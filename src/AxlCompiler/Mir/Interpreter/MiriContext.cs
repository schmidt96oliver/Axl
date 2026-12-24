using AxlCompiler.Binding;
using AxlCompiler.Symbols;

namespace AxlCompiler.Mir.Interpreter;

public sealed class MiriBenchmark
{
    public int ExecutedInstructions { get; private set; }

    public int ExecutedCalls { get; private set; }

    public int Allocations { get; private set; }

    public int UsedFuel { get; private set; }

    public int CopiedArrays { get; private set; }


    internal void AddInstruction() => ExecutedInstructions++;
    internal void AddCall() => ExecutedCalls++;
    internal void UseFuel() => UsedFuel++;
    internal void AddAllocation() => Allocations++;
    internal void AddArrayCopy() => CopiedArrays++;
}

/// <param name="Fuel">
/// Used to prevent Miri from hitting infinite loops. Fuel will be taken for backward
/// jumps and calls. It might still overcount.
/// </param>
/// <param name="TryGetConstEvaluation">
/// The callback for evaluation <see cref="Operand.ConstEval"/>. If it returns
/// <c>null</c> for a specific <see cref="ConstSymbol"/>, Miri will stop
/// with <see cref="MiriResult.CannotEvaluateConst"/>. If <paramref name="TryGetConstEvaluation"/>
/// is <c>null</c>, Miri will run constants like a static fun.
/// </param>
public sealed record MiriContext(
    TypeSymbol UnitType,
    Stream StdIn,
    Stream StdOut,
    Stream StdErr,
    int? Fuel,
    Func<ConstSymbol, ConstValue?>? TryGetConstEvaluation,
    MiriBenchmark? Benchmark = null);