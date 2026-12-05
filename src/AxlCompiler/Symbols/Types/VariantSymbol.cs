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

    public override VariantSymbol Substitute(TypeMap map)
        => Definition.Specialize(Owner.Substitute(map), []);

    /// <inheritdoc />
    public override void Complete(BinderSideEffects sideEffects)
    {
        if (_isIdentity)
            Definition.Complete(sideEffects);
    }
}