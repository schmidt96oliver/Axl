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
    // We use the information about recovered patterns that we have here to reduce
    // error cascades. If there is no such information, an error must be seen
    // as never matching.
    public override bool IsIrrefutable => RecoveredPatterns.Length > 0 && RecoveredPatterns.All(p => p.IsIrrefutable);
}