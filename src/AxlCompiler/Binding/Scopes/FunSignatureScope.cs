using System.Collections.Immutable;
using AxlCompiler.Symbols;

namespace AxlCompiler.Binding.Scopes;

public sealed class FunSignatureScope : Scope
{
    public FunSignatureScope(Scope enclosingScope)
        : base(enclosingScope, flags: BindingFlags.None)
    {
        Guard.MustBe(OwnerAsFun is not null);
    }

    /// <inheritdoc />
    protected override ImmutableArray<Symbol> AllVisibleSymbols()
    {
        return [.. OwnerAsFun!.TypeParameters];
    }
}