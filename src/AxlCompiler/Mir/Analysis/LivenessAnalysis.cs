namespace AxlCompiler.Mir.Analysis;

public sealed class LivenessAnalysis
{
    private readonly MutMirFunction _function;
    private BitSetMap<LocalDef> _locals;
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
    /// If <paramref name="local"/> is read after the given position. For
    /// <c>x = copy x</c>, returns false on x.
    /// </summary>
    public bool IsReadAfter(LocalDef local, MutBasicBlock block, int instruction)
    {
        Guard.InRange(instruction >= 0 && instruction < block.Instructions.Count);
        //TODO: Handle references correctly (local is alive as long as any references or itself)
        
        var live = _outStates[block];
        for (var i = block.Instructions.Count - 1; i > instruction; i--)
            live = TransferInstruction(live, block.Instructions[i]);

        var isWrittenHere = block.Instructions[instruction].Targets.Any(t => t is Place.Local localPlace && localPlace.Def == local);
        return !isWrittenHere && _locals.Contains(live, local);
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
        foreach (var targetLocal in instruction.Targets.OfType<Place.Local>())
            live = _locals.Without(live, targetLocal.Def);
        
        // Operands can only read, so order doesn't matter.
        foreach (var operand in instruction.Operands)
            live = TransferOperand(live, operand);

        return live;
    }

    private BitSet TransferOperand(BitSet live, Operand operand) => operand switch
    {
        Operand.Copy { Place.Root: Place.Local localPlace } => _locals.With(live, localPlace.Def),
        Operand.Move { Place.Root: Place.Local localPlace } => _locals.With(live, localPlace.Def),
        Operand.Borrow { Place.Root: Place.Local localPlace } => _locals.With(live, localPlace.Def),
        Operand.Ref { Place.Root: Place.Local localPlace } => _locals.With(live, localPlace.Def),

        _ => live,
    };
}