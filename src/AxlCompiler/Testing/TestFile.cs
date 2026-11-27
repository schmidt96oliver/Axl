using System.Collections.Immutable;
using AxlCompiler.Diagnostics;
using AxlCompiler.Syntax;
using AxlCompiler.Text;

namespace AxlCompiler.Testing;

public enum TestKind
{
    /// <summary>
    ///     The test file contains no directive, or it
    ///     could not be recognized.
    /// </summary>
    Error,

    /// <summary>
    ///     Checks diagnostics that are visible after completion. That means
    ///     those that are visible inside the editor as well. Does not include
    ///     diagnostics reported by later stages (monomorphization, const eval, ...)
    /// </summary>
    Check,

    /// <summary>
    ///     Run the entire compilation and checks all diagnostics. In contrast to
    ///     <see cref="Check" />, this includes diagnostics which are not visible
    ///     inside the editor and only come up during building.
    /// </summary>
    Build,

    /// <summary>
    ///     Runs the entire test file and checks against expected output as well
    ///     as diagnostics during compilation.
    /// </summary>
    Run
}

public sealed class TestFile
{
    private Evaluation? _evaluation;


    private TestFile(SourceText sourceText,
        TestKind kind,
        ImmutableArray<Fragment> fragments,
        ImmutableArray<Annotation> annotations)
    {
        SourceText = sourceText;
        Kind = kind;
        Fragments = fragments;
        Annotations = annotations;
    }

    public TestKind Kind { get; }

    public SourceText SourceText { get; }

    public ImmutableArray<Fragment> Fragments { get; }

    public ImmutableArray<Annotation> Annotations { get; }

    public Evaluation Evaluation
    {
        get
        {
            _evaluation ??= Evaluator.Evaluate(this);
            return _evaluation.Value;
        }
    }


    public static TestFile From(SourceText sourceText)
    {
        var annotations = ParseAnnotations(sourceText);
        var fragments = ParseFragments(sourceText);

        var kind = annotations.FirstOrDefault(a =>
                a.Kind is AnnotationKind.CheckDirective or AnnotationKind.RunDirective
                    or AnnotationKind.BuildDirective) switch
            {
                { Kind: AnnotationKind.CheckDirective } => TestKind.Check,
                { Kind: AnnotationKind.BuildDirective } => TestKind.Build,
                { Kind: AnnotationKind.RunDirective } => TestKind.Run,
                _ => TestKind.Error
            };

        return new TestFile(sourceText, kind, fragments, annotations);
    }


    /// <summary>
    ///     Returns <paramref name="location" /> relative to <see cref="SourceText" />.
    ///     Expects that <paramref name="location" /> refers to this test file or
    ///     one of its fragments.
    /// </summary>
    public SourceLocation MapToTestFile(SourceLocation location)
    {
        if (TryMapToTestFile(location) is not SourceLocation mappedLocation)
        {
            throw new ArgumentException(
                $"The given {nameof(location)} does not reference this {nameof(TestFile)} or a fragment thereof.",
                nameof(location));
        }

        return mappedLocation;
    }

    /// <summary>
    ///     Returns <paramref name="location" /> relative to <see cref="SourceText" />.
    ///     Returns <c>null</c>, if <paramref name="location" /> does not refer to
    ///     this test file or a fragment thereof.
    /// </summary>
    public SourceLocation? TryMapToTestFile(SourceLocation location)
    {
        if (ReferenceEquals(location.SourceText, SourceText))
            return location;

        var fragment = Fragments.FirstOrDefault(frag => frag.SourceText == location.SourceText);
        if (fragment is null)
            return null;

        var range = SourceRange.FromLength(location.Start + fragment.Location.Start, location.Length);
        return new SourceLocation(SourceText, range);
    }

    /// <summary>
    ///     Returns the given <paramref name="location" /> relative to the
    ///     appropriate fragment. Return <c>null</c>, if <paramref name="location" />
    ///     does not refer to this test file or one of its fragments or if it
    ///     spans multiple fragments.
    /// </summary>
    public SourceLocation? TryMapToFragment(SourceLocation location)
    {
        if (Fragments.Any(f => f.SourceText == location.SourceText))
            return location;

        if (location.SourceText != SourceText)
            return null;

        var fragment = Fragments.FirstOrDefault(f => f.Location.Contains(location));
        if (fragment is null)
            return null;
        var range = SourceRange.FromLength(location.Start - fragment.Location.Start, location.Length);
        return new SourceLocation(fragment.SourceText, range);
    }

