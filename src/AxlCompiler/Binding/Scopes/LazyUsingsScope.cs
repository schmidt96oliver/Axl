using System.Collections.Immutable;
using AxlCompiler.Symbols;
using AxlCompiler.Syntax.Tree;
using AxlCompiler.Text;

namespace AxlCompiler.Binding.Scopes;

public sealed class LazyUsingsScope(Scope enclosingScope, ImmutableArray<UsingDirectiveSyntax> usingSyntaxes)
    : Scope(enclosingScope)
{
    private readonly BinderSideEffects _sideEffects = new();
    private bool _isBindingUsings = false;

    private ImmutableArray<Symbol> _declaredSymbols;
    
    /// <inheritdoc />
    protected override IEnumerable<Symbol> DeclaredSymbolsAt(SourceLocation at)
    {
        if (!_declaredSymbols.IsDefault)
            return _declaredSymbols;
        
        if (_isBindingUsings)
            throw new CycleException();
        _isBindingUsings = true;

        var usedNamespaces = new Binder(EnclosingScope!, _sideEffects).BindUsingDirectives(usingSyntaxes);
        _isBindingUsings = false;

        _declaredSymbols = [.. usedNamespaces.SelectMany(ns => ns.MembersVisibleFrom(Compilation))];
        return _declaredSymbols;
    }

    public void Complete(BinderSideEffects sideEffects)
    {
        if (usingSyntaxes.Length == 0) return;

        var fileStart = new SourceLocation(usingSyntaxes[0].Location.SourceText, SourceRange.EmptyAt(0));
        
        foreach (var _ in DeclaredSymbolsAt(fileStart))
        {
        }
        sideEffects.MergeWith(_sideEffects);
    }
}