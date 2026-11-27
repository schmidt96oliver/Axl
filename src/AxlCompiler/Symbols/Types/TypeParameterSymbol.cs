using System.Collections.Immutable;
using AxlCompiler.Syntax;
using AxlCompiler.Syntax.Tree;

namespace AxlCompiler.Symbols;

public class TypeParameterSymbol(string name, Symbol owner, int ordinal, TypeParamSyntax declarationSyntax)
    : TypeSymbol(owner.Compilation, name, owner)
{
    public TypeParamSyntax DeclarationSyntax { get; } = declarationSyntax;

    public int Ordinal { get; } = ordinal;

    public override bool IsValueType => false;
    public override bool IsReferenceType => false;

    /// <inheritdoc />
    public override bool CanBeReferencedByName => true;

    /// <inheritdoc />
    public override ImmutableArray<SyntaxNode> DeclaringSyntax => [DeclarationSyntax];

    /// <inheritdoc />
    public override bool IsPrimitive => false;

    /// <inheritdoc />
    public override ImmutableArray<Token> NameSyntax => [DeclarationSyntax.Name];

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