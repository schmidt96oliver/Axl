using AxlCompiler;
using AxlCompiler.Optimization;
using AxlCompiler.Text;
using Meziantou.Framework.InlineSnapshotTesting;
using Shouldly;

namespace Axl.Tests.Compiler.Optimizations;

public sealed class OwnershipPassTests
{
    private string Decisions(string input)
    {
        var compilation = Compilation.From(SourceText.From(input)).WithBaseLibrary();
        var log = new DecisionLog();
        var result = compilation.Build(compilation.Scripts[0], BuildOptions.Optimized, log);
        result.IsSuccessful.ShouldBeTrue();

        // Order decisions, because ordering might depend on the specific lowering.
        return string.Join('\n', log.DecisionOf<OwnershipPass>().Order());
    }

    [Fact]
    public void JoinedBranch()
        // v should be owned
        => InlineSnapshot.Validate(Decisions("""
                                             struct Two { A: Array[I32]; B: Array[I32]; init;
                                               mut fun Put(v: Array[I32], left: Bool) { if (left) A = v; else B = v; } 
                                             }

                                             var t = Two(Array[I32].Empty(), Array[I32].Empty());
                                             t.Put(Array[I32].Empty(), true);
                                             """), """
            Two.<init> => _2[A] is owned, because its last use is copy in all paths.
            Two.<init> => _3[B] is owned, because its last use is copy in all paths.
            Two.Put => _2[v] is owned, because its last use is copy in all paths.
            """);

    [Fact]
    public void DisjointBranch()
        // v should _not_ be owned
        => InlineSnapshot.Validate(Decisions("""
                                             struct Two { A: Array[I32]; B: Array[I32]; init;
                                               mut fun Put(v: Array[I32], actually: Bool) { if (actually) A = v; } 
                                             }

                                             var t = Two(Array[I32].Empty(), Array[I32].Empty());
                                             t.Put(Array[I32].Empty(), true);
                                             """), """
            Two.<init> => _2[A] is owned, because its last use is copy in all paths.
            Two.<init> => _3[B] is owned, because its last use is copy in all paths.
            """);

    [Fact]
    public void SyntheticInit()
        // <init> A should be owned
        => InlineSnapshot.Validate(Decisions("""
                                             struct Test { A: Array[I32]; init; }
                                             let t = Test(Array[I32].Empty());
                                             """), "Test.<init> => _2[A] is owned, because its last use is copy in all paths.");
    [Fact]
    public void ExplicitInit()
        // a should be owned
        => InlineSnapshot.Validate(Decisions("""
                                             struct Test { A: Array[I32]; init(a: Array[I32]) { A = a; } }
                                             let t = Test(Array[I32].Empty());
                                             """), "Test.<init> => _2[a] is owned, because its last use is copy in all paths.");
    
    [Fact]
    public void Nested()
        // Set value should be owned
        => InlineSnapshot.Validate(Decisions("""
                                             fun Set(mut array: Array[Array[I32]], value: Array[I32]) {
                                                 array.Set(0, value);
                                             }
                                             var a = Array[Array[I32]].Repeat(Array[I32].Empty(), 1);
                                             Set(mut a, Array[I32].Repeat(1, 1));
                                             """), """
            Base.Array[Base.Array[Base.I32]].Set => _3[value] is owned, because its last use is copy in all paths.
            Set => _2[value] is owned, because its last use is copy in all paths.
            """);
}