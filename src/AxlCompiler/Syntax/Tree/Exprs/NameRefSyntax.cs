using System.Collections.Immutable;

namespace AxlCompiler.Syntax.Tree;

public sealed class NameRefSyntax(ImmutableArray<SyntaxElement> children)
    : ExprSyntax(SyntaxKind.NameRef, children)
{
    public Token Token => Children.FirstNonTriviaToken();
}