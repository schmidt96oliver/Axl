using System.Collections.Immutable;
using AxlCompiler.Mir;
using AxlCompiler.Mir.Analysis;

namespace AxlCompiler.Optimization;

/// <summary>
/// If the last use of a local is `copy`, it can be turned into a `move`,
/// which is more efficient especially for arrays.
/// </summary>
public sealed class LastCopyPass(MirProgram program, DecisionLog? decisionLog)
{
    public void Run()
    {
        foreach (var function in program.MirFunctions)
            RunFunction(function, LivenessAnalysis.Of(function));
        Validator.AssertValid(program, MirStage.BetweenOptimization);
    }

    private void RunFunction(MutMirFunction function, LivenessAnalysis liveness)
    {
        foreach (var block in function.BasicBlocks)
        {
            for (var i = 0; i < block.Instructions.Count; i++)
            {
                var instruction = block.Instructions[i];
                var replaced = RunInstruction(function, block, i, liveness);
                if (replaced != instruction)
                    block.ReplaceAt(i, replaced);
            }

            if (block.Terminator is { })
            {
                var replaced = RunTerminator(function, block, liveness);
                if (replaced != block.Terminator)
                    block.Terminator = replaced;
            }
        }
    }

    private Instruction RunInstruction(MutMirFunction function, MutBasicBlock block, int instructionIndex, LivenessAnalysis liveness)
    {
        var instruction = block.Instructions[instructionIndex];
        var replacedOperands = ReplaceOperands(instruction.Operands, function, block, instructionIndex, liveness);
        
        return WithOperands(instruction, replacedOperands);
    }

    private Terminator RunTerminator(MutMirFunction function, MutBasicBlock block, LivenessAnalysis liveness)
    {
        var terminator = block.Terminator!;
        var replacedOperands = ReplaceOperands(terminator.Operands, function, block, null, liveness);
        return WithOperands(terminator, replacedOperands);
    }

    private ImmutableArray<Operand> ReplaceOperands(ImmutableArray<Operand> operands, MutMirFunction function, MutBasicBlock block, int? instructionIndex, LivenessAnalysis liveness)
    {
        var usedLocals = operands.SelectMany(UsedLocals).Distinct().ToArray();
        var replacedOperands = operands.ToArray();
        
        foreach (var local in usedLocals)
        {
            if (local.Kind is LocalKind.Return) continue;
            if (!local.IsOwned) continue;
            if (IsBorrowed(local, operands)) continue;
            if (instructionIndex is { } && liveness.IsValueLiveAfter(local, block, instructionIndex.Value)) 
                continue;
            if (instructionIndex is null && liveness.IsLiveAfterTerminator(local, block))
                continue;

            var lastUse = operands.FindLastIndex(o => UsedLocals(o).Contains(local));
            if (lastUse < 0) continue;
            if (operands[lastUse] is not Operand.Copy copy) continue;
            if (copy.Place is not Place.Local localPlace || localPlace.Def != local)
                continue;

            decisionLog?.Log(this, function, format =>
                $"{format.FormatBlockName(block)}, {instructionIndex?.ToString() ?? "terminator"}: `copy {format.FormatLocalName(local)}` rewritten to `move {format.FormatLocalName(local)}`, because it is the last use.");
            replacedOperands[lastUse] = new Operand.Move(copy.Place);
        }

        return [.. replacedOperands];
    }

    private static Instruction WithOperands(Instruction instruction, ImmutableArray<Operand> o)
    {
        if (instruction.Operands.SequenceEqual(o)) return instruction;
        
        return instruction switch
        {
            Instruction.Assign x => new Instruction.Assign(x.Target, (Operand.Owned)o[0], x.Syntax),
            Instruction.Call x => new Instruction.Call(x.Fun, x.Target, o, x.Syntax),
            Instruction.VmCall x => new Instruction.VmCall(x.Kind, x.Target, o, x.Syntax),
            Instruction.Operator x => new Instruction.Operator(x.Kind, x.Target, o, x.Syntax),
            Instruction.OperatorWithOverflow x => new Instruction.OperatorWithOverflow(x.Kind, x.ResultTarget, x.OverflowTarget, o[0], o[1], x.Syntax),
            Instruction.PanicIf x => new Instruction.PanicIf(o[0], o[1], x.Syntax),
            Instruction.Variant x => new Instruction.Variant(x.Target, x.VariantSymbol, (Operand.Owned)o[0], x.Syntax),
            Instruction.NewClass or Instruction.NewStruct => instruction,
        };
    }

    private static Terminator WithOperands(Terminator terminator, ImmutableArray<Operand> o)
    {
        if (terminator.Operands.SequenceEqual(o)) return terminator;

        return terminator switch
        {
            Terminator.Branch branch => new Terminator.Branch(o[0], branch.True, branch.False, branch.Syntax),
            Terminator.SwitchEnum switchEnum => new Terminator.SwitchEnum(o[0], switchEnum.JumpPairs, switchEnum.Syntax),
            Terminator.MissingReturn => terminator,
            Terminator.Goto => terminator,
            Terminator.Return => terminator,
            Terminator.Unreachable => terminator,
        };
    }

    private bool IsBorrowed(LocalDef local, ImmutableArray<Operand> operands)
    {
        // We cannot turn a copy into move, when the local is borrowed as well.
        // We must see a `ref` as borrow as well, since the callee can change it.
        // With something like `copy x, copy x`, it is still safe to turn the 
        // last copy into `move`.
        // Note that copy after move cannot happen, because the validator would
        // throw on that. On move after copy, copy is not the last use.
        return operands.Any(o => o is Operand.Borrow borrow && borrow.Place.BaseLocal == local ||
                                             o is Operand.Ref @ref && @ref.Place.BaseLocal == local);
    }
    
    private IEnumerable<LocalDef> UsedLocals(Operand operand) => operand switch
    {
        Operand.Borrow borrow => borrow.Place.BaseLocal is { } local ? [local] : [],
        Operand.Copy copy => copy.Place.BaseLocal is { } local ? [local] : [],
        Operand.Move move => move.Place.BaseLocal is { } local ? [local] : [],
        Operand.Ref @ref => @ref.Place.BaseLocal is { } local ? [local] : [],
        Operand.Const or Operand.ConstEval or Operand.Error or Operand.Unreachable => [],
    };
}