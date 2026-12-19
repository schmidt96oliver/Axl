using AxlCompiler.Symbols;
using AxlCompiler.Syntax;

namespace AxlCompiler.Binding.BoundTree;

public sealed class BoundVariantRef(BoundVariant variant, SyntaxNode? syntax = null) 
    : BoundValue(syntax)
{
    public BoundVariant Variant { get; } = variant;

    /// <inheritdoc />
    public override IEnumerable<BoundStmt> GetChildren()
        => [Variant];

    /// <inheritdoc />
    public override TypeSymbol Type { get; } 
        = variant.Type is not ErrorTypeSymbol ? new RefTypeSymbol(variant.Type) : variant.Type;
}