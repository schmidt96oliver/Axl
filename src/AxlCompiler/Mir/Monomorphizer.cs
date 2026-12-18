using System.Collections.Immutable;
using System.Diagnostics;
using AxlCompiler.Diagnostics;
using AxlCompiler.Symbols;

namespace AxlCompiler.Mir;

public class Monomorphizer
{
    private sealed record Instance(
        MutMirFunction Function,
        TypeMap Map,
        Dictionary<LocalDef, LocalDef> LocalDefMap,
        Dictionary<MutBasicBlock, MutBasicBlock> BlockMap);
    
    private readonly DiagnosticBag _diagnosticBag;
    private readonly Queue<BodyOwner> _worklist = [];
    private readonly Dictionary<BodyOwner, MutMirFunction> _instantiatedMirFuns = [];
    private readonly Func<BodyOwner, MutMirFunction> _lowerDefinition;


    private Monomorphizer(Func<BodyOwner, MutMirFunction> lowerDefinition, DiagnosticBag diagnosticBag)
    {
        _lowerDefinition = lowerDefinition;
        _diagnosticBag = diagnosticBag;
    }

    /// <summary>
    /// Instantiates every seen concrete fun and type symbols. Starts at entry.
    /// <paramref name="lowerBodyDefinition"/> lowers each definition fun symbol and is expected to cache its result.
    /// Return <c>null</c>, if monomorphization failed and reports it error into <paramref name="diagnosticBag"/>.
    /// </summary>
    public static MirProgram? TryMonomorphize(FunSymbol entry,
        Func<BodyOwner, MutMirFunction> lowerBodyDefinition,
        DiagnosticBag diagnosticBag)
    {
        Guard.MustBe(entry.IsConcrete, "Cannot monomorphize generic, unspecialized funs.");

        var monomorphizer = new Monomorphizer(lowerBodyDefinition, diagnosticBag);
        monomorphizer._worklist.Enqueue(entry);

        while (monomorphizer._worklist.Count > 0)
        {
            var instance = monomorphizer._worklist.Dequeue();
            if (!monomorphizer.Instantiate(instance))
                return null;
        }

        var program = new MirProgram(entry, monomorphizer._instantiatedMirFuns);
        Validator.AssertValid(program, MirStage.Monomorphized);
        return program;
    }

    private void AddToWorklist(BodyOwner instance)
    {
        Debug.Assert(instance.Symbol.IsConcrete, "Generic fun symbol enqueued for monomorphization.");
        if (_instantiatedMirFuns.ContainsKey(instance) || _worklist.Contains(instance))
            return;
        _worklist.Enqueue(instance);
    }

    private bool Instantiate(BodyOwner owner)
    {
        Debug.Assert(owner.Symbol.IsConcrete, "Generic fun symbol enqueued for monomorphization.");
        if (owner is FunSymbol fun && !CheckTypeArgumentDepth(fun))
            return false;

        // If the fun and its owners have no type parameters, we don't need to instantiate it.
        // But just to test the monomorphizer, we do it anyway and bugs
        // will appear in any corpus test.

        if (_instantiatedMirFuns.ContainsKey(owner))
            return true;

        var originalMirFun = _lowerDefinition(owner);
        var typeMap = TypeMap.For(owner.Symbol, strict: true);

        // We instantiate locals and by keeping the order, we can build a map
        var instantiatedLocals = originalMirFun.Locals
            .Select(l => l.WithType(l.Type.Substitute(typeMap)))
            .ToImmutableArray();
        var localMap = Enumerable.Range(0, instantiatedLocals.Length)
            .ToDictionary(keySelector: i => originalMirFun.Locals[i],
                elementSelector: i => instantiatedLocals[i]);

        var instantiatedMirFun = new MutMirFunction(MirFacts.MirFunName(owner), instantiatedLocals);
        
        var instantiatedBlocks = originalMirFun.BasicBlocks.ToDictionary(b => b,
            original => original == originalMirFun.Entry ? instantiatedMirFun.Entry :
                instantiatedMirFun.AddBasicBlock(original.DebugLabel));
        
        var instance = new Instance(instantiatedMirFun, typeMap, localMap, instantiatedBlocks);
        _instantiatedMirFuns[owner] = instantiatedMirFun;

        foreach (var originalBlock in originalMirFun.BasicBlocks)
            InstantiateBlock(originalBlock, instance);
        return true;
    }

