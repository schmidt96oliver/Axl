using AxlCompiler.Binding;
using AxlCompiler.Symbols;
using AxlCompiler.Syntax;

namespace AxlCompiler.Mir;

/// <param name="Syntax">
/// Same rule as <see cref="Place.Syntax"/>: the entire syntax of the bound node this
/// operand was lowered from. <see cref="Copy"/> and <see cref="Ref"/> take it from their place.
/// <c>null</c> for temps and synthesized operands (e.g. an implicit <c>self</c>); consumers
/// then fall back to the syntax of the <see cref="Instruction"/> or <see cref="Terminator"/>.
/// </param>
public closed record Operand(TypeSymbol Type, SyntaxNode? Syntax)
{
    /// <summary>
    /// Copies a value.
    /// </summary>
    public sealed record Copy(Place Place)
        : Operand(Place.Type, Place.Syntax)
    {
        public Copy(LocalDef localDef, SyntaxNode? syntax = null)
            : this(new Place.Local(localDef, syntax))
        {
        }
    }
    
    /// <summary>
    /// Only looks at a value. Provides a read-only view. Must
    /// not appear in assignments.
    /// </summary>
    public sealed record Borrow(Place Place)
        : Operand(Place.Type, Place.Syntax)
    {
        public Borrow(LocalDef localDef, SyntaxNode? syntax = null)
            : this(new Place.Local(localDef, syntax))
        {
        }
    }
    
    /// <summary>
    /// Hands ownership of <see cref="Place"/> over. <see cref="Place"/> must
    /// be owned.
    /// </summary>
    public sealed record Move(Place Place)
        : Operand(Place.Type, Place.Syntax)
    {
        public Move(LocalDef localDef, SyntaxNode? syntax = null)
            : this(new Place.Local(localDef, syntax))
        {
        }
    }

    public sealed record Ref(Place Place) :
        Operand(new RefTypeSymbol(Place.Type), Place.Syntax);

    public sealed record Const(ConstValue Value, TypeSymbol Type, SyntaxNode? Syntax = null)
        : Operand(Type, Syntax);

    public sealed record ConstEval(ConstSymbol ConstSymbol, SyntaxNode? Syntax = null)
        : Operand(ConstSymbol.Type, Syntax);

    public sealed record Unreachable(TypeSymbol Type) : Operand(Type, null);

    public sealed record Error(TypeSymbol Type) : Operand(Type, null);
}