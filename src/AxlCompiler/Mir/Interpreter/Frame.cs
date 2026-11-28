namespace AxlCompiler.Mir.Interpreter;

public sealed class Frame(int capacity) : IDisposable
{
    private readonly object?[] _localValues = new object?[capacity];
    private bool _alive = true;

    public object Read(LocalId local)
    {
        Guard.IsState(_alive);
        return _localValues[local.Value] ?? throw new InvalidOperationException(
            $"Local {local} has not been assigned before read.");
    }

    public void Store(LocalId local, object value)
    {
        Guard.IsState(_alive);
        _localValues[local.Value] = value;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _alive = false;
    }
}