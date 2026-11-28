using System.Collections.Immutable;
using AxlCompiler.Syntax;

namespace AxlCompiler.Mir;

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