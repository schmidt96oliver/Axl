using AxlCompiler.Symbols;
using AxlCompiler.Syntax;

namespace AxlCompiler.Binding.BoundTree;

/// <summary>
/// The taken reference of a place.
/// </summary>
public sealed class BoundPlaceRef(BoundValue placeValue, SyntaxNode? syntax = null) 
    : BoundValue(syntax)
{
    public BoundValue PlaceValue { get; } = placeValue;

    /// <inheritdoc />
    public override IEnumerable<BoundStmt> GetChildren()
        => [PlaceValue];

    /// <inheritdoc />
    public override TypeSymbol Type { get; } 
        = placeValue.Type is not ErrorTypeSymbol ? new RefTypeSymbol(placeValue.Type) : placeValue.Type;
}