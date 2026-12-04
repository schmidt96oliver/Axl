using System.Collections.Immutable;
using AxlCompiler.Diagnostics;
using AxlCompiler.Taxl;
using AxlCompiler.Text;

namespace Axl.Tests;

public sealed class CorpusTests
{
    [Theory, Corpus, RequiresHealthyBaseLib]
    public void T(string path)
    {
        var sourceText = SourceText.LoadFile(path);
        var evaluation = TaxlEvaluator.Evaluate(TaxlFile.From(sourceText));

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
        
        var namedDiagnostics = TaxlFile.From(SourceText.LoadFile(path)).Annotations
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

    [Fact]
    public void AllDiagnostics_NamedAtLeastOnce()
    {
        Type[] allowList =
        [
            // Syntax diagnostics are not tested in corpus
            typeof(Diagnostic.UnknownEscapeSequence), typeof(Diagnostic.UnknownNumberSuffix),
            typeof(Diagnostic.MissingToken), typeof(Diagnostic.UnexpectedToken), typeof(Diagnostic.InvalidOperatorChaining),
            
            // Unsupported feature is just a skip marker
            typeof(Diagnostic.UnsupportedFeature),
            
            // Taxl errors are not tested
            typeof(Diagnostic.UnknownTaxlDirective), typeof(Diagnostic.InvalidTaxlAnnotation), typeof(Diagnostic.MissingTaxlDirective),
            
            // Global diagnostics cannot really be tested :/
            typeof(Diagnostic.CannotFindBaseNamespace), typeof(Diagnostic.CannotFindBaseType),
            
            // Can currently not be reported.
            // But keep it in, so when nested types are added, it just reports.
            typeof(Diagnostic.MemberOfEnclosingType),
        ];
        
        var namedDiagnostics = Corpus.AllTestFilePaths
            .Select(path => TaxlFile.From(SourceText.LoadFile(path)))
            .SelectMany(testFile => testFile.Annotations
                .Where(a => a.Kind is AnnotationKind.ExpectError or AnnotationKind.ExpectLint)
                .Select(a => a.Text.Text.Trim().ToString()))
            .Distinct()
            .ToHashSet();

        var notNamed = typeof(Diagnostic).Assembly.GetTypes()
            .Where(t => !t.IsAbstract && t.IsSubclassOf(typeof(Diagnostic)))
            .Except(allowList)
            .Select(t => t.Name)
            .Where(id => !namedDiagnostics.Contains(id))
            .ToArray();
        if (notNamed.Length > 0)
        {
            var names = string.Join("\n", notNamed.Select(s => "- " + s));
            Assert.Fail($"The following diagnostics are never expected:\n{names}");
        }
    }
}