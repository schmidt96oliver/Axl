using System.Collections.Immutable;
using AxlCompiler.Symbols;

namespace AxlCompiler.Binding.Scopes;

public sealed class MemberScope(Scope enclosingScope, Symbol symbol)
    : Scope(enclosingScope, symbol, BindingFlags.None)
{
    /// <inheritdoc />
    protected override ImmutableArray<Symbol> SymbolsInScope()
    {
        return Owner is TypeSymbol type
            ? [.. Owner.DeclaredMembers, .. type.TypeParameters]
            : Owner.DeclaredMembers;
    }
}