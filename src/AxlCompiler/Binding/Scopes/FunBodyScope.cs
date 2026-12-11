using System.Collections.Immutable;
using AxlCompiler.Symbols;
using AxlCompiler.Text;

namespace AxlCompiler.Binding.Scopes;

public sealed class FunBodyScope : Scope
{
    public FunBodyScope(Scope enclosingScope)
        : base(enclosingScope, flags: BindingFlags.None)
    {
        Guard.MustBe(OwnerAsFun is not null);
    }

    /// <inheritdoc />
    protected override IEnumerable<Symbol> DeclaredSymbolsAt(SourceLocation at)
        => [.. OwnerAsFun!.Parameters];
}