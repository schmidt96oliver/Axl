using AxlCompiler.Symbols;
using AxlCompiler.Syntax;

namespace AxlCompiler.Binding.BoundTree;

public sealed class BoundVariantPattern(VariantSymbol variant, SyntaxNode? syntax)
    : BoundPattern(syntax)
{
    public VariantSymbol Variant { get; } = variant;

    /// <inheritdoc />
    public override TypeSymbol InputType => Variant.Owner;
}