namespace AxlCompiler.Mir.Analysis;

public sealed class LivenessAnalysis
{
    private readonly MutMirFunction _function;
    private readonly BitSetMap<LocalDef> _locals;
    private Dictionary<MutBasicBlock, BitSet> _outStates = [];

    private LivenessAnalysis(MutMirFunction function)
    {
        _function = function;
        _locals = new BitSetMap<LocalDef>([.. function.Locals]);
    }

    public static LivenessAnalysis Of(MutMirFunction function)
    {
        var analysis = new LivenessAnalysis(function);
        analysis.Solve();
        return analysis;
    }

    /// <summary>
    /// If the value that <paramref name="local"/> carries before the given instruction is read after it. For
    /// <c>x = copy x</c> followed by a use of x, returns false. This is the
    /// only difference to <see cref="IsBindingLiveAfter"/>.
    /// </summary>
    public bool IsValueLiveAfter(LocalDef local, MutBasicBlock block, int instruction)
    {
        Guard.InRange(instruction >= 0 && instruction < block.Instructions.Count);
        
        var isWrittenHere = block.Instructions[instruction].Targets.Any(t => t is Place.Local localPlace && localPlace.Def == local);
        return !isWrittenHere && IsBindingLiveAfter(local, block, instruction);
    }

    /// <summary>
    /// If <paramref name="local"/> is read after the given position. For
    /// <c>x = copy x</c> followed by a use of x, returns true. This is the
    /// only difference to <see cref="IsValueLiveAfter"/>.
    /// </summary>
    public bool IsBindingLiveAfter(LocalDef local, MutBasicBlock block, int instruction)
    {
        Guard.InRange(instruction >= 0 && instruction < block.Instructions.Count);

        // Note: As long as references are not storable, we don't need to care about them:
        //       They are either passed through an operand to a call and are immediately
        //       dead thereafter. Or they are obtained from the outside through a mut returning
        //       call, in which case the local that holds the reference is tracked.

        var live = _outStates[block];
        for (var i = block.Instructions.Count - 1; i > instruction; i--)
            live = TransferInstruction(live, block.Instructions[i]);

        return _locals.Contains(live, local);
    }

    public bool IsLiveAfterTerminator(LocalDef local, MutBasicBlock block)
    {
        var live = _outStates[block];
        return _locals.Contains(live, local);
    }
    
    
    
    private void Solve()
    {
        _outStates = _function.BasicBlocks.ToDictionary(block => block, _ => BitSet.Empty);
        
        var worklist = new Queue<MutBasicBlock>();
        foreach (var block in _function.BasicBlocks)
            worklist.Enqueue(block);

        while (worklist.TryDequeue(out var block))
        {
            var outState = _outStates[block];
            var inState = TransferBlock(outState, block);

            foreach (var predecessor in _function.PredecessorsOf(block))
            {
                var predecessorState = _outStates[predecessor];
                var newPredecessorState = Join(inState, predecessorState);
                if (newPredecessorState != predecessorState)
                {
                    _outStates[predecessor] = newPredecessorState;
                    if (!worklist.Contains(predecessor)) worklist.Enqueue(predecessor);
                }
            }
        }
    }

    private BitSet Join(BitSet a, BitSet b)
        => a | b;

    private BitSet TransferBlock(BitSet live, MutBasicBlock block)
    {
        // Work bottom-to-top
        foreach (var operand in block.Terminator?.Operands ?? [])
            live = TransferOperand(live, operand);
        
        foreach (var instruction in block.Instructions.Reverse())
            live = TransferInstruction(live, instruction);

        return live;
    }

    private BitSet TransferInstruction(BitSet live, Instruction instruction)
    {
        // Writes unset the targeted local
        foreach (var target in instruction.Targets)
        {
            // Writes to projections - e.g. `a.field = ...` - are keep the variable live.
            if (target is Place.Local local)
                live = _locals.Without(live, local.Def);
            else
                live = TransferPlaceRead(live, target);
        }
        
        // Operands can only read, so order doesn't matter.
        foreach (var operand in instruction.Operands)
            live = TransferOperand(live, operand);

        return live;
    }

    private BitSet TransferOperand(BitSet live, Operand operand) => operand switch
    {
        Operand.Copy copy => TransferPlaceRead(live, copy.Place),
        Operand.Borrow borrow => TransferPlaceRead(live, borrow.Place),
        Operand.Move move => TransferPlaceRead(live, move.Place),
        Operand.Ref @ref => TransferPlaceRead(live, @ref.Place),

        _ => live,
    };

    private BitSet TransferPlaceRead(BitSet live, Place read)
        => read.BaseLocal is { } local ? _locals.With(live, local) : live;
}