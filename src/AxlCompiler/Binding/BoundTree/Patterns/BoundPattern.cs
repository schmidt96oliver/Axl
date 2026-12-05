using AxlCompiler.Symbols;
using AxlCompiler.Syntax;

namespace AxlCompiler.Binding.BoundTree;

public closed class BoundPattern(SyntaxNode? syntax)
    : BoundNode(syntax)
{
    public abstract TypeSymbol InputType { get; }
}