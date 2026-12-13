using System.Collections.Immutable;
using System.Diagnostics;
using AxlCompiler.Symbols;
using AxlCompiler.Syntax;
using AxlCompiler.Text;

namespace AxlCompiler.Binding.Scopes;

public sealed class LocalScope : Scope
{
    public ImmutableArray<LocalSymbol> Locals { get; }

    /// <inheritdoc />
    internal override bool IsCompletionRequired
        => Locals.Any(l => !l.IsFinalized) || EnclosingScope?.IsCompletionRequired == true;

    /// <param name="locals">All declared locals in source order.</param>
    public LocalScope(Scope enclosingScope, ImmutableArray<LocalSymbol> locals, BindingFlags? flags = null)
        : base(enclosingScope, flags: flags)
    {
        Debug.Assert(locals.OrderBy(l => l.VisibleFrom is { } visibleFrom ? visibleFrom.Start : 0).SequenceEqual(locals),
            "Locals must be given in source order.");
        Locals = locals;
    }

    internal LocalSymbol? DeclaredLocal(SyntaxNode declarationSyntax)
        => Locals.FirstOrDefault(l => l.DeclaringSyntax.Contains(declarationSyntax));
    
    /// <inheritdoc />
    protected override IEnumerable<Symbol> DeclaredSymbolsAt(SourceLocation at)
    {
        var seenNames = new HashSet<string>();

        for (var i = Locals.Length - 1; i >= 0; i--)
        {
            var local = Locals[i];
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
        
        for (var i = Locals.Length - 1; i >= 0; i--)
        {
            var local = Locals[i];
            if (local.Name != name) continue;
            if (local.VisibleFrom is { } visibleFrom && at.Start < visibleFrom.Start)
                continue;

            return [local];
        }

        return [];
    }
}