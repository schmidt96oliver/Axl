using System.Collections.Immutable;
using AxlCompiler.Syntax;
using AxlCompiler.Syntax.Tree;

namespace AxlCompiler.Symbols;

public closed class InitFunDefinition(
    Symbol owner,
    InitDeclSyntax declarationSyntax)
    : FunDefinition(owner.Compilation, 
        name: declarationSyntax.InitToken.Kind is TokenKind.UnderscoreInitKw ? "_<init>" : "<init>", 
        FunRole.Init, owner)
{
    public override Symbol Owner { get; } = owner;

    public InitDeclSyntax DeclarationSyntax { get; } = declarationSyntax;

    /// <inheritdoc />
    public override bool CanBeReferencedByName => false;

    /// <inheritdoc />
    public override ImmutableArray<SyntaxNode> DeclaringSyntax => [DeclarationSyntax];

    /// <inheritdoc />
    public override ImmutableArray<Token> NameSyntax => [DeclarationSyntax.InitToken];

    /// <inheritdoc />
    public override TypeSymbol ReturnType => Compilation.BaseLibrary.Unit;

    /// <inheritdoc />
    public override bool IsReturnMut => false;

    /// <inheritdoc />
    public override ParameterSymbol SelfParameter
    {
        get
        {
            if (field is null)
            {
                if (Owner is not NamedTypeSymbol { Definition: SourceStructOrClassDefinition } type)
                    throw new InvalidOperationException("Init is only valid on struct and class.");
                var definition = new ParameterDefinition(Names.Self, owner: Identity,
                    type,
                    type.Definition is StructDefinition ? ParameterMode.Mut : ParameterMode.Borrowed,
                    isSelf: true);
                field = definition.Identity;
            }

            return field;
        }
    }
}