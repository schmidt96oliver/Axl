using System.Collections.Immutable;
using AxlCompiler.Binding.BoundTree;

namespace AxlCompiler.Symbols;

public closed class FunDefinition(Compilation compilation, string name, FunRole role, Symbol? owner)
    : Definition<FunSymbol>(compilation, name, owner)
{
    /// <summary>
    /// Number of parameters. Can be derived from syntax and is therefore faster
    /// to access than <see cref="Parameters"/>.Length, which needs to bind parameters
    /// first.
    /// </summary>
    public abstract int Arity { get; }

    public FunRole Role { get; } = role;

    /// <summary>
    /// Declared parameters as locals of the body. Excluding <see cref="SelfParameter"/>.
    /// </summary>
    public abstract ImmutableArray<ParameterSymbol> Parameters { get; }

    public abstract ParameterSymbol? SelfParameter { get; }

    public ImmutableArray<ParameterSymbol> SelfAndParameters =>
        SelfParameter is not null ? [SelfParameter, .. Parameters] : Parameters;

    public abstract TypeSymbol ReturnType { get; }

    public abstract bool IsReturnMut { get; }

    /// <summary>
    /// Whether this fun has a <see cref="Body"/>. Unlike <see cref="Body"/>, this does not bind anything.
    /// </summary>
    public virtual bool HasBody => true;

    /// <summary>
    /// The bound body or <c>null</c> for funs without one (e.g. magic funs), see <see cref="HasBody"/>.
    /// </summary>
    public abstract BoundBody? Body { get; }

    protected override FunSymbol Create(Symbol? owner, ImmutableArray<TypeSymbol>? typeArguments)
        => new(this, owner, typeArguments);
}