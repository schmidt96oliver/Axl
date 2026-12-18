using System.Collections.Immutable;

namespace AxlCompiler.Syntax.Tree;

public sealed class StructOrClassDeclSyntax(ImmutableArray<SyntaxElement> children)
    : MemberDeclSyntax(SyntaxKind.StructOrClassDecl, children)
{
    public Token StructOrClassKw
        => Children.OfType<Token>().First(child => child is { Kind: TokenKind.ClassKw or TokenKind.StructKw });
    
    public Token? RefOnlyKw => Children.OfType<Token>().FirstOrDefault(child => child is { Kind: TokenKind.RefOnlyKw });
    
    public TypeParamListSyntax? TypeParameterList => Children.FirstOfTypeOrNull<TypeParamListSyntax>();
    
    public Token Name => Children.OfType<Token>().First(t => t.Kind is TokenKind.Identifier);
    
    public StructOrClassBodySyntax? Body => Children.FirstOfTypeOrNull<StructOrClassBodySyntax>();
}