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
            for (var i = 0; i < block.Instructions.Count; i++)
            {
                var instruction = block.Instructions[i];
                var replaced = RunInstruction(function, block, i, liveness);
                if (replaced != instruction)
                    block.ReplaceAt(i, replaced);
            }
        
        // Note: Terminator need not be visited, because they only ever borrow.
    }

    private Instruction RunInstruction(MutMirFunction function, MutBasicBlock block, int instructionIndex, LivenessAnalysis liveness)
    {
        var instruction = block.Instructions[instructionIndex];
        var usedLocals = UsedLocals(instruction);
        var operands = instruction.Operands.ToArray();
        
        foreach (var local in usedLocals)
        {
            if (local.Kind is LocalKind.Return) continue;
            if (!local.IsOwned) continue;
            if (IsBorrowed(local, instruction)) continue;
            if (liveness.IsValueLiveAfter(local, block, instructionIndex)) continue;

            var lastUse = operands.FindLastIndex(o => UsedLocals(o).Contains(local));
            if (lastUse < 0) continue;
            if (operands[lastUse] is not Operand.Copy copy) continue;
            if (copy.Place is not Place.Local localPlace || localPlace.Def != local)
                continue;
            
            decisionLog?.Log(this, function, format => 
                $"{format.FormatBlockName(block)}, {instructionIndex}: `copy {format.FormatLocalName(local)}` rewritten to `move {format.FormatLocalName(local)}`, because it is the last use.");
            operands[lastUse] = new Operand.Move(copy.Place);
        }
        
        return WithOperands(instruction, [.. operands]);
    }

    private static Instruction WithOperands(Instruction instruction, ImmutableArray<Operand> o) => instruction switch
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

    private bool IsBorrowed(LocalDef local, Instruction instruction)
    {
        // We cannot turn a copy into move, when the local is borrowed as well.
        // We must see a `ref` as borrow as well, since the callee can change it.
        // With something like `copy x, copy x`, it is still safe to turn the 
        // last copy into `move`.
        // Note that copy after move cannot happen, because the validator would
        // throw on that. On move after copy, copy is not the last use.
        return instruction.Operands.Any(o => o is Operand.Borrow borrow && borrow.Place.BaseLocal == local ||
                                             o is Operand.Ref @ref && @ref.Place.BaseLocal == local);
    }
    
    private LocalDef[] UsedLocals(Instruction instruction)
        => [.. instruction.Operands.SelectMany(UsedLocals).Distinct()];

    private IEnumerable<LocalDef> UsedLocals(Operand operand) => operand switch
    {
        Operand.Borrow borrow => borrow.Place.BaseLocal is { } local ? [local] : [],
        Operand.Copy copy => copy.Place.BaseLocal is { } local ? [local] : [],
        Operand.Move move => move.Place.BaseLocal is { } local ? [local] : [],
        Operand.Ref @ref => @ref.Place.BaseLocal is { } local ? [local] : [],
        Operand.Const or Operand.ConstEval or Operand.Error or Operand.Unreachable => [],
    };
}