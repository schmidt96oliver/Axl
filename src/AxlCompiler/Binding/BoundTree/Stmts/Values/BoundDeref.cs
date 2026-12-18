using System.Diagnostics;
using AxlCompiler.Symbols;
using AxlCompiler.Syntax;

namespace AxlCompiler.Binding.BoundTree;

public sealed class BoundDeref : BoundValue
{
    public BoundDeref(BoundValue refPlace, SyntaxNode? syntax = null) : base(syntax)
    {
        Guard.MustBe(refPlace.PlaceKind is PlaceKind.MutPlace or PlaceKind.ReadOnlyPlace, "Deref only valid on places.");

        Type = refPlace.Type switch
        {
            RefTypeSymbol refType => refType.Inner,
            ErrorTypeSymbol => refPlace.Type,
            _ => throw new InvalidOperationException("Deref only valid on error or ref types.")
        };
        
        RefPlace = refPlace;
    }

    public BoundValue RefPlace { get; }

    /// <inheritdoc />
    public override IEnumerable<BoundStmt> GetChildren()
        => [RefPlace];

    /// <inheritdoc />
    public override TypeSymbol Type { get; }

    public override PlaceKind PlaceKind => PlaceKind.MutPlace;
}