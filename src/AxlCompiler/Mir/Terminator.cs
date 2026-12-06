using System.Collections.Immutable;
using System.Diagnostics;
using AxlCompiler.Symbols;
using AxlCompiler.Syntax;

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

    public sealed record SwitchEnum : Terminator
    {
        public SwitchEnum(Operand Operand,
            ImmutableArray<(VariantSymbol, MutBasicBlock)> JumpPairs,
            SyntaxNode? syntax = null) : base(syntax)
        {
            AssertValidJumpPairs(JumpPairs);
            
            this.Operand = Operand;
            this.JumpPairs = JumpPairs;
        }

        [Conditional("DEBUG")]
        private static void AssertValidJumpPairs(ImmutableArray<(VariantSymbol, MutBasicBlock)> jumpPairs)
        {
            Debug.Assert(jumpPairs.Length > 0);
            var allVariants = jumpPairs.Select(pair => pair.Item1).ToArray();
            var enumOwner = allVariants[0].Owner;
            Debug.Assert(allVariants.All(v => v.Owner == enumOwner), "All variants stem from the same enum.");
            Debug.Assert(allVariants.GroupBy(v => v).All(grp => grp.Count() == 1), "No duplicate variants");
            Debug.Assert(enumOwner.DeclaredMembers.OfType<VariantSymbol>()
                .ToHashSet().SetEquals(allVariants), "All variants are covered.");
        }

        /// <inheritdoc />
        public override ImmutableArray<MutBasicBlock> Successors => [.. JumpPairs.Select(pair => pair.Item2)];

        /// <inheritdoc />
        public override ImmutableArray<Operand> Operands => [Operand];

        public Operand Operand { get; }
        public ImmutableArray<(VariantSymbol, MutBasicBlock)> JumpPairs { get; }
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