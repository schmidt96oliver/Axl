using AxlCompiler.Symbols;
using AxlCompiler.Syntax;

namespace AxlCompiler.Binding.BoundTree;

public sealed class BoundRefType(RefTypeSymbol type, BoundType inner, SyntaxNode? syntax) 
    : BoundType(type, [], syntax)
{
    public override RefTypeSymbol Type { get; } = type;
    public BoundType Inner { get; } = inner;
}