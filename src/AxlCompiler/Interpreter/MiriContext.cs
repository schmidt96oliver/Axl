using System.Collections.Immutable;
using AxlCompiler.Binding;
using AxlCompiler.Mir;
using AxlCompiler.Symbols;

namespace AxlCompiler.Interpreter;

public sealed class MiriRecorder(bool recordArrayCopies = false)
{
    public readonly record struct ArrayCopy(string Array, string CopyLocation, ImmutableArray<string> ShareLocations);
    
    private readonly Dictionary<ArrayValue, List<string>> _arrayShares = [];
    private readonly List<ArrayCopy> _arrayCopies = [];
    
    
    public int ExecutedInstructions { get; private set; }

    public int ExecutedCalls { get; private set; }

    public int Allocations { get; private set; }

    public int UsedFuel { get; private set; }

    public int CopiedArrays => recordArrayCopies 
        ? _arrayCopies.Count 
        : throw new InvalidOperationException("Array copies are not recorded.");

    public IEnumerable<ArrayCopy> ArrayCopies => recordArrayCopies
        ? _arrayCopies
        : throw new InvalidOperationException("Array copies are not recorded.");


    internal void Instruction() => ExecutedInstructions++;
    internal void Call() => ExecutedCalls++;
    internal void UseFuel() => UsedFuel++;
    internal void Allocation() => Allocations++;

    internal void ArrayShared(ArrayValue array, Frame frame)
    {
        if (!recordArrayCopies) return;
        
        if (_arrayShares.TryGetValue(array, out var shares))
            shares.Add(frame.LocationText);
        else
            _arrayShares[array] = [frame.LocationText];
    }

    internal void ArrayCopied(Pointer array, Frame frame)
    {
        if (!recordArrayCopies) return;
        
        var value = (ArrayValue)Miri.Read(array);
        var shares = _arrayShares.GetValueOrDefault(value);
        _arrayCopies.Add(new ArrayCopy(array.ToString(), frame.LocationText, shares is { } ? [.. shares] : []));
    }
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
public sealed record MiriContext(Stream StdIn,
    Stream StdOut,
    Stream StdErr,
    int? Fuel,
    Func<ConstSymbol, ConstValue?>? TryGetConstEvaluation,
    MiriRecorder? Benchmark = null);