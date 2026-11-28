using System.Collections.Immutable;
using AxlCompiler.Symbols;

namespace AxlCompiler.Binding.Scopes;

public closed class Scope
{
    protected Scope(Scope enclosingScope, Symbol? owner = null, BindingFlags? flags = null)
    {
        (EnclosingScope, Owner, Flags)
            = (enclosingScope, owner ?? enclosingScope.Owner, flags ?? enclosingScope.Flags);
    }

    protected Scope(Scope? enclosingScope, Symbol owner, BindingFlags flags)
    {
        (EnclosingScope, Owner, Flags) = (enclosingScope, owner, flags);
    }

    public Compilation Compilation => Owner.Compilation;

    public Scope? EnclosingScope { get; }

    /// <summary>
    ///     The innermost <see cref="Symbol" /> the binder is currently
    ///     inside.
    /// </summary>
    public virtual Symbol Owner { get; }

    public BindingFlags Flags { get; }

    /// <summary>
    ///     Returns symbols that are visible here.
    /// </summary>
    public ImmutableArray<Symbol> VisibleSymbols
    {
        get
        {
            if (field.IsDefault)
                field = [.. SymbolsInScope().Where(s => s.IsVisibleFrom(Compilation))];
            return field;
        }
    }


    public FunSymbol? OwnerAsFun => Owner as FunSymbol;

    public TypeSymbol? OwnerAsType => Owner as TypeSymbol;

    public TypeSymbol? InstanceType => OwnerAsFun?.SelfParameter?.Type;

    public bool IsInsideLoop => (Flags & BindingFlags.InsideLoop) != 0;


    public ImmutableArray<Symbol> Lookup(string name)
    {
        return [.. VisibleSymbols.Where(s => s.Name == name)];
    }

    /// <summary>
    ///     Called only once and then cached. Returns all symbols that are in scope here.
    ///     Including those that might not be visible. Results are filtered by visibility
    ///     thereafter, so it can return anything.
    /// </summary>
    protected abstract ImmutableArray<Symbol> SymbolsInScope();


    public Scope WithOwner(Symbol owner)
    {
        return new OwnerScope(this, owner);
    }

    public IEnumerable<Scope> SelfAndEnclosingScopes()
    {
        for (var current = this; current is not null; current = current.EnclosingScope)
            yield return current;
    }
}