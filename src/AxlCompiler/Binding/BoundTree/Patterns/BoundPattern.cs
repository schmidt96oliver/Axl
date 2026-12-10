using System.Collections.Immutable;
using AxlCompiler.Symbols;
using AxlCompiler.Syntax;

namespace AxlCompiler.Binding.BoundTree;

public closed class BoundPattern(SyntaxNode? syntax)
    : BoundNode(syntax)
{
    public abstract TypeSymbol InputType { get; }

    public abstract ImmutableArray<LocalSymbol> Bindings { get; }

    /// <summary>
    /// <c>true</c>, if this pattern always matches. <c>false</c>, if
    /// matching can fail.
    /// </summary>
    public abstract bool IsIrrefutable { get; }
}