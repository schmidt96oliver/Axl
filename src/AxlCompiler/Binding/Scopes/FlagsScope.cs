using System.Collections.Immutable;
using AxlCompiler.Symbols;
using AxlCompiler.Text;

namespace AxlCompiler.Binding.Scopes;

public sealed class FlagsScope(Scope enclosingScope, BindingFlags flags)
    : Scope(enclosingScope, flags: flags)
{
    /// <inheritdoc />
    protected override IEnumerable<Symbol> DeclaredSymbolsAt(SourceLocation at)
        => [];
}