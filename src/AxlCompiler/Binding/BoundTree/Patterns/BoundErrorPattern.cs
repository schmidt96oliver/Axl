using AxlCompiler.Symbols;
using AxlCompiler.Syntax;

namespace AxlCompiler.Binding.BoundTree;

public sealed class BoundErrorPattern(ErrorTypeSymbol errorType, SyntaxNode? syntax)
    : BoundPattern(syntax)
{
    public override TypeSymbol InputType { get; } = errorType;
}