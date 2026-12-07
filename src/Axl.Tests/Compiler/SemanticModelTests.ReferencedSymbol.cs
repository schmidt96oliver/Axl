using AxlCompiler;
using AxlCompiler.Symbols;
using AxlCompiler.Syntax;
using AxlCompiler.Syntax.Tree;
using AxlCompiler.Taxl;
using AxlCompiler.Text;
using Meziantou.Framework.InlineSnapshotTesting;

namespace Axl.Tests.Compiler;

public partial class SemanticModelTests
{
    public sealed class ReferencedSymbol
    {
        /// <summary>
        ///     Each input is its own file. Carets can be placed in any of them.
        /// </summary>
        private string Info(params string[] inputs)
        {
            List<(int File, int Caret)> carets = [];
            for (var file = 0; file < inputs.Length; file++)
                while (true)
                {
                    inputs[file] = inputs[file].RemoveCaret(out var caret);
                    if (caret < 0) break;
                    carets.Add((file, caret));
                }

            var compilation = Compilation.From(inputs.Select(input => SourceText.From(input))).WithBaseLibrary();
            var texts = carets
                .Select(c => compilation.SyntaxTrees[c.File].TokenAt(c.Caret).Parent as NameRefSyntax
                             ?? throw new InvalidOperationException("Caret is not on a name ref."))
                .Select(nameRef => $"\'{nameRef.Text}\' " + CaretInfo(compilation, nameRef));

            return string.Join("\n", texts);
        }

        private string CaretInfo(Compilation compilation, NameRefSyntax nameRef)
        {
            var symbolInfo = compilation.SemanticModel.TryReferencedSymbolFor(nameRef);
            return symbolInfo switch
            {
                null => "<NULL>",
                SymbolReference.Resolved(var symbol, _, _) => $"Resolved: {symbol.FullDisplayText}",
                SymbolReference.Unresolved(var candidates, _) => $"Unresolved:\n   {
                    string.Join("\n   ", candidates.Select(c => c.FullDisplayText))}"
            };
        }

        [Theory, Corpus, RequiresHealthyBaseLib]
        public void Corpus_AllNameRef_NonNullSymbol(TaxlFile file)
        {
            var compilation = Compilation.From(file).WithBaseLibrary();
            var nameRefs = compilation.SyntaxTrees
                .SelectMany(tree => tree.FileSyntax.Traverse().OfType<NameRefSyntax>())
                .ToList();

            var wrongSymbols = nameRefs
                .Select(nameRef => (Ref: nameRef, Fail: CheckInfoAgainstNameRef(
                    compilation.SemanticModel.TryReferencedSymbolFor(nameRef),
                    nameRef)))
                .Where(pair => pair.Fail is not null)
                .Select(pair =>
                    $"\'{pair.Ref.Text}\' in \'{pair.Ref.Parent?.Location.Text.ToString().Replace("\n", " ") ?? ""}\':\n   {pair.Fail}")
                .ToList();
            if (wrongSymbols.Count > 0) Assert.Fail($"$Invalid references:\n{string.Join("\n", wrongSymbols)}");
        }

        private string? CheckInfoAgainstNameRef(SymbolReference? info, NameRefSyntax nameRef)
        {
            if (info is null)
                return "GAP! No symbol info.";

            var symbols = info switch
            {
                SymbolReference.Resolved(var s, _, _) => [s],
                SymbolReference.Unresolved(var c, _) => c
            };
            
            // Magic identifier (currently) bind only the identifier part
            var expectedName = nameRef.Token.Kind is TokenKind.MagicIdentifier
                ? nameRef.Text[1..].ToString()
                : nameRef.Text.ToString();
            
            var wrongName = symbols.Where(s => s.Name != expectedName).ToList();
            if (wrongName.Count > 0)
                return "Unexpected name on " + string.Join(", ", wrongName.Select(s => s.ShortDisplayText));

            return null;
        }


        // --- Locals and parameters

        [Fact]
        public void Locals()
        {
            InlineSnapshot.Validate(Info("""
                                         fun A[T](p: I32) {
                                             let a = p;
                                             |a;   // Resolved: let a
                                             |p;   // Resolved: parameter p
                                             |T;   // Resolved: type parameter T
                                         }
                                         """), """
                                               'a' Resolved: let a: Base.I32
                                               'p' Resolved: parameter p: Base.I32
                                               'T' Resolved: type parameter T
                                               """);
        }

