using System.Collections.Immutable;
using AxlCompiler.Syntax;
using AxlCompiler.Syntax.Tree;

namespace AxlCompiler.Symbols;

public class TypeParameterSymbol(string name, Symbol owner, int ordinal, bool isCopyable, TypeParamSyntax? declarationSyntax)
    : TypeSymbol(owner.Compilation, name, owner)
{
    public TypeParamSyntax? DeclarationSyntax { get; } = declarationSyntax;

    public int Ordinal { get; } = ordinal;

    /// <inheritdoc />
    public override bool IsCopyable { get; } = isCopyable;

    /// <inheritdoc />
    public override bool CanBeReferencedByName => true;

    /// <inheritdoc />
    public override ImmutableArray<SyntaxNode> DeclaringSyntax => DeclarationSyntax is { } ? [DeclarationSyntax] : [];

    /// <inheritdoc />
    public override ImmutableArray<Token> NameSyntax => DeclarationSyntax is { } ? [DeclarationSyntax.Name] : [];

    /// <inheritdoc />
    public override bool IsConcrete => false;

    /// <inheritdoc />
    public override ImmutableArray<TypeParameterSymbol> TypeParameters => [];

    /// <inheritdoc />
    public override ImmutableArray<TypeSymbol> TypeArguments => [];

    /// <inheritdoc />
    public override TypeSymbol Substitute(TypeMap map)
    {
        return map.Map(this);
    }
}