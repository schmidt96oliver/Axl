using AxlCompiler;
using AxlCompiler.Text;
using AxlLsp.Handlers;
using Meziantou.Framework.InlineSnapshotTesting;
using OmniSharp.Extensions.LanguageServer.Protocol.Models;
using Shouldly;


namespace Axl.Tests.Lsp;

public sealed class CompletionTests
{
    private static string Items(string input, CompletionItemKind? onlyKind = null)
    {
        input = input.RemoveCaret(out var caret);
        var sourceText = SourceText.From(input);
        var compilation = Compilation.From(sourceText).WithBaseLibrary();

        var itemTexts = CompletionHandler
            .GetCompletionItems(SourceLocation.EmptyAt(sourceText, caret), compilation, excludeReferencedCompilations: true)
            .GroupBy(item => item.Kind)
            .Where(item => onlyKind is null || item.Key == onlyKind)
            .Select(grp => string.Join(" ", grp.Select(item => item.Label)))
            .Order();
        return string.Join("\n", itemTexts);
    }
    
    private static string ItemsWithBase(string input, bool internalsVisible = false)
    {
        input = input.RemoveCaret(out var caret);
        var sourceText = SourceText.From(input);
        var compilation = Compilation.From(sourceText).WithBaseLibrary();
        if (internalsVisible)
            compilation = compilation.WithVisibleInternals();

        var itemTexts = CompletionHandler
            .GetCompletionItems(SourceLocation.EmptyAt(sourceText, caret), compilation, excludeReferencedCompilations: false)
            .GroupBy(item => item.Kind)
            .Select(grp => string.Join(" ", grp.Select(item => item.Label)))
            .Order();
        return string.Join("\n", itemTexts);
    }

    [Fact]
    public void Empty()
        => InlineSnapshot.Validate(Items("|"), "fun var let namespace return if while using struct const class for enum switch refonly true false");

    [Fact]
    public void MagicFun_1()
        => InlineSnapshot.Validate(ItemsWithBase("let b = @|"), "Assert Require TypeNameOf");
    [Fact]
    public void MagicFun_2()
        => InlineSnapshot.Validate(ItemsWithBase("let b = @_A|"), "Assert Require TypeNameOf");
    
    [Fact]
    public void Nothing_Comment1()
        => InlineSnapshot.Validate(ItemsWithBase("// p|"), "");

    [Fact]
    public void Nothing_Comment2()
        => InlineSnapshot.Validate(ItemsWithBase("let a = 1; // ab|"), "");

    [Fact]
    public void Nothing_String1()
        => InlineSnapshot.Validate(ItemsWithBase("\"te|xt\";"), "");
    [Fact]
    public void Nothing_String2()
        => InlineSnapshot.Validate(ItemsWithBase("\"|text\";"), "");
    
    [Fact]
    public void Nothing_String3()
        => InlineSnapshot.Validate(ItemsWithBase("\"text|\";"), "");
    
    [Fact]
    public void Nothing_String4()
        => InlineSnapshot.Validate(ItemsWithBase("\"te|{\";"), "");

    [Fact]
    public void Nothing_AfterExpr()
        => InlineSnapshot.Validate(ItemsWithBase("1|;"), "div mod is");

    [Fact]
    public void Nothing_LetName()
        => InlineSnapshot.Validate(ItemsWithBase("let |"), "");

    [Fact]
    public void Nothing_FunName()
        => InlineSnapshot.Validate(ItemsWithBase("fun |"), "div mod");

    [Fact]
    public void Nothing_StructName()
        => InlineSnapshot.Validate(ItemsWithBase("struct |"), "");

    [Fact]
    public void Nothing_NamespaceName()
        => InlineSnapshot.Validate(ItemsWithBase("struct |"), "");

    [Fact]
    public void Nother_AfterLet()
        => InlineSnapshot.Validate(ItemsWithBase("let a = 1 |"), "div mod is");

    [Fact]
    public void InStruct()
        => InlineSnapshot.Validate(ItemsWithBase("struct S { | }"), "fun static mut const init _init");

    [Fact]
    public void Members1()
        => InlineSnapshot.Validate(ItemsWithBase("""
                                                 struct Test
                                                 { 
                                                    Yes1: I32;
                                                    fun Yes2() { }
                                                    static fun Nope() { }
                                                 }
                                                 
                                                 let t: Test;   // Never mind the missing initializer
                                                 t.|
                                                 """), """
            Yes1
            Yes2
            """);
    [Fact]
    public void Members2()
        => InlineSnapshot.Validate(ItemsWithBase("""
                                                 struct Test
                                                 { 
                                                    Nope1: I32;
                                                    fun Nope2() { }
                                                    static fun Yes() { }
                                                 }
                                                 
                                                 Test.|
                                                 """), "Yes");
    [Fact]
    public void Members_ColorColor()
        => InlineSnapshot.Validate(ItemsWithBase("""
                                                 struct Test
                                                 {
                                                    Yes1: I32;
                                                    fun Yes2() { }
                                                    static fun Yes3() { }
                                                 }
                                                 
                                                 struct Outer 
                                                 {
                                                    Test: Test;
                                                    fun Do()
                                                    { Test.| }
                                                 }
                                                 """), """
            Yes1
            Yes2
            Yes3
            """);
    
