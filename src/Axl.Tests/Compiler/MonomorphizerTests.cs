using AxlCompiler;
using AxlCompiler.Symbols;
using AxlCompiler.Text;
using Meziantou.Framework.InlineSnapshotTesting;

namespace Axl.Tests.Compiler;

public sealed class MonomorphizerTests
{
    private string Signatures(string input)
    {
        var compilation = Compilation.From(SourceText.From(input)).WithBaseLibrary();
        var program = compilation.Build(compilation.Scripts[0]);
        if (!program.IsSuccessful)
            Assert.Fail("Compilation unsuccessful.");
        var mirFuns = program.Program!.MirFunctions.OrderBy(f => f.DisplayName, StringComparer.InvariantCulture);
        return string.Join('\n', mirFuns.Select(f => 
            $"{ f.DisplayName }({ string.Join(", ", f.Parameters.Select(p => $"{p.Name}: {p.Type.FullName}")) }): {f.Return.Type.FullName}"));
    }

    [Fact, RequiresHealthyBaseLib]
    public void NeverInstantiated()
        => InlineSnapshot.Validate(Signatures("fun A[T: copy](t: T): T = t;"), "<script>(): Base.Unit");

    [Fact, RequiresHealthyBaseLib]
    public void MultipleCalls()
        => InlineSnapshot.Validate(Signatures("""
                                              A[I32]();
                                              A[I32]();
                                              A[I32]();
                                              A[I32]();
                                              
                                              fun A[T]() { A[T](); }
                                              """), """
            <script>(): Base.Unit
            A[Base.I32](): Base.Unit
            """);
    [Fact, RequiresHealthyBaseLib]
    public void Cyclic()
        => InlineSnapshot.Validate(Signatures("""
                                              A[I32]();
                                              A[String]();
                                              
                                              fun A[T]() { A[T](); }
                                              """), """
            <script>(): Base.Unit
            A[Base.I32](): Base.Unit
            A[Base.String](): Base.Unit
            """);
    [Fact, RequiresHealthyBaseLib]
    public void Mixed_1()
        => InlineSnapshot.Validate(Signatures("""
                                              A[I32]();
                                              A[String]();
                                              
                                              fun A[T]() { A[T](); A[I32](); A[String](); }
                                              """), """
            <script>(): Base.Unit
            A[Base.I32](): Base.Unit
            A[Base.String](): Base.Unit
            """);
    [Fact, RequiresHealthyBaseLib]
    public void Mixed_2()
        => InlineSnapshot.Validate(Signatures("""
                                              A[I32]();
                                              A[Bool]();
                                              
                                              fun A[T]() { B[String](); }
                                              fun B[T]() { }
                                              """), """
            <script>(): Base.Unit
            A[Base.Bool](): Base.Unit
            A[Base.I32](): Base.Unit
            B[Base.String](): Base.Unit
            """);
    [Fact, RequiresHealthyBaseLib]
    public void SwappedParams()
        => InlineSnapshot.Validate(Signatures("""
                                              A[I32, String]();
                                              
                                              fun A[T1, T2]() { B[T2, T1](); }
                                              fun B[T1, T2]() { A[T2, T1](); }
                                              """), """
            <script>(): Base.Unit
            A[Base.I32, Base.String](): Base.Unit
            B[Base.String, Base.I32](): Base.Unit
            """);
}