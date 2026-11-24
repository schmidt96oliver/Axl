using AxlCompiler;
using AxlCompiler.Diagnostics;
using AxlCompiler.Text;

namespace Axl.Tests;

public class AxlProgramTests
{
    [Theory, AxlPrograms]
    public void BuildWithoutDiagnostics(string path)
    {
        var compilation = Compilation.From(SourceText.LoadFile(path)).WithBaseLibrary();
        if (compilation.Diagnostics.Length > 0)
        {
            TestContext.Current.TestOutputHelper?.WriteLine(compilation.Diagnostics.Print());
            Assert.Fail("Program has diagnostics.");
        }
    }
}