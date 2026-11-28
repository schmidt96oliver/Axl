using AxlCompiler.Symbols;
using AxlCompiler.Syntax;

namespace AxlCompiler.Mir;

public readonly record struct LocalId(int Value)
{
    /// <inheritdoc />
    public override string ToString()
        => $"_{Value}";
}

public enum LocalKind
{
    Return,
    Parameter,
    Variable,
    Temp
}

/// <summary>
/// A reference to a place.
/// </summary>
/// <param name="Syntax">The syntax that references the place.</param>
public closed record Place(TypeSymbol Type, SyntaxNode? Syntax)
{
    public sealed record Local(LocalId Id, TypeSymbol Type, SyntaxNode? Syntax = null) : Place(Type, Syntax)
    {
        public Local(LocalDef def, SyntaxNode? syntax = null)
            : this(def.Id, def.Type, syntax)
        {
        }
    }

    public sealed record Field(Place Receiver, FieldSymbol FieldSymbol, SyntaxNode? Syntax = null) : Place(FieldSymbol.Type, Syntax);

    public sealed record Deref(Place Reference, SyntaxNode? Syntax = null)
        : Place(((RefTypeSymbol)Reference.Type).Inner, Syntax)
    {
        public Deref(LocalDef localDef, SyntaxNode? syntax = null)
            : this(new Local(localDef, syntax), syntax)
        {

        }
    }

    public sealed record Discard(TypeSymbol Type) : Place(Type, null);

    public sealed record Error(TypeSymbol Type) : Place(Type, null);
}