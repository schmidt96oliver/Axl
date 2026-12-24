using AxlCompiler.Symbols;

namespace AxlCompiler.Mir.Interpreter;

public sealed class EnumVariantValue(VariantSymbol variant, object payload)
{
    public VariantSymbol Variant { get; } = variant;
    
    public ValueFlag Flag { get; set; } = ValueFlag.Owned;
    
    private object _payload = payload;

    public ref object PayloadRef(ValueAccess access)
    {
        if (Flag is ValueFlag.Moved)
            throw new InvalidOperationException("Invalid access on moved enum.");
        if (Flag is ValueFlag.Borrowed && access is ValueAccess.Write)
            throw new InvalidOperationException("Invalid write into borrowed enum variant.");
        return ref _payload;
    }
}