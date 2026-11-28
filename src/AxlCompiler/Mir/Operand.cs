using AxlCompiler.Binding;
using AxlCompiler.Symbols;
using AxlCompiler.Syntax;

namespace AxlCompiler.Mir;

public closed record Operand(TypeSymbol Type, SyntaxNode? Syntax)
{
    public sealed record Copy(Place Place)
        : Operand(Place.Type, Place.Syntax)
    {
        public Copy(LocalDef localDef, SyntaxNode? syntax = null)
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