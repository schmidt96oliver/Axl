using AxlCompiler;
using AxlCompiler.Symbols;
using AxlCompiler.Text;
using Meziantou.Framework.InlineSnapshotTesting;

namespace Axl.Tests.Compiler;

public partial class SemanticModelTests
{
    public sealed class BodyAt
    {
        private string At(string input)
        {
            input = input.RemoveAllCarets(out var carets);
            var sourceText = SourceText.From(input);
            var compilation = Compilation.From(sourceText).WithBaseLibrary();
            return string.Join("\n", carets.Select(caret => compilation.SemanticModel
                    .BodyOwnerAt(SourceLocation.EmptyAt(sourceText, caret)) switch
                {
                    null => "<null>",
                    ConstSymbol constSymbol => constSymbol.FullInternalName,
                    FunSymbol funSymbol => funSymbol.FullInternalName,
                }));
        }

        [Fact]
        public void Script()
            => InlineSnapshot.Validate(At("|//bla|bla\n let a =| 1; f|un A() { |} const Const: |I32|"), """
                                                                                      <script>
                                                                                      <script>
                                                                                      <script>
                                                                                      A
                                                                                      A
                                                                                      Const
                                                                                      <script>
                                                                                      """);
        
        [Fact]
        public void Namespace()
            => InlineSnapshot.Validate(At("let a =| 1; f|un A() { |} |"), """
                                                                        <script>
                                                                        A
                                                                        A
                                                                        <script>
                                                                        """);
    }
}