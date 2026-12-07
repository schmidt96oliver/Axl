using System.Collections.Immutable;
using System.Diagnostics;

namespace AxlCompiler.Syntax.Tree;

public sealed class VarDeclSyntax(ImmutableArray<SyntaxElement> children)
    : StmtSyntax(SyntaxKind.VarDecl, children)
{
    public Token VarOrLetKwToken
    {
        get
        {
            var firstElement = SyntaxElements().First();
            Debug.Assert(firstElement is Token { Kind: TokenKind.LetKw or TokenKind.VarKw });
            return (Token)firstElement;
        }
    }
    
    public Token Name => Children.OfType<Token>().First(t => t.Kind is TokenKind.Identifier);

    public ExprSyntax? TypeAnnotation => Children
        .FirstOfTypeOrNull<TypeAnnotationClauseSyntax>()?
        .TypeExpr;

    public ExprSyntax? Initializer => Children
        .FirstOfTypeOrNull<InitializerClauseSyntax>()?.Expr;
}