using System.Collections.Immutable;

namespace AxlCompiler.Syntax.Tree;

public sealed class ForStmtSyntax(ImmutableArray<SyntaxElement> children)
    : StmtSyntax(SyntaxKind.ForStmt, children)
{
    public Token IterationVariableName => Children.OfType<Token>().First(t => t.Kind is TokenKind.Identifier);
    
    public ExprSyntax IterableExpr => Children.FirstOfType<ExprSyntax>();

    public StmtSyntax Body => Children.FirstOfType<StmtSyntax>();
}