using AxlCompiler;
using AxlCompiler.Diagnostics;
using Shouldly;

namespace Axl.Tests;

public sealed class BaseLibHealthTest
{
    [Fact]
    public void BaseLib_NoErrors()
    {
        TestContext.Current.TestOutputHelper?.WriteLine(BaseLibHealth.Diagnostics.Value.Print(
            workingDirectory: Compilation.BaseLibraryDirectory));
        BaseLibHealth.HasErrors.ShouldBeFalse();
    }
}