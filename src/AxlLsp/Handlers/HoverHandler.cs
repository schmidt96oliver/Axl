using AxlCompiler;
using AxlCompiler.Symbols;
using AxlCompiler.Syntax;
using AxlLsp.Projects;
using OmniSharp.Extensions.LanguageServer.Protocol.Client.Capabilities;
using OmniSharp.Extensions.LanguageServer.Protocol.Document;
using OmniSharp.Extensions.LanguageServer.Protocol.Models;

namespace AxlLsp.Handlers;

public class HoverHandler : HoverHandlerBase
{
    protected override HoverRegistrationOptions CreateRegistrationOptions(HoverCapability capability,
        ClientCapabilities clientCapabilities)
        => new()
        {
            DocumentSelector = TextDocumentSelector.ForAxlAndTaxl
        };

    public override Task<Hover?> Handle(HoverParams request, CancellationToken cancellationToken)
    {
        var uri = request.TextDocument.Uri;

        if (ProjectStore.TryMapToAxl(request) is not { } axlLocation)
            return Task.FromResult<Hover?>(null);

        var context = SyntaxContext.At(axlLocation);

        var word = context.TouchingWord;
        if (word?.Kind is not (TokenKind.Identifier or TokenKind.MagicIdentifier)) 
            return Task.FromResult<Hover?>(null);

        var symbol = axlLocation.Compilation.SemanticModel.SymbolFor(word);

        if (HoverTextFor(axlLocation.Compilation, symbol) is { } markup)
        {
            var lspLocation = ProjectStore.TryMapToLsp(word.Location);
            if (lspLocation is null || lspLocation.Uri != uri)
                return Task.FromResult<Hover?>(null);

            return Task.FromResult<Hover?>(new Hover
            {
                Contents = new MarkedStringsOrMarkupContent(markup),
                Range = lspLocation.Range
            });
        }

        return Task.FromResult<Hover?>(null);
    }

    private static MarkupContent? HoverTextFor(Compilation compilation, SymbolReference reference) => reference switch
    {
        SymbolReference.Resolved resolved => new MarkupContent{ Kind = MarkupKind.Markdown, Value = 
                $"```axl\n{SymbolText(compilation, resolved)}\n```"
        },
        SymbolReference.Unresolved unresolved => HoverTextFor(compilation, unresolved),
    };

    private static string SymbolText(Compilation compilation, SymbolReference.Resolved symbolRef) => symbolRef.Symbol switch
    {
        // If the type is declared 'nocopy', then symbol formatter will already display it.
        TypeSymbol type and not NamedTypeSymbol { Definition.IsNoCopy: true } 
            => (type.IsCopyable ? "(copy) " : "(nocopy) ") + symbolRef.Symbol.MinimalDisplayText(compilation, symbolRef.ReferenceLocation),
        _ => symbolRef.Symbol.MinimalDisplayText(compilation, symbolRef.ReferenceLocation),
    };
    
    private static MarkupContent? HoverTextFor(Compilation compilation, SymbolReference.Unresolved unresolved)
    {
        if (unresolved.Candidates.Length == 0)
            return null;

        var candidatesText = string.Join('\n', unresolved.Candidates.Select(s => s.MinimalDisplayText(compilation, unresolved.ReferenceLocation)));
        return new MarkupContent { Kind = MarkupKind.Markdown, Value = $"Could mean any of:\n```axl\n{candidatesText}\n```" };
    }

}