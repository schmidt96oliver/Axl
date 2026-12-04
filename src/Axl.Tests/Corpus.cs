using System.Collections.Frozen;
using System.Runtime.CompilerServices;
using AxlCompiler.Taxl;
using AxlCompiler.Text;


namespace Axl.Tests;

public static class Corpus
{
    private static string ThisFilePath([CallerFilePath] string sourceFile = "")
        => Path.GetDirectoryName(sourceFile)!;

    public static string RootDirectory
        => Path.Combine(ThisFilePath(), "Corpus");

    private static FrozenDictionary<string, TaxlFile> ByPath
    {
        get
        {
            field ??= Directory.EnumerateFiles(RootDirectory, "*.taxl", SearchOption.AllDirectories)
                .ToDictionary(
                    keySelector: path => path, 
                    elementSelector: path => TaxlFile.From(SourceText.LoadFile(path)))
                .ToFrozenDictionary();
            return field;
        }
    }

    public static IEnumerable<TaxlFile> Files(params TestKind[] only)
        => only.Length > 0
            ? ByPath.Values.Where(file => only.Contains(file.Kind))
            : ByPath.Values;

    public static TaxlFile Get(string path)
        => ByPath.TryGetValue(path, out var file)
            ? file
            : throw new InvalidOperationException(
                $"'{path}' is not part of the corpus (anymore). Rediscover the tests.");

    public static string PathOf(TaxlFile file)
        => file.SourceText.FileName
           ?? throw new ArgumentException("Corpus files always have a file name.", nameof(file));
}