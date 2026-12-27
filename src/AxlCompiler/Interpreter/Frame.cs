using AxlCompiler.Mir;

namespace AxlCompiler.Interpreter;

public sealed class Frame(MutMirFunction function) : IDisposable
{
    private readonly Dictionary<LocalDef, object?> _localValues = [];
    private bool _alive = true;

    public MirFormatter Formatter
    {
        get
        {
            field ??= new MirFormatter(Function);
            return field;
        }
    }
    
    /// <summary>
    /// The function this frame is executing.
    /// </summary>
    public MutMirFunction Function { get; } = function;

    /// <summary>
    /// The block this frame is currently in.
    /// </summary>
    public MutBasicBlock CurrentBlock = function.Entry;

    public string LocationText 
        => $"{Function.DisplayName}: {Formatter.FormatBlockName(CurrentBlock)}, {CurrentInstruction?.ToString() ?? "terminator"}";
    
    /// <summary>
    /// The instruction this frame is currently at.
    /// <c>null</c> for the terminator.
    /// </summary>
    public int? CurrentInstruction = 0;

    public object Read(LocalDef local)
    {
        Guard.IsState(_alive);
        return _localValues.TryGetValue(local, out var value) && value is { }
            ? value
            : throw new InvalidOperationException($"Local {Formatter.FormatLocalName(local)} has not been assigned before read.");
    }

    public void Store(LocalDef local, object value)
    {
        Guard.IsState(_alive);
        _localValues[local] = value;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _alive = false;
    }
}