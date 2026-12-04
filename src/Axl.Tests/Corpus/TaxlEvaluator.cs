using System.Collections.Immutable;
using System.Diagnostics;
using AxlCompiler;
using AxlCompiler.Diagnostics;
using AxlCompiler.Mir.Interpreter;
using AxlCompiler.Taxl;

namespace Axl.Tests;

public readonly record struct Evaluation(bool HasFailed, bool HasUnsupportedFeatures, string Message)
{
    public static readonly Evaluation Succeeded = new(false, false, string.Empty);

    public static Evaluation Failed(string message)
        => new(true, false, message);

    public static Evaluation Unsupported(string message)
        => new(false, true, message);
}

public sealed class TaxlEvaluator
{
    private readonly record struct FailedCheck(int LineNumber, string Message)
    {
        public override string ToString() => $"l.{LineNumber + 1}: {Message}";
    }

    private enum DiagnosticKind
    {
        Error,
        Lint,
    }
    
    private readonly record struct DiagnosticId(DiagnosticKind Kind, string Id)
    {
        public override string ToString() => $"{Kind} \'{Id}\'";
    }
    
    
    private readonly List<FailedCheck> _failedChecks = [];
    private readonly TaxlFile _taxlFile;
    private readonly bool _ignoreGlobalDiagnostics;

    private TaxlEvaluator(TaxlFile taxlFile)
    {
        _taxlFile = taxlFile;

        _ignoreGlobalDiagnostics =
            _taxlFile.Annotations.Any(a => a.Kind is AnnotationKind.IgnoreGlobalDiagnosticsDirective);
    }

    public static Evaluation Evaluate(TaxlFile taxlFile)
    {
        var compilation = Compilation
            .From(taxlFile)
            .WithBaseLibrary();
        
        // The test file might still contain unsupported features.
        // In that case, tests should be skipped instead of failing.
        var unsupportedFeatures = compilation
            .Diagnostics
            .OfType<Diagnostic.UnsupportedFeature>()
            .ToList();
        if (unsupportedFeatures.Count > 0)
        {
            var message = string.Join('\n', unsupportedFeatures.Select(diagnostic =>
                $"l.{diagnostic.Locations[0].StartLine}: {diagnostic.Message}"));
            return Evaluation.Unsupported(message);
        }

        if (!taxlFile.Validate(out var errorMessage))
            return Evaluation.Failed($"Invalid taxl file: {errorMessage}");

        return taxlFile.Kind switch
        {
            TestKind.Check => EvaluateCheck(taxlFile, compilation),
            TestKind.Build => EvaluateCompile(taxlFile, compilation),
            TestKind.Run => EvaluateRun(taxlFile, compilation),
            
            _ => throw new UnreachableException($"Unknown {nameof(TestKind)}.{taxlFile.Kind}.")
        };
    }

    private static Evaluation EvaluateCheck(TaxlFile taxlFile, Compilation compilation)
    {
        var evaluator = new TaxlEvaluator(taxlFile);
        evaluator.CheckDiagnostics(compilation.Diagnostics);
        return evaluator.Finish();
    }

    private static Evaluation EvaluateCompile(TaxlFile taxlFile, Compilation compilation)
    {
        if (compilation.Scripts is not [var script])
            return Evaluation.Failed("//@build test must provide exactly one script.");
        
        var evaluator = new TaxlEvaluator(taxlFile);
        var compilationResult = compilation.Build(script);
        evaluator.CheckDiagnostics(compilationResult.Diagnostics);
        return evaluator.Finish();
    }

    private static Evaluation EvaluateRun(TaxlFile taxlFile, Compilation compilation)
    {
        if (compilation.Scripts is not [var script])
            return Evaluation.Failed("//@run test must provide exactly one script.");

        var evaluator = new TaxlEvaluator(taxlFile);
        var compilationResult = compilation.Build(script);
        evaluator.CheckDiagnostics(compilationResult.Diagnostics);
        
        if (!compilationResult.IsSuccessful)
        {
            evaluator._failedChecks.Add(new FailedCheck(0, "Cannot run test file due to errors."));
            return evaluator.Finish();
        }

        if (!int.TryParse(taxlFile.Annotations
                .FirstOrDefault(a => a.Kind is AnnotationKind.SetFuel)?.Text.Text
                .ToString(), out var fuel))
        {
            fuel = 1000;
        }


        var stdOutStream = new MemoryStream();
        var stdErrStream = new MemoryStream();
        var result = Miri.Run(compilationResult.Program!,
            new MiriContext(compilation.BaseLibrary.Unit,
                StdIn: Stream.Null,
                StdOut: stdOutStream, 
                StdErr: stdErrStream,
                fuel,
                TryGetConstEvaluation: null));

        evaluator.CheckStdOut(stdOutStream.Utf8String());
        evaluator.CheckRunResult(result, stdErrStream.Utf8String());
        
        return result switch
        {
            MiriResult.Ok or MiriResult.Panicked => evaluator.Finish(),
            
            MiriResult.OutOfFuel => Evaluation.Failed($"Miri ran out of fuel. It had {fuel}."),
            MiriResult.CannotEvaluateConst => Evaluation.Failed("Test was unable to evaluate a const."),
            MiriResult.HeapAllocatedConst => Evaluation.Failed("Test return value was heap allocated."),
        };
    }

    
    private Evaluation Finish()
    {
        if (_failedChecks.Count > 0)
        {
            var message = string.Join('\n', _failedChecks);
            return Evaluation.Failed(message);
        }

        return Evaluation.Succeeded;
    }
    
