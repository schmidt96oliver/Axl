using System.Runtime.InteropServices;
using AxlCompiler.Symbols;

namespace AxlCompiler.Mir.Interpreter;

public sealed class StructValue(TypeSymbol symbol)
{
    public TypeSymbol Symbol { get; } = symbol;


    private readonly Dictionary<FieldSymbol, object> _fields = [];

    public IReadOnlyDictionary<FieldSymbol, object> FieldValues => _fields.AsReadOnly();

    public ref object FieldRef(FieldSymbol field)
    {
        return ref CollectionsMarshal.GetValueRefOrAddDefault(_fields, field, out _)!;
    }
}