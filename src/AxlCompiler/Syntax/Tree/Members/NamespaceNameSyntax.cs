using System.Collections.Immutable;

namespace AxlCompiler.Syntax.Tree;

public sealed class NamespaceNameSyntax(ImmutableArray<SyntaxElement> children)
    : SyntaxNode(SyntaxKind.NamespaceName, children)
{
    public IEnumerable<Token> Parts => Children.OfType<Token>().Where(t => t.Kind is TokenKind.Identifier);
}