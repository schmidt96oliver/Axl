using AxlCompiler.Symbols;

namespace AxlCompiler.Mir;

public sealed class MirProgram(MutMirFunction entry, Dictionary<BodyOwner, MutMirFunction> mirFunctionsByInstance)
{
    public MutMirFunction Entry { get; } = entry;
    public IReadOnlyCollection<MutMirFunction> MirFunctions { get; } = mirFunctionsByInstance.Values;

    public MutMirFunction GetMirFunction(BodyOwner instance)
        => mirFunctionsByInstance[instance];

    public void RemoveUnusedFunctions()
    {
        var used = new HashSet<BodyOwner>();
        Collect(null, Entry);

        var unused = mirFunctionsByInstance
            .Where(kvp => kvp.Value != Entry && !used.Contains(kvp.Key))
            .Select(kvp => kvp.Key)
            .ToList();
        foreach (var fun in unused)
            mirFunctionsByInstance.Remove(fun);

        return;

        void Collect(BodyOwner? instance, MutMirFunction function)
        {
            if (instance is not null)
                used.Add(instance.Value);
            
            foreach (var block in function.BasicBlocks)
            {
                foreach (var call in block.Instructions)
                {
                    if (call is Instruction.Call { Fun: var fun } && used.Add(fun))
                        Collect(fun, mirFunctionsByInstance[fun]);
                    foreach (var constEval in call.Operands.OfType<Operand.ConstEval>())
                    {
                        if (used.Add(constEval.ConstSymbol))
                            Collect(constEval.ConstSymbol, mirFunctionsByInstance[constEval.ConstSymbol]);
                    }
                }

                if (block.Terminator is Terminator.Branch { Condition: Operand.ConstEval constEval1 }
                    && used.Add(constEval1.ConstSymbol))
                {
                    Collect(constEval1.ConstSymbol, mirFunctionsByInstance[constEval1.ConstSymbol]);
                }
            }
        }
    }
}