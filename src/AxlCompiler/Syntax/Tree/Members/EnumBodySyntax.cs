using System.Collections.Immutable;

namespace AxlCompiler.Syntax.Tree;

public sealed class EnumBodySyntax(ImmutableArray<SyntaxElement> children)
    : SyntaxNode(SyntaxKind.EnumBody, children)
{
}