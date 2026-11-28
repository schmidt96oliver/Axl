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
/// <param name="Syntax">
/// The entire syntax of the bound node this place was lowered from, i.e. the usage
/// (<c>self.X</c>, not just <c>X</c>). Narrow it with <see cref="Diagnostics.SyntaxLocations"/>
/// when reporting. <c>null</c> for temps and synthesized places; consumers then fall back
/// to the syntax of the <see cref="Instruction"/> or <see cref="Terminator"/>.
/// Records compare <c>Syntax</c> too, so two usages of the same place are not <c>==</c>.
/// Compare by <see cref="LocalId"/> or structurally instead.
/// </param>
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