using System.Collections.Immutable;

namespace AxlCompiler.Syntax.Tree;

public sealed class SwitchExprSyntax(ImmutableArray<SyntaxElement> children)
    : ExprSyntax(SyntaxKind.SwitchExpr, children)
{
    public ExprSyntax Subject => Children.FirstOfType<SwitchSubjectSyntax>().Expr;

    public IEnumerable<SwitchArmSyntax> Arms => Children.FirstOfType<SwitchBodySyntax>().Arms;
}

public sealed class SwitchSubjectSyntax(ImmutableArray<SyntaxElement> children)
    : SyntaxNode(SyntaxKind.SwitchSubject, children)
{
    public ExprSyntax Expr => Children.FirstOfType<ExprSyntax>();
}

public sealed class SwitchBodySyntax(ImmutableArray<SyntaxElement> children)
    : SyntaxNode(SyntaxKind.SwitchBody, children)
{
    public IEnumerable<SwitchArmSyntax> Arms => Children.OfType<SwitchArmSyntax>();
}

public sealed class SwitchArmSyntax(ImmutableArray<SyntaxElement> children)
    : SyntaxNode(SyntaxKind.SwitchArm, children)
{
    public SwitchArmLabelSyntax Label => Children.FirstOfType<SwitchArmLabelSyntax>();
    
    public ExprSyntax Body => Children.FirstOfType<ExprSyntax>();
}

public closed class SwitchArmLabelSyntax(SyntaxKind kind, ImmutableArray<SyntaxElement> children)
    : SyntaxNode(kind, children)
{
    
}

public sealed class SwitchArmElseLabelSyntax(ImmutableArray<SyntaxElement> children)
    : SwitchArmLabelSyntax(SyntaxKind.SwitchArmElseLabel, children)
{
    public Token ElseKw => Children.FirstNonTriviaToken();
}

public sealed class SwitchArmPatternLabelSyntax(ImmutableArray<SyntaxElement> children)
    : SwitchArmLabelSyntax(SyntaxKind.SwitchArmPatternLabel, children)
{
    public PatternSyntax Pattern => Children.FirstOfType<PatternSyntax>();
}