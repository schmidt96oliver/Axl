using AxlCompiler.Binding;
using AxlCompiler.Syntax.Tree;

namespace AxlCompiler.Symbols;

public sealed class StructDefinition(StructOrClassDeclSyntax declarationSyntax, Symbol owner)
    : SourceStructOrClassDefinition(declarationSyntax, owner)
{
    public override bool IsValueType => true;
    public override bool IsReferenceType => false;

    protected override void CheckMembers(Binder binder)
        => binder.CheckRecursiveStructLayout(Identity);
}