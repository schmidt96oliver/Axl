using System.Collections.Immutable;
using AxlCompiler.Binding;
using AxlCompiler.Binding.Scopes;
using AxlCompiler.Syntax;
using AxlCompiler.Syntax.Tree;

namespace AxlCompiler.Symbols;

public sealed class VariantDefinition(
    VariantDeclSyntax declarationSyntax,
    Scope enclosingScope,
    TypeSymbol owner)
    : Definition<VariantSymbol>(owner.Compilation, declarationSyntax.Name.Text.ToString(),
        owner)
{
    public VariantDeclSyntax DeclarationSyntax { get; } = declarationSyntax;

    /// <inheritdoc />
    public override ImmutableArray<SyntaxNode> DeclaringSyntax => [DeclarationSyntax];

    /// <inheritdoc />
    public override ImmutableArray<Token> NameSyntax => [DeclarationSyntax.Name];

    /// <inheritdoc />
    public override void Complete(BinderSideEffects sideEffects)
    {
    }

    protected override VariantSymbol Create(Symbol? owner, ImmutableArray<TypeSymbol>? typeArguments)
        => new(this, (TypeSymbol)owner!, isIdentity: typeArguments is null);
}