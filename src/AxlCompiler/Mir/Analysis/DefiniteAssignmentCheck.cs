using AxlCompiler.Diagnostics;
using AxlCompiler.Syntax.Tree;

namespace AxlCompiler.Mir.Analysis;

public sealed class DefiniteAssignmentCheck : ForwardDataflowAnalysis<BitSet>
{
    private readonly DiagnosticBag _diagnosticBag;
    private readonly BitSetMap<LocalDef> _locals;
    
    private DefiniteAssignmentCheck(MutMirFunction function, DiagnosticBag diagnosticBag) : base(function)
    {
        _diagnosticBag = diagnosticBag;
        
        // Only variables need to be analysed.
        // Returns and temps should not be analysed. Parameters are always assigned anyway.
        _locals = new BitSetMap<LocalDef>([.. function.Locals.Where(l => l.Kind is LocalKind.Variable)]);
    }

    
    public static void Run(MutMirFunction function, DiagnosticBag diagnosticBag)
    {
        new DefiniteAssignmentCheck(function, diagnosticBag).Run();
    }
    
    
    protected override BitSet EntryState => BitSet.Empty;

    protected override BitSet TransferInstruction(Instruction instruction, BitSet state)
    {
        foreach (var target in instruction.Targets)
        {
            if (target is Place.Local { Def: { Kind: LocalKind.Variable } def })
                state = _locals.With(state, def);
        }

        return state;
    }

    protected override BitSet TransferTerminator(Terminator terminator, BitSet state) 
        => state;

    protected override void CheckInstruction(Instruction instruction, BitSet state)
    {
        foreach (var operand in instruction.Operands) 
            CheckOperand(operand, state);
        foreach (var target in instruction.Targets)
        {
            if (target is Place.Local) continue;
            CheckPlace(target, state);
        }
    }

    protected override void CheckTerminator(Terminator terminator, BitSet state)
    {
        foreach (var operand in terminator.Operands)
            CheckOperand(operand, state);
    }

    private Void CheckPlace(Place place, BitSet set) => place switch
    {
        Place.Local local => CheckLocal(local, set),
        Place.Field field => CheckPlace(field.Receiver, set),
        Place.Deref deref => CheckPlace(deref.Reference, set),
        
        Place.Discard => default,
        Place.Error => default,
    };

    private Void CheckLocal(Place.Local local, BitSet set)
    {
        if (local.Def.Kind is not LocalKind.Variable) return new Void();

        if (_locals.Contains(set, local.Def)) return new Void();

        if (local.Syntax is null)
            throw new InvalidOperationException("Mir uses an unassigned variable but without syntax!");

        _diagnosticBag.ReportError(new Diagnostic.VariableUsedBeforeAssignment(
            local.Def.Name!,
            local.Def.DeclarationSyntax as VarDeclSyntax,
            local.Syntax));

        return new Void();
    }

    private Void CheckOperand(Operand operand, BitSet set) => operand switch
    {
        Operand.Copy copy => CheckPlace(copy.Place, set),
        Operand.Ref @ref => CheckPlace(@ref.Place, set),
        
        Operand.Const or Operand.ConstEval or Operand.Error or Operand.Unreachable 
            => new Void(),
    };
    

    protected override BitSet Join(BitSet a, BitSet b) => a & b;
    protected override bool AreEqual(BitSet a, BitSet b) => a == b;
}