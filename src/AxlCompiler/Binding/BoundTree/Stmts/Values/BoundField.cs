using System.Collections.Immutable;
using AxlCompiler.Symbols;
using AxlCompiler.Syntax;

namespace AxlCompiler.Binding.BoundTree;

public sealed class BoundField(BoundValue receiver, FieldSymbol field, SyntaxNode? syntax = null)
    : BoundValue(syntax), IBoundSymbol
{
    public BoundValue Receiver { get; } = receiver;
    public FieldSymbol Field { get; } = field;

    /// <inheritdoc />
    public override TypeSymbol Type => Field.Type;

    /// <inheritdoc />
    public Symbol Symbol => Field;

    /// <inheritdoc />
    public override PlaceKind PlaceKind => Receiver.PlaceKind;

    /// <inheritdoc />
    public override ImmutableArray<BoundValue> PlacePath => [.. Receiver.PlacePath, this];
    
    public override IEnumerable<BoundStmt> GetChildren()
        => [Receiver];
}