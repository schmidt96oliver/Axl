using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using AxlCompiler.Testing;
using AxlCompiler.Text;

namespace Axl.Tests;

public static class Corpus
{
    private static string ThisFilePath([CallerFilePath] string sourceFile = "")
        => Path.GetDirectoryName(sourceFile)!;

    public static string RootDirectory
        => Path.Combine(ThisFilePath(), "Corpus");

    public static ImmutableArray<string> AllTestFilePaths
    {
        get
        {
            if (field.IsDefault)
                field = [.. Directory.EnumerateFiles(RootDirectory, "*.taxl", SearchOption.AllDirectories)];

            return field;
        }
    }

    public static IEnumerable<string> TestFilePaths(params TestKind[] only)
        => only.Length > 0 
            ? AllTestFilePaths.Where(path => only.Contains(TestFile.From(SourceText.LoadFile(path)).Kind))
            : AllTestFilePaths;
}