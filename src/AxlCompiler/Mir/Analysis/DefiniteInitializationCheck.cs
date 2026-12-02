using System.Collections.Immutable;
using AxlCompiler.Diagnostics;
using AxlCompiler.Symbols;
using AxlCompiler.Syntax;

namespace AxlCompiler.Mir.Analysis;

public sealed class DefiniteInitializationCheck
{
    private readonly SourceInitFunDefinition _initFun;
    private readonly MutMirFunction _fun;
    private readonly DiagnosticBag _diagnosticBag;
    private readonly List<FieldSymbol> _fields;
    private readonly ulong _allFields;
    
    private readonly Dictionary<BasicBlockId, ulong> _inSets;

    
    public static void Check(SourceInitFunDefinition initFun, MutMirFunction fun, DiagnosticBag bag)
    {
        var checker = new DefiniteInitializationCheck(initFun, fun, bag);
        checker.CalculateInSets();
        
        foreach (var block in fun.BasicBlocks)
            checker.Check(block);
    }
    
    
    private DefiniteInitializationCheck(SourceInitFunDefinition initFun, MutMirFunction fun, DiagnosticBag diagnosticBag)
    {
        _initFun = initFun;
        _fun = fun;
        _diagnosticBag = diagnosticBag;

        _fields = [.. initFun.Owner.DeclaredMembers.OfType<FieldSymbol>()];
        Guard.MustBe(_fields.Count <= 64, "Can only check up to 64 fields.");

        // For 4 fields, this is ...0001111, so the last
        // n = amount of fields bits are set.
        _allFields = _fields.Count == 64 
            ? ulong.MaxValue 
            : (1uL << _fields.Count) - 1;
        
        // Start entry with no fields initialized,
        // all other blocks start fully initialized.
        _inSets = [];
        foreach (var block in fun.BasicBlocks)
            _inSets.Add(block.Id, block.Id == fun.Entry.Id ? 0L : ulong.MaxValue);
    }
    
    private void CalculateInSets()
    {
        var worklist = new Queue<BasicBlockId>();
        worklist.Enqueue(_fun.Entry.Id);
        while (worklist.TryDequeue(out var blockId))
        {
            var block = _fun.BasicBlockAt(blockId);
            var outSet = _inSets[blockId] | AssignedIn(block);

            foreach (var successor in block.Terminator?.Successors ?? [])
                Visit(successor.Id, outSet);
        }

        return;

        void Visit(BasicBlockId blockId, ulong incoming)
        {
            var inSet = _inSets[blockId];
            var newInSet = inSet & incoming;
            if (inSet != newInSet)
            {
                _inSets[blockId] = newInSet; 
                worklist.Enqueue(blockId);
            }
        }
    }

    private ulong AssignedIn(MutBasicBlock block)
    {
        var fields = 0uL;

        foreach (var instruction in block.Instructions)
            fields |= AssignedOn(instruction);

        return fields;
    }

    private ulong AssignedOn(Instruction instruction)
    {
        var assigned = 0uL;

        foreach (var target in instruction.Targets)
            assigned |= AssignedOn(target);

        return assigned;
    }

    private ulong AssignedOn(Place target)
    {
        // Assignment to a mut self assigns all fields.
        if (target is Place.Deref { Reference: Place.Local derefLocal } && derefLocal.Id == _fun.Parameters[0].Id)
            return _allFields;

        if (target is Place.Field { Receiver: var receiver, FieldSymbol: var field } && IsSelfReference(receiver))
            return 1uL << _fields.IndexOf(field);

        return 0uL;
    }

    private (ulong Field, SyntaxNode? Syntax) ReferencedFieldOn(Place place)
    {
        // This is slightly different from AssignedOn in that it
        // descends into nested fields. For self.A.B.C it returns self.A
        
        if (place is not Place.Field { Receiver: var receiver, FieldSymbol: var field })
            return (0uL, null);

        if (IsSelfReference(receiver))
            return (1uL << _fields.IndexOf(field), place.Syntax);

        return ReferencedFieldOn(receiver);
    }

    private bool IsSelfReference(Operand operand) => operand switch
    {
        Operand.Copy copy => IsSelfReference(copy.Place),
        Operand.Ref @ref => IsSelfReference(@ref.Place),
        Operand.Const or Operand.ConstEval or Operand.Error or Operand.Unreachable => false,
    };

    private bool IsSelfReference(Place place)
        => place is Place.Local local && local.Id == _fun.Parameters[0].Id ||
           place is Place.Deref { Reference: Place.Local derefLocal } && derefLocal.Id == _fun.Parameters[0].Id;
    
    private ImmutableArray<FieldSymbol> FieldSymbols(ulong fields) 
        => [.. _fields.Where((_, i) => (fields & (1uL << i)) != 0)];

    private void Check(MutBasicBlock block)
    {
        var assignedFields = _inSets[block.Id];
        foreach (var instruction in block.Instructions)
        {
            foreach (var operand in instruction.Operands)
                CheckOperand(operand, assignedFields, enclosingSyntax: instruction.Syntax);

            // If the target assigns, a reference is of course valid. Otherwise,
            // it must be checked too.
            foreach (var target in instruction.Targets)
            {
                var targetAssigned = AssignedOn(target);
                if (targetAssigned == 0)
                    CheckReferencedField(target, assignedFields);
                else
                    assignedFields |= targetAssigned;
            }
        }

        if (block.Terminator is not null)
        {
            foreach (var operand in block.Terminator?.Operands ?? [])
                CheckOperand(operand, assignedFields, enclosingSyntax: block.Terminator?.Syntax);
        }

        if (block.Terminator is Terminator.Return returnTerminator)
            CheckReturn(returnTerminator.Syntax, assignedFields);
    }

    private void CheckOperand(Operand operand, ulong assignedFields, SyntaxNode? enclosingSyntax)
    {
        if (IsSelfReference(operand))
        {
            if ((assignedFields & _allFields) == _allFields)
                return;

            var syntax = operand.Syntax ?? enclosingSyntax;
            if (syntax is null)
                throw new InvalidOperationException("Mir uses self before init but without syntax!");

            _diagnosticBag.ReportError(new Diagnostic.SelfUsedBeforeInit(FieldSymbols(~assignedFields), syntax));
        }
        else
        {
            _ = operand switch
            {
                Operand.Copy copy => CheckReferencedField(copy.Place, assignedFields),
                Operand.Ref @ref => CheckReferencedField(@ref.Place, assignedFields),
                Operand.Const or Operand.ConstEval or Operand.Error or Operand.Unreachable => new Void(),
            };
        }
    }

    private Void CheckReferencedField(Place place, ulong assignedFields)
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

    private void CheckReturn(SyntaxNode? syntax, ulong assignedFields)
    {
        if ((assignedFields & _allFields) == _allFields)
            return;

        _diagnosticBag.ReportError(new Diagnostic.InitMissingFields(_initFun,
            MissingFields: FieldSymbols(~assignedFields),
            ReturnSyntax: syntax));
    }
}