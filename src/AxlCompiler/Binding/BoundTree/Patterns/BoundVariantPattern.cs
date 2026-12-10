using System.Collections.Immutable;
using AxlCompiler.Symbols;
using AxlCompiler.Syntax;

namespace AxlCompiler.Binding.BoundTree;

public sealed class BoundVariantPattern(VariantSymbol variant, BoundPattern? payloadPattern, SyntaxNode? syntax)
    : BoundPattern(syntax)
{
    public VariantSymbol Variant { get; } = variant;
    
    public BoundPattern? PayloadPattern { get; } = payloadPattern;

    /// <inheritdoc />
    public override TypeSymbol InputType => Variant.Owner;

    /// <inheritdoc />
    public override ImmutableArray<LocalSymbol> Bindings
        => PayloadPattern?.Bindings ?? [];

    /// <inheritdoc />
    public override bool IsIrrefutable => false;
}