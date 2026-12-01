using System.Collections.Immutable;
using AxlCompiler.Syntax;

namespace AxlCompiler.Symbols;

public enum AnnotationScope
{
    Fun
}

public sealed class AnnotationSymbol(Symbol owner, string name, AnnotationScope scope)
    : Symbol(owner.Compilation, name, owner)
{
    public AnnotationScope Scope { get; } = scope;

    /// <inheritdoc />
    public override bool CanBeReferencedByName => true;

    /// <inheritdoc />
    public override ImmutableArray<SyntaxNode> DeclaringSyntax => [];

    /// <inheritdoc />
    public override ImmutableArray<Token> NameSyntax => [];

    /// <inheritdoc />
    public override bool IsConcrete => true;
}