    /// <summary>
    ///     Checks, whether this test file can be used for test execution.
    /// </summary>
    public bool Validate(out string errorMessage)
    {
        if (Kind is TestKind.Error)
        {
            errorMessage = "Missing test directive.";
            return false;
        }

        if (Annotations.Count(a =>
                a.Kind is AnnotationKind.CheckDirective or
                    AnnotationKind.RunDirective or
                    AnnotationKind.BuildDirective) > 1)
        {
            errorMessage = "Multiple test directives.";
            return false;
        }

        if (Kind is TestKind.Run &&
            !Annotations.Any(a => a.Kind is AnnotationKind.ExpectOutput or AnnotationKind.ExpectPanic))
        {
            errorMessage = "Missing expected output.";
            return false;
        }

        if (Kind is not TestKind.Run && Annotations.Any(a => a.Kind is AnnotationKind.ExpectPanic))
        {
            errorMessage = "Panic outside of run test.";
            return false;
        }

        if (Annotations.Count(a => a.Kind is AnnotationKind.ExpectPanic) > 1)
        {
            errorMessage = "Multiple expected panics.";
            return false;
        }

        if (Annotations.Any(a => a.Kind is AnnotationKind.ExpectPanic && a.Text.Text.Trim() is ""))
        {
            errorMessage = "Expected panic without expected message.";
            return false;
        }

        if (Kind is TestKind.Run && Annotations.Count(a => a.Kind is AnnotationKind.SetFuel) >= 2)
        {
            errorMessage = "Only one fuel directive is allowed.";
            return false;
        }

        if (Kind is not TestKind.Run && Annotations.Any(a => a.Kind is AnnotationKind.SetFuel))
        {
            errorMessage = "@fuel is only allowed in run tests.";
            return false;
        }

        var invalidAnnotations = Annotations.Where(a =>
                a.Kind is AnnotationKind.ExpectError or AnnotationKind.ExpectLint
                && a.Text.Text.Trim() is "")
            .Select(a => a.Prefix.StartLine).ToList();
        if (invalidAnnotations.Count > 0)
        {
            errorMessage = $"Error or Lint annotation with missing ID at ll. {string.Join(", ", invalidAnnotations)}";
            return false;
        }

        errorMessage = "";
        return true;
    }


    private static ImmutableArray<Annotation> ParseAnnotations(SourceText sourceText)
    {
        // Just run the lexer, since it already knows best where to find
        // the correct comments in sourceText text.

        var annotations = ImmutableArray.CreateBuilder<Annotation>();
        var annotationLocations = Lexer.Lex(sourceText, new DiagnosticBag())
            .Where(t => t.Kind is TokenKind.Comment)
            .Select(t => new SourceLocation(sourceText, t.FullRange))
            .Where(l => l.Text.StartsWith("//~") || l.Text.StartsWith("//=") || l.Text.StartsWith("//@"));

        foreach (var location in annotationLocations)
            if (ParseSingleAnnotation(location) is { } annotation)
                annotations.Add(annotation);

        return annotations.DrainToImmutable();
    }

    private static Annotation? ParseSingleAnnotation(SourceLocation location)
    {
        var isSingleLine = location.SourceText.Lines[location.StartLine].Start == location.Start
                           && location.StartLine == location.EndLine;
        var text = location.Text;

        if (isSingleLine && text.TrimEnd() is "//@run")
        {
            return new Annotation(AnnotationKind.RunDirective,
                location,
                SourceLocation.EmptyAfter(location));
        }

        if (isSingleLine && text.TrimEnd() is "//@check")
        {
            return new Annotation(AnnotationKind.CheckDirective,
                location,
                SourceLocation.EmptyAfter(location));
        }

        if (isSingleLine && text.TrimEnd() is "//@build")
        {
            return new Annotation(AnnotationKind.BuildDirective,
                location,
                SourceLocation.EmptyAfter(location));
        }

        if (isSingleLine && text.TrimEnd() is "//@ignore-global-diagnostics")
        {
            return new Annotation(AnnotationKind.IgnoreGlobalDiagnosticsDirective,
                location,
                SourceLocation.EmptyAfter(location));
        }

        if (isSingleLine && text.TrimEnd() is "//@internals-visible")
        {
            return new Annotation(AnnotationKind.InternalsVisibleDirective,
                location,
                SourceLocation.EmptyAfter(location));
        }

        return TryMakeWithPrefix("//@panic", AnnotationKind.ExpectPanic) ??
               TryMakeWithPrefix("//@fuel", AnnotationKind.SetFuel) ??
               TryMakeWithPrefix("//=", AnnotationKind.ExpectOutput) ??
               TryMakeWithPrefix("//~error", AnnotationKind.ExpectError) ??
               TryMakeWithPrefix("//~lint", AnnotationKind.ExpectLint);

        Annotation? TryMakeWithPrefix(string prefix, AnnotationKind kind)
        {
            if (!location.Text.StartsWith(prefix))
                return null;
            var prefixLocation = location[..prefix.Length];
            var textLocation = location[prefix.Length..];
            return new Annotation(kind, prefixLocation, textLocation);
        }
    }

    private static ImmutableArray<Fragment> ParseFragments(SourceText sourceText)
    {
        // Fragments are separated by "//---" that must start the line (modulo whitespace).
        // A fragment contains everything starting with the delimiter up
        // to, but excluding, the next delimiter.

        if (sourceText.Lines.Length == 0)
            return [new Fragment(SourceLocation.FromLength(sourceText, 0, sourceText.Length))];

        var splitLines = Enumerable.Range(0, sourceText.Lines.Length)
            .Where(i => sourceText.GetText(sourceText.Lines[i].Range).TrimStart().StartsWith("//---"))
            .ToList();

        // The very first line must start a fragment.
        if (splitLines.Count == 0 || splitLines[0] != 0)
            splitLines.Insert(0, 0);

        var fragments = ImmutableArray.CreateBuilder<Fragment>();

        for (var i = 0; i < splitLines.Count; i++)
        {
            // Fragment ends on the line before the next delimiter
            // or on the last line.
            var firstLine = splitLines[i];
            var lastLine = i + 1 < splitLines.Count
                ? splitLines[i + 1] - 1
                : sourceText.Lines.Length - 1;

            var range = SourceRange.FromTo(sourceText.Lines[firstLine].RangeWithLineBreak,
                sourceText.Lines[lastLine].RangeWithLineBreak);
            var location = new SourceLocation(sourceText, range);

            fragments.Add(new Fragment(location));
        }

        return fragments.DrainToImmutable();
    }
}