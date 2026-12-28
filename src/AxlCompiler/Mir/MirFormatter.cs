using System.Collections.Immutable;
using System.Globalization;
using System.Text;
using AxlCompiler.Binding;
using AxlCompiler.Mir.Analysis;
using AxlCompiler.Symbols;

namespace AxlCompiler.Mir;

[Flags]
public enum FormattingOptions
{
    None = 1 << 0,
    PrintLiveness = 1 << 1,
}

public class MirFormatter
{
    private const string Indent = "  ";
    
    private readonly MutMirFunction _function;
    private readonly FormattingOptions _options;
    private readonly Dictionary<LocalDef, int> _localIds;
    private readonly Dictionary<MutBasicBlock, int> _blockIds;

    private LivenessAnalysis? _livenessAnalysis;
    
    public MirFormatter(MutMirFunction function, FormattingOptions options = FormattingOptions.None)
    {
        _function = function;
        _options = options;
        _localIds = function.Locals.Distinct().Index().ToDictionary(pair => pair.Item, pair => pair.Index);
        
        // The entry block might not be the first block, since the
        // property is unordered, but we want it as bb0.
        // Distinct, because we want to format if the mir has errors (validator
        // calls this formatter). This way, only one duplicated block gets
        // an id, the other gets none. Otherwise, ToDictionary would throw.
        _blockIds = OrderBlocks().Distinct().Index().ToDictionary(pair => pair.Item, pair => pair.Index);
        return;
        
        IEnumerable<MutBasicBlock> OrderBlocks()
            => [function.Entry, .. function.BasicBlocks.Except([function.Entry])];
    }

    /// <summary>
    /// The id this formatter assigned to <paramref name="local"/>
    /// or <c>-1</c> if it is not part of the function.
    /// </summary>
    private int LocalId(LocalDef local)
        => _localIds.GetValueOrDefault(local, -1);

    
    /// <summary>
    /// The id this formatter assigned to <paramref name="block"/>
    /// or <c>-1</c> if it is not part of the function.
    /// </summary>
    private int BlockId(MutBasicBlock block)
        => _blockIds.GetValueOrDefault(block, -1);

    public static string Format(MirProgram program, FormattingOptions options = FormattingOptions.None) =>
        string.Join("\n\n", program.MirFunctions
            .OrderBy(f => f.DisplayName.StartsWith("Base"))
            .ThenBy(f => f.DisplayName, StringComparer.InvariantCulture)
            .Select(f => Format(f, options)));

    public static string Format(MutMirFunction function, FormattingOptions options = FormattingOptions.None)
        => new MirFormatter(function, options).FormatFunction();

    public string FormatFunction()
    {
        var locals = _function.Locals.Where(l => l.Kind is not LocalKind.Parameter).ToImmutableArray();
        var localPadding = locals.Length > 0 ? locals.Select(FormatLocalName).Max(l => l.Length) : 1;
        var localLines = locals.Select(l => $"{Indent}{FormatLocal(l, localPadding)}");
        var parameters = _function.Locals.Where(l => l.Kind is LocalKind.Parameter).Select(FormatLocal);

        return $"""
                fun {_function.DisplayName}({string.Join(", ", parameters)})
                {string.Join('\n', localLines)}

                {string.Join("\n\n", _function.BasicBlocks.Select(FormatBlock))}
                """;

        string FormatLocal(LocalDef def, int padding = 0) => def.ParameterMode switch
            {
                ParameterLocalMode.Mut => "mut ",
                ParameterLocalMode.Owned => "owned ",
                _ => ""
            } + $"{FormatLocalName(def).PadRight(padding)}: {FormatType(def.Type)}";
    }
    
