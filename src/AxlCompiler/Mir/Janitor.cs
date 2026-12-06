using System.Net.Http.Headers;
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
    private readonly HashSet<BodyOwner> _seenCalls;

    private Janitor(MutMirFunction function, HashSet<BodyOwner> seenCalls)
    {
        _function = function;
        _seenCalls = seenCalls;
    }

    public static void Clean(MirProgram program)
    {
        var hasChanges = true;
        while (hasChanges)
        {
            hasChanges = false;
            HashSet<BodyOwner> seenCalls = [program.EntryOwner];
            foreach (var function in program.MirFunctions)
            {
                var janitor = new Janitor(function, seenCalls);
                if (janitor.CleanFunction())
                    hasChanges = true;
            }
            
            // Remove unused functions
            var unusedFunctions = program.BodyOwners.Except(seenCalls).ToArray();
            foreach (var unusedFunction in unusedFunctions)
                program.Remove(unusedFunction);
        }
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
        
        VisitBlock(_function.Entry);

        // Remove blocks and locals which have not been seen
        _function.RemoveAllBasicBlocks(block => !_reachableBlocks.Contains(block));
        _function.RemoveAllLocals(local => !_usedLocals.Contains(local));

        return _function.Version != previousVersion;
    }

    private void VisitBlock(MutBasicBlock block)
    {
        if (!_reachableBlocks.Add(block))
            return;

        foreach (var instruction in block.Instructions)
        {
            if (instruction is Instruction.Call { Fun: var fun })
                _seenCalls.Add(fun);
            
            // Add constevals to seen calls as well, although at this stage,
            // they should not be in the mir. Just for resilience :).
            foreach (var constEval in instruction.Operands.OfType<Operand.ConstEval>())
                _seenCalls.Add(constEval.ConstSymbol);
            
            foreach (var local in GetUsedLocals(instruction))
                _usedLocals.Add(local.Def);
        }
        
        switch (block.Terminator)
        {
            case Terminator.Goto @goto:
                VisitBlock(@goto.Block);
                break;
            
            case Terminator.SwitchEnum switchEnum:
                foreach (var pair in switchEnum.JumpPairs)
                    VisitBlock(pair.Item2);
                break;

            case Terminator.Branch branch:
                if (branch.Condition is Operand.Const { Value: true })
                {
                    VisitBlock(branch.True);
                    block.Terminator = new Terminator.Goto(branch.True, branch.Syntax);
                }
                else if (branch.Condition is Operand.Const { Value: false })
                {
                    VisitBlock(branch.False);
                    block.Terminator = new Terminator.Goto(branch.False, branch.Syntax);
                }
                else
                {
                    foreach (var usedLocal in GetUsedLocals(branch.Condition))
                        _usedLocals.Add(usedLocal.Def);
                    
                    VisitBlock(branch.True);
                    VisitBlock(branch.False);
                }

                break;

            case null:
            case Terminator.Return:
            case Terminator.MissingReturn:
            case Terminator.Unreachable:
                break;
        }
    }

    private IEnumerable<Place.Local> GetUsedLocals(Instruction instruction)
        => [.. instruction.Targets.SelectMany(GetUsedLocals), .. instruction.Operands.SelectMany(GetUsedLocals)];

    private IEnumerable<Place.Local> GetUsedLocals(Operand operand) => operand switch
    {
        Operand.Copy copy => GetUsedLocals(copy.Place),
        Operand.Ref @ref => GetUsedLocals(@ref.Place),
        Operand.Const or Operand.ConstEval => [],
        Operand.Unreachable or Operand.Error => [],
    };

    private IEnumerable<Place.Local> GetUsedLocals(Place place) => place switch
    {
        Place.Local local => [local],
        Place.Deref deref => GetUsedLocals(deref.Reference),
        Place.Field field => GetUsedLocals(field.Receiver),
        Place.Discard or Place.Error => [],
    };
}