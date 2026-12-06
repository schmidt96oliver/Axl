using System.Collections.Immutable;

namespace AxlCompiler.Syntax.Tree;

public sealed class FieldDeclSyntax(ImmutableArray<SyntaxElement> children)
    : MemberDeclSyntax(SyntaxKind.FieldDecl, children)
{
    public IdentifierToken Name => Children.FirstOfType<IdentifierToken>();

    public ExprSyntax TypeExpr => Children.FirstOfType<TypeAnnotationClauseSyntax>().TypeExpr;
}