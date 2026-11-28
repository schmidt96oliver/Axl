using System.Collections.Immutable;
using AxlCompiler.Symbols;
using AxlCompiler.Syntax.Tree;

namespace AxlCompiler.Binding.Scopes;

public sealed class LazyUsingsScope(Scope enclosingScope, ImmutableArray<UsingDirectiveSyntax> usingSyntaxes)
    : Scope(enclosingScope)
{
    private readonly BinderSideEffects _sideEffects = new();
    private bool _isBindingUsings = false;

    /// <inheritdoc />
    protected override ImmutableArray<Symbol> SymbolsInScope()
    {
        if (_isBindingUsings)
            throw new CycleException();
        _isBindingUsings = true;

        var usedNamespaces = new Binder(EnclosingScope!, _sideEffects).BindUsingDirectives(usingSyntaxes);
        _isBindingUsings = false;

        return [.. usedNamespaces.SelectMany(ns => ns.MembersVisibleFrom(Compilation))];
    }

    public void Complete(BinderSideEffects sideEffects)
    {
        _ = VisibleSymbols;
        sideEffects.MergeWith(_sideEffects);
    }
}