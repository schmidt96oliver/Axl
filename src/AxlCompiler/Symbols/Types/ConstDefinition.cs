using System.Collections.Immutable;
using AxlCompiler.Binding;
using AxlCompiler.Binding.BoundTree;
using AxlCompiler.Binding.Scopes;
using AxlCompiler.Syntax;
using AxlCompiler.Syntax.Tree;

namespace AxlCompiler.Symbols;

public sealed class ConstDefinition(
    ConstDeclSyntax declarationSyntax,
    Scope enclosingScope,
    Symbol owner)
    : Definition<ConstSymbol>(owner.Compilation, declarationSyntax.Name.Text.ToString(),
        owner)
{
    private readonly BinderSideEffects _sideEffects = new();
    private bool _isBindingType = false;
    private bool _isBindingValue = false;
    private bool _isBindingAnnotations = false;

    public ConstDeclSyntax DeclarationSyntax { get; } = declarationSyntax;

    /// <inheritdoc />
    public override ImmutableArray<SyntaxNode> DeclaringSyntax => [DeclarationSyntax];

    /// <inheritdoc />
    public override ImmutableArray<Token> NameSyntax => [DeclarationSyntax.Name];


    public ImmutableArray<AnnotationSymbol> Annotations
    {
        get
        {
            if (field.IsDefault)
            {
                if (_isBindingAnnotations)
                    throw new CycleException();
                _isBindingAnnotations = true;

                field = new Binder(enclosingScope.WithOwner(Identity), _sideEffects)
                    .BindAnnotations([.. DeclarationSyntax.Annotations]);

                _isBindingAnnotations = false;
            }

            return field;
        }
    }

    
    public TypeSymbol Type
    {
        get
        {
            if (field is null)
            {
                if (_isBindingType)
                    throw new CycleException();
                _isBindingType = true;

                field = new Binder(enclosingScope.WithOwner(Identity), _sideEffects)
                    .BindType(DeclarationSyntax.TypeExpr, TypeUsage.Signature).Type;

                _isBindingType = false;
            }

            return field;
        }
    }

    public BoundValue BoundValue
    {
        get
        {
            if (field is null)
            {
                if (_isBindingValue)
                    throw new CycleException();
                _isBindingValue = true;

                field = new Binder(enclosingScope.WithOwner(Identity), _sideEffects)
                    .BindConstValue(DeclarationSyntax.ValueExpr);

                _isBindingValue = false;
            }

            return field;
        }
    }
    
    /// <inheritdoc />
    public override void Complete(BinderSideEffects sideEffects)
    {
        _ = Type;
        _ = BoundValue;
        _ = Annotations;
        sideEffects.MergeWith(_sideEffects);
    }

    protected override ConstSymbol Create(Symbol? owner, ImmutableArray<TypeSymbol>? typeArguments)
        => new(this, owner!, isIdentity: typeArguments is null);
}