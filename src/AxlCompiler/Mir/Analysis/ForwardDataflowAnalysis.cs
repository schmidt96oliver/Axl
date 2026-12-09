using AxlCompiler.Binding;

namespace AxlCompiler.Mir.Analysis;

public abstract class ForwardDataflowAnalysis<TState>(MutMirFunction function)
{
    protected MutMirFunction Function { get; } = function;

    /// <summary>
    /// No entry means the block has not been seen.
    /// </summary>
    private readonly Dictionary<MutBasicBlock, TState> _inStates = [];

    protected abstract TState EntryState { get; }


    protected virtual void Run()
    {
        Solve();
        Check();
    }

    private void Solve()
    {
        _inStates[Function.Entry] = EntryState;

        var worklist = new Queue<MutBasicBlock>();
        worklist.Enqueue(Function.Entry);

        while (worklist.TryDequeue(out var block))
        {
            if (block.Terminator is null) continue;
            
            var outState = TransferBlock(block, _inStates[block]);

            foreach (var successor in Successors(block))
            {
                if (_inStates.TryGetValue(successor, out var currentInState))
                {
                    // Block has already been seen. Only add to worklist, when
                    // state has been updated.
                    
                    var newInState = Join(outState, currentInState);
                    if (AreEqual(currentInState, newInState)) continue;

                    _inStates[successor] = newInState;
                    worklist.Enqueue(successor);
                }
                else
                {
                    // Block has not been seen yet.
                    
                    _inStates[successor] = outState;
                    worklist.Enqueue(successor);
                }
            }
        }
    }

    protected virtual TState TransferBlock(MutBasicBlock block, TState state)
    {
        foreach (var instruction in block.Instructions)
            state = TransferInstruction(instruction, state);
        
        if (block.Terminator is { })
            state = TransferTerminator(block.Terminator, state);

        return state;
    }

    protected abstract TState TransferInstruction(Instruction instruction, TState state);

    protected abstract TState TransferTerminator(Terminator terminator, TState state);

    
    protected virtual IEnumerable<MutBasicBlock> Successors(MutBasicBlock block) => block.Terminator switch
    {
        Terminator.Branch { Condition: Operand.Const { Value: true } } constTrueBranch
            => [constTrueBranch.True],
        Terminator.Branch { Condition: Operand.Const { Value: false } } constFalseBranch
            => [constFalseBranch.False],
        Terminator.SwitchEnum { Operand: Operand.Const { Value: ConstVariantValue { Variant: var variant } } } constSwitchEnum
            => [constSwitchEnum.JumpPairs.First(pair => pair.Item1 == variant).Item2],
        
        null => [],
        _ => block.Terminator.Successors,
    };
    
    
    private void Check()
    {
        foreach (var block in Function.BasicBlocks)
        {
            if (!_inStates.TryGetValue(block, out var state))
                continue;

            foreach (var instruction in block.Instructions)
            {
                CheckInstruction(instruction, state);
                state = TransferInstruction(instruction, state);
            }

            if (block.Terminator is { })
                CheckTerminator(block.Terminator, state);
        }
    }

    protected abstract void CheckInstruction(Instruction instruction, TState state);
    
    protected abstract void CheckTerminator(Terminator terminator, TState state);

    

    protected abstract TState Join(TState a, TState b);

    protected abstract bool AreEqual(TState a, TState b);
}