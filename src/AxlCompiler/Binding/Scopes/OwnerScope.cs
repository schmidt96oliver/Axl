using System.Collections.Immutable;
using AxlCompiler.Symbols;
using AxlCompiler.Text;

namespace AxlCompiler.Binding.Scopes;

public sealed class OwnerScope(Scope enclosingScope, Symbol owner)
    : Scope(enclosingScope, owner, BindingFlags.None)
{
    /// <inheritdoc />
    protected override IEnumerable<Symbol> DeclaredSymbolsAt(SourceLocation at)
    {
        return [];
    }
}