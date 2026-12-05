using AxlCompiler.Symbols;

namespace AxlCompiler.Mir.Interpreter;

public sealed class StructValue(TypeSymbol symbol)
{
    public TypeSymbol Symbol { get; } = symbol;
    public readonly Dictionary<FieldSymbol, object> Fields = [];
}