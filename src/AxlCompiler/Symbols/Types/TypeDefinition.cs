using System.Collections.Immutable;

namespace AxlCompiler.Symbols;

public closed class TypeDefinition(Compilation compilation, string name, Symbol? owner)
    : Definition<NamedTypeSymbol>(compilation, name, owner)
{
    /// <summary>
    /// Members as identity symbols, owned by <see cref="Definition{TSymbol}.Identity"/>.
    /// </summary>
    public abstract ImmutableArray<Symbol> DeclaredMembers { get; }

    /// <summary>
    /// If this type cannot be copied. If <c>true</c>, its <see cref="NamedTypeSymbol"/>
    /// will not be copyable. Otherwise, it is copyable when all its fields are copyable. 
    /// </summary>
    public abstract bool IsNoCopy { get; }

    protected override NamedTypeSymbol Create(Symbol? owner, ImmutableArray<TypeSymbol>? typeArguments)
        => new(this, owner, typeArguments);
}