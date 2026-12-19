using System.Collections.Immutable;

namespace AxlCompiler.Syntax.Tree;

public sealed class StructDeclSyntax(ImmutableArray<SyntaxElement> children)
    : MemberDeclSyntax(SyntaxKind.StructDecl, children)
{
    public Token? RefOnlyKw => Children.OfType<Token>().FirstOrDefault(child => child is { Kind: TokenKind.RefOnlyKw });
    
    public TypeParamListSyntax? TypeParameterList => Children.FirstOfTypeOrNull<TypeParamListSyntax>();
    
    public Token Name => Children.OfType<Token>().First(t => t.Kind is TokenKind.Identifier);
    
    public StructBodySyntax? Body => Children.FirstOfTypeOrNull<StructBodySyntax>();
}