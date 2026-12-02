using System.Collections.Immutable;
using AxlCompiler.Symbols;
using AxlCompiler.Syntax;

namespace AxlCompiler.Binding.BoundTree;

public sealed class BoundCallError(ImmutableArray<FunSymbol> candidates, ImmutableArray<BoundArgument> arguments, ErrorTypeSymbol type, SyntaxNode? syntax = null) 
    : BoundError(type, syntax)
{
    public ImmutableArray<FunSymbol> Candidates { get; } = candidates;
    public ImmutableArray<BoundArgument> Arguments { get; } = arguments;
}