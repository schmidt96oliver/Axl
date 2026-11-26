using System.Collections.Immutable;
using AxlCompiler.Symbols;
using AxlCompiler.Text;

namespace AxlCompiler;

public closed record SymbolReference(SourceLocation ReferenceLocation)
{
    /// <summary>
    /// The meaning of the reference is clear and would bind correctly.
    /// Note that this doesn't mean that the surrounding code binds correctly.
    /// </summary>
    public sealed record Resolved(Symbol Symbol, SourceLocation ReferenceLocation) 
        : SymbolReference(ReferenceLocation);

    /// <summary>
    /// The meaning of the reference is unclear. Note that <see cref="Candidates"/>
    /// can contain only a single symbol, because it could not correctly bind.
    /// </summary>
    public sealed record Unresolved(ImmutableArray<Symbol> Candidates, SourceLocation ReferenceLocation) 
        : SymbolReference(ReferenceLocation);

    public ImmutableArray<Symbol> Symbols => this switch
    {
        Resolved(var s, _) => [s],
        Unresolved(var c, _) => c
    };
}