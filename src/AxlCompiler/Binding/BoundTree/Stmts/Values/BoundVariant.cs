using AxlCompiler.Symbols;
using AxlCompiler.Syntax;

namespace AxlCompiler.Binding.BoundTree;

public sealed class BoundVariant(VariantSymbol variant, BoundValue payload, SyntaxNode? syntax)
    : BoundValue(syntax), IBoundSymbolRef
{
    public VariantSymbol Variant { get; } = variant;

    public BoundValue Payload { get; } = payload;

    /// <inheritdoc />
    public override TypeSymbol Type => Variant.Owner;

    /// <inheritdoc />
    public override IEnumerable<BoundStmt> GetChildren()
        => [];

    /// <inheritdoc />
    public Symbol Symbol => Variant;
}