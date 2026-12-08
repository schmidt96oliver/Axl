using AxlCompiler;
using AxlCompiler.Mir.Interpreter;
using AxlCompiler.Text;
using Shouldly;

namespace Axl.Tests.Compiler;

public sealed class LowererTests
{
    private MiriBenchmark Run(string input)
    {
        var compilation = Compilation.From(SourceText.From(input))
            .WithBaseLibrary()
            .WithVisibleInternals();
        var result = compilation.Build(compilation.Scripts[0], new BuildOptions(RunJanitor: false));
        result.IsSuccessful.ShouldBeTrue();
        result.Diagnostics.ShouldBeEmpty();
        result.Program.ShouldNotBeNull();

        var benchmark = new MiriBenchmark();
        Miri.Run(result.Program, new MiriContext(compilation.BaseLibrary.Unit,
            Stream.Null, Stream.Null, Stream.Null, Fuel: null, TryGetConstEvaluation: null, Benchmark: benchmark));
        return benchmark;
    }

    private void SameBenchmark(params string[] inputs)
    {
        var benchmarks = inputs.Select(Run).ToArray();
        benchmarks.ShouldAllBe(b => b.ExecutedCalls == benchmarks[0].ExecutedCalls);
        benchmarks.ShouldAllBe(b => b.ExecutedInstructions == benchmarks[0].ExecutedInstructions);
        benchmarks.ShouldAllBe(b => b.UsedFuel == benchmarks[0].UsedFuel);
    }

    [Fact]
    public void MagicInlining_BoolNot()
        // `!` is inlined and lowered into a branch
        => SameBenchmark("""
                         let c = false;
                         if (!c) Print("Yes"); else Print("no");
                         """, """
                         let c = true;
                         if (c) Print("Yes"); else Print("no");
                         """, """
                         let c = false;
                         if (@_NotBool(c)) Print("Yes"); else Print("no");     
                         """);

    [Fact]
    public void MagicInlining_AddI32Ovf()
        // Basic magic funs are inlined and cost the same as calling the magic directly.
        => SameBenchmark("""
                         let c = 1 + 2;
                         """, """
                         let c = @_AddI32Ovf(1, 2);
                         """);

    [Fact]
    public void MagicInlining_AddWrap()
        // Basic magic funs are inlined and cost the same as calling the magic directly.
        => SameBenchmark("""
                         let c = 1.AddWrapped(2);
                         """, """
                         let c = @_AddI32Wrap(1, 2);
                         """);
    
    [Fact]
    public void MagicInlining_SubI32Ovf()
        // Basic magic funs are inlined and cost the same as calling the magic directly.
        => SameBenchmark("""
                         let c = 1 - 2;
                         """, """
                         let c = @_SubI32Ovf(1, 2);
                         """);
    
    [Fact]
    public void MagicInlining_MulI32Ovf()
        // Basic magic funs are inlined and cost the same as calling the magic directly.
        => SameBenchmark("""
                         let c = 1 * 2;
                         """, """
                         let c = @_MulI32Ovf(1, 2);
                         """);
}