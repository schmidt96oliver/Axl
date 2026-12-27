using AxlCompiler.Mir;

namespace AxlCompiler.Optimization;

/// <summary>
/// Runs and orchestrates all optimization on a <see cref="MirProgram"/>.
/// </summary>
public class Optimizer(DecisionLog? decisionLog = null)
{
    public void Run(MirProgram program)
    {
        new OwnershipPass(program, decisionLog).Run();
        new LastCopyPass(program, decisionLog).Run();
    }
}