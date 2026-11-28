using System.Collections.Frozen;
using System.Collections.Immutable;
using AxlCompiler.Symbols;
using AxlCompiler.Syntax;

namespace AxlCompiler.Mir;

/// <param name="Syntax">
/// The entire statement or expression this instruction was lowered from (e.g. the whole call).
/// It is the fallback location for <see cref="Operands"/> and <see cref="Target"/>
/// without syntax of their own.
/// </param>
public closed record Instruction(Place Target, ImmutableArray<Operand> Operands, SyntaxNode? Syntax)
{
    public sealed record Operator(
        OperatorKind Kind,
        Place Target,
        ImmutableArray<Operand> Arguments,
        SyntaxNode? Syntax = null)
        : Instruction(Target, Arguments.CastArray<Operand>(), Syntax);

    public sealed record VmCall(
        VmCallKind Kind,
        Place Target,
        ImmutableArray<Operand> Arguments,
        SyntaxNode? Syntax =
            null)
        : Instruction(Target, Arguments, Syntax);

    public sealed record Call(FunSymbol Fun, Place Target, ImmutableArray<Operand> Arguments, SyntaxNode? Syntax = null)
        : Instruction(Target, Arguments, Syntax);

    public sealed record StructInit(
        // Must be TypeSymbol, because it might be specialized and
        // the specialized symbol is not StructSymbol anymore.
        TypeSymbol Struct,
        Place Target,
        FrozenDictionary<FieldSymbol, Operand> FieldValues,
        SyntaxNode? Syntax = null)
        : Instruction(Target, [.. FieldValues.Values], Syntax);

    public sealed record ClassInit(
        // Must be TypeSymbol, because it might be specialized and
        // the specialized symbol is not StructSymbol anymore.
        TypeSymbol Class,
        Place Target,
        FrozenDictionary<FieldSymbol, Operand> FieldValues,
        SyntaxNode? Syntax = null)
        : Instruction(Target, [.. FieldValues.Values], Syntax);

    public sealed record Assign(Place Target, Operand Value, SyntaxNode? Syntax = null)
        : Instruction(Target, [Value], Syntax);

    public sealed record Allocate(Place Target, TypeSymbol Class, SyntaxNode? Syntax = null)
        : Instruction(Target, [], Syntax);
}