    private void CheckDiagnostics(ImmutableArray<Diagnostic> actualDiagnostics)
    {
        var expected = GetExpectedDiagnostics();
        var actual = GetActualDiagnostics(actualDiagnostics);
        HashSet<int> lines = [.. expected.Keys, .. actual.Keys];
        
        foreach (var line in lines)
        {
            DiagnosticId? expectedId = expected.TryGetValue(line, out var eId) ? eId : null;
            DiagnosticId? actualId = actual.TryGetValue(line, out var aId) ? aId : null;

            if (CheckSingleLineDiagnostic(line, expected: expectedId, got: actualId) is FailedCheck failedCheck)
                _failedChecks.Add(failedCheck);
        }
    }

    private static FailedCheck? CheckSingleLineDiagnostic(int line, DiagnosticId? expected, DiagnosticId? got)
        => (expected, got) switch
        {
            (null, null) => null,
            (var actualExpected, null) => new(line, $"Expected {actualExpected}, but not reported."),
            (null, var actualGot) => new(line, $"Got {actualGot}, but not expected."),
            var (actualExpected, actualGot) => actualExpected == actualGot
                ? null
                : new(line, $"Reported {actualGot} differs from expected {actualExpected}")
        };

    private Dictionary<int, DiagnosticId> GetExpectedDiagnostics()
    {
        var annotations = _taxlFile.Annotations
            .Where(a => a.Kind is AnnotationKind.ExpectError or AnnotationKind.ExpectLint);
        
        var table = new Dictionary<int, DiagnosticId>();
        foreach (var annotation in annotations)
        {
            var lineNumber = annotation.Prefix.StartLine;
            var kind = annotation.Kind is AnnotationKind.ExpectError ? DiagnosticKind.Error : DiagnosticKind.Lint;
            var id = annotation.Text.Text.Trim().ToString();
            table.Add(lineNumber, new DiagnosticId(kind, id));
        }

        return table;
    }

    private Dictionary<int, DiagnosticId> GetActualDiagnostics(ImmutableArray<Diagnostic> diagnostics)
    {
        var table = new Dictionary<int, DiagnosticId>();
        foreach (var diagnostic in diagnostics)
        {
            if (diagnostic.Locations.Length == 0)
            {
                if (!_ignoreGlobalDiagnostics)
                    _failedChecks.Add(new FailedCheck(0, $"Global diagnostic: \'{diagnostic.Id}\'"));
                continue;
            }
            
            foreach (var location in diagnostic.Locations.Select(_taxlFile.MapToTestFile))
            {
                var line = location.StartLine;
                if (line != location.EndLine)
                {
                    _failedChecks.Add(new FailedCheck(line, $"Multi-line diagnostic \'{diagnostic.Id}\'"));
                    continue;
                }

                var id = new DiagnosticId(diagnostic is Diagnostic.Error ? DiagnosticKind.Error : DiagnosticKind.Lint,
                    diagnostic.Id);

                if (!table.TryAdd(line, id))
                    _failedChecks.Add(new FailedCheck(line, "Multiple reported diagnostics."));
            }
        }

        return table;
    }
    
    
    private void CheckStdOut(string stdout)
    {
        var expectedOutput = Normalize(_taxlFile.Annotations
            .Where(a => a.Kind is AnnotationKind.ExpectOutput)
            .Select(a => a.Text.Text.ToString()));
        
        var actualOutput = Normalize(stdout);
        if (actualOutput != expectedOutput)
        {
            var message = $"Output was '{actualOutput}', but expected '{expectedOutput}'.";
            _failedChecks.Add(new FailedCheck(0, message));
        }
    }

    private void CheckRunResult(MiriResult result, string stderr)
    {
        var panicAnnotation = _taxlFile.Annotations.FirstOrDefault(a => a.Kind is AnnotationKind.ExpectPanic);
        var expectPanic = panicAnnotation is not null;
        var gotPanic = result is MiriResult.Panicked;

        if (expectPanic && !gotPanic)
        {
            _failedChecks.Add(new FailedCheck(0, "Expected panic, but did not panic."));
            return;
        }
        
        if (!expectPanic && gotPanic)
        {
            _failedChecks.Add(new FailedCheck(0, $"Unexpected panic. StdErr:\n{stderr}"));
            return;
        }

        var expectedErr = Normalize(panicAnnotation?.Text.Text.ToString() ?? "?????");
        if (gotPanic && !stderr.Contains(expectedErr, StringComparison.InvariantCultureIgnoreCase))
        {
            Debug.Assert(expectPanic);

            var message = $"Expected stderr to contain \'{expectedErr}\'. Got:\n{stderr}";
            _failedChecks.Add(new FailedCheck(0, message));
        }
    }

    /// <summary>
    /// Removes whitespace that start and end each line and replaces line-breaks
    /// with '\n'. Used for comparing output.
    /// </summary>
    private string Normalize(string input)
        => Normalize(input.Split('\n'));

    private string Normalize(IEnumerable<string> lines)
        => string.Join('\n', lines.Select(line => line.Trim())).Trim();
}