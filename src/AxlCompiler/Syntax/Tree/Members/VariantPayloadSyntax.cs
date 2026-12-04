using System.Collections.Immutable;

namespace AxlCompiler.Syntax.Tree;

public sealed class VariantPayloadSyntax(ImmutableArray<SyntaxElement> children)
    : SyntaxNode(SyntaxKind.VariantPayload, children)
{
    public Token StructOrClassKw => Children.FirstNonTriviaToken();
    
    public StructOrClassBodySyntax Body => Children.FirstOfType<StructOrClassBodySyntax>();
}