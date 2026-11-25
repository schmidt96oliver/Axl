using AxlCompiler.Symbols;

namespace AxlCompiler.Mir.Interpreter;

public sealed class BufferValue(object?[] array)
{
    public object?[] Array { get; } = array;
}

public sealed class StructValue(TypeSymbol symbol)
{
    public TypeSymbol Symbol { get; } = symbol;
    public readonly Dictionary<FieldSymbol, object> Fields = [];
}

public sealed class ClassValue(TypeSymbol symbol)
{
    public TypeSymbol Symbol { get; } = symbol;
    public readonly Dictionary<FieldSymbol, object> Fields = [];
}