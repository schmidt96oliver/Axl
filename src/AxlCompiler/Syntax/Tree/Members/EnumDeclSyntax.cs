using System.Collections.Immutable;

namespace AxlCompiler.Syntax.Tree;

public sealed class EnumDeclSyntax(ImmutableArray<SyntaxElement> children)
    : MemberDeclSyntax(SyntaxKind.EnumDecl, children)
{
    public IEnumerable<AnnotationSyntax> Annotations => Children.OfType<AnnotationSyntax>();
    
    public IdentifierToken Name => Children.FirstOfType<IdentifierToken>();

    public TypeParamListSyntax? TypeParameterList => Children.FirstOfTypeOrNull<TypeParamListSyntax>();
    
    public EnumBodySyntax? Body => Children.FirstOfTypeOrNull<EnumBodySyntax>();
}