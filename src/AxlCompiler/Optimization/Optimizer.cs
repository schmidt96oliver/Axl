using AxlCompiler.Mir;

namespace AxlCompiler.Optimization;

public readonly record struct AfterPassEventData(string PassName, MirProgram Program);

/// <summary>
/// Runs and orchestrates all optimization on a <see cref="MirProgram"/>.
/// </summary>
public class Optimizer(DecisionLog? decisionLog = null)
{
    public event Action<AfterPassEventData>? AfterPass;
    
    public void Run(MirProgram program)
    {
        new OwnershipPass(program, decisionLog).Run();
        AfterPass?.Invoke(new (nameof(OwnershipPass), program));
        
        new LastCopyPass(program, decisionLog).Run();
        AfterPass?.Invoke(new (nameof(LastCopyPass), program));
    }
}