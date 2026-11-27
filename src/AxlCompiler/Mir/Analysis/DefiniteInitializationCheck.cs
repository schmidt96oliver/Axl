using System.Text;
using AxlCompiler.Diagnostics;
using AxlCompiler.Symbols;

namespace AxlCompiler.Mir.Analysis;

public sealed class DefiniteInitializationCheck
{
    private readonly MutMirFunction _fun;
    private readonly DiagnosticBag _diagnosticBag;
    private readonly List<FieldSymbol> _fields;
    private readonly Dictionary<BasicBlockId, ulong> _inSets;

    
    public static string Check(TypeSymbol type, MutMirFunction fun, DiagnosticBag bag)
    {
        var checker = new DefiniteInitializationCheck(type, fun, bag);
        checker.CalculateInSets();

        var str = new StringBuilder();
        foreach (var (block, inSet) in checker._inSets)
        {
            var fieldTexts = string.Join(", ", checker._fields
                .Where((_, i) => (inSet & (1uL << i)) != 0)
                .Select((f, _) => f.Name));
            str.AppendLine($"{block}: {fieldTexts}");
        }

        return str.ToString();
    }
    
    
    private DefiniteInitializationCheck(TypeSymbol type, MutMirFunction fun, DiagnosticBag diagnosticBag)
    {
        _fun = fun;
        _diagnosticBag = diagnosticBag;

        _fields = [.. type.AllMembers.OfType<FieldSymbol>()];
        Guard.MustBe(_fields.Count <= 64, "Can only check up to 64 fields.");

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
            var block = _fun.GetBasicBlock(blockId);
            var outSet = _inSets[blockId] | AssignedFieldsFor(block);

            _ = block.Terminator switch
            {
                Terminator.Branch branch => Visit2(branch.True.Id, branch.False.Id, outSet),
                Terminator.Goto @goto => Visit1(@goto.Block.Id, outSet),

                Terminator.MissingReturn
                    or Terminator.Return
                    or Terminator.Unreachable 
                    or null => new Void(),
            };
        }

        return;

        Void Visit1(BasicBlockId blockId, ulong incoming)
        {
            var inSet = _inSets[blockId];
            var newInSet = inSet & incoming;
            if (inSet != newInSet)
            {
                _inSets[blockId] = newInSet; 
                worklist.Enqueue(blockId);
            }

            return new Void();
        }

        Void Visit2(BasicBlockId block1Id, BasicBlockId block2Id, ulong incoming)
        {
            Visit1(block1Id, incoming);
            Visit1(block2Id, incoming);
            return new Void();
        }
    }

    private ulong AssignedFieldsFor(MutBasicBlock block)
    {
        var fields = 0uL;

        foreach (var instruction in block.Instructions)
        {
            if (AssignedFieldFor(instruction) is { } field)
                fields |= (1uL << _fields.IndexOf(field));
        }

        return fields;
    }

    private FieldSymbol? AssignedFieldFor(Instruction instruction)
    {
        var target = instruction.Target;
        if (target is not Place.Field { Receiver: var receiver, FieldSymbol: var field })
            return null;

        if (receiver is Place.Local local && local == _fun.ParameterPlaces[0])
            return field;
        if (receiver is Place.Deref { Reference: Place.Local derefLocal } && derefLocal == _fun.ParameterPlaces[0])
            return field;

        return null;
    }
}