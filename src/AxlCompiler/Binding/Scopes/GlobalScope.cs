using System.Collections.Immutable;
using AxlCompiler.Symbols;
using AxlCompiler.Text;

namespace AxlCompiler.Binding.Scopes;

public sealed class GlobalScope(Compilation compilation)
    : Scope(null, null!, BindingFlags.None)
{
    // Global scope creation triggers root namespace creation,
    // which trigger glocal scope creation. That's why we pass null
    // as owner initially and evaluate it here.
    /// <inheritdoc />
    public override Symbol Owner => compilation.RootNamespace;

    /// <inheritdoc />
    protected override IEnumerable<Symbol> DeclaredSymbolsAt(SourceLocation at)
    {
        // Everything on Base is implicitly visible.
        return
        [
            .. Compilation.RootNamespace.MembersVisibleFrom(Compilation),
            .. Compilation.ReferencedCompilations.SelectMany(refCompilation =>
                refCompilation.RootNamespace.MembersVisibleFrom(Compilation)),
            .. Compilation.BaseLibrary.BaseNamespace.MembersVisibleFrom(Compilation)
        ];
    }
}