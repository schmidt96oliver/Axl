using AxlCompiler;
using AxlCompiler.Symbols;
using AxlCompiler.Text;
using Meziantou.Framework.InlineSnapshotTesting;

namespace Axl.Tests.Compiler;

public sealed partial class SemanticModelTests
{
    public sealed class EnclosingSymbol
    {
        private string Symbol(string input)
        {
            input = input.RemoveAllCarets(out var carets);
            var sourceText = SourceText.From(input);
            var compilation = Compilation.From(sourceText).WithBaseLibrary();
            return string.Join('\n', carets.Select(caret => compilation.SemanticModel
                .EnclosingSymbolAt(SourceLocation.EmptyAt(sourceText, caret)) is { } symbol
                ? $"{symbol.KindName} {symbol.FullInternalName}"
                : "<null>"));
        }

        [Fact]
        public void Empty()
            => InlineSnapshot.Validate(Symbol("|"), "script ");
        
        [Fact]
        public void ScriptTrivia()
            => InlineSnapshot.Validate(Symbol("// | ello\nlet a = 1;\n|"), """
                script 
                script 
                """);
        
        [Fact]
        public void Fun_InScript()
            => InlineSnapshot.Validate(Symbol("""
                                              |
                                              |fun A() { | }|
                                              """), """
                script 
                fun A
                fun A
                script 
                """);
        
        [Fact]
        public void Fun_InNamespace()
            => InlineSnapshot.Validate(Symbol("""
                                              namespace A;
                                              |
                                              fu|n B() { | }
                                              |
                                              """), """
                namespace A
                fun A.B
                fun A.B
                namespace A
                """);
        
        [Fact]
        public void Fun_InStruct()
            => InlineSnapshot.Validate(Symbol("""
                                              |struct Test 
                                              {
                                                |
                                                fun |A() { | }  |
                                              }
                                              """), """
                struct Test
                struct Test
                fun Test.A
                fun Test.A
                struct Test
                """);
        
        [Fact]
        public void Const()
            => InlineSnapshot.Validate(Symbol("""
                                              namespace Test;
                                              cons|t A: I32 = 1|0;
                                              str|uct Struct 
                                              { const B: I|32 = 2|0; }
                                              """), """
                const Test.A
                const Test.A
                struct Test.Struct
                const Test.Struct.B
                const Test.Struct.B
                """);
    }
}