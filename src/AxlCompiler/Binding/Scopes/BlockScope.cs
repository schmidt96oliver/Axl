using System.Collections.Immutable;
using System.Diagnostics;
using AxlCompiler.Symbols;
using AxlCompiler.Text;

namespace AxlCompiler.Binding.Scopes;

public sealed class BlockScope : Scope
{
    private readonly ImmutableArray<LocalSymbol> _locals;

    private BlockScope(Scope enclosingScope, ImmutableArray<LocalSymbol> locals)
        : base(enclosingScope)
    {
        Debug.Assert(locals.OrderBy(l => l.VisibleFrom is { } visibleFrom ? visibleFrom.Start : 0).SequenceEqual(locals),
            "Locals must be given in source order.");
        _locals = locals;
    }


    /// <summary>
    ///     Creates a new block scope without local funs or variables
    ///     that inherits flags from <paramref name="enclosingScope" />.
    /// </summary>
    public BlockScope(Scope enclosingScope)
        : this(enclosingScope, [])
    {
    }

    public BlockScope WithLocals(params ImmutableArray<LocalSymbol> locals)
    {
        Guard.IsState(EnclosingScope is not null, "Block scopes must always have an enclosing scope.");

        // The new locals will shadow those with the same name.

        
        //TODO: Rework construction and comments here entirely
        
        // var adjacentVars = _locals.Where(v => !locals.Any(l => l.Name == v.Name));
        return new BlockScope(EnclosingScope, [.. _locals, .. locals]);
    }

    /// <inheritdoc />
    protected override IEnumerable<Symbol> DeclaredSymbolsAt(SourceLocation at)
    {
        var seenNames = new HashSet<string>();

        for (var i = _locals.Length - 1; i >= 0; i--)
        {
            var local = _locals[i];
            if (local.Name.Length == 0) continue;
            if (local.VisibleFrom is { } visibleFrom && at.Start < visibleFrom.Start)
                continue;
            if (!seenNames.Add(local.Name))
                continue;

            yield return local;
        }
    }

    /// <inheritdoc />
    protected override IEnumerable<Symbol> LookupDeclaredSymbols(string name, SourceLocation at)
    {
        if (name.Length == 0) return [];
        
        // Locals can be shadowed, so we need to find the last one that matches.
        
        for (var i = _locals.Length - 1; i >= 0; i--)
        {
            var local = _locals[i];
            if (local.Name != name) continue;
            if (local.VisibleFrom is { } visibleFrom && at.Start < visibleFrom.Start)
                continue;

            return [local];
        }

        return [];
    }
}