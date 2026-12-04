using System.Reflection;
using AxlCompiler.Testing;
using Xunit.Sdk;
using Xunit.v3;

namespace Axl.Tests;

[AttributeUsage(AttributeTargets.Method)]
public sealed class CorpusAttribute(params TestKind[] only) 
    : DataAttribute, IBeforeAfterTestAttribute
{
    public override ValueTask<IReadOnlyCollection<ITheoryDataRow>> GetData(MethodInfo testMethod, DisposalTracker disposalTracker)
    {
        var filePaths = Corpus.TestFilePaths(only);
        var rows = filePaths.Select(path => new TheoryDataRow<string>(path)
        {
            TestDisplayName = GetDisplayName(path),
            Label = ""
        }).ToList();
        return new(rows);

        string GetDisplayName(string path)
        {
            var relativePath = Path.GetRelativePath(Corpus.RootDirectory, path);
            var directory = Path.GetDirectoryName(relativePath) ?? "";
            directory = directory.Replace(Path.DirectorySeparatorChar, '/');
            var fileName = Path.GetFileNameWithoutExtension(relativePath);
            return string.Concat(directory, "/", fileName);
        }
    }

    public override bool SupportsDiscoveryEnumeration()
        => true;

    
    public void After(MethodInfo methodUnderTest, IXunitTest test)
    {
        
    }
    
    public void Before(MethodInfo methodUnderTest, IXunitTest test)
    {
        TestContext.Current.TestOutputHelper?.WriteLine($"at {
            test.TestMethodArguments[0]?.ToString() ?? ""}");
    }
}