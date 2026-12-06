namespace AxlCompiler.Mir.Interpreter;

public sealed class Frame : IDisposable
{
    private readonly Dictionary<LocalDef, object?> _localValues = [];
    private bool _alive = true;

    public object Read(LocalDef local)
    {
        Guard.IsState(_alive);
        return _localValues.TryGetValue(local, out var value) && value is { }
            ? value
            : throw new InvalidOperationException($"Local {local} has not been assigned before read.");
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