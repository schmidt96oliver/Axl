using AxlCompiler;
using AxlCompiler.Symbols;
using AxlCompiler.Text;
using Meziantou.Framework.InlineSnapshotTesting;

namespace Axl.Tests.Compiler;

public sealed partial class SemanticModelTests
{
    public sealed class VisibleSymbols
    {
        /// <summary>
        /// Prints visible symbols at `|` inside <paramref name="input"/>.
        /// </summary>
        private string VisibleSymbolsAt(string input, bool showBase = false)
        {
            input = input.RemoveCaret(out var caret);
            var compilation = Compilation.From(SourceText.From(input)).WithBaseLibrary();
            var visibleSymbols = compilation.SemanticModel
                .VisibleSymbolsAtUnmapped(compilation.SyntaxTrees[0], caret)
                .Where(s => showBase || !compilation.ReferencedCompilations.Contains(s.Compilation));
            return string.Join('\n', visibleSymbols.Select(s => $"{s.Name} ({s.FullDisplayText})"));
        }

        [Fact]
        public void Shadowing_1()
            => InlineSnapshot.Validate(VisibleSymbolsAt("""
                                                        let a = 10;
                                                        {
                                                            let a = "";
                                                            |
                                                        }
                                                        """), "a (let a: Base.String)");

        [Fact]
        public void Shadowing_2()
            => InlineSnapshot.Validate(VisibleSymbolsAt("""
                                                        struct Test;
                                                        let Test = 10;
                                                        |
                                                        """), "Test (let Test: Base.I32)");

        [Fact]
        public void Shadowing_3()
            // Here, P is shadowed, but lookup is specific to types only.
            => InlineSnapshot.Validate(VisibleSymbolsAt("""
                                                        struct P { X: I32; }
                                                        let P = 2;
                                                        let a: |
                                                        """), "P (struct P)");

        [Fact]
        public void Shadowing_4()
            // Here, P is shadowed normally.
            => InlineSnapshot.Validate(VisibleSymbolsAt("""
                                                        struct P { X: I32; }
                                                        let P: I32 = 2;
                                                        |
                                                        let P: String = "";
                                                        """), "P (let P: Base.I32)");


        [Fact]
        public void Script_1()
            => InlineSnapshot.Validate(VisibleSymbolsAt("""
                                                        let a = 10;
                                                        |
                                                        let b = 11;
                                                        """), "a (let a: Base.I32)");

        [Fact]
        public void Script_2()
            => InlineSnapshot.Validate(VisibleSymbolsAt("""
                                                        let a = 10;
                                                        let b = |
                                                        let c = 11;
                                                        """), "a (let a: Base.I32)");

        [Fact]
        public void Script_3()
            => InlineSnapshot.Validate(VisibleSymbolsAt("""
                                                        let a = 10;
                                                        if (|
                                                        """), "a (let a: Base.I32)");

        [Fact]
        public void Script_4()
            => InlineSnapshot.Validate(VisibleSymbolsAt("""
                                                        let a = 10;
                                                        { |
                                                        """), "a (let a: Base.I32)");

        [Fact]
        public void Member_1()
            => InlineSnapshot.Validate(VisibleSymbolsAt("""
                                                        let a = 10;
                                                        a.|
                                                        """, showBase: true), """
                WrapToU8 (fun Base.I32.WrapToU8(): Base.U8)
                ToU8 (fun Base.I32.ToU8(): Base.U8)
                ToI64 (fun Base.I32.ToI64(): Base.I64)
                RoundToF32 (fun Base.I32.RoundToF32(): Base.F32)
                ToF64 (fun Base.I32.ToF64(): Base.F64)
                AddWrapped (fun Base.I32.AddWrapped(right: Base.I32): Base.I32)
                SubWrapped (fun Base.I32.SubWrapped(right: Base.I32): Base.I32)
                MulWrapped (fun Base.I32.MulWrapped(right: Base.I32): Base.I32)
                ToString (fun Base.I32.ToString(): Base.String)
                """);

        [Fact]
        public void Member_2()
            => InlineSnapshot.Validate(VisibleSymbolsAt("""
                                                        Base.|
                                                        """, showBase: true), """
                List (struct Base.List[T])
                Maybe (enum Base.Maybe[T])
                MutList (refonly struct Base.MutList[T])
                MutString (refonly struct Base.MutString)
                Panic (fun Base.Panic(message: Base.String): Base.Never)
                Panic (fun Base.Panic(): Base.Never)
                Unreachable (fun Base.Unreachable(): Base.Never)
                Never (enum Base.Never)
                Unit (struct Base.Unit)
                Bool (struct Base.Bool)
                U8 (struct Base.U8)
                I32 (struct Base.I32)
                I64 (struct Base.I64)
                F32 (struct Base.F32)
                F64 (struct Base.F64)
                Print (fun Base.Print(string: Base.String): Base.Unit)
                PrintLine (fun Base.PrintLine(): Base.Unit)
                PrintLine (fun Base.PrintLine(string: Base.String): Base.Unit)
                Range (struct Base.Range)
                String (struct Base.String)
                Io (namespace Base.Io)
                """);


        [Fact]
        public void Comment()
            => InlineSnapshot.Validate(VisibleSymbolsAt("""
                                                        let a = 10;
                                                        // |
                                                        """), "");

        [Fact]
        public void String()
            => InlineSnapshot.Validate(VisibleSymbolsAt("""
                                                        let a = "|";
                                                        """), "");

        [Fact]
        public void StringInterpolation()
            => InlineSnapshot.Validate(VisibleSymbolsAt("""
                                                        let a = 1;
                                                        let b = "{|
                                                        """), "a (let a: Base.I32)");
    }
}