using AxlCompiler.Binding.Scopes;
using AxlCompiler.Syntax.Tree;

namespace AxlCompiler.Symbols;

public sealed class ClassDefinition(
    StructOrClassDeclSyntax declarationSyntax,
    Scope enclosingScope,
    bool isPrimitive)
    : SourceStructOrClassDefinition(declarationSyntax, enclosingScope, isPrimitive)
{
    public override bool IsValueType => false;
    public override bool IsReferenceType => true;
}