    private bool CheckTypeArgumentDepth(FunSymbol fun)
        => fun.TypeArguments.All(arg => CheckTypeArgumentDepth(fun, arg, 0));

    private bool CheckTypeArgumentDepth(FunSymbol fun, TypeSymbol type, int depth)
    {
        const int depthLimit = 128;
        if (depth > depthLimit)
        {
            _diagnosticBag.ReportError(new Diagnostic.InfiniteInstantiation(fun));
            return false;
        }

        return type.TypeArguments.All(arg => CheckTypeArgumentDepth(fun, arg, depth + 1));
    }


    private MutBasicBlock InstantiateBlock(MutBasicBlock original, Instance instance)
    {
        var block = instance.BlockMap[original];
        Debug.Assert(block.Instructions.Count == 0);
        
        foreach (var originalInstruction in original.Instructions)
            block.Add(InstantiateInstruction(originalInstruction, instance));

        block.Terminator = original.Terminator is { }
            ? InstantiateTerminator(original.Terminator, instance)
            : null;
        return block;
    }

    private Instruction InstantiateInstruction(Instruction original, Instance instance)
        => original switch
        {
            Instruction.Assign originalAssign => new Instruction.Assign(
                InstantiatePlace(originalAssign.Target, instance),
                InstantiateOperand(originalAssign.Value, instance),
                originalAssign.Syntax),

            Instruction.Operator originalOperator => new Instruction.Operator(
                originalOperator.Kind,
                InstantiatePlace(originalOperator.Target, instance),
                [.. originalOperator.Arguments.Select(arg => InstantiateOperand(arg, instance))],
                originalOperator.Syntax),
            
            Instruction.OperatorWithOverflow originalOp => new Instruction.OperatorWithOverflow(
                originalOp.Kind,
                InstantiatePlace(originalOp.ResultTarget, instance),
                InstantiatePlace(originalOp.OverflowTarget, instance),
                InstantiateOperand(originalOp.Left, instance),
                InstantiateOperand(originalOp.Right, instance),
                originalOp.Syntax),

            Instruction.Call originalCall => InstantiateCall(originalCall, instance),

            Instruction.NewStruct originalNewStruct => new Instruction.NewStruct(
                InstantiatePlace(originalNewStruct.Target, instance),
                originalNewStruct.Struct.Substitute(instance.Map),
                originalNewStruct.Syntax),
            
            Instruction.NewClass originalNewClass => new Instruction.NewClass(
                InstantiatePlace(originalNewClass.Target, instance),
                originalNewClass.Class.Substitute(instance.Map),
                originalNewClass.Syntax),
            
            Instruction.NewBox originalNewBox => new Instruction.NewBox(
                InstantiatePlace(originalNewBox.Target, instance),
                originalNewBox.Struct.Substitute(instance.Map),
                originalNewBox.Syntax),

            Instruction.VmCall originalVmCall => new Instruction.VmCall(
                originalVmCall.Kind,
                InstantiatePlace(originalVmCall.Target, instance),
                [.. originalVmCall.Arguments.Select(arg => InstantiateOperand(arg, instance))],
                originalVmCall.Syntax),
            
            Instruction.PanicIf originalPanic => new Instruction.PanicIf(
                InstantiateOperand(originalPanic.Condition, instance),
                InstantiateOperand(originalPanic.Message, instance),
                originalPanic.Syntax),
            
            Instruction.Variant originalVariant => new Instruction.Variant(
                InstantiatePlace(originalVariant.Target, instance),
                originalVariant.VariantSymbol.Substitute(instance.Map),
                InstantiateOperand(originalVariant.Payload, instance),
                originalVariant.Syntax),
        };

