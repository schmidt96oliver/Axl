using System.Collections.Immutable;

namespace AxlCompiler.Syntax.Tree;

public class IsPatternExprSyntax(ImmutableArray<SyntaxElement> children)
    : ExprSyntax(SyntaxKind.IsPatternExpr, children)
{
    public ExprSyntax Left => Children.FirstOfType<ExprSyntax>();
    
    public PatternSyntax Pattern => Children.FirstOfType<PatternSyntax>();
}