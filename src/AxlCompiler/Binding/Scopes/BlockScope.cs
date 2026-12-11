using System.Collections.Immutable;
using System.Diagnostics;
using AxlCompiler.Symbols;
using AxlCompiler.Syntax;
using AxlCompiler.Text;

namespace AxlCompiler.Binding.Scopes;

public sealed class BlockScope : Scope
{
    private readonly ImmutableArray<LocalSymbol> _locals;

    /// <param name="locals">All declared locals in source order.</param>
    public BlockScope(Scope enclosingScope, ImmutableArray<LocalSymbol> locals)
        : base(enclosingScope)
    {
        Debug.Assert(locals.OrderBy(l => l.VisibleFrom is { } visibleFrom ? visibleFrom.Start : 0).SequenceEqual(locals),
            "Locals must be given in source order.");
        _locals = locals;
    }

    internal LocalSymbol? DeclaredLocal(SyntaxNode declarationSyntax)
        => _locals.FirstOrDefault(l => l.DeclaringSyntax.Contains(declarationSyntax));
    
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