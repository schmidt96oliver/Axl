using System.Collections.Immutable;

namespace AxlCompiler.Syntax.Tree;

public sealed class VariantDeclSyntax(ImmutableArray<SyntaxElement> children)
    : SyntaxNode(SyntaxKind.VariantDecl, children)
{
    public IdentifierToken Name => Children.FirstOfType<IdentifierToken>();
}