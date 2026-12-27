using AxlCompiler.Symbols;
using AxlCompiler.Syntax;

namespace AxlCompiler.Mir;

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
/// </param>
public closed record Place(TypeSymbol Type, SyntaxNode? Syntax)
{
    /// <summary>
    /// The place where this place started.
    /// </summary>
    public abstract Place Root { get; }

    public LocalDef? BaseLocal => this switch
    {
        Local local => local.Def,
        Field fieldPlace => fieldPlace.Receiver.BaseLocal,
        Payload payload => payload.Subject.BaseLocal,
        Deref or Discard or Error => null,
    };
    
    public sealed record Local(LocalDef Def, SyntaxNode? Syntax = null) : Place(Def.Type, Syntax)
    {
        /// <inheritdoc />
        public override Place Root => this;
    }

    public sealed record Field(Place Receiver, FieldSymbol FieldSymbol, SyntaxNode? Syntax = null) : Place(FieldSymbol.Type, Syntax)
    {
        /// <inheritdoc />
        // Class fields live behind a reference, so like a deref, they start there.
        public override Place Root => Receiver.Type.IsReferenceType ? this : Receiver.Root;
    }

    public sealed record Deref(Place Reference, SyntaxNode? Syntax = null)
        : Place(((RefTypeSymbol)Reference.Type).Inner, Syntax)
    {
        public Deref(LocalDef localDef, SyntaxNode? syntax = null)
            : this(new Local(localDef, syntax), syntax)
        {

        }

        /// <inheritdoc />
        public override Place Root => this;
    }

    /// <summary>
    /// Represents the payload of an enum variant as its specific variant symbol.
    /// </summary>
    public sealed record Payload(Place Subject, VariantSymbol AsVariant, SyntaxNode? Syntax = null)
        : Place(AsVariant.PayloadType, Syntax)
    {
        /// <inheritdoc />
        public override Place Root => Subject.Root;
    }
    
    public sealed record Discard(TypeSymbol Type) : Place(Type, null)
    {
        /// <inheritdoc />
        public override Place Root => this;
    }

    public sealed record Error(TypeSymbol Type) : Place(Type, null)
    {
        /// <inheritdoc />
        public override Place Root => this;
    }
}