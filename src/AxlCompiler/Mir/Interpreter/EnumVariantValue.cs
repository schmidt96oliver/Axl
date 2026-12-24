using AxlCompiler.Symbols;

namespace AxlCompiler.Mir.Interpreter;

public sealed class EnumVariantValue(VariantSymbol variant, object payload)
{
    public VariantSymbol Variant { get; } = variant;
    
    
    private object _payload = payload;

    public ref object PayloadRef()
    {
        return ref _payload;
    }
}