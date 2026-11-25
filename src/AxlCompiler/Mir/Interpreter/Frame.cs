namespace AxlCompiler.Mir.Interpreter;

public sealed class Frame(int capacity) : IDisposable
{
    private readonly object?[] _localValues = new object?[capacity];
    private bool _alive = true;

    public object Read(Place.Local local)
    {
        Guard.IsState(_alive);
        return _localValues[local.Id.Value] ?? throw new InvalidOperationException(
            $"Local {local.Id} has not been assigned before read.");
    }

    public void Store(Place.Local local, object value)
    {
        Guard.IsState(_alive);
        _localValues[local.Id.Value] = value;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _alive = false;
    }
}