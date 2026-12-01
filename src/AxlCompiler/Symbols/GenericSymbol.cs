using System.Collections.Immutable;

namespace AxlCompiler.Symbols;

public closed class GenericSymbol(Compilation compilation, string name, Symbol? owner)
    : Symbol(compilation, name, owner)
{
    /// <inheritdoc />
    public override bool IsConcrete
        => Owner?.IsConcrete != false && TypeArguments.All(arg => arg.IsConcrete);
    
    public abstract ImmutableArray<TypeParameterSymbol> TypeParameters { get; }

    /// <summary>
    /// The type arguments that fill <see cref="TypeParameters"/>. In their
    /// initial state, <see cref="TypeArguments"/> is filled with the parameters
    /// themselves. Might be specialized.
    /// </summary>
    public abstract ImmutableArray<TypeSymbol> TypeArguments { get; }
    
    public abstract GenericSymbol Specialize(ImmutableArray<TypeSymbol> typeArguments);
}