        [Fact]
        public void Locals_Shadowing()
        {
            InlineSnapshot.Validate(Info("""
                                         struct T;
                                         fun A[T](a: I32) {
                                             let a = "";
                                             |a;          // Resolved: the String local, not the parameter
                                             let b: |T;   // Resolved: the type parameter, not the struct
                                         }
                                         let c: I32 = 1;
                                         let c: String = "";
                                         let d = |c;      // Resolved: the String c
                                         """), """
                                               'a' Resolved: let a: Base.String
                                               'T' Resolved: type parameter T
                                               'c' Resolved: let c: Base.String
                                               """);
        }

        // --- Named arguments

        [Fact]
        public void NamedArgument_Fun()
            => InlineSnapshot.Validate(Info("""
                                       fun Test(a: I32, b: I32, c: I32) { }
                                       Test(|a = 2, |c = 1, |b = 2);
                                       """), """
                'a' Resolved: parameter a: Base.I32
                'c' Resolved: parameter c: Base.I32
                'b' Resolved: parameter b: Base.I32
                """);
        [Fact]
        public void NamedArgument_ErrorFun()
            => InlineSnapshot.Validate(Info("""
                                       fun Test(a: I32, b: I32, c: I32) { }
                                       Test(|a = 2, no|pe = 1, |b = 2);
                                       Test(|a = 2, |a = 2, |c = 3);
                                       """), """
                'a' Resolved: parameter a: Base.I32
                'nope' Unresolved:

                'b' Resolved: parameter b: Base.I32
                'a' Unresolved:

                'a' Unresolved:

                'c' Resolved: parameter c: Base.I32
                """);
        [Fact]
        public void NamedArgument_ExplicitInit()
            => InlineSnapshot.Validate(Info("""
                                       struct Test { 
                                            Field1: I32; Field2: I32; Field3: I32;
                                            init(field1: I32, field2: I32, field3: I32) { }
                                       }
                                       let t = Test(f|ield1 = 2, |field2 = 1, fiel|d3 = 2);
                                       """), """
                'field1' Resolved: parameter field1: Base.I32
                'field2' Resolved: parameter field2: Base.I32
                'field3' Resolved: parameter field3: Base.I32
                """);
        [Fact]
        public void NamedArgument_SyntheticInit()
            // Should map to the _fields_ here
            => InlineSnapshot.Validate(Info("""
                                       struct Test { 
                                            Field1: I32; Field2: I32; Field3: I32;
                                            init;
                                       }
                                       let t = Test(F|ield1 = 2, |Field2 = 1, Fiel|d3 = 2);
                                       """), """
                'Field1' Resolved: field Test.Field1: Base.I32
                'Field2' Resolved: field Test.Field2: Base.I32
                'Field3' Resolved: field Test.Field3: Base.I32
                """);
        
        // --- Types and namespaces

        [Fact]
        public void Types_InDeclarations()
        {
            InlineSnapshot.Validate(Info("""
                                         struct S[T] {
                                             A: |T;               // Resolved: type parameter T of S
                                             B: |I32;             // Resolved: Base.I32
                                             C: B|ase.I|32;       // Resolved: namespace Base, then Base.I32
                                         }
                                         fun F(p: |S[|I32]): |I32 = 1;   // Resolved: S[I32] (specialized), I32, I32
                                         """), """
                                               'T' Resolved: type parameter T
                                               'I32' Resolved: struct Base.I32
                                               'Base' Resolved: namespace Base
                                               'I32' Resolved: struct Base.I32
                                               'S' Resolved: struct S[Base.I32]
                                               'I32' Resolved: struct Base.I32
                                               'I32' Resolved: struct Base.I32
                                               """);
        }

        [Fact]
        public void Types_NamespaceQualified()
        {
            InlineSnapshot.Validate(Info("""
                                         namespace A.B;
                                         struct Type;
                                         fun Test(p: |A.|B.|Type) {}   // Resolved: namespace A, namespace A.B, struct A.B.Type
                                         """), """
                                               'A' Resolved: namespace A
                                               'B' Resolved: namespace A.B
                                               'Type' Resolved: struct A.B.Type
                                               """);
        }

        [Fact]
        public void Types_GenericWithoutArguments()
        {
            InlineSnapshot.Validate(Info("""
                                         struct Box[T] { Value: T; }
                                         let a: |Box;
                                         |Box.Value; 
                                         """), """
                'Box' Unresolved:
                   struct Box[T]
                'Box' Unresolved:
                   struct Box[T]
                """);
        }

