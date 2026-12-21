using Meziantou.Framework.InlineSnapshotTesting;

namespace Axl.Tests.Compiler.Syntax;

public partial class ParserTests
{
    public sealed class ContextualKw
    {
        [Fact]
        public void Copy_InTypeRestriction()
            => InlineSnapshot.Validate(Tree("struct Test[T: copy];"), """
                StructDecl
                · 'struct'
                · 'Test'
                · TypeParamList
                · · '['
                · · TypeParam
                · · · 'T'
                · · · TypeParamCopyRestriction ':' 'copy'
                · · ']'
                · ';'
                """);
        
        [Fact]
        public void Copy_InVariable()
            => InlineSnapshot.Validate(Tree("let copy = copy;"), """
                VarDecl
                · 'let'
                · 'copy'
                · InitializerClause
                · · '='
                · · NameRef 'copy'
                · ';'
                """);
    }
}