    [Fact]
    public void AfterIf1()
        => InlineSnapshot.Validate(Items("if (c) {} |"), "fun var let return if else while struct const class for div mod enum is switch refonly true false");
    
    [Fact]
    public void AfterIf2()
        => InlineSnapshot.Validate(Items("if (c) {}; |"), "fun var let return if else while struct const class for enum switch refonly true false");

    [Fact]
    public void StringInterpolation1()
        => InlineSnapshot.Validate(Items("let a = 10; \"te{|\";"), """
            a
            return if switch true false
            """);
    
    [Fact]
    public void StringInterpolation2()
        => InlineSnapshot.Validate(Items("let a = 10; \"te{|"), """
            a
            return if switch true false
            """);

    [Fact]
    public void NamedArgs_Fun1()
        => InlineSnapshot.Validate(Items("""
                                         fun Test(P1: I32, P2: I32, P3: I32) { }
                                         Test(| );              // P1, P2, P3
                                         """, CompletionItemKind.Field), "P1 =  P2 =  P3 = ");
    [Fact]
    public void NamedArgs_Fun2()
        => InlineSnapshot.Validate(Items("""
                                         fun Test(P1: I32, P2: I32, P3: I32) { }
                                         Test(P1 = 1, | );      // P2, P3
                                         """), "P2 =  P3 = ");
    [Fact]
    public void NamedArgs_Fun3()
        => InlineSnapshot.Validate(Items("""
                                         fun Test(P1: I32, P2: I32, P3: I32) { }
                                         Test(P2 = 2, P1 = 1, | );  // P3
                                         """), "P3 = ");
    
    [Fact]
    public void NamedArgs_ExplicitInit1()
        => InlineSnapshot.Validate(Items("""
                                         struct Test 
                                         { 
                                            Field1: I32; Field2: I32; Field3: I32; 
                                            init(P1: I32, P2: I32, P3: I32) { }
                                         }
                                         Test(| );              // P1, P2, P3
                                         """, CompletionItemKind.Field), "P1 =  P2 =  P3 = ");
    [Fact]
    public void NamedArgs_ExplicitInit2()
        => InlineSnapshot.Validate(Items("""
                                         struct Test 
                                         { 
                                            Field1: I32; Field2: I32; Field3: I32; 
                                            init(P1: I32, P2: I32, P3: I32) { }
                                         }
                                         Test(P1 = 1, | );      // P2, P3
                                         """), "P2 =  P3 = ");
    [Fact]
    public void NamedArgs_ExplicitInit3()
        => InlineSnapshot.Validate(Items("""
                                         struct Test 
                                         { 
                                            Field1: I32; Field2: I32; Field3: I32; 
                                            init(P1: I32, P2: I32, P3: I32) { }
                                         }
                                         Test(P2 = 2, P1 = 1, | );  // P3
                                         """), "P3 = ");
    
    [Fact]
    public void NamedArgs_SyntheticInit1()
        => InlineSnapshot.Validate(Items("""
                                         struct Test 
                                         { 
                                            Field1: I32; Field2: I32; Field3: I32; 
                                            init;
                                         }
                                         Test(| );              // Field1, Field2, Field3
                                         """, CompletionItemKind.Field), "Field1 =  Field2 =  Field3 = ");
    
    [Fact]
    public void NamedArgs_SyntheticInit2()
        => InlineSnapshot.Validate(Items("""
                                         struct Test 
                                         { 
                                            Field1: I32; Field2: I32; Field3: I32; 
                                            init;
                                         }
                                         Test(Field1 = 1, | );      // Field2, Field3
                                         """), "Field2 =  Field3 = ");
    
    [Fact]
    public void NamedArgs_SyntheticInit3()
        => InlineSnapshot.Validate(Items("""
                                         struct Test 
                                         { 
                                            Field1: I32; Field2: I32; Field3: I32; 
                                            init;
                                         }
                                         Test(Field2 = 2, Field1 = 1, | );  // Field3
                                         """), "Field3 = ");
    
    
    [Theory]
    [InlineData("|", true)]
    [InlineData("namespace Test; |", false)]
    [InlineData("using Test; |", false)]
    [InlineData("let a = 1; |", false)]
    [InlineData("{ | }", false)]
    public void Namespace(string input, bool available)
    {
        if (available) ItemsWithBase(input).ShouldContain("namespace");
        else ItemsWithBase(input).ShouldNotContain("namespace");
    }

    [Fact]
    public void NamespaceFile()
        => InlineSnapshot.Validate(ItemsWithBase("namespace Test; |"), "fun using struct const class enum refonly");
    
    [Theory]
    [InlineData("|", true)]
    [InlineData("namespace Test; |", true)]
    [InlineData("using Test; |", true)]
    [InlineData("using Test; let a = 1; |", false)]
    [InlineData("let a = 1; |", false)]
    [InlineData("{ | }", false)]
    public void Using(string input, bool available)
    {
        if (available) ItemsWithBase(input).ShouldContain("using");
        else ItemsWithBase(input).ShouldNotContain("using");
    }
    
