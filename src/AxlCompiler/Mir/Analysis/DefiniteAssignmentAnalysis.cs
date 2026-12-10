using AxlCompiler.Syntax;

namespace AxlCompiler.Mir.Analysis;

public abstract class DefiniteAssignmentAnalysis : ForwardDataflowAnalysis<BitSet>
{
    // Initializes before Run(). It cannot be initialized in the constructor,
    // because it calls the protected IsTracked, which might rely on state.
    private BitSetMap<LocalDef> _trackedLocals = null!;

    protected DefiniteAssignmentAnalysis(MutMirFunction function) : base(function)
    {
    }

    /// <inheritdoc />
    protected override void Run()
    {
        _trackedLocals = new BitSetMap<LocalDef>([.. Function.Locals.Where(IsTracked)]);
        base.Run();
    }

    protected abstract bool IsTracked(LocalDef local);

    protected abstract void ReportUsedBeforeAssigned(LocalDef local, SyntaxNode? syntax);


    protected override BitSet EntryState 
        // Parameters start out initialized.
        => _trackedLocals.SetOf(Function.Locals.Where(l => l.Kind is LocalKind.Parameter && IsTracked(l)));

    protected override BitSet TransferInstruction(Instruction instruction, BitSet state)
    {
        foreach (var target in instruction.Targets)
        {
            if (target is Place.Local local && IsTracked(local.Def))
                state = _trackedLocals.With(state, local.Def);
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
        
        if (terminator is Terminator.Return && IsTracked(Function.Return) && !_trackedLocals.Contains(state, Function.Return))
            ReportUsedBeforeAssigned(Function.Return, terminator.Syntax);
    }

    private Void CheckPlace(Place place, BitSet set) => place switch
    {
        Place.Local local => CheckLocal(local, set),
        Place.Field field => CheckPlace(field.Receiver, set),
        Place.Deref deref => CheckPlace(deref.Reference, set),
        Place.Payload payload => CheckPlace(payload.Subject, set),
        
        Place.Discard => default,
        Place.Error => default,
    };

    private Void CheckLocal(Place.Local local, BitSet set)
    {
        if (!IsTracked(local.Def) || _trackedLocals.Contains(set, local.Def)) 
            return new Void();

        ReportUsedBeforeAssigned(local.Def, local.Syntax);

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