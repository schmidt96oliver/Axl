using System.Collections.Immutable;

namespace AxlCompiler.Syntax.Tree;

public sealed class VariantDeclSyntax(ImmutableArray<SyntaxElement> children)
    : MemberDeclSyntax(SyntaxKind.VariantDecl, children)
{
    public Token Name => Children.OfType<Token>().First(t => t.Kind is TokenKind.Identifier);

    public ExprSyntax? PayloadTypeName => Children.FirstOfTypeOrNull<VariantPayloadSyntax>()?.TypeName;
}

public sealed class VariantPayloadSyntax(ImmutableArray<SyntaxElement> children)
    : SyntaxNode(SyntaxKind.VariantPayload, children)
{
    public ExprSyntax TypeName => Children.FirstOfType<ExprSyntax>();
}