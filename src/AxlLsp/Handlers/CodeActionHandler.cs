using AxlCompiler.Mir;
using AxlLsp.Projects;
using OmniSharp.Extensions.LanguageServer.Protocol.Client.Capabilities;
using OmniSharp.Extensions.LanguageServer.Protocol.Document;
using OmniSharp.Extensions.LanguageServer.Protocol.Models;
using OmniSharp.Extensions.LanguageServer.Protocol.Server;

namespace AxlLsp.Handlers;

public class CodeActionHandler(ILanguageServerFacade facade) : CodeActionHandlerBase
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
            ShowMirActions(lspLocation, axlLocation, facade.ClientSettings.ClientInfo?.Name)));
    }

    private static IEnumerable<CommandOrCodeAction> ShowMirActions(Location lspLocation, ProjectLocation axlLocation, string? clientName)
    {
        if (clientName?.Contains("Visual Studio Code", StringComparison.InvariantCultureIgnoreCase) == false)
            yield break;

        if (axlLocation.Compilation.SemanticModel.BodyOwnerAt(axlLocation.Location) is { } body)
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
                Title = $"Show Mir 0: Lowered '{MirFacts.MirFunName(body)}'"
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
                    (int)ShowMirKind.BuiltNoCleanup
                ],
                Title = "Show Mir 1: Built (no cleanup)",
            };
            yield return new Command
            {
                Name = "axl.showMir",
                Arguments =
                [
                    lspLocation.Uri.ToString(),
                    lspLocation.Range.Start.Line, lspLocation.Range.Start.Character,
                    (int)ShowMirKind.BuiltCleaned
                ],
                Title = "Show Mir 2: Built clean",
            };
            yield return new Command
            {
                Name = "axl.showMir",
                Arguments =
                [
                    lspLocation.Uri.ToString(),
                    lspLocation.Range.Start.Line, lspLocation.Range.Start.Character,
                    (int)ShowMirKind.BuiltOptimized
                ],
                Title = "Show Mir 3: Built optimized",
            };
        }
    }

    /// <inheritdoc />
    public override Task<CodeAction> Handle(CodeAction request, CancellationToken cancellationToken)
    {
        return Task.FromResult(request);
    }
}