        [Fact]
        public void Types_Subscripts()
        {
            InlineSnapshot.Validate(Info("""
                                         let x = 1;
                                         |x[I32];
                                         |I32[Bool]; 
                                         Base[|I32];
                                         Nope[|I32];
                                         """), """
                                               'x' Resolved: let x: Base.I32
                                               'I32' Resolved: struct Base.I32
                                               'I32' Resolved: struct Base.I32
                                               'I32' Resolved: struct Base.I32
                                               """);
        }


        [Fact]
        public void Types_ThroughUsings()
        {
            InlineSnapshot.Validate(Info(
                """
                using |Lib;              // Resolved: namespace Lib
                using |Lib.|Inner;       // Resolved: namespace Lib, namespace Lib.Inner
                using |Nope;             // Unresolved (NotFound)

                let a = |Thing(V = 1);   // Resolved: struct Lib.Thing, found through using Lib
                let b: |Deep;            // Resolved: struct Lib.Inner.Deep, found through using Lib.Inner
                let c: |Same;            // Unresolved (Ambiguous): Lib.Same, Lib.Inner.Same
                """,
                """
                namespace Lib;
                struct Thing { V: I32; }
                struct Same;
                """,
                """
                namespace Lib.Inner;
                struct Deep;
                struct Same;
                """), """
                'Lib' Resolved: namespace Lib
                'Lib' Resolved: namespace Lib
                'Inner' Resolved: namespace Lib.Inner
                'Nope' Unresolved:

                'Thing' Resolved: struct Lib.Thing
                'Deep' Resolved: struct Lib.Inner.Deep
                'Same' Unresolved:
                   struct Lib.Same
                   struct Lib.Inner.Same
                """);
        }

        // --- Calls

        [Fact]
        public void Calls_Overloads()
        {
            InlineSnapshot.Validate(Info("""
                                         fun Over() {}
                                         fun Over(a: String) {}
                                         |Over();
                                         |Over("");
                                         |Over(true);
                                         |Over(1, 2);
                                         """), """
                'Over' Resolved: fun Over()
                'Over' Resolved: fun Over(a: Base.String)
                'Over' Unresolved:
                   fun Over(a: Base.String)
                'Over' Unresolved:
                   fun Over()
                   fun Over(a: Base.String)
                """);
        }

        [Fact]
        public void Calls_GenericFun()
        {
            InlineSnapshot.Validate(Info("""
                                         fun Id[T](t: T): T = t;
                                         |Id(1);              // Resolved: Id[I32], inferred
                                         |Id[I32](1);         // Resolved: Id[I32], explicit
                                         |Id[I32, I32](1);    // Unresolved (NoApplicableOverload): Id[T]
                                         |Id();               // Unresolved (NoApplicableOverload): Id[T], nothing to infer from
                                         """), """
                'Id' Resolved: fun Id[Base.I32](t: Base.I32)
                'Id' Resolved: fun Id[Base.I32](t: Base.I32)
                'Id' Unresolved:
                   fun Id[T](t: T)
                'Id' Unresolved:
                   fun Id[T](t: T)
                """);
        }

        [Fact]
        public void Calls_FunAsValue()
        {
            InlineSnapshot.Validate(Info("""
                                         fun F() {}
                                         let f = |F;    // Unresolved (NotUsable): F, a fun used as a value
                                         """), """
                'F' Unresolved:
                   fun F()
                """);
        }


        // --- Members and receivers

        [Fact]
        public void Members_ImplicitSelf()
        {
            InlineSnapshot.Validate(Info("""
                                         struct Q {
                                             X: I32;
                                             fun Len(): I32 = 1;
                                             fun F() { |X; |Len(); }          // Resolved: field X, fun Len
                                             static fun G() { |X; |Len(); }   // Unresolved (NotUsable): X, Len, no self here
                                         }
                                         """), """
                'X' Resolved: field Q.X: Base.I32
                'Len' Resolved: fun Q.Len()
                'X' Unresolved:
                   field Q.X: Base.I32
                'Len' Unresolved:
                   fun Q.Len()
                """);
        }