    private Instruction.Call InstantiateCall(Instruction.Call original, Instance instance)
    {
        var substitutedFun = original.Fun.Substitute(instance.Map);
        Debug.Assert(substitutedFun.IsConcrete, "After substitution, funs must be concrete.");

        AddToWorklist(substitutedFun);

        return new Instruction.Call(substitutedFun,
            InstantiatePlace(original.Target, instance),
            [.. original.Arguments.Select(arg => InstantiateOperand(arg, instance))],
            original.Syntax);
    }

    private Place InstantiatePlace(Place original, Instance instance) => original switch
    {
        Place.Local originalLocal => InstantiateLocal(originalLocal, instance),

        Place.Field originalField => InstantiateField(originalField, instance),

        Place.Deref originalDeref => new Place.Deref(
            InstantiatePlace(originalDeref.Reference, instance),
            originalDeref.Syntax),
        
        Place.Payload originalPayload => new Place.Payload(
            InstantiatePlace(originalPayload.Subject, instance),
            originalPayload.AsVariant.Substitute(instance.Map),
            originalPayload.Syntax),

        Place.Discard => original,
        Place.Error => throw new UnreachableException("Cannot monomorphize errors."),
    };

    private Place.Local InstantiateLocal(Place.Local original, Instance instance)
    {
        var instantiatedDef = instance.LocalDefMap[original.Def];
        return new Place.Local(instantiatedDef, original.Syntax);
    }

    private Place.Field InstantiateField(Place.Field original, Instance instance)
    {
        var specializedField = original.FieldSymbol.Substitute(instance.Map);
        var instantiatedReceiver = InstantiatePlace(original.Receiver, instance);
        return new Place.Field(instantiatedReceiver, specializedField, original.Syntax);
    }

    private Operand InstantiateOperand(Operand original, Instance instance)
        => original switch
        {
            Operand.Const originalConst => new Operand.Const(
                originalConst.Value,
                originalConst.Type.Substitute(instance.Map),
                originalConst.Syntax),

            Operand.ConstEval originalConstExpr => InstantiateConstExpr(originalConstExpr, instance.Map),

            Operand.Copy originalCopy => new Operand.Copy(InstantiatePlace(originalCopy.Place, instance)),

            Operand.Ref originalRef => new Operand.Ref(InstantiatePlace(originalRef.Place, instance)),
            
            Operand.Unreachable => original,
            Operand.Error => throw new UnreachableException("Errors cannot be monomorphized."),
        };

    private Operand InstantiateConstExpr(Operand.ConstEval original, TypeMap map)
    {
        var substitutedConstSymbol = original.ConstSymbol.Substitute(map);
        AddToWorklist(substitutedConstSymbol);

        return new Operand.ConstEval(substitutedConstSymbol, original.Syntax);
    }

    private Terminator InstantiateTerminator(Terminator original, Instance instance)
        => original switch
        {
            Terminator.Branch originalBranch => new Terminator.Branch(
                InstantiateOperand(originalBranch.Condition, instance),
                instance.BlockMap[originalBranch.True],
                instance.BlockMap[originalBranch.False],
                originalBranch.Syntax),

            Terminator.Goto originalGoto => new Terminator.Goto(
                instance.BlockMap[originalGoto.Block],
                originalGoto.Syntax),

            Terminator.SwitchEnum originalSwitchEnum => new Terminator.SwitchEnum(
                InstantiateOperand(originalSwitchEnum.Operand, instance),
                [
                    .. originalSwitchEnum.JumpPairs.Select(pair =>
                        (pair.Item1.Substitute(instance.Map), instance.BlockMap[pair.Item2]))
                ],
                originalSwitchEnum.Syntax),

            // Note: missing return might still be in, because definite return only
            //       rejects _reachable_ missing returns. Janitor might run thereafter.
            //       So be resilient here.
            Terminator.Return or Terminator.Unreachable or Terminator.MissingReturn => original,
        };
}