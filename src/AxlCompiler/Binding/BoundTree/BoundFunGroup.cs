using System.Collections.Immutable;
using AxlCompiler.Symbols;
using AxlCompiler.Syntax;

namespace AxlCompiler.Binding.BoundTree;

public sealed class BoundFunGroup(
    ImmutableArray<FunSymbol> candidates,
    BoundNode? receiver,
    ImmutableArray<BoundType> typeArguments,
    SyntaxNode syntax)
    : BoundNode(syntax)
{
    public BoundFunGroup(ImmutableArray<FunSymbol> candidates, BoundNode? receiver, SyntaxNode syntax)
        : this(candidates, receiver, [], syntax)
    {
    }

    public ImmutableArray<FunSymbol> Candidates { get; } = candidates;

    public ImmutableArray<BoundType> TypeArguments { get; } = typeArguments;

    public bool HasTypeArguments => TypeArguments.Length > 0;

    public BoundNode? Receiver { get; } = receiver;

    public BoundFunGroup WithTypeArguments(ImmutableArray<BoundType> typeArguments, SyntaxNode syntax)
        => new(Candidates, Receiver, typeArguments, syntax);
}