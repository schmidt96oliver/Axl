using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using AxlCompiler.Binding;
using AxlCompiler.Syntax;
using AxlCompiler.Text;

namespace AxlCompiler.Symbols;

public closed class Symbol(Compilation compilation, string name, Symbol? owner)
    : IEquatable<Symbol>
{
    public Compilation Compilation { get; } = compilation;

    public virtual Symbol? Owner { get; } = owner;

    public TypeSymbol? OwningType
        => SelfAndOwners().OfType<TypeSymbol>().FirstOrDefault();

    /// <summary>
    ///     If it is generic, this
    ///     symbol might be specialized, so <see cref="OriginalDefinition" />
    ///     refers to the symbol as originally defined in source code.
    /// </summary>
    public virtual Symbol OriginalDefinition => this;

    /// <summary>
    ///     Iterates through all owners starting with the owner of this symbol.
    /// </summary>
    public IEnumerable<Symbol> Owners()
    {
        for (var current = Owner; current is not null; current = current.Owner)
            yield return current;
    }

    /// <summary>
    ///     Iterates through all owners starting with this symbol.
    /// </summary>
    public IEnumerable<Symbol> SelfAndOwners()
    {
        for (var current = this; current is not null; current = current.Owner)
            yield return current;
    }


    /// <summary>
    ///     Ensures that lazy symbols are fully bound and analyzed and
    ///     transfers side effects to <paramref name="sideEffects" />. Completes
    ///     members as well and can by called multiple times.
    /// </summary>
    public virtual void Complete(BinderSideEffects sideEffects)
    {
    }


    #region Name and Syntax

    public string Name { get; } = name;

    /// <summary>
    ///     Whether this symbols name can be written in source code.
    /// </summary>
    public abstract bool CanBeReferencedByName { get; }

    /// <summary>
    ///     All syntax nodes that originally declared this symbol.
    ///     Empty for generated symbols. Used for descending into
    ///     symbols by location.
    /// </summary>
    public abstract ImmutableArray<SyntaxNode> DeclaringSyntax { get; }

    /// <summary>
    ///     All tokens that introduce the name for this symbol.
    ///     Empty for generated symbols.
    /// </summary>
    public abstract ImmutableArray<Token> NameSyntax { get; }

    public bool DeclarationContains(SourceLocation location)
    {
        return location.Length == 0
            ? DeclaringSyntax.Any(syntax => syntax.Location.SourceText == location.SourceText &&
                                            syntax.Location.Range.Contains(location.Start))
            : DeclaringSyntax.Any(syntax => syntax.Location.Contains(location));
    }

    public bool IsDeclaredIn(SyntaxTree syntaxTree)
    {
        return DeclaringSyntax.Any(syntax => syntax.Tree == syntaxTree);
    }

    #endregion

    #region Generics

    /// <summary>
    ///     <c>false</c>, if this symbol has unfilled type parameters or if
    ///     they are filled with generic arguments. Intuitively, <c>false</c>,
    ///     if it is generic. <c>true</c>, if all type parameters are substituted
    ///     by concrete types.
    /// </summary>
    public abstract bool IsConcrete { get; }

    /// <summary>
    ///     Replaces all type parameters within this symbol
    ///     through the given <paramref name="map" />.
    /// </summary>
    public virtual Symbol Substitute(TypeMap map)
    {
        return this;
    }

    #endregion

    #region Members and Accessibility

    /// <summary>
    ///     Whether this symbol can only be accessed within the same compilation.
    /// </summary>
    public virtual bool IsInternal => Name is ['_', ..] or ['@', '_', ..] || Owner?.IsInternal == true;

    /// <summary>
    ///     All members that are declared on this symbol. They could not be visible.
    /// </summary>
    public virtual ImmutableArray<Symbol> DeclaredMembers => [];

    /// <summary>
    ///     Enumerates all members which are visible from the given <paramref name="compilation" />.
    /// </summary>
    public IEnumerable<Symbol> MembersVisibleFrom(Compilation compilation)
    {
        return DeclaredMembers.Where(s => s.IsVisibleFrom(compilation));
    }

    /// <summary>
    ///     Returns all members visible to <paramref name="from"/> that match the specified <paramref name="name" />.
    ///     In no particular order.
    /// </summary>
    public ImmutableArray<Symbol> LookupMembers(string name, Compilation from)
    {
        return [.. MembersVisibleFrom(from).Where(s => s.Name == name)];
    }

    public Symbol? LookupSingleMember(string name, Compilation from) 
        => MembersVisibleFrom(from).FirstOrDefault(s => s.Name == name);

    public T? LookupSingleMember<T>(string name, Compilation from) where T : Symbol 
        => MembersVisibleFrom(from).OfType<T>().FirstOrDefault(s => s.Name == name);

    /// <summary>
    ///     Whether this symbol is visible from <paramref name="compilation" />.
    /// </summary>
    public bool IsVisibleFrom(Compilation compilation) 
        => !IsInternal || compilation.CanSeeInternals || Compilation == compilation;

    #endregion


    #region Equality

    // !!! Equality needs to be overwritten sometimes, because symbols with 
    //     substituted type parameters could come through different paths.
    //     Most symbols will implement reference equality, if they are source
    //     declared. But some use value equality.

    /// <inheritdoc />
    public virtual bool Equals(Symbol? other)
    {
        return ReferenceEquals(this, other);
    }

    /// <inheritdoc />
    public override bool Equals(object? obj)
    {
        if (obj is null) return false;
        if (ReferenceEquals(this, obj)) return true;
        if (obj is not Symbol otherSymbol) return false;
        return Equals(otherSymbol);
    }

    /// <inheritdoc />
    public override int GetHashCode()
    {
        return RuntimeHelpers.GetHashCode(this);
    }

    public static bool operator ==(Symbol? left, Symbol? right)
    {
        return ReferenceEquals(left, right) || (left is not null && left.Equals(right));
    }

    public static bool operator !=(Symbol? left, Symbol? right)
    {
        return !(left == right);
    }

    #endregion
}