using System.Collections.Immutable;
using AxlCompiler.Syntax;

namespace AxlCompiler.Symbols;

public class MagicTypeSymbol(Compilation compilation, string text) 
    : TypeSymbol(compilation, text, owner: null)
{
    /// <inheritdoc />
    public override bool CanBeReferencedByName => false;

    /// <inheritdoc />
    // It cannot even be named, so it definitely does not copy.
    public override bool IsCopyable => false;
    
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
}