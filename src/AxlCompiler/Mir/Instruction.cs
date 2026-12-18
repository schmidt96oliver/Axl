using System.Collections.Frozen;
using System.Collections.Immutable;
using AxlCompiler.Symbols;
using AxlCompiler.Syntax;

namespace AxlCompiler.Mir;

/// <param name="Syntax">
/// The entire statement or expression this instruction was lowered from (e.g. the whole call).
/// It is the fallback location for <see cref="Operands"/> and <see cref="Targets"/>
/// without syntax of their own.
/// </param>
public closed record Instruction(ImmutableArray<Place> Targets, ImmutableArray<Operand> Operands, SyntaxNode? Syntax)
{
    public sealed record Operator(
        OperatorKind Kind,
        Place Target,
        ImmutableArray<Operand> Arguments,
        SyntaxNode? Syntax = null)
        : Instruction([Target], Arguments.CastArray<Operand>(), Syntax);

    public sealed record OperatorWithOverflow(
        OperatorWithOverflowKind Kind,
        Place ResultTarget,
        Place OverflowTarget,
        Operand Left,
        Operand Right,
        SyntaxNode? Syntax = null)
        : Instruction([ResultTarget, OverflowTarget], [Left, Right], Syntax);
    
    public sealed record PanicIf(Operand Condition, Operand Message, SyntaxNode? Syntax = null)
        : Instruction([], [Condition, Message], Syntax);

    public sealed record VmCall(
        VmCallKind Kind,
        Place Target,
        ImmutableArray<Operand> Arguments,
        SyntaxNode? Syntax =
            null)
        : Instruction([Target], Arguments, Syntax);

    public sealed record Call(FunSymbol Fun, Place Target, ImmutableArray<Operand> Arguments, SyntaxNode? Syntax = null)
        : Instruction([Target], Arguments, Syntax);

    public sealed record Assign(Place Target, Operand Value, SyntaxNode? Syntax = null)
        : Instruction([Target], [Value], Syntax);

    /// <summary>
    /// Probably a no-op in most backends, but it gives them a chance to initialize a struct
    /// before it's passed to the initializer. It's also here, so definite assignment doesn't
    /// trip over it.
    /// </summary>
    public sealed record NewStruct(Place Target, TypeSymbol Struct, SyntaxNode? Syntax = null)
        : Instruction([Target], [], Syntax);
    
    public sealed record NewClass(Place Target, TypeSymbol Class, SyntaxNode? Syntax = null)
        : Instruction([Target], [], Syntax);
    
    public sealed record NewBox(Place Target, TypeSymbol Struct, SyntaxNode? Syntax = null)
        : Instruction([Target], [], Syntax);

    public sealed record Variant(Place Target, VariantSymbol VariantSymbol, Operand Payload, SyntaxNode? Syntax = null)
        : Instruction([Target], [Payload], Syntax);
}