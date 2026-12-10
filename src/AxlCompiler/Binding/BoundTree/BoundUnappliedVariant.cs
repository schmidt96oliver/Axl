using AxlCompiler.Symbols;
using AxlCompiler.Syntax;

namespace AxlCompiler.Binding.BoundTree;

public sealed class BoundUnappliedVariant(VariantSymbol variant, SyntaxNode? syntax)
    : BoundNode(syntax), IBoundSymbolRef
{
    public VariantSymbol Variant { get; } = variant;

    /// <inheritdoc />
    public Symbol Symbol => Variant;
}