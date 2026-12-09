using AxlCompiler.Syntax;

namespace AxlCompiler.Mir.Analysis;

public sealed class DefiniteAssignmentValidation : DefiniteAssignmentAnalysis
{
    private readonly MirFormatter _formatter;
    private string? _error = null;

    private DefiniteAssignmentValidation(MutMirFunction function, MirFormatter formatter) : base(function)
    {
        _formatter = formatter;
    }

    public static string? Check(MutMirFunction function, MirFormatter formatter, MirStage stage)
    {
        var checker = new DefiniteAssignmentValidation(function, formatter);
        checker.Run();
        return checker._error;
    }

    /// <inheritdoc />
    protected override bool IsTracked(LocalDef local) 
        // This runs after monomorphization, so all locals must be assigned to.
        => true;

    /// <inheritdoc />
    protected override void ReportUsedBeforeAssigned(LocalDef local, SyntaxNode? syntax)
    {
        // Don't overwrite the first error.
        if (_error is { }) return;
        
        _error = local == Function.Return
            ? $"The function returns before {_formatter.FormatLocalName(Function.Return)} is assigned."
            : $"{_formatter.FormatLocalName(local)} is used before assigned.";
    }
}