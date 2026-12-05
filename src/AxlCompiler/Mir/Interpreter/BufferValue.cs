namespace AxlCompiler.Mir.Interpreter;

public sealed class BufferValue(object?[] array, bool isFrozen)
{
    public ReadOnlySpan<object?> ReadOnly => array;

    /// <summary>
    /// Returns the array as is. Panics, if the buffer is frozen.
    /// </summary>
    public object?[] Mutable
    {
        get
        {
            if (IsFrozen) throw new PanicException("Store in frozen memory.");
            return array;
        }
    }

    public int Length => array.Length;
    
    public bool IsFrozen { get; private set; } = isFrozen;

    public void Freeze()
        => IsFrozen = true;
}