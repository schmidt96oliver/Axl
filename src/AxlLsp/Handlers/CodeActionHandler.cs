using AxlCompiler.Symbols;
using AxlLsp.Projects;
using OmniSharp.Extensions.LanguageServer.Protocol.Client.Capabilities;
using OmniSharp.Extensions.LanguageServer.Protocol.Document;
using OmniSharp.Extensions.LanguageServer.Protocol.Models;

namespace AxlLsp.Handlers;

public class CodeActionHandler : CodeActionHandlerBase
{
    /// <inheritdoc />
    protected override CodeActionRegistrationOptions CreateRegistrationOptions(CodeActionCapability capability,
        ClientCapabilities clientCapabilities) => new()
    {
        DocumentSelector = TextDocumentSelector.ForAxlAndTaxl,
        CodeActionKinds = null,
    };

    /// <inheritdoc />
    public override Task<CommandOrCodeActionContainer?> Handle(CodeActionParams request, CancellationToken cancellationToken)
    {
        var lspLocation = new Location { Uri = request.TextDocument.Uri, Range = request.Range };
        if (ProjectStore.TryMapToAxl(lspLocation) is not { } axlLocation)
            return Task.FromResult<CommandOrCodeActionContainer?>(null);

        return Task.FromResult<CommandOrCodeActionContainer?>(new CommandOrCodeActionContainer(
            ShowMirActions(lspLocation, axlLocation)));
    }

    private static IEnumerable<CommandOrCodeAction> ShowMirActions(Location lspLocation, ProjectLocation axlLocation)
    {
        if (ShowMirHandler.LowerableFunAt(axlLocation) is { } lowerableFun)
        {
            yield return new Command
            {
                Name = "axl.showMir",
                Arguments =
                [
                    lspLocation.Uri.ToString(),
                    lspLocation.Range.Start.Line, lspLocation.Range.Start.Character,
                    (int)ShowMirKind.Lowered
                ],
                Title = $"Show Mir: Lowered for '{lowerableFun.FullInternalName}'"
            };
        }

        if (ShowMirHandler.BuildableScriptAt(axlLocation) is not null)
        {
            yield return new Command
            {
                Name = "axl.showMir",
                Arguments =
                [
                    lspLocation.Uri.ToString(),
                    lspLocation.Range.Start.Line, lspLocation.Range.Start.Character,
                    (int)ShowMirKind.Built
                ],
                Title = "Show Mir: Built from this script"
            };
        }
    }

    /// <inheritdoc />
    public override Task<CodeAction> Handle(CodeAction request, CancellationToken cancellationToken)
    {
        return Task.FromResult(request);
    }
}