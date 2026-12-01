using System.Collections.Immutable;

namespace AxlCompiler.Symbols;

public closed class TypeSymbol(Compilation compilation, string name, Symbol? owner)
    : GenericSymbol(compilation, name, owner)
{
    public abstract bool IsValueType { get; }
    public abstract bool IsReferenceType { get; }

    public override TypeSymbol OriginalDefinition => this;

    public abstract bool IsPrimitive { get; }

    public LayoutGraphNode LayoutGraphNode
    {
        get
        {
            field ??= new LayoutGraphNode(this);
            return field;
        }
    }

    public abstract override TypeSymbol Substitute(TypeMap map);

    public override TypeSymbol Specialize(ImmutableArray<TypeSymbol> typeArguments)
    {
        Guard.MustBe(TypeArguments.SequenceEqual(TypeParameters), "For specialization, the type must still be open.");
        Guard.MustBe(typeArguments.Length == TypeParameters.Length);
        if (typeArguments.Length == 0)
            return this;

        if (this is not NamedTypeSymbol named)
            throw new InvalidOperationException($"Cannot specialize {GetType().Name}");

        return named.Definition.Specialize(Owner, typeArguments);
    }
}