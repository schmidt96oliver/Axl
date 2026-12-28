using AxlCompiler;
using AxlCompiler.Diagnostics;
using AxlCompiler.Mir;
using AxlCompiler.Optimization;
using AxlCompiler.Symbols;
using AxlLsp.Projects;
using MediatR;
using OmniSharp.Extensions.JsonRpc;
using OmniSharp.Extensions.LanguageServer.Protocol.Models;
using FormattingOptions = AxlCompiler.Mir.FormattingOptions;
using Range = OmniSharp.Extensions.LanguageServer.Protocol.Models.Range;

namespace AxlLsp.Handlers;

public enum ShowMirKind
{
    Lowered,
    BuiltNoCleanup,
    BuiltCleaned,
    BuiltOptimized,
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
            ShowMirKind.BuiltNoCleanup => Task.FromResult(BuiltMirAt(axlLocation, BuildOptions.BareBones)),
            ShowMirKind.BuiltCleaned => Task.FromResult(BuiltMirAt(axlLocation, BuildOptions.Cleaned)),
            ShowMirKind.BuiltOptimized => Task.FromResult(BuiltMirAt(axlLocation, BuildOptions.Optimized)),
        };
    }

    private static string? LoweredMirAt(ProjectLocation location)
    {
        if (location.Compilation.SemanticModel.BodyOwnerAt(location.Location) is { } body)
        {
            return MirFormatter.Format(location.Compilation.LoweredBodyFor(body).MirFunction, FormattingOptions.PrintLiveness);
        }
        
        return null;
    }

    private static string? BuiltMirAt(ProjectLocation location, BuildOptions buildOptions)
    {
        if (BuildableScriptAt(location) is not { } script)
            return null;

        try
        {
            var decisionLog = buildOptions.Optimize ? new DecisionLog() : null;
            var result = location.Compilation.Build(script, buildOptions, decisionLog);
            if (!result.IsSuccessful || result.Program is null)
            {
                var testFile = (location.Project as TaxlProject)?.TaxlFile;
                var filePath = ProjectStore.TryMapToLsp(location.Location)?.Uri.GetFileSystemPath();
                var workingDirectory = filePath is not null ? Path.GetDirectoryName(filePath) : null;

                return "Build failed with:\n" +
                       result.Diagnostics.Format(workingDirectory, testFile is not null
                           ? l => testFile.TryMapToTestFile(l) ?? l
                           : l => l);
            }

            var decisions = decisionLog?.DisplayText() ?? "";
            var mir = MirFormatter.Format(result.Program, FormattingOptions.PrintLiveness);
            return decisions.Length > 0 ? decisions + "\n\n" + mir : mir;
        }
        catch (Exception e)
        {
            return $"Build failed with exception:\n{e}";
        }
    }

    public static ScriptSymbol? BuildableScriptAt(ProjectLocation location)
        =>  location.Compilation.SemanticModel.EnclosingSymbolAt(location.Location) as ScriptSymbol;
         
}