        [Fact]
        public void Members_Receivers()
        {
            InlineSnapshot.Validate(Info("""
                                         struct P {
                                             X: I32;
                                             fun Len(): I32 = X;
                                             mut fun Bump() { X = X + 1; }
                                             static fun Make(): P = P(X = 1);
                                         }
                                         let p = P.Make();
                                         var q = P.Make();
                                         |P.|Make();    // Resolved: struct P, fun Make
                                         p.|Len();      // Resolved: fun Len
                                         q.|Bump();     // Resolved: fun Bump
                                         p.|Make();     // Unresolved (NotUsable): Make, static through instance
                                         P.|Len();      // Unresolved (NotUsable): Len, instance through type
                                         p.|Bump();     // Unresolved (NotUsable): Bump, p is not mutable
                                         P.|X;          // Unresolved (NotUsable): X, instance field through type
                                         """), """
                'P' Resolved: struct P
                'Make' Resolved: fun P.Make()
                'Len' Resolved: fun P.Len()
                'Bump' Resolved: fun P.Bump()
                'Make' Unresolved:
                   fun P.Make()
                'Len' Unresolved:
                   fun P.Len()
                'Bump' Unresolved:
                   fun P.Bump()
                'X' Unresolved:
                   field P.X: Base.I32
                """);
        }

        [Fact]
        public void Members_Specialized()
        {
            InlineSnapshot.Validate(Info("""
                                         struct Box[T] {
                                             Value: T; init;
                                             fun Get(): |T = |Value;                    // Resolved: T, field Box[T].Value
                                             fun Copy(): |Box[T] = Box(Value = Value);  // Resolved: Box[T]
                                         }
                                         let b = Box(Value = 1);
                                         b.|Value;      // Resolved: field Box[I32].Value
                                         """), """
                                               'T' Resolved: type parameter T
                                               'Value' Resolved: field Box[T].Value: T
                                               'Box' Resolved: struct Box[T]
                                               'Value' Resolved: field Box[Base.I32].Value: Base.I32
                                               """);
        }

        [Fact]
        public void Members_ColorColor()
        {
            InlineSnapshot.Validate(Info("""
                                         struct Color { R: I32; init; static fun Red(): Color = Color(R = 1); }
                                         struct S {
                                             Color: Color;
                                             fun F() { |Color.|R; }             // Resolved: field Color (value), field R
                                             fun G() { |Color.|Red(); }         // Resolved: struct Color (static access), fun Red
                                             fun H() { |Color; }                // Resolved: field Color (implicit self)
                                             static fun K() { |Color.|Red(); }  // Resolved: struct Color, no self to read a field from
                                             fun L(c: |Color) {}                // Resolved: struct Color
                                         }
                                         """), """
                                               'Color' Resolved: field S.Color: Color
                                               'R' Resolved: field Color.R: Base.I32
                                               'Color' Resolved: struct Color
                                               'Red' Resolved: fun Color.Red()
                                               'Color' Resolved: field S.Color: Color
                                               'Color' Resolved: struct Color
                                               'Red' Resolved: fun Color.Red()
                                               'Color' Resolved: struct Color
                                               """);
        }


        // --- Lookup errors


        [Fact]
        public void Errors_MixedKinds()
        {
            InlineSnapshot.Validate(Info("""
                                         struct F;
                                         fun F() {}
                                         |F();            // Unresolved (Ambiguous): struct F, fun F
                                         """), """
                'F' Unresolved:
                   struct F
                   fun F()
                """);
        }

        [Fact]
        public void Errors_WrongKind()
        {
            InlineSnapshot.Validate(Info("""
                                         let x = 1;
                                         let a: |x = 1;   // Unresolved (NotUsable): x, not a type
                                         |x();            // Unresolved (NotUsable): x, not callable
                                         """), """
                'x' Unresolved:
                   let x: Base.I32
                'x' Unresolved:
                   let x: Base.I32
                """);
        }

        [Fact]
        public void Errors_UsingNotANamespace()
        {
            InlineSnapshot.Validate(Info("""
                                         using |Base.|I32;   // Resolved: namespace Base; Unresolved (NotUsable): I32, not a namespace
                                         """), """
                'Base' Resolved: namespace Base
                'I32' Unresolved:
                   struct Base.I32
                """);
        }


        // --- Mut returns

        [Fact]
        public void MutReturn_Mismatch()
        {
            InlineSnapshot.Validate(Info("""
                                         fun A(mut a: I32): mut I32 = |a;      // Resolved: parameter a, only the missing mut is wrong
                                         fun B(mut b: I32): I32 = mut |b;      // Resolved: parameter b, only the unexpected mut is wrong
                                         """), """
                                               'a' Resolved: parameter a: mut Base.I32
                                               'b' Resolved: parameter b: mut Base.I32
                                               """);
        }
    }
}