using System.Collections.Immutable;
using AxlCompiler.Symbols;
using AxlCompiler.Syntax;

namespace AxlCompiler.Binding.BoundTree;

public sealed class BoundLetPattern(LocalSymbol binding, SyntaxNode? syntax)
    : BoundPattern(syntax)
{
    public LocalSymbol Binding { get; } = binding;

    /// <inheritdoc />
    public override TypeSymbol InputType => Binding.Type;

    /// <inheritdoc />
    public override ImmutableArray<LocalSymbol> Bindings
        => [Binding];

    /// <inheritdoc />
    public override bool IsIrrefutable => true;
}