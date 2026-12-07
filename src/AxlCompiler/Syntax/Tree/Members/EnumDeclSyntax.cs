using System.Collections.Immutable;

namespace AxlCompiler.Syntax.Tree;

public sealed class EnumDeclSyntax(ImmutableArray<SyntaxElement> children)
    : MemberDeclSyntax(SyntaxKind.EnumDecl, children)
{
    public IEnumerable<AnnotationSyntax> Annotations => Children.OfType<AnnotationSyntax>();
    
    public Token Name => Children.OfType<Token>().First(t => t.Kind is TokenKind.Identifier);

    public TypeParamListSyntax? TypeParameterList => Children.FirstOfTypeOrNull<TypeParamListSyntax>();
    
    public EnumBodySyntax? Body => Children.FirstOfTypeOrNull<EnumBodySyntax>();
}