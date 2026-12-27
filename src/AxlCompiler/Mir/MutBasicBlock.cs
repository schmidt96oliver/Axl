using System.Collections.Immutable;

namespace AxlCompiler.Mir;

public sealed class MutBasicBlock(MutMirFunction mirFunction, string debugLabel = "")
{
    private readonly List<Instruction> _instructions = [];
    
    public MutMirFunction MirFunction { get; } = mirFunction;
    public string DebugLabel { get; } = debugLabel;
    public IReadOnlyList<Instruction> Instructions => _instructions;


    public Terminator? Terminator
    {
        get;
        set
        {
            if (field != value)
                MirFunction.CfgVersion++;
            
            field = value;
        }
    }
    
    public ImmutableArray<MutBasicBlock> Successors => Terminator?.Successors ?? [];

    public void Add(Instruction instruction)
    {
        _instructions.Add(instruction);
        
        // Adding an instruction does not change the CFG.
        MirFunction.Version++;
    }

    public void ReplaceAt(int i, Instruction newInstruction)
    {
        Guard.InRange(i >= 0 && i < Instructions.Count);
        if (Instructions[i] == newInstruction)
            return;
        
        _instructions[i] = newInstruction;
        MirFunction.Version++;
    }

    public void RemoveAt(int i)
    {
        _instructions.RemoveAt(i);
        MirFunction.Version++;
    }
}