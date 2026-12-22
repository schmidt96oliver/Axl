using System.Collections.Immutable;
using System.Numerics;
using AxlCompiler.Diagnostics;
using AxlCompiler.Symbols;
using AxlCompiler.Syntax;

namespace AxlCompiler.Mir.Analysis;

public sealed class DefiniteInitializationCheck : ForwardDataflowAnalysis<BigInteger>
{
    private readonly SourceInitFunDefinition _initFun;
    private readonly MutMirFunction _fun;
    private readonly DiagnosticBag _diagnosticBag;
    private readonly List<FieldSymbol> _fields;
    private readonly BigInteger _allFields;


    public static void Run(SourceInitFunDefinition initFun, MutMirFunction fun, DiagnosticBag bag)
        => new DefiniteInitializationCheck(initFun, fun, bag).Run();


    private DefiniteInitializationCheck(SourceInitFunDefinition initFun, MutMirFunction fun, DiagnosticBag diagnosticBag)
        : base(fun)
    {
        _initFun = initFun;
        _fun = fun;
        _diagnosticBag = diagnosticBag;

        _fields = [.. initFun.Owner.DeclaredMembers.OfType<FieldSymbol>()];

        // For 4 fields, this is ...0001111, so the last
        // n = amount of fields bits are set.
        _allFields = (BigInteger.One << _fields.Count) - 1;
    }

    
    protected override BigInteger EntryState => BigInteger.Zero;
    
    protected override BigInteger Join(BigInteger a, BigInteger b)
        => a & b;

    protected override bool AreEqual(BigInteger a, BigInteger b) 
        => a == b;

    protected override BigInteger TransferInstruction(Instruction instruction, BigInteger state)
    {
        foreach (var target in instruction.Targets)
            state |= AssignedOn(target);

        return state;
    }

    protected override BigInteger TransferTerminator(Terminator terminator, BigInteger state) 
        => state;

    
    protected override void CheckInstruction(Instruction instruction, BigInteger state)
    {
        foreach (var operand in instruction.Operands)
            CheckOperand(operand, state, enclosingSyntax: instruction.Syntax);

        // If the target assigns, a reference is of course valid. Otherwise,
        // it must be checked too.
        foreach (var target in instruction.Targets)
        {
            var targetAssigned = AssignedOn(target);
            if (targetAssigned == 0)
                CheckReferencedField(target, state);
        }
    }

    protected override void CheckTerminator(Terminator terminator, BigInteger state)
    {
        foreach (var operand in terminator.Operands)
            CheckOperand(operand, state, enclosingSyntax: terminator.Syntax);

        if (terminator is Terminator.Return returnTerminator)
            CheckReturn(returnTerminator.Syntax, state);
    }

    private Void CheckOperand(Operand operand, BigInteger assignedFields, SyntaxNode? enclosingSyntax)
    {
        if (IsSelfReference(operand))
        {
            if ((assignedFields & _allFields) == _allFields)
                return new Void();

            var syntax = operand.Syntax ?? enclosingSyntax;
            if (syntax is null)
                throw new InvalidOperationException("Mir uses self before init but without syntax!");

            _diagnosticBag.ReportError(new Diagnostic.SelfUsedBeforeInit(FieldSymbols(~assignedFields), syntax));
            return new Void();
        }

        return operand switch
        {
            Operand.Copy copy => CheckReferencedField(copy.Place, assignedFields),
            Operand.Move move => CheckReferencedField(move.Place, assignedFields),
            Operand.Borrow borrow => CheckReferencedField(borrow.Place, assignedFields),
            Operand.Ref @ref => CheckReferencedField(@ref.Place, assignedFields),
            Operand.Const or Operand.ConstEval or Operand.Error or Operand.Unreachable => new Void(),
        };
    }

    private Void CheckReferencedField(Place place, BigInteger assignedFields)
    {
        var referenced = ReferencedFieldOn(place);
        if (referenced.Field == 0 || (referenced.Field & assignedFields) != 0)
            return new Void();

        if (referenced.Syntax is null)
            throw new InvalidOperationException("Mir with field use before init but without syntax!");

        _diagnosticBag.ReportError(new Diagnostic.FieldUsedBeforeInit(
            FieldSymbols(referenced.Field)[0],
            referenced.Syntax));

        return new Void();
    }

    private void CheckReturn(SyntaxNode? syntax, BigInteger assignedFields)
    {
        if ((assignedFields & _allFields) == _allFields)
            return;

        _diagnosticBag.ReportError(new Diagnostic.InitMissingFields(_initFun,
            MissingFields: FieldSymbols(~assignedFields),
            ReturnSyntax: syntax));
    }

    
    private BigInteger AssignedOn(Place target)
    {
        // Assignment to a mut self assigns all fields.
        if (target is Place.Deref { Reference: Place.Local derefLocal } && derefLocal.Def == _fun.Parameters[0])
            return _allFields;

        if (target is Place.Field { Receiver: var receiver, FieldSymbol: var field } && IsSelfReference(receiver))
            return BigInteger.One << _fields.IndexOf(field);

        return BigInteger.Zero;
    }

    private (BigInteger Field, SyntaxNode? Syntax) ReferencedFieldOn(Place place)
    {
        // This is slightly different from AssignedOn in that it
        // descends into nested fields. For self.A.B.C it returns self.A
        
        if (place is not Place.Field { Receiver: var receiver, FieldSymbol: var field })
            return (BigInteger.Zero, null);

        if (IsSelfReference(receiver))
            return (BigInteger.One << _fields.IndexOf(field), place.Syntax);

        return ReferencedFieldOn(receiver);
    }

    private bool IsSelfReference(Operand operand) => operand switch
    {
        Operand.Copy copy => IsSelfReference(copy.Place),
        Operand.Move move => IsSelfReference(move.Place),
        Operand.Borrow borrow => IsSelfReference(borrow.Place),
        Operand.Ref @ref => IsSelfReference(@ref.Place),
        Operand.Const or Operand.ConstEval or Operand.Error or Operand.Unreachable => false,
    };

    private bool IsSelfReference(Place place)
        => place is Place.Local local && local.Def == _fun.Parameters[0] ||
           place is Place.Deref { Reference: Place.Local derefLocal } && derefLocal.Def == _fun.Parameters[0];
    
    private ImmutableArray<FieldSymbol> FieldSymbols(BigInteger fields) 
        => [.. _fields.Where((_, i) => (fields & (BigInteger.One << i)) != 0)];
}