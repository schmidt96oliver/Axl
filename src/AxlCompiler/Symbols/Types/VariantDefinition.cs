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
    private readonly BinderSideEffects _sideEffects = new();
    private bool _isBindingPayloadType = false;
    
    public VariantDeclSyntax DeclarationSyntax { get; } = declarationSyntax;

    /// <inheritdoc />
    public override ImmutableArray<SyntaxNode> DeclaringSyntax => [DeclarationSyntax];

    /// <inheritdoc />
    public override ImmutableArray<Token> NameSyntax => [DeclarationSyntax.Name];

    /// <summary>
    /// Whether a payload type was specified for this variant.
    /// If no payload type was given, <see cref="PayloadType"/> will
    /// be <c>Unit</c>.
    /// </summary>
    public bool HasPayload => DeclarationSyntax.PayloadTypeName is { };
    
    /// <summary>
    /// The type specified as this variants' payload. <c>Unit</c>, if no
    /// payload has been specified in syntax.
    /// </summary>
    public TypeSymbol PayloadType
    {
        get
        {
            if (field is { }) 
                return field;
            if (DeclarationSyntax.PayloadTypeName is null) 
                return Compilation.BaseLibrary.Unit;

            if (_isBindingPayloadType)
                throw new CycleException();
            _isBindingPayloadType = true;

            field = new Binder(enclosingScope, _sideEffects)
                .BindType(DeclarationSyntax.PayloadTypeName, TypeUsage.Signature)
                .Type;
            
            _isBindingPayloadType = false;

            return field;
        }
    }
    
    /// <inheritdoc />
    public override void Complete(BinderSideEffects sideEffects)
    {
        _ = PayloadType;
        
        sideEffects.MergeWith(_sideEffects);
    }

    protected override VariantSymbol Create(Symbol? owner, ImmutableArray<TypeSymbol>? typeArguments)
        => new(this, (TypeSymbol)owner!, isIdentity: typeArguments is null);
}