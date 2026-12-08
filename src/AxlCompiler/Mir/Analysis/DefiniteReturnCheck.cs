using AxlCompiler.Binding;
using AxlCompiler.Diagnostics;
using AxlCompiler.Symbols;

namespace AxlCompiler.Mir.Analysis;

public class DefiniteReturnCheck
{
    private readonly Dictionary<MutBasicBlock, bool> _reachable;

    private DefiniteReturnCheck(MutMirFunction function)
    {
        _reachable = function.BasicBlocks.ToDictionary(b => b, _ => false);
        Visit(function.Entry);
    }

    public static void Check(SourceFunDefinition funDefinition, MutMirFunction mirFunction, DiagnosticBag diagnosticBag)
    {
        // Suppress missing return if return type is an error.
        if (mirFunction.Return.Type is ErrorTypeSymbol)
            return;

        var check = new DefiniteReturnCheck(mirFunction);
        
        if (check.IsMissingReturnReachable())
        {
            if (funDefinition.DeclarationSyntax is null)
            {
                throw new ArgumentException("The given function is synthetic and not all code paths return a value.",
                    nameof(mirFunction));
            }

            diagnosticBag.ReportError(new Diagnostic.MissingReturn(funDefinition));
            return;
        }

        if (funDefinition.ReturnType != funDefinition.Compilation.BaseLibrary.Never && !check.IsReturnReachable())
        {
            diagnosticBag.ReportError(new Diagnostic.FunNeverReturns(funDefinition));
        }
    }

    private bool IsMissingReturnReachable()
        => _reachable.Any(kvp => kvp.Value && kvp.Key.Terminator is Terminator.MissingReturn);

    private bool IsReturnReachable()
        => _reachable.Any(kvp => kvp.Value && kvp.Key.Terminator is Terminator.Return);
    
    private Void Visit(MutBasicBlock block)
    {
        // If the block is already reachable, dont visit again.
        if (_reachable[block])
            return new Void();
        _reachable[block] = true;

        return block.Terminator switch
        {
            Terminator.Goto @goto => Visit(@goto.Block),
            Terminator.Branch branch => VisitBranch(branch),
            Terminator.SwitchEnum switchEnum => VisitSwitchEnum(switchEnum),
            
            Terminator.Unreachable or Terminator.Return or Terminator.MissingReturn or null
                => new Void(),
        };
    }

    private Void VisitBranch(Terminator.Branch branch)
    {
        if (branch.Condition is Operand.Const { Value: true })
            return Visit(branch.True);
        if (branch.Condition is Operand.Const { Value: false })
            return Visit(branch.False);

        Visit(branch.True);
        Visit(branch.False);
        return new Void();
    }

    private Void VisitSwitchEnum(Terminator.SwitchEnum switchEnum)
    {
        if (switchEnum.Operand is Operand.Const { Value: ConstVariantValue { Variant: var variant } })
            return Visit(switchEnum.JumpPairs.First(pair => pair.Item1 == variant).Item2);

        foreach (var pair in switchEnum.JumpPairs)
            Visit(pair.Item2);
        return new Void();
    }
}