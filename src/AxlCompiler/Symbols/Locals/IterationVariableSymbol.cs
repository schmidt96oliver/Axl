using System.Collections.Immutable;
using AxlCompiler.Binding.BoundTree;
using AxlCompiler.Syntax;
using AxlCompiler.Syntax.Tree;
using AxlCompiler.Text;

namespace AxlCompiler.Symbols;

public sealed class IterationVariableSymbol(Symbol owner, TypeSymbol type, ForStmtSyntax syntax)
    : LocalSymbol(syntax.IterationVariableName.Text.ToString(), owner)
{
    public ForStmtSyntax ForStmtSyntax { get; } = syntax;

    /// <inheritdoc />
    public override ImmutableArray<SyntaxNode> DeclaringSyntax => [ForStmtSyntax];

    /// <inheritdoc />
    public override ImmutableArray<Token> NameSyntax => [ForStmtSyntax.IterationVariableName];

    /// <inheritdoc />
    public override PlaceKind PlaceKind => PlaceKind.ReadOnlyPlace;

    /// <inheritdoc />
    public override TypeSymbol Type { get; } = type;

    /// <inheritdoc />
    // The iteration variable is visible inside it's loop block.
    public override SourceLocation? VisibleFrom => null;

    /// <inheritdoc />
    // The iteration variable is created with a type directly.
    internal override bool IsFinalized => true;
}