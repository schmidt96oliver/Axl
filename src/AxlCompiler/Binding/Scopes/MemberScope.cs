using System.Collections.Immutable;
using AxlCompiler.Symbols;
using AxlCompiler.Text;

namespace AxlCompiler.Binding.Scopes;

public sealed class MemberScope(Scope enclosingScope, Symbol symbol)
    : Scope(enclosingScope, symbol, BindingFlags.None)
{
    /// <inheritdoc />
    protected override IEnumerable<Symbol> DeclaredSymbolsAt(SourceLocation at)
    {
        return Owner is TypeSymbol type
            ? [.. Owner.DeclaredMembers, .. type.TypeParameters]
            : Owner.DeclaredMembers;
    }
}