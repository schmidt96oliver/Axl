using AxlCompiler.Symbols;
using AxlCompiler.Syntax;

namespace AxlCompiler.Binding.BoundTree;

public sealed class BoundIsPattern(BoundValue input, BoundPattern pattern, TypeSymbol boolType, SyntaxNode? syntax = null)
    : BoundValue(syntax)
{
    public BoundValue Input { get; } = input;
    public BoundPattern Pattern { get; } = pattern;

    /// <inheritdoc />
    public override IEnumerable<BoundStmt> GetChildren()
        => [Input];

    /// <inheritdoc />
    public override TypeSymbol Type { get; } = boolType;
}