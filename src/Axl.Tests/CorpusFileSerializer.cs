using System.Diagnostics.CodeAnalysis;
using Axl.Tests;
using AxlCompiler.Taxl;
using Xunit.Sdk;

[assembly: RegisterXunitSerializer(typeof(CorpusFileSerializer), typeof(TaxlFile))]

namespace Axl.Tests;

/// <summary>
///     Lets xUnit serialize corpus files by their path, so every corpus file
///     shows up as its own test case during discovery.
/// </summary>
public sealed class CorpusFileSerializer : IXunitSerializer
{
    public object Deserialize(Type type, string serializedValue)
        => Corpus.Get(serializedValue);

    public bool IsSerializable(Type type, object? value, [NotNullWhen(false)] out string? failureReason)
    {
        if (value is TaxlFile { SourceText.FileName: not null })
        {
            failureReason = null;
            return true;
        }

        failureReason = $"Only {nameof(TaxlFile)}s loaded from the corpus are serializable.";
        return false;
    }

    public string Serialize(object value)
        => Corpus.PathOf((TaxlFile)value);
}