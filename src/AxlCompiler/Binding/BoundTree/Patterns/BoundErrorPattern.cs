using System.Collections.Immutable;
using AxlCompiler.Symbols;
using AxlCompiler.Syntax;

namespace AxlCompiler.Binding.BoundTree;

public sealed class BoundErrorPattern(ImmutableArray<BoundPattern> recoveredPatterns, ErrorTypeSymbol errorType, SyntaxNode? syntax)
    : BoundPattern(syntax)
{
    public ImmutableArray<BoundPattern> RecoveredPatterns { get; } = recoveredPatterns;
    
    public override TypeSymbol InputType { get; } = errorType;

    /// <inheritdoc />
    public override ImmutableArray<LocalSymbol> Bindings => [.. RecoveredPatterns.SelectMany(p => p.Bindings)];

    /// <inheritdoc />
    public override bool IsIrrefutable => true;
}