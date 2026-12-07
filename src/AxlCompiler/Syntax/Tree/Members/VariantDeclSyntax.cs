using System.Collections.Immutable;

namespace AxlCompiler.Syntax.Tree;

public sealed class VariantDeclSyntax(ImmutableArray<SyntaxElement> children)
    : MemberDeclSyntax(SyntaxKind.VariantDecl, children)
{
    public Token Name => Children.OfType<Token>().First(t => t.Kind is TokenKind.Identifier);
}