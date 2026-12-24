namespace AxlCompiler.Mir.Interpreter;

public sealed class ArrayValue(object?[] values)
{
    public object?[] Values { get; } = values;

    /// <summary>
    /// Simulates copy-on-write. A copy of this value will set
    /// <see cref="IsShared"/> and the next write to it will actually
    /// copy the array.
    /// </summary>
    public bool IsShared { get; set; } = false;

    public ArrayValue Copy(Func<object, object> copyElement) 
        => new([.. Values.Select(val => val is { } ? copyElement(val) : val)]);
}