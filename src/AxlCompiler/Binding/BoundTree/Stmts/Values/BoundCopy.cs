using AxlCompiler.Symbols;
using AxlCompiler.Syntax;

namespace AxlCompiler.Binding.BoundTree;

public sealed class BoundCopy(BoundValue place, SyntaxNode? syntax = null)
    : BoundValue(syntax)
{
    public BoundValue Place { get; } = place;

    /// <inheritdoc />
    public override IEnumerable<BoundStmt> GetChildren()
        => [Place];

    /// <inheritdoc />
    public override TypeSymbol Type => Place.Type;
}