using System.Collections.Immutable;
using AxlCompiler.Syntax;

namespace AxlCompiler.Symbols;

public class MagicTypeSymbol(Compilation compilation, string text) 
    : TypeSymbol(compilation, text, owner: null)
{
    /// <inheritdoc />
    public override bool CanBeReferencedByName => false;

    /// <inheritdoc />
    public override ImmutableArray<SyntaxNode> DeclaringSyntax => [];

    /// <inheritdoc />
    public override ImmutableArray<Token> NameSyntax => [];

    /// <inheritdoc />
    public override TypeSymbol Substitute(TypeMap map) => this;

    /// <inheritdoc />
    public override ImmutableArray<TypeParameterSymbol> TypeParameters => [];

    /// <inheritdoc />
    public override ImmutableArray<TypeSymbol> TypeArguments => [];

    /// <inheritdoc />
    public override bool IsValueType => false;

    /// <inheritdoc />
    public override bool IsReferenceType => false;
}