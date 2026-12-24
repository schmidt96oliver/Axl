namespace AxlCompiler;

/// <summary>
/// Used to return a sentinel value from non-returning C# method
/// in order to use exhaustive switch expressions.
/// </summary>
public readonly record struct Void
{
    public T Return<T>(T value) => value;
}