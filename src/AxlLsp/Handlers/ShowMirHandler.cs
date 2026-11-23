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
public interface IShowMirHandler : IJsonRpcRequestHandler<ShowMirParams, string?>;

public record ShowMirParams : TextDocumentPositionParams, IRequest<string?>;

public class ShowMirHandler : IShowMirHandler
{
    /// <inheritdoc />
    public Task<string?> Handle(ShowMirParams request, CancellationToken cancellationToken)
    {
        var lspLocation = new Location { Uri = request.TextDocument.Uri, Range = new Range(request.Position, request.Position) };
        if (ProjectStore.TryMapToAxl(lspLocation) is not { } axlLocation)
            return Task.FromResult<string?>(null);

        if (LowerableFunAt(axlLocation) is not { } lowerableFun)
            return Task.FromResult<string?>(null);

        return Task.FromResult<string?>(axlLocation.Compilation.GetLoweredFunBody(lowerableFun.Definition).MirFunction.Print());
    }

    public static FunSymbol? LowerableFunAt(ProjectLocation location)
    {
        var enclosingSymbol = location.Compilation.SemanticModel.EnclosingSymbolAt(location.Location);
        return enclosingSymbol switch
        {
            ScriptSymbol script => script.Fun,
            FunSymbol { Definition.Body: BoundBlock } fun => fun,
            ConstSymbol @const => @const.ValueFun,
            _ => null
        };
    }
}