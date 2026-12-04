using System.Collections.Immutable;
using AxlCompiler.Diagnostics;
using AxlCompiler.Testing;
using AxlCompiler.Text;

namespace Axl.Tests.Corpus;

public sealed class CorpusTests
{
    [Theory, Corpus, RequiresHealthyBaseLib]
    public void T(string path)
    {
        var sourceText = SourceText.LoadFile(path);
        var evaluation = TestFile.From(sourceText).Evaluation;

        if (evaluation.HasUnsupportedFeatures)
        {
            TestContext.Current.TestOutputHelper?.Write(evaluation.Message);
            Assert.Skip("Unsupported features.");
        }
        
        if (evaluation.HasFailed)
        {
            TestContext.Current.TestOutputHelper?.Write(evaluation.Message);
            Assert.Fail("Test failed.");
        }
    }

    [Theory, Corpus(TestKind.Check, TestKind.Build)]
    public void CheckFiles_NamedAfterDiagnostic(string path)
    {
        var fileName = Path.GetFileName(path);
        
        // NoCascade tests explicitly do _not_ name their diagnostic.
        if (fileName.Contains("_NoCascade"))
            return;
        
        var namedDiagnostics = TestFile.From(SourceText.LoadFile(path)).Annotations
            .Where(a => a.Kind is AnnotationKind.ExpectError or AnnotationKind.ExpectLint)
            .Select(a => a.Text.Text.Trim().ToString())
            .Distinct()
            .ToImmutableArray();
        
        // If the test names no diagnostics, it can be named anything.
        if (namedDiagnostics.Length == 0)
            return;
        
        if (!namedDiagnostics.Any(fileName.StartsWith))
            Assert.Fail($"'{fileName}' must name one of its expected diagnostics. Those are: {string.Join(", ", namedDiagnostics)}");
    }
}