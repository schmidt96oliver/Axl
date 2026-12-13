using System.Collections.Immutable;
using AxlCompiler.Symbols;
using AxlCompiler.Text;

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

    public virtual Symbol Owner { get; }

    public BindingFlags Flags { get; }

    /// <summary>
    /// If full usage of the symbols this scope exposes requires completing
    /// the surrounding context before.
    /// <para>
    /// Used for local scopes, where <see cref="LocalSymbol"/>s
    /// are created by the scope, but still require a binder to run for types
    /// to be determined.
    /// </para>
    /// </summary>
    internal virtual bool IsCompletionRequired
        => EnclosingScope?.IsCompletionRequired == true;


    public FunSymbol? OwnerAsFun => Owner as FunSymbol;

    public TypeSymbol? OwnerAsType => Owner as TypeSymbol;

    public TypeSymbol? InstanceType => OwnerAsFun?.SelfParameter?.Type;

    public bool IsInsideLoop => (Flags & BindingFlags.InsideLoop) != 0;


    /// <summary>
    /// All declared symbols which match <paramref name="name"/> and are declared
    /// and usable and the given location. Does not need to filter by visibility.
    /// </summary>
    protected virtual IEnumerable<Symbol> LookupDeclaredSymbols(string name, SourceLocation at)
        => name.Length > 0 ? DeclaredSymbolsAt(at).Where(s => s.Name == name) : [];

    /// <summary>
    /// All declared symbols which are usable at the given location. Does not need to
    /// filter by visibility.
    /// </summary>
    protected abstract IEnumerable<Symbol> DeclaredSymbolsAt(SourceLocation at);

    public ImmutableArray<Symbol> VisibleSymbolsAt(SourceLocation at)
        => [.. DeclaredSymbolsAt(at).Where(s => s.IsVisibleFrom(Compilation))];
    
    /// <summary>
    /// Finds all symbols with the matching <paramref name="name"/> that
    /// are visible inside this scope at the given location.
    /// </summary>
    public ImmutableArray<Symbol> Lookup(string name, SourceLocation at)
        => name.Length > 0 ? [.. LookupDeclaredSymbols(name, at).Where(s => s.IsVisibleFrom(Compilation))] : [];

    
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