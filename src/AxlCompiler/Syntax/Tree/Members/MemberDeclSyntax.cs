using System.Collections.Immutable;

namespace AxlCompiler.Syntax.Tree;

public closed class MemberDeclSyntax(SyntaxKind kind, ImmutableArray<SyntaxElement> children)
    : SyntaxNode(kind, children)
{
    
}