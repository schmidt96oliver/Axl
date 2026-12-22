using AxlCompiler.Diagnostics;
using AxlCompiler.Symbols;
using AxlCompiler.Syntax;
using AxlCompiler.Syntax.Tree;

namespace AxlCompiler.Mir.Analysis;

public sealed class DefiniteAssignmentSourceCheck : DefiniteAssignmentAnalysis
{
    private readonly DiagnosticBag _diagnosticBag;
    
    private DefiniteAssignmentSourceCheck(MutMirFunction function, DiagnosticBag diagnosticBag) 
        : base(function)
    {
        _diagnosticBag = diagnosticBag;
    }

    
    public static void Run(MutMirFunction function, DiagnosticBag diagnosticBag)
    {
        new DefiniteAssignmentSourceCheck(function, diagnosticBag).Run();
    }

    protected override bool IsTracked(LocalDef local)
        // Parameters start initialized but can be moved, so we need to
        // track them as well as variables.
        => local.Kind is not (LocalKind.Return or LocalKind.Temp);

    protected override void ReportUsedBeforeAssigned(LocalDef local, SyntaxNode? syntax)
    {
        if (syntax is null)
            throw new InvalidOperationException("Mir uses an unassigned variable without syntax!");
        if (local.Name is null)
            throw new InvalidOperationException("Mir uses an unassigned variable without name!");
        
        // Be silent if there already was an error
        if (local.Type is ErrorTypeSymbol)
            return;
        
        _diagnosticBag.ReportError(new Diagnostic.VariableUsedBeforeAssignment(
            local.Name,
            local.DeclarationSyntax as VarDeclSyntax,
            syntax));
    }
}