using System.Collections.Immutable;

namespace AxlCompiler.Syntax.Tree;

public sealed class TypeParamSyntax(ImmutableArray<SyntaxElement> children)
    : SyntaxNode(SyntaxKind.TypeParam, children)
{
    public Token Name => Children.OfType<Token>().First(t => t.Kind is TokenKind.Identifier);
    
    public TypeParamRestrictionSyntax? Restriction => Children.FirstOfTypeOrNull<TypeParamRestrictionSyntax>();
}