using System.Collections.Immutable;

namespace AxlCompiler.Syntax.Tree;

public sealed class VariantDeclSyntax(ImmutableArray<SyntaxElement> children)
    : MemberDeclSyntax(SyntaxKind.VariantDecl, children)
{
    public IdentifierToken Name => Children.FirstOfType<IdentifierToken>();
}