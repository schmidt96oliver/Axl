using System.Collections.Immutable;

namespace AxlCompiler.Syntax.Tree;

public sealed class NamePatternSyntax(ImmutableArray<SyntaxElement> children)
    : PatternSyntax(SyntaxKind.NamePattern, children)
{
    public ExprSyntax Name => Children.FirstOfType<ExprSyntax>();

    public PatternSyntax? SubPattern => Children.FirstOfTypeOrNull<PatternSyntax>();
}