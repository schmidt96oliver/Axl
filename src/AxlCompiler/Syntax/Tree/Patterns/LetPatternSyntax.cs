using System.Collections.Immutable;

namespace AxlCompiler.Syntax.Tree;

public sealed class LetPatternSyntax(ImmutableArray<SyntaxElement> children)
    : PatternSyntax(SyntaxKind.LetPattern, children)
{
    public Token Name => Children.OfType<Token>().First(t => t.Kind is TokenKind.Identifier);
}