using AxlCompiler.Syntax.Tree;

namespace AxlCompiler.Symbols;

public sealed class ClassDefinition(StructOrClassDeclSyntax declarationSyntax, Symbol owner)
    : SourceStructOrClassDefinition(declarationSyntax, owner)
{
    public override bool IsValueType => false;
    public override bool IsReferenceType => true;
}