using System.Collections.Immutable;

namespace AxlCompiler.Syntax.Tree;

public sealed class ImplicitMemberAccessExprSyntax(ImmutableArray<SyntaxElement> children)
    : ExprSyntax(SyntaxKind.ImplicitMemberAccessExpr, children)
{
    public Token Dot => Children.FirstNonTriviaToken();
    
    public NameRefSyntax Member => Children
        .AfterToken(TokenKind.Dot)
        .FirstOfType<NameRefSyntax>();
}