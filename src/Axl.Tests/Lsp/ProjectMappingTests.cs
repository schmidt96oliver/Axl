using AxlCompiler.Taxl;
using AxlLsp.Projects;
using OmniSharp.Extensions.LanguageServer.Protocol;
using OmniSharp.Extensions.LanguageServer.Protocol.Models;
using Shouldly;
using Range = OmniSharp.Extensions.LanguageServer.Protocol.Models.Range;

namespace Axl.Tests.Lsp;

public sealed class ProjectMappingTests
{
    [Theory, Corpus]
    public void Corpus_Taxl_PositionsRoundTrip(TaxlFile file)
    {
        var uri = DocumentUri.FromFileSystemPath(Corpus.PathOf(file));
        var project = TaxlProject.From(uri, file.SourceText.Text);

        var text = project.TaxlFile.SourceText;

        for (var i = 0; i <= text.Length; i++)
        {
            var line = text.GetLineIndex(i);
            var column = i - text.Lines[line].Start;
            
            var lspLocation = new Location { Uri = uri, Range = new Range(line, column, line, column) };
            var axlLocation = project.TryMapToAxl(lspLocation);
            axlLocation.ShouldNotBeNull();
            
            var backLocation = project.TryMapToLsp(axlLocation.Value);
            backLocation.ShouldNotBeNull();
            backLocation.ShouldBe(lspLocation);
        }
    }
    
    [Theory, Corpus]
    public void Corpus_Taxl_NodeLocationsRoundTrip(TaxlFile file)
    {
        var uri = DocumentUri.FromFileSystemPath(Corpus.PathOf(file));
        var project = TaxlProject.From(uri, file.SourceText.Text);

        foreach (var tree in project.GetSyntaxTrees(uri))
        foreach (var node in tree.FileSyntax.Traverse())
        {
            var lspLocation = project.TryMapToLsp(node.Location);
            lspLocation.ShouldNotBeNull();
            
            var axlLocation = project.TryMapToAxl(lspLocation);
            axlLocation.ShouldBe(node.Location);
        }
    }
}