using AxlCompiler.Diagnostics;
using AxlCompiler.Symbols;

namespace AxlCompiler.Mir.Analysis;

public class DefiniteReturnCheck : ForwardDataflowAnalysis<bool>
{
    private bool _missingReturnReachable = false, _returnReachable = false;
    
    private DefiniteReturnCheck(MutMirFunction function) : base(function)
    {
    }

    public static void Run(SourceFunDefinition funDefinition, MutMirFunction mirFunction, DiagnosticBag diagnosticBag)
    {
        // Suppress missing return if return type is an error.
        if (mirFunction.Return.Type is ErrorTypeSymbol)
            return;

        var check = new DefiniteReturnCheck(mirFunction);
        check.Run();
        
        if (check._missingReturnReachable)
        {
            if (funDefinition.DeclarationSyntax is null)
            {
                throw new ArgumentException("The given function is synthetic and not all code paths return a value.",
                    nameof(mirFunction));
            }

            diagnosticBag.ReportError(new Diagnostic.MissingReturn(funDefinition));
            return;
        }

        if (funDefinition.ReturnType != funDefinition.Compilation.BaseLibrary.Never && !check._returnReachable)
        {
            diagnosticBag.ReportLint(new Diagnostic.FunNeverReturns(funDefinition));
        }
    }

    
    // The dataflow analysis just analysis block reachability here.
    
    protected override bool EntryState => true;

    protected override bool TransferInstruction(Instruction instruction, bool state) 
        => state;

    protected override bool TransferTerminator(Terminator terminator, bool state) 
        => state;

    protected override void CheckInstruction(Instruction instruction, bool state)
    {
    }

    protected override void CheckTerminator(Terminator terminator, bool state)
    {
        if (terminator is Terminator.MissingReturn) _missingReturnReachable = true;
        if (terminator is Terminator.Return) _returnReachable = true;
    }

    protected override bool Join(bool a, bool b) => a || b;
    protected override bool AreEqual(bool a, bool b) => a == b;
}