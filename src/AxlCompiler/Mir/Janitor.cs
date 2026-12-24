using System.Diagnostics;
using AxlCompiler.Binding;
using AxlCompiler.Symbols;

namespace AxlCompiler.Mir;

/// <summary>
/// Performs basic cleanup on a <see cref="MirProgram"/>.
/// </summary>
public sealed class Janitor
{
    // A single Janitor instance runs on the function. Whole program cleanup is
    // done by static methods, but they only remove unused functions.
    
    private readonly MutMirFunction _function;
    private readonly HashSet<MutBasicBlock> _reachableBlocks = [];
    private readonly HashSet<LocalDef> _usedLocals = [];
    
    private readonly HashSet<BodyOwner> _seenCalls = [];

    private Janitor(MutMirFunction function)
    {
        _function = function;
    }

    public static void Clean(MirProgram program)
    {
        while (CleanSingleRound(program))
        {
        }
        Validator.AssertValid(program, MirStage.Cleaned);
    }

    /// <summary>
    /// Returns whether anything has changed.
    /// </summary>
    private static bool CleanSingleRound(MirProgram program)
    {
        HashSet<BodyOwner> seenCalls = [program.EntryOwner];
        Queue<BodyOwner> worklist = [];
        worklist.Enqueue(program.EntryOwner);

        var hasChanges = false;
        while (worklist.TryDequeue(out var fun))
        {
            var janitor = new Janitor(program.GetMirFunction(fun));
            if (janitor.CleanFunction())
                hasChanges = true;
            
            foreach (var unseenCall in janitor._seenCalls.Except(seenCalls))
            {
                worklist.Enqueue(unseenCall);
                seenCalls.Add(unseenCall);
            }
        }

        // Remove unused functions
        var unusedFunctions = program.BodyOwners.Except(seenCalls).ToArray();
        foreach (var unusedFunction in unusedFunctions)
            program.Remove(unusedFunction);
        
        return hasChanges;
    }
    
    /// <summary>
    /// Returns whether anything has changed.
    /// </summary>
    private bool CleanFunction()
    {
        var previousVersion = _function.Version;
        
        // Return place and parameter must not be removed
        _usedLocals.Add(_function.Return);
        foreach (var param in _function.Parameters)
            _usedLocals.Add(param);
        
        // The entry block must follow trampolines, because it might one itself.
        _function.Entry = FollowTrampolines(_function.Entry);
        
        VisitBlock(_function.Entry);

        // Remove blocks and locals which have not been seen
        _function.RemoveAllBasicBlocks(block => !_reachableBlocks.Contains(block));
        _function.RemoveAllLocals(local => !_usedLocals.Contains(local));

        // Block merging must happen after everything else, because other passes
        // might change the predecessor list and they provide good ground for merging.
        MergeBlocks();
        
        return _function.Version != previousVersion;
    }

    /// <summary>
    /// Returns all predecessors. <c>null</c> as a predecessor means, that
    /// the block is an entry.
    /// </summary>
    private Dictionary<MutBasicBlock, HashSet<MutBasicBlock?>> CalculatePredecessors()
    {
        var predecessors = _function.BasicBlocks.ToDictionary(b => b, _ => new HashSet<MutBasicBlock?>());
        foreach (var block in _function.BasicBlocks)
        foreach (var successor in block.Terminator?.Successors ?? [])
            predecessors[successor].Add(block);

        predecessors[_function.Entry].Add(null);

        return predecessors;
    }

    private void MergeBlocks()
    {
        var predecessors = CalculatePredecessors();
        var worklist = new Queue<MutBasicBlock>();
        var seen = new HashSet<MutBasicBlock>();
        
        worklist.Enqueue(_function.Entry);
        while (worklist.TryDequeue(out var block))
        {
            if (block.Terminator is Terminator.Goto { Block: var next } && predecessors[next].Count == 1)
            {
                if (next == block)
                {
                    // The block has the form
                    //  bb0: ... goto bb0
                    // So we don't do anything here.
                    continue;
                }
                
                // We are it's predecessor
                Debug.Assert(predecessors[next].First() == block);

                // Drop its instructions and terminator here
                foreach (var instruction in next.Instructions)
                    block.Add(instruction);
                block.Terminator = next.Terminator;

                // The next block is stale now
                _function.RemoveBasicBlock(next);
                predecessors.Remove(next);

                // All block that had the merged block as its predecessor, now
                // have _us_ as its predecessor.
                foreach (var (_, otherPredecessors) in predecessors)
                {
                    if (otherPredecessors.Remove(next))
                        otherPredecessors.Add(block);
                }
                
                // This block could be merged again
                worklist.Enqueue(block);
            }
            else
            {
                foreach (var successor in block.Terminator?.Successors ?? [])
                {
                    if (seen.Add(successor)) worklist.Enqueue(successor);
                }
            }
        }
    }
    
