using System.Collections.Immutable;
using System.Diagnostics;
using AxlCompiler.Binding;
using AxlCompiler.Binding.Scopes;
using AxlCompiler.Syntax;
using AxlCompiler.Syntax.Tree;

namespace AxlCompiler.Symbols;

public sealed class EnumDefinition(EnumDeclSyntax declarationSyntax, Scope enclosingScope)
    : TypeDefinition(enclosingScope.Compilation, declarationSyntax.Name.Text.ToString(), enclosingScope.Owner)
{
    private readonly BinderSideEffects _sideEffects = new();
    private bool _isBindingAnnotations = false;
    private bool _isBindingMembers = false;
    private bool _isBindingTypeParameters = false;
    
    public EnumDeclSyntax DeclarationSyntax { get; } = declarationSyntax;

    /// <inheritdoc />
    public override ImmutableArray<SyntaxNode> DeclaringSyntax => [DeclarationSyntax];

    /// <inheritdoc />
    public override ImmutableArray<Token> NameSyntax => [DeclarationSyntax.Name];

    /// <inheritdoc />
    public override bool IsValueType => true;

    /// <inheritdoc />
    public override bool IsReferenceType => false;

    /// <inheritdoc />
    public override ImmutableArray<TypeParameterSymbol> TypeParameters
    {
        get
        {
            if (field.IsDefault)
            {
                if (DeclarationSyntax.TypeParameterList is null)
                {
                    field = [];
                    return field;
                }

                if (_isBindingTypeParameters)
                    throw new CycleException();
                _isBindingTypeParameters = true;

                var binder = new Binder(enclosingScope.WithOwner(Identity), _sideEffects);
                field = binder.BindTypeParameters(DeclarationSyntax.TypeParameterList);

                _isBindingTypeParameters = false;
            }

            return field;
        }
    }
    
    /// <inheritdoc />
    public override ImmutableArray<Symbol> DeclaredMembers
    {
        get
        {
            if (field.IsDefault)
            {
                if (DeclarationSyntax.Body is null)
                {
                    field = [];
                    return field;
                }
                
                if (_isBindingMembers)
                    throw new CycleException();
                _isBindingMembers = true;

                var binder = new Binder(new MemberScope(enclosingScope, Identity), _sideEffects);

                field =
                [
                    .. DeclarationSyntax.Body.SyntaxNodes()
                        .Select(syntax => syntax switch
                        {
                            FunDeclSyntax funDecl => binder.BindSourceFunDeclaration(funDecl),
                            ConstDeclSyntax constDecl => binder.BindConstDeclaration(constDecl),
                            VariantDeclSyntax variantDecl => binder.BindVariantDeclaration(variantDecl),
                            _ => throw new UnreachableException($"Unknown type member syntax {syntax.GetType().Name}"),
                        }),
                ];

                _isBindingMembers = false;

                // The following checks accesses members, so they need to run
                // after binding is done.
                binder.CheckDuplicateDeclarations([.. field, .. TypeParameters]);
            }

            return field;
        }
    }

    /// <inheritdoc />
    public override ImmutableArray<AnnotationSymbol> Annotations
    {
        get
        {
            if (field.IsDefault)
            {
                if (_isBindingAnnotations)
                    throw new CycleException();
                _isBindingAnnotations = true;

                field = new Binder(new MemberScope(enclosingScope, Identity), _sideEffects)
                    .BindAnnotations([.. DeclarationSyntax.Annotations]);

                _isBindingAnnotations = false;
            }

            return field;
        }
    }

    public override void Complete(BinderSideEffects sideEffects)
    {
        _ = TypeParameters;
        _ = Annotations;
        foreach (var member in DeclaredMembers)
            member.Complete(sideEffects);

        sideEffects.MergeWith(_sideEffects);
    }
}