using System.Runtime.InteropServices;
using AxlCompiler.Symbols;

namespace AxlCompiler.Mir.Interpreter;

public sealed class StructValue(TypeSymbol symbol)
{
    public TypeSymbol Symbol { get; } = symbol;

    public ValueFlag Flag { get; set; } = ValueFlag.Owned;

    private readonly Dictionary<FieldSymbol, object> _fields = [];

    public IReadOnlyDictionary<FieldSymbol, object> FieldValues => _fields.AsReadOnly();

    public ref object FieldRef(FieldSymbol field, ValueAccess access)
    {
        if (Flag is ValueFlag.Moved)
            throw new InvalidOperationException("Invalid access on moved struct.");
        if (Flag is ValueFlag.Borrowed && access is ValueAccess.Write)
            throw new InvalidOperationException("Invalid write on borrowed struct.");
        return ref CollectionsMarshal.GetValueRefOrAddDefault(_fields, field, out _)!;
    }
}