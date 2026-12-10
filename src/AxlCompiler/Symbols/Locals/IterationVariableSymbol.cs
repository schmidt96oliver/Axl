using System.Collections.Immutable;
using AxlCompiler.Binding.BoundTree;
using AxlCompiler.Syntax;
using AxlCompiler.Syntax.Tree;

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
}