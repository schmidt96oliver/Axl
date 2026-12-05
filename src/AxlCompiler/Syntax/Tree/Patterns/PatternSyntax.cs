using System.Collections.Immutable;

namespace AxlCompiler.Syntax.Tree;

public closed class PatternSyntax(SyntaxKind kind, ImmutableArray<SyntaxElement> children)
    : SyntaxNode(kind, children)
{
    
}