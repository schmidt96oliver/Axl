using System.Collections.Immutable;
using AxlCompiler.Syntax;

namespace AxlCompiler.Symbols;

public sealed class MissingBaseNamespaceSymbol(Symbol owner)
    : NamespaceSymbol(owner.Compilation, "base", owner, false)
{
    /// <inheritdoc />
    public override bool CanBeReferencedByName => false;

    /// <inheritdoc />
    public override ImmutableArray<SyntaxNode> DeclaringSyntax => [];

    /// <inheritdoc />
    public override ImmutableArray<Token> NameSyntax => [];
}