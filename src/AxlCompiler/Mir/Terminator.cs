using System.Collections.Immutable;
using AxlCompiler.Symbols;
using AxlCompiler.Syntax;
using AxlCompiler.Syntax.Tree;

namespace AxlCompiler.Mir;

/// <param name="Syntax">
/// The entire construct this terminator was lowered from (<c>if</c>, <c>while</c>, <c>return</c>).
/// It is the fallback location for <see cref="Operands"/> without syntax of their own.
/// <c>null</c> for implicit terminators, like the return at the end of a body.
/// </param>
public closed record Terminator(SyntaxNode? Syntax)
{
    public abstract ImmutableArray<MutBasicBlock> Successors { get; }

    public abstract ImmutableArray<Operand> Operands { get; }

    public sealed record Goto(MutBasicBlock Block, SyntaxNode? Syntax = null)
        : Terminator(Syntax)
    {
        /// <inheritdoc />
        public override ImmutableArray<MutBasicBlock> Successors => [Block];

        /// <inheritdoc />
        public override ImmutableArray<Operand> Operands => [];
    }

    public sealed record Branch(Operand Condition, MutBasicBlock True, MutBasicBlock False, SyntaxNode? Syntax = null)
        : Terminator(Syntax)
    {
        /// <inheritdoc />
        public override ImmutableArray<MutBasicBlock> Successors => [True, False];

        /// <inheritdoc />
        public override ImmutableArray<Operand> Operands => [Condition];
    }

    public sealed record SwitchEnum(
        Operand Operand,
        ImmutableArray<(VariantSymbol, MutBasicBlock)> JumpPairs,
        SyntaxNode? Syntax = null)
        : Terminator(Syntax)
    {
        /// <inheritdoc />
        public override ImmutableArray<MutBasicBlock> Successors => [.. JumpPairs.Select(pair => pair.Item2)];

        /// <inheritdoc />
        public override ImmutableArray<Operand> Operands => [Operand];
    }
    
    public sealed record Return(SyntaxNode? Syntax = null)
        : Terminator(Syntax)
    {
        /// <inheritdoc />
        public override ImmutableArray<MutBasicBlock> Successors => [];

        /// <inheritdoc />
        public override ImmutableArray<Operand> Operands => [];
    }

    public sealed record MissingReturn() : Terminator(Syntax: null)
    {
        /// <inheritdoc />
        public override ImmutableArray<MutBasicBlock> Successors => [];

        /// <inheritdoc />
        public override ImmutableArray<Operand> Operands => [];
    }
    
    public sealed record Unreachable(SyntaxNode? Syntax = null)
        : Terminator(Syntax)
    {
        /// <inheritdoc />
        public override ImmutableArray<MutBasicBlock> Successors => [];

        /// <inheritdoc />
        public override ImmutableArray<Operand> Operands => [];
    }
}