    private void VisitBlock(MutBasicBlock block)
    {
        if (!_reachableBlocks.Add(block))
            return;

        // Visit instructions
        for (var i = block.Instructions.Count - 1; i >= 0; i--)
        {
            var instruction = block.Instructions[i];
            VisitInstruction(instruction);
            if (CanRemoveInstruction(instruction))
                block.RemoveAt(i);
        }

        // Fold the terminator and visit
        block.Terminator = FoldTerminator(block.Terminator);
        if (block.Terminator is null)
            return;

        block.Terminator = block.Terminator.ReplaceSuccessors(FollowTrampolines);

        foreach (var usedLocal in block.Terminator.Operands.SelectMany(GetUsedLocals))
            _usedLocals.Add(usedLocal.Def);
        foreach (var successor in block.Terminator.Successors)
            VisitBlock(successor);
    }

    private void VisitInstruction(Instruction instruction)
    {
        if (instruction is Instruction.Call { Fun: var fun })
            _seenCalls.Add(fun);

        // Const evals would mean we have to visit more functions, but
        // these should be evaluated by now.
        Debug.Assert(instruction.Operands.All(o => o is not Operand.ConstEval));

        foreach (var local in GetUsedLocals(instruction))
            _usedLocals.Add(local.Def);
    }

    private bool CanRemoveInstruction(Instruction instruction) => instruction switch
    {
        // These have no side effects if they assign to discard
        Instruction.Assign or Instruction.NewClass or Instruction.NewStruct or 
            Instruction.Operator or Instruction.OperatorWithOverflow or Instruction.Variant
            => instruction.Targets.All(t => t is Place.Discard),

        // panicif never panics if false
        Instruction.PanicIf panicIf => panicIf.Condition is Operand.Const { Value: false },

        // Calls and vmcalls might have side effects
        Instruction.Call or Instruction.VmCall => false,
    };


    private Terminator? FoldTerminator(Terminator? terminator) => terminator switch
    {
        Terminator.SwitchEnum { Operand: Operand.Const { Value: ConstVariantValue { Variant: var constVariant } } } switchEnum
            => new Terminator.Goto(
                switchEnum.JumpPairs.First(pair => pair.Item1 == constVariant).Item2,
                switchEnum.Syntax),
        
        Terminator.SwitchEnum { JumpPairs.Length: > 0 } switchEnum when switchEnum.JumpPairs.All(pair => pair.Item2 == switchEnum.JumpPairs[0].Item2)
            => new Terminator.Goto(switchEnum.JumpPairs[0].Item2, switchEnum.Syntax),

        Terminator.Branch { Condition: Operand.Const { Value: true } } branch
            => new Terminator.Goto(branch.True, branch.Syntax),
        Terminator.Branch { Condition: Operand.Const { Value: false } } branch
            => new Terminator.Goto(branch.False, branch.Syntax),
        Terminator.Branch branch when branch.True == branch.False
            => new Terminator.Goto(branch.True, branch.Syntax),

        Terminator.Goto { Block.Instructions.Count: 0 } @goto 
            => @goto.Block.Terminator,
        
        _ => terminator,
    };

    private MutBasicBlock FollowTrampolines(MutBasicBlock start)
    {
        // A trampoline is a block that just jumps. It is of the form
        //  bb0:
        //    goto bb1

        var seen = new HashSet<MutBasicBlock>();
        
        var current = start;
        while (true)
        {
            if (current.Instructions.Count == 0 && current.Terminator is Terminator.Goto @goto)
            {
                // If we happen upon a cycle, stop one short of it.
                // This happens for while (true) { } for example.
                if (!seen.Add(current))
                    return current;
                current = @goto.Block;
            }
            else
                return current;
        }
    }
    
    
    private IEnumerable<Place.Local> GetUsedLocals(Instruction instruction)
        => [.. instruction.Targets.SelectMany(GetUsedLocals), .. instruction.Operands.SelectMany(GetUsedLocals)];

    private IEnumerable<Place.Local> GetUsedLocals(Operand operand) => operand switch
    {
        Operand.Copy copy => GetUsedLocals(copy.Place),
        Operand.Move move => GetUsedLocals(move.Place),
        Operand.Borrow borrow => GetUsedLocals(borrow.Place),
        Operand.Ref @ref => GetUsedLocals(@ref.Place),
        Operand.Const or Operand.ConstEval => [],
        Operand.Unreachable or Operand.Error => [],
    };

    private IEnumerable<Place.Local> GetUsedLocals(Place place) => place switch
    {
        Place.Local local => [local],
        Place.Deref deref => GetUsedLocals(deref.Reference),
        Place.Field field => GetUsedLocals(field.Receiver),
        Place.Payload payload => GetUsedLocals(payload.Subject),
        Place.Discard or Place.Error => [],
    };
}