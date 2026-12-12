using System.Collections.Immutable;
using AxlCompiler.Binding.BoundTree;
using AxlCompiler.Syntax;
using AxlCompiler.Syntax.Tree;
using AxlCompiler.Text;

namespace AxlCompiler.Symbols;

public sealed class IterationVariableSymbol(Symbol owner, ForStmtSyntax syntax)
    : LocalSymbol(syntax.IterationVariableName.Text.ToString(), owner)
{
    private TypeSymbol? _type = null;
    
    public ForStmtSyntax ForStmtSyntax { get; } = syntax;

    /// <inheritdoc />
    public override ImmutableArray<SyntaxNode> DeclaringSyntax => [ForStmtSyntax];

    /// <inheritdoc />
    public override ImmutableArray<Token> NameSyntax => [ForStmtSyntax.IterationVariableName];

    /// <inheritdoc />
    public override PlaceKind PlaceKind => PlaceKind.ReadOnlyPlace;

    public override TypeSymbol Type => _type ?? throw new InvalidOperationException("This local is not yet finalized.");

    /// <inheritdoc />
    // The iteration variable is visible inside it's loop block.
    public override SourceLocation? VisibleFrom => null;

    /// <inheritdoc />
    internal override bool IsFinalized => _type is { };

    internal void Finalize(TypeSymbol type)
    {
        Guard.IsState(!IsFinalized);
        _type = type;
    }
}