    private string FormatBlock(MutBasicBlock basicBlock)
    {
        var debugLabel = basicBlock.DebugLabel.Length > 0 ? $"// {basicBlock.DebugLabel}" : "";
        var instructions = basicBlock.Instructions
            .Select(i => $"{Indent}{Indent}" + FormatInstruction(i))
            .ToArray();
        if ((_options & FormattingOptions.PrintLiveness) != 0 && instructions.Length > 0)
        {
            _livenessAnalysis ??= LivenessAnalysis.Of(_function);
            var maxLength = instructions.Max(i => i.Length);

            for (var i = 0; i < instructions.Length; i++)
            {
                var valueLiveAfter = string.Join(", ", _function.Locals
                    // ReSharper disable once AccessToModifiedClosure
                    .Where(l => _livenessAnalysis.IsValueLiveAfter(l, basicBlock, i))
                    .Select(FormatLocalName));
                var extraBindings = string.Join(", ", _function.Locals
                    // ReSharper disable once AccessToModifiedClosure
                    .Where(l => _livenessAnalysis.IsBindingLiveAfter(l, basicBlock, i) && !_livenessAnalysis.IsValueLiveAfter(l, basicBlock, i))
                    .Select(FormatLocalName));
                var livenessText = $"// values live after: {valueLiveAfter}";
                if (extraBindings.Length > 0)
                    livenessText += $" + as bindings {extraBindings}";
                instructions[i] = instructions[i].PadRight(maxLength + 2) + livenessText;
            }
        }
        
        return instructions.Length > 0
            ? $"""
               {Indent}{FormatBlockName(basicBlock)}: {debugLabel}
               {string.Join('\n', instructions)}
               {Indent}{Indent}{FormatTerminator(basicBlock.Terminator)}
               """
            : $"""
               {Indent}{FormatBlockName(basicBlock)}: {debugLabel}
               {Indent}{Indent}{FormatTerminator(basicBlock.Terminator)}
               """;
    }
    
    private string FormatInstruction(Instruction instruction) => instruction switch
    {
        Instruction.Assign assign => $"{FormatPlace(assign.Target)} = {FormatOperand(assign.Value)}",

        Instruction.Call call => $"{FormatPlace(call.Target)} = call {
            call.Fun.FullInternalName}({string.Join(", ", call.Arguments.Select(FormatOperand))})",

