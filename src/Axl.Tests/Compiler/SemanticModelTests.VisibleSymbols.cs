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
        /// Prints visible symbols at `|` inside <paramref name="input"/>, except those
        /// from Base. <paramref name="otherInputs"/> are further files without a caret.
        /// </summary>
        private string VisibleSymbolsAt(string input, params string[] otherInputs)
        {
            input = input.RemoveCaret(out var caret);
            var compilation = Compilation.From([SourceText.From(input), .. otherInputs.Select(other => SourceText.From(other))]).WithBaseLibrary();
            var visibleSymbols = compilation.SemanticModel
                .VisibleSymbolsAtUnmapped(compilation.SyntaxTrees[0], caret)
                .Where(s => !compilation.ReferencedCompilations.Contains(s.Compilation));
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
                                                        struct Test
                                                        {
                                                            Yes1: I32;
                                                            fun Yes2(a: I32): String = "";
                                                            fun Yes3() { }
                                                            fun Yes3(a: I32) { }
                                                            static fun Nope1() { }
                                                            const Nope2: I32 = 1;
                                                            fun +(right: Test): Test = self;   // Operators are not accessible by name
                                                        }
                                                        let t: Test;
                                                        t.|      // Yes1, Yes2, Yes3 (both overloads)
                                                        """), """
                Yes1 (field Test.Yes1: Base.I32)
                Yes2 (fun Test.Yes2(a: Base.I32): Base.String)
                Yes3 (fun Test.Yes3(): Base.Unit)
                Yes3 (fun Test.Yes3(a: Base.I32): Base.Unit)
                """);

        [Fact]
        public void Member_2()
            => InlineSnapshot.Validate(VisibleSymbolsAt("""
                                                        namespace Lib;
                                                        struct Struct[T];
                                                        class Class;
                                                        enum Enum { A; }
                                                        const Const: I32 = 1;
                                                        fun Fun() { }
                                                        fun Fun(a: I32) { }
                                                        fun Test() { Lib.| }     // Everything in Lib including Test and Inner, but not Deep
                                                        """,
                                                        """
                                                        namespace Lib.Inner;
                                                        struct Deep;
                                                        """), """
                Struct (struct Lib.Struct[T])
                Class (class Lib.Class)
                Enum (enum Lib.Enum)
                Const (const Lib.Const: Base.I32)
                Fun (fun Lib.Fun(): Base.Unit)
                Fun (fun Lib.Fun(a: Base.I32): Base.Unit)
                Test (fun Lib.Test(): Base.Unit)
                Inner (namespace Lib.Inner)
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