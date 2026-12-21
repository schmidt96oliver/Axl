using System.Collections.Immutable;

namespace AxlCompiler.Syntax.Tree;

public closed class TypeParamRestrictionSyntax(SyntaxKind kind, ImmutableArray<SyntaxElement> children)
    : SyntaxNode(kind, children);

public sealed class TypeParamCopyRestrictionSyntax(ImmutableArray<SyntaxElement> children)
    : TypeParamRestrictionSyntax(SyntaxKind.TypeParamCopyRestriction, children)
{
    public Token CopyKw => Children.OfType<Token>().First(t => t.Kind is TokenKind.CopyKw);
}