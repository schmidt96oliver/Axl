using AxlCompiler.Diagnostics;
using AxlCompiler.Mir;
using AxlCompiler.Mir.Analysis;
using AxlCompiler.Symbols;
using AxlLsp.Projects;
using MediatR;
using OmniSharp.Extensions.JsonRpc;
using OmniSharp.Extensions.LanguageServer.Protocol.Models;
using Range = OmniSharp.Extensions.LanguageServer.Protocol.Models.Range;

namespace AxlLsp.Handlers;

public enum ShowMirKind
{
    Lowered,
    Built,
}

[Method("axl/mir")]
public interface IShowMirHandler : IJsonRpcRequestHandler<ShowMirParams, string?>;

public record ShowMirParams(ShowMirKind Kind) : TextDocumentPositionParams, IRequest<string?>;

public class ShowMirHandler : IShowMirHandler
{
    /// <inheritdoc />
    public Task<string?> Handle(ShowMirParams request, CancellationToken cancellationToken)
    {
        var lspLocation = new Location { Uri = request.TextDocument.Uri, Range = new Range(request.Position, request.Position) };
        if (ProjectStore.TryMapToAxl(lspLocation) is not { } axlLocation)
            return Task.FromResult<string?>(null);

        return request.Kind switch
        {
            ShowMirKind.Lowered => Task.FromResult(LoweredMirAt(axlLocation)),
            ShowMirKind.Built => Task.FromResult(BuiltMirAt(axlLocation)),
        };
    }

    private static string? LoweredMirAt(ProjectLocation location)
    {
        if (location.Compilation.SemanticModel.BodyAt(location.Location) is { } body)
        {
            var loweredBody = location.Compilation.LoweredBodyFor(body).MirFunction;
            var str = "";
            if (body is FunSymbol { Role: FunRole.Init } fun)
            {
                var type = fun.OwningType!;
                str += DefiniteInitializationCheck.Check(type, loweredBody, DiagnosticBag.Discard);
            }
            return str + loweredBody.Print();
        }
        
        return null;
    }

    private static string? BuiltMirAt(ProjectLocation location)
    {
        if (BuildableScriptAt(location) is not { } script)
            return null;

        try
        {
            var result = location.Compilation.Build(script);
            if (!result.IsSuccessful || result.Program is null)
            {
                var testFile = (location.Project as TaxlProject)?.TestFile;
                var filePath = ProjectStore.TryMapToLsp(location.Location)?.Uri.GetFileSystemPath();
                var workingDirectory = filePath is not null ? Path.GetDirectoryName(filePath) : null;

                return "Build failed with:\n" +
                       result.Diagnostics.Print(workingDirectory, testFile is not null
                           ? l => testFile.TryMapToTestFile(l) ?? l
                           : l => l);
            }

            return result.Program.Print();
        }
        catch (Exception e)
        {
            return $"Build failed with exception:\n{e}";
        }
    }

    public static ScriptSymbol? BuildableScriptAt(ProjectLocation location)
        =>  location.Compilation.SemanticModel.EnclosingSymbolAt(location.Location) as ScriptSymbol;
         
}