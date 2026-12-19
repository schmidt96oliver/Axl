using System.Collections.Immutable;

namespace AxlCompiler.Syntax.Tree;

public sealed class DerefExprSyntax(ImmutableArray<SyntaxElement> children)
    : ExprSyntax(SyntaxKind.DerefExpr, children)
{
    public ExprSyntax Left => Children.FirstOfType<ExprSyntax>();

    public Token Star => Children.OfType<Token>().First(t => t.Kind == TokenKind.Star);
}