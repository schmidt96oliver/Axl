using AxlCompiler.Syntax;

namespace AxlCompiler.Mir.Analysis;

public sealed class DefiniteAssignmentValidation : DefiniteAssignmentAnalysis
{
    private readonly MirStage _stage;
    private readonly MirFormatter _formatter;
    private string? _error = null;

    private DefiniteAssignmentValidation(MutMirFunction function, MirStage stage, MirFormatter formatter) : base(function)
    {
        _stage = stage;
        _formatter = formatter;
    }

    public static string? Check(MutMirFunction function, MirStage stage, MirFormatter formatter)
    {
        var checker = new DefiniteAssignmentValidation(function, stage, formatter);
        checker.Run();
        return checker._error;
    }

    /// <inheritdoc />
    protected override bool IsTracked(LocalDef local) 
        // Before monomorphization, variables don't have to be definitely assigned.
        // The separate SourceDefiniteAssignmentCheck reports errors on those.
        // Later, the mir should not be passed along with errors.
        => _stage >= MirStage.Monomorphized || local.Kind is not LocalKind.Variable;

    /// <inheritdoc />
    protected override void ReportUsedBeforeAssigned(LocalDef local, SyntaxNode? syntax)
    {
        // Don't overwrite the first error.
        if (_error is { }) return;
        
        // Find the block where it's used

        _error = local == Function.Return
            ? $"The function returns before {_formatter.FormatLocalName(Function.Return)} is assigned."
            : $"{_formatter.FormatLocalName(local)} is used before assigned.";
    }
}