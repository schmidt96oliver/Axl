using AxlCompiler.Symbols;

namespace AxlCompiler.Interpreter;

public sealed class ClassValue(TypeSymbol symbol)
{
    public TypeSymbol Symbol { get; } = symbol;
    public readonly Dictionary<FieldSymbol, object> Fields = [];
}