using AxlCompiler.Binding.BoundTree;
using AxlCompiler.Mir;
using AxlCompiler.Symbols;
using AxlLsp.Projects;
using MediatR;
using OmniSharp.Extensions.JsonRpc;
using OmniSharp.Extensions.LanguageServer.Protocol.Models;
using Range = OmniSharp.Extensions.LanguageServer.Protocol.Models.Range;

namespace AxlLsp.Handlers;

[Method("axl/mir")]
public interface IMirHandler : IJsonRpcRequestHandler<MirParams, string?>;

public record MirParams : TextDocumentPositionParams, IRequest<string?>;

public class MirHandler : IMirHandler
{
    /// <inheritdoc />
    public Task<string?> Handle(MirParams request, CancellationToken cancellationToken)
    {
        var lspLocation = new Location { Uri = request.TextDocument.Uri, Range = new Range(request.Position, request.Position) };
        if (ProjectStore.TryMapToAxl(lspLocation) is not { } axlLocation)
            return Task.FromResult<string?>(null);

        var enclosingSymbol = axlLocation.Compilation.SemanticModel.EnclosingSymbolAt(axlLocation.Location);
        var funSymbol = enclosingSymbol switch
        {
            ScriptSymbol script => script.Fun,
            FunSymbol { Definition.Body: BoundBlock } fun => fun,
            _ => null
        };

        if (funSymbol is null)
            return Task.FromResult<string?>(null);

        return Task.FromResult<string?>(axlLocation.Compilation.GetLoweredFunBody(funSymbol.Definition).MirFunction.Print());
    }
}