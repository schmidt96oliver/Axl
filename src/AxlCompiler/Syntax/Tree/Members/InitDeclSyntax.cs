using System.Collections.Immutable;

namespace AxlCompiler.Syntax.Tree;

public sealed class InitDeclSyntax(ImmutableArray<SyntaxElement> children)
    : MemberDeclSyntax(SyntaxKind.InitDecl, children)
{
    public Token InitToken => Children.FirstNonTriviaToken();

    public ParamListSyntax? ParameterList => Children.FirstOfTypeOrNull<ParamListSyntax>();

    public BlockExprSyntax? Body => Children.FirstOfTypeOrNull<BlockExprSyntax>();
}