        Instruction.Variant variant =>
            $"{FormatPlace(variant.Target)} = variant {variant.VariantSymbol.FullName}({
                FormatOperand(variant.Payload)
            })",

        Instruction.Operator op => $"{FormatPlace(op.Target)} = op {
            op.Kind}({string.Join(", ", op.Arguments.Select(FormatOperand))})",

        Instruction.OperatorWithOverflow op =>
            $"{FormatPlace(op.ResultTarget)}, {FormatPlace(op.OverflowTarget)} = op {
                op.Kind}({FormatOperand(op.Left)}, {FormatOperand(op.Right)})",

        Instruction.VmCall vmCall => $"{FormatPlace(vmCall.Target)} = vmcall {
            vmCall.Kind}({string.Join(", ", vmCall.Arguments.Select(FormatOperand))})",

        Instruction.NewClass newClass => $"{FormatPlace(newClass.Target)} = newclass {newClass.Class.FullName}",
        Instruction.NewStruct newStruct => $"{FormatPlace(newStruct.Target)} = newstruct {newStruct.Struct.FullName}",

        Instruction.PanicIf panic => $"panicif {FormatOperand(panic.Condition)}, {FormatOperand(panic.Message)}",
    };

    private string FormatPlace(Place place)
        => place switch
        {
            Place.Local local => FormatLocalName(local.Def),
            Place.Field { Receiver: var receiver, FieldSymbol: var field } => $"{FormatPlace(receiver)}.{field.Name}",
            Place.Deref { Reference: var reference } => $"(deref {FormatPlace(reference)})",
            Place.Payload payload => $"(payload {FormatPlace(payload.Subject)} as {payload.AsVariant.Name})",
            Place.Discard => "_",
            Place.Error => "???",
        };
    
    private string FormatOperand(Operand operand)
        => operand switch
        {
            Operand.Copy { Place: var place } => $"copy {FormatPlace(place)}",
            Operand.Move { Place: var place } => $"move {FormatPlace(place)}",
            Operand.Borrow { Place: var place } => $"borrow {FormatPlace(place)}",
            Operand.Ref { Place: var place } => $"ref {FormatPlace(place)}",
            Operand.Const { Value: var constValue } => $"{FormatConstValue(constValue, operand.Type)}",
            Operand.ConstEval { ConstSymbol: var constSymbol } => $"consteval {constSymbol.FullName}",

            Operand.Unreachable => "unreachable",
            Operand.Error => "???",
        };
    
    private string FormatTerminator(Terminator? terminator)
        => terminator switch
        {
            Terminator.Branch branch =>
                $"branch {FormatOperand(branch.Condition)} -> [true: {FormatBlockName(branch.True)}, false: {FormatBlockName(branch.False)}]",
            Terminator.Goto @goto => $"goto {FormatBlockName(@goto.Block)}",
            Terminator.SwitchEnum switchEnum =>
                $"switchenum {FormatOperand(switchEnum.Operand)} -> [{ string.Join(", ", 
                    switchEnum.JumpPairs.Select(pair => $"{pair.Item1.Name}: {FormatBlockName(pair.Item2)}")) }]",
            Terminator.Return => "return",
            Terminator.MissingReturn => "missing return",
            Terminator.Unreachable => "unreachable",
            null => "missing terminator",
        };
    
    public string FormatLocalName(LocalDef local)
    {
        var id = LocalId(local);
        var idName = id >= 0 ? $"_{id}" : "_??";
        return local.Name is not null
            ? $"{idName}[{local.Name}]"
            : idName;
    }

    public string FormatBlockName(MutBasicBlock block)
    {
        var id = BlockId(block);
        return id >= 0 ? $"bb{id}" : "bb??";
    }
    
    private static string FormatType(TypeSymbol type) => type is RefTypeSymbol refType
        ? $"ref {FormatType(refType.Inner)}"
        : type.FullInternalName;

    
    private static string FormatConstValue(ConstValue value, TypeSymbol type) => value switch
    {
        ConstStructValue structValue => FormatConstStruct(structValue, type),
        ConstArrayValue array => FormatConstArray(array, type),
        ConstVariantValue variant => FormatConstVariant(variant),
        
        bool b => b ? "true" : "false",
        byte b => b.ToString(),
        double d => d.ToString(CultureInfo.InvariantCulture),
        float f => f.ToString(CultureInfo.InvariantCulture),
        int i => i.ToString(),
        long l => l.ToString(),
    };

    private static string FormatConstStruct(ConstStructValue structValue, TypeSymbol type)
    {
        if (type.Name is "String" && structValue.FieldValues.Values is [ConstArrayValue utf8Buffer])
        {
            return '"' + Encoding.UTF8.GetString(utf8Buffer.Values.Select(v => (byte)v!.Value.Value).ToArray()).Replace("\n", "\\n").Replace("\r", "\\r") + '"';
        }

        var fields = structValue.FieldValues.Select(f => $"{f.Key.Name} = {FormatConstValue(f.Value, f.Key.Type)}");
        return $"const struct {type.FullName}({string.Join(", ", fields)})";
    }

    private static string FormatConstVariant(ConstVariantValue variant)
        => $"{variant.Variant.FullName}({FormatConstValue(variant.Payload, variant.Variant.PayloadType)})";

    private static string FormatConstArray(ConstArrayValue array, TypeSymbol type)
    {
        return $"[{string.Join(", ", array.Values.Select(FormatItem))}]";

        string FormatItem(ConstValue? item) => item is { } constItem
            ? FormatConstValue(constItem, type.TypeArguments[0])
            : "?";
    }
}