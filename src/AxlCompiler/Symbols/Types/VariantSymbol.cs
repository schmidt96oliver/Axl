using System.Collections.Immutable;
using AxlCompiler.Binding;
using AxlCompiler.Syntax;

namespace AxlCompiler.Symbols;

public sealed class VariantSymbol : Symbol
{
    private readonly bool _isIdentity;
    
    internal VariantSymbol(VariantDefinition definition, TypeSymbol owner, bool isIdentity)
        : base(definition.Compilation, definition.Name, owner)
    {
        Definition = definition;
        Owner = owner;
        _isIdentity = isIdentity;
    }

    public VariantDefinition Definition { get; }

    public override TypeSymbol Owner { get; }
    
    public override VariantSymbol OriginalDefinition => Definition.Identity;

    /// <inheritdoc />
    public override bool CanBeReferencedByName => Definition.CanBeReferencedByName;

    /// <inheritdoc />
    public override bool IsConcrete => Owner.IsConcrete;

    /// <inheritdoc />
    public override ImmutableArray<SyntaxNode> DeclaringSyntax => Definition.DeclaringSyntax;

    /// <inheritdoc />
    public override ImmutableArray<Token> NameSyntax => Definition.NameSyntax;

    /// <summary>
    /// Whether a payload type was specified for this variant.
    /// If no payload type was given, <see cref="PayloadType"/> will
    /// be <c>Unit</c>.
    /// </summary>
    public bool HasPayload => Definition.HasPayload;

    
    /// <summary>
    /// The type specified as this variants' payload. <c>Unit</c>, if no
    /// payload has been specified in syntax.
    /// </summary>
    public TypeSymbol PayloadType
    {
        get
        {
            if (field is { }) return field;
            
            var typeMap = TypeMap.For(this);
            field = Definition.PayloadType.Substitute(typeMap);
            return field;
        }
    }
    
    public override VariantSymbol Substitute(TypeMap map)
        => Definition.Specialize(Owner.Substitute(map), []);

    /// <inheritdoc />
    public override void Complete(BinderSideEffects sideEffects)
    {
        if (_isIdentity)
            Definition.Complete(sideEffects);
    }
}