    [Theory]
    [InlineData("|", false)]
    [InlineData("namespace Test; |", false)]
    [InlineData("struct Test { | }", true)]
    [InlineData("class Test { | }", false)]
    [InlineData("enum Test { | }", true)]
    [InlineData("fun A(|", true)]
    [InlineData("fun A(m|", true)]
    [InlineData("fun A(m|u", true)]
    [InlineData("fun A(mut |", false)]
    [InlineData("fun A()|", false)]
    [InlineData("fun A(): |", true)]
    [InlineData("fun A(): m|", true)]
    [InlineData("fun A(): m|u", true)]
    [InlineData("fun A(): mut |", false)]
    public void Mut_Declaration(string input, bool available)
    {
        if (available) ItemsWithBase(input).ShouldContain("mut", Case.Sensitive);
        else ItemsWithBase(input).ShouldNotContain("mut", Case.Sensitive);
    }
    
    [Theory]
    [InlineData("let a = 1; |", false)]
    [InlineData("let a = |", false)]
    [InlineData("{ | }", false)]
    [InlineData("Call(|", true)]
    [InlineData("Call(m|", true)]
    [InlineData("Call(m|u", true)]
    [InlineData("Call(mut |", false)]
    [InlineData("Call(a, |", true)]
    [InlineData("Call(a, m|", true)]
    [InlineData("Call(a, mut |", false)]
    [InlineData("return |", true)]
    [InlineData("fun A() { return | }", true)]
    [InlineData("fun A() { return m| }", true)]
    [InlineData("fun A() { return m|u }", true)]
    [InlineData("fun A() { return mut | }", false)]
    [InlineData("fun A() = |", true)]
    [InlineData("fun A() = m|", true)]
    [InlineData("fun A() = m|u", true)]
    [InlineData("fun A() = mut |", false)]
    public void Mut_Stmt(string input, bool available)
    {
        if (available) ItemsWithBase(input).ShouldContain("mut", Case.Sensitive);
        else ItemsWithBase(input).ShouldNotContain("mut", Case.Sensitive);
    }
    
    [Theory]
    [InlineData("|", false)]
    [InlineData("| fun A(){}", false)]
    [InlineData("namespace A; |", false)]
    [InlineData("namespace Test; fun A() { } |", false)]
    [InlineData("struct A { | }", true)]
    [InlineData("struct Test { fun A() { } | }", true)]
    [InlineData("struct A { | fun A(){} }", true)]
    [InlineData("class A { | }", true)]
    [InlineData("class A { | fun A(){} }", true)]
    [InlineData("class A { fun A(){} | }", true)]
    [InlineData("enum A { | }", true)]
    [InlineData("enum A { | fun A(){} }", true)]
    [InlineData("enum A { fun A(){} | }", true)]
    public void Static(string input, bool available)
    {
        if (available) ItemsWithBase(input).ShouldContain("static");
        else ItemsWithBase(input).ShouldNotContain("static");
    }
    
    [Theory]
    [InlineData("|", false)] 
    [InlineData("fun A() { | }", false)]
    [InlineData("namespace Test; fun A() { | }", false)]
    [InlineData("fun A() { let a = | }", false)]
    [InlineData("struct A { | }", false)]
    [InlineData("struct A { fun T() { | } }", true)]
    [InlineData("struct A { static fun T() { | } }", false)]
    public void Self(string input, bool available)
    {
        if (available) ItemsWithBase(input).ShouldContain("self");
        else ItemsWithBase(input).ShouldNotContain("self");
    }
    
    [Theory]
    [InlineData("|", false)]
    [InlineData("{ | }", false)]
    [InlineData("let a = |", false)]
    [InlineData("while (true) { | }", true)]
    [InlineData("while (true) { let a = | }", true)]
    [InlineData("fun A() { | }", false)]
    [InlineData("fun A() { let a = | }", false)]
    [InlineData("fun A() { return | }", false)]
    [InlineData("fun A() { while (true) { | }", true)]
    public void BreakContinue(string input, bool available)
    {
        if (available)
        {
            ItemsWithBase(input).ShouldSatisfyAllConditions(
                i => i.ShouldContain("break"), i => i.ShouldContain("continue"));
        }
        else
        {
            ItemsWithBase(input).ShouldSatisfyAllConditions(
                i => i.ShouldNotContain("break"), i => i.ShouldNotContain("continue"));
        }
    }

    [Theory]
    [InlineData("|", true)]
    [InlineData("let a = 1; |", true)]
    [InlineData("let a = b; | let c = 1;", true)]
    [InlineData("fun A() { | }", true)]
    [InlineData("const A: I32 = |", false)]
    [InlineData("const A: I32 = { | }", false)]
    public void Return(string input, bool available)
    {
        if (available) ItemsWithBase(input).ShouldContain("return");
        else ItemsWithBase(input).ShouldNotContain("return");
    }
}