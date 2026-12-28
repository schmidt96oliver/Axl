using System.Collections.Immutable;
using AxlCompiler.Mir;
using AxlCompiler.Mir.Analysis;
using AxlCompiler.Symbols;

namespace AxlCompiler.Optimization;

/// <summary>
/// <para>
/// Arrays are values and copy on write, so they benefit from moves and borrows wherever possible to
/// reduce copy counts.
/// </para>
/// <para>
/// This pass changes parameters to `owned` where appropriate and rewrites the caller to `copy`
/// instead of `borrow`. A later pass can then turn the last `copy` into a `move`, which brings
/// all the benefit. 
/// </para>
/// <para>
/// Since only the last `copy` will turn into a `move`, all we care about here is the last use
/// of a parameter: If it is a copy on all paths, we make the parameter owned and rewrite its
/// callers. Otherwise, it stays borrowed.
/// </para>
/// </summary>
public sealed class OwnershipPass(MirProgram program, DecisionLog? decisionLog)
{
    private enum LastUse
    {
        None,
        Copy,
        Other,
    }
    
    private sealed class LastUseAnalysis(LocalDef local, MutMirFunction function) 
        : ForwardDataflowAnalysis<LastUse>(function)
    {
        public static bool IsCopy(LocalDef local, MutMirFunction function)
        {
            var analysis = new LastUseAnalysis(local, function);
            analysis.Run();
            return analysis._isCopy == true;
        }
        
        
        /// <inheritdoc />
        protected override LastUse EntryState => LastUse.None;

        private bool? _isCopy = null;

        /// <inheritdoc />
        protected override LastUse TransferInstruction(Instruction instruction, LastUse state)
        {
            foreach (var operand in instruction.Operands)
                state = TransferOperand(operand, state);
            return state;
        }

        /// <inheritdoc />
        protected override LastUse TransferTerminator(Terminator terminator, LastUse state)
        { 
            foreach (var operand in terminator.Operands)
                state = TransferOperand(operand, state);
            return state;
        }

        private LastUse TransferOperand(Operand operand, LastUse state)
        {
            return operand switch
            {
                // Only a full copy counts as LastUse.Copy.
                Operand.Copy copy => IsWantedLocal(copy.Place)
                    ? LastUse.Copy
                    : IsWantedLocal(copy.Place.Root)
                        ? LastUse.Other
                        : state,

                Operand.Borrow { Place: var place } => IsWantedLocal(place.Root) ? LastUse.Other : state,
                Operand.Move { Place: var place } => IsWantedLocal(place.Root) ? LastUse.Other : state,

                Operand.Const or Operand.ConstEval or Operand.Error or Operand.Ref or Operand.Unreachable
                    => state,
            };

            
        }

        private bool IsWantedLocal(Place place) 
            => place is Place.Local { Def: var def } && def == local;

        protected override LastUse Join(LastUse a, LastUse b) => (a, b) switch
        {
            (LastUse.Copy, LastUse.Copy) => LastUse.Copy,
            (LastUse.None, LastUse.None) => LastUse.None,
            _ => LastUse.Other,
        };

        protected override bool AreEqual(LastUse a, LastUse b) => a == b;
        
        
        protected override void CheckInstruction(Instruction instruction, LastUse state)
        {
            // Nothing to check
        }

        protected override void CheckTerminator(Terminator terminator, LastUse state)
        {
            if (terminator is not Terminator.Return) return;
            if (state == LastUse.Copy && _isCopy is null)
                _isCopy = true;
            else if (state != LastUse.Copy) 
                _isCopy = false;
        }

       
    }

    
    public void Run()
    {
        var calledBy = CalledBy();

        while (true)
        {
            var changed = MakeParametersOwned();
            if (changed.Count == 0) break;

            foreach (var changedFunction in changed)
            foreach (var caller in calledBy[changedFunction])
                CopyIntoOwnedParameters(caller);
        }

        Validator.AssertValid(program, MirStage.BetweenOptimization);
    }

    private Dictionary<MutMirFunction, HashSet<MutMirFunction>> CalledBy()
    {
        var calledBy = program.MirFunctions.ToDictionary(f => f, _ => new HashSet<MutMirFunction>());
        foreach (var function in program.MirFunctions)
        foreach (var block in function.BasicBlocks)
        foreach (var call in block.Instructions.OfType<Instruction.Call>())
        {
            var callee = program.GetMirFunction(call.Fun);
            calledBy[callee].Add(function);
        }

        return calledBy;
    }
    
    /// <summary>
    /// Returns all functions where any parameter changed from borrowed to owned.
    /// </summary>
    private HashSet<MutMirFunction> MakeParametersOwned()
    {
        var changedFunctions = new HashSet<MutMirFunction>();
        foreach (var function in program.MirFunctions)
        foreach (var parameter in function.Parameters)
        {
            // Only borrowed parameters that contain arrays make sense to analyze.
            if (parameter.ParameterMode is not ParameterLocalMode.Borrowed) continue;
            if (!ContainsArray(parameter.Type, [])) continue;
            if (!LastUseAnalysis.IsCopy(parameter, function)) continue;
            
            parameter.MakeOwned();
            changedFunctions.Add(function);
            decisionLog?.Log(this, function, formatter => $"{formatter.FormatLocalName(parameter)} is owned, because its last use is copy in all paths.");
        }

        return changedFunctions;
    }

    /// <summary>
    /// Call sites: Rewrites `borrow` into `copy` where the corresponding parameter is owned.
    /// </summary>
    private void CopyIntoOwnedParameters(MutMirFunction function)
    {
        foreach (var block in function.BasicBlocks)
        {
            for (var i = 0; i < block.Instructions.Count; i++)
            {
                if (block.Instructions[i] is not Instruction.Call call) continue;

                var parameters = program.GetMirFunction(call.Fun).Parameters;
                var arguments = call.Arguments
                    .Zip(parameters, (arg, param) =>
                        arg is Operand.Borrow borrow && param.IsOwned
                            ? new Operand.Copy(borrow.Place)
                            : arg)
                    .ToImmutableArray();

                if (!arguments.SequenceEqual(call.Arguments))
                    block.ReplaceAt(i, new Instruction.Call(call.Fun, call.Target, arguments, call.Syntax));
            }
        }
    }

    private static bool ContainsArray(TypeSymbol type, HashSet<TypeSymbol> seen)
    {
        // Copying a class only copies the pointer, never the array itself.
        if (type.IsReferenceType || !seen.Add(type)) return false;
        
        var genericArray = type.Compilation.BaseLibrary.Array();
        if (type.OriginalDefinition == genericArray) return true;

        return type.DeclaredMembers.Any(m => m switch
        {
            FieldSymbol field => ContainsArray(field.Type, seen),
            VariantSymbol { HasPayload: true } variant => ContainsArray(variant.PayloadType, seen),
            _ => false
        });
    }
}