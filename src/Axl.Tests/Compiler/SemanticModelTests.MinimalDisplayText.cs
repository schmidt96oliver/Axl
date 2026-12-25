using AxlCompiler;
using AxlCompiler.Symbols;
using AxlCompiler.Text;
using Meziantou.Framework.InlineSnapshotTesting;

namespace Axl.Tests.Compiler;

public partial class SemanticModelTests
{
    public sealed class MinimalDisplayText
    {
        /// <summary>
        /// Each input is its own file. Carets can be placed in any of them and
        /// must touch an identifier. Prints what hover would show there.
        /// </summary>
        private string Info(params string[] inputs)
        {
            List<(int File, int Caret)> carets = [];
            for (var file = 0; file < inputs.Length; file++)
            {
                while (true)
                {
                    inputs[file] = inputs[file].RemoveCaret(out var caret);
                    if (caret < 0) break;
                    carets.Add((file, caret));
                }
            }

            var compilation = Compilation.From(inputs.Select(input => SourceText.From(input))).WithBaseLibrary();
            var model = compilation.SemanticModel;
            var texts = carets
                .Select(c => compilation.SyntaxTrees[c.File].TokenAt(c.Caret))
                .Select(token => $"'{token.Text}' " + model.SymbolFor(token) switch
                {
                    SymbolReference.Resolved resolved
                        => resolved.Symbol.MinimalDisplayText(compilation, resolved.ReferenceLocation),
                    SymbolReference.Unresolved unresolved => $"Unresolved:\n   {
                        string.Join("\n   ", unresolved.Candidates.Select(s => s.MinimalDisplayText(compilation, unresolved.ReferenceLocation)))}"
                });

            return string.Join("\n", texts);
        }

        [Fact]
        public void NothingShadowed()
            => InlineSnapshot.Validate(Info("""
                                            namespace Geo;
                                            struct Point { X: I32; init; }
                                            """,
                                            """
                                            fun Move(p: Geo.Point, by: I32): Geo.Point = p;
                                            let p = Geo.Point(X = 1);
                                            |p;                     // let p: Geo.Point     (Geo needed, Base not)
                                            |Move(p, 2);            // fun Move(p: Geo.Point, by: I32)
                                            let s: |String = "";    // struct String
                                            """), """
                'p' let p: Geo.Point
                'Move' fun Move(p: Geo.Point, by: I32): Geo.Point
                'String' struct String
                """);

        [Fact]
        public void BaseTypeShadowed()
            => InlineSnapshot.Validate(Info("""
                                            struct String;
                                            fun Take(s: |String, i: I32) {     // struct String   (the user's)
                                                |s;                 // parameter s: String
                                                |i;                 // parameter i: I32     (unrelated Base type stays short)
                                            }
                                            let a = "";
                                            |a;                     // let a: Base.String   (user String shadows it)
                                            """), """
                'String' struct String
                's' parameter s: String
                'i' parameter i: I32
                'a' let a: Base.String
                """);

        [Fact]
        public void MemberOfGenericType()
            => InlineSnapshot.Validate(Info("""
                                            struct Box[T] { init; fun Put(item: T) { } }
                                            let box = Box[I32]();
                                            |box.|Put(1);           // let box: Box[I32]
                                                                    // fun Box[I32].Put(item: I32): Unit
                                            fun Wrap[T](b: Box[T]) {
                                                |b;                 // parameter b: Box[T]
                                            }
                                            """), """
                'box' let box: Box[I32]
                'Put' fun Box[I32].Put(item: I32): Unit
                'b' parameter b: Box[T]
                """);

        [Fact]
        public void InsideOwnType()
            => InlineSnapshot.Validate(Info("""
                                            struct Counter
                                            {
                                                Value: I32;
                                                init;
                                                fun Inc(): I32 = |Value + 1;       // field Value: I32   (no Counter. inside)
                                                fun Twice(): I32 = |Inc() + 1;     // fun Inc()
                                            }
                                            let c = Counter(Value = 1);
                                            c.|Value;               // field Counter.Value: I32
                                            """), """
                'Value' field Value: I32
                'Inc' fun Inc(): I32
                'Value' field Counter.Value: I32
                """);
    }
}