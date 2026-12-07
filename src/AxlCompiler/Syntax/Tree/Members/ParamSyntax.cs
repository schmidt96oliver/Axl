using System.Collections.Immutable;

namespace AxlCompiler.Syntax.Tree;

public sealed class ParamSyntax(ImmutableArray<SyntaxElement> children)
    : SyntaxNode(SyntaxKind.Param, children)
{
    public Token? MutKw => Children.OfType<Token>().FirstOrDefault(t => t .Kind is TokenKind.MutKw);

    public Token Name => Children.OfType<Token>().First(t => t.Kind is TokenKind.Identifier);

    public ExprSyntax TypeAnnotation => Children
        .FirstOfType<TypeAnnotationClauseSyntax>().TypeExpr;
}