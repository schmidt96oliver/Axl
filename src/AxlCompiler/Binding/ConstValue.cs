using System.Collections.Frozen;
using System.Collections.Immutable;
using AxlCompiler.Symbols;

namespace AxlCompiler.Binding;

public union ConstValue(byte, int, long, float, double, bool, ConstUnsafeMutBufferU8Value, ConstStructValue, ConstVariantValue, ConstArrayValue);

public class ConstUnsafeMutBufferU8Value(byte[] array)
{
    public byte[] Array { get; } = array;
}

public sealed class ConstArrayValue(ImmutableArray<ConstValue> values)
{
    public ImmutableArray<ConstValue> Values { get; } = values;
}

public sealed class ConstStructValue(FrozenDictionary<FieldSymbol, ConstValue> fieldValues)
{
    public FrozenDictionary<FieldSymbol, ConstValue> FieldValues { get; } = fieldValues;
}

public sealed class ConstVariantValue(VariantSymbol variant, ConstValue payload)
{
    public VariantSymbol Variant { get; } = variant;
    public ConstValue Payload { get; } = payload;
}