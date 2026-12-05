using System.Collections.Immutable;
using System.Globalization;
using System.Text;
using AxlCompiler.Binding;
using AxlCompiler.Symbols;

namespace AxlCompiler.Mir;

public static class MirPrinter
{
    private const string Indent = "  ";

    public static string Print(this MirProgram program) =>
        string.Join("\n\n", program.MirFunctions
            .OrderBy(f => f.DisplayName.StartsWith("Base"))
            .ThenBy(f => f.DisplayName, StringComparer.InvariantCulture)
            .Select(f => f.Print()));

    public static string Print(this MutMirFunction function)
    {
        var locals = function.Locals.Where(l => l.Kind is not LocalKind.Parameter).ToImmutableArray();
        var localPadding = locals.Select(PrintLocalName).Max(l => l.Length);
        var localLines = locals.OrderBy(l => l.Id.Value)
            .Select(l => $"{Indent}{PrintLocal(l, localPadding)}");
        var parameters = function.Locals.Where(l => l.Kind is LocalKind.Parameter).Select(PrintLocal);

        return $"""
                fun {function.DisplayName}({string.Join(", ", parameters)})
                {string.Join('\n', localLines)}

                {string.Join("\n\n", function.BasicBlocks.Select(b => b.Print(function)))}
                """;

        string PrintLocalName(LocalDef def)
            => $"{def.Id}" + (def.Name is not null ? $"[{def.Name}]" : "");

        string PrintLocal(LocalDef def, int padding = 0)
            => $"{PrintLocalName(def).PadRight(padding)}: {def.Type.Print()}";
    }

    private static string Print(this Place place, MutMirFunction function)
        => place switch
        {
            Place.Local local => function.LocalDefAt(local.Id).Name is { } name ? $"{local.Id}[{name}]" : $"{local.Id}",
            Place.Field { Receiver: var receiver, FieldSymbol: var field } =>
                $"{receiver.Print(function)}.{field.Name}",
            Place.Deref { Reference: var reference } => $"(deref {reference.Print(function)})",
            Place.Discard => "_",
            Place.Error => "???",
        };

    private static string Print(this TypeSymbol type) => type is RefTypeSymbol refType
        ? $"ref {refType.Inner.Print()}"
        : type.FullInternalName;

    private static string Print(this Operand operand, MutMirFunction function)
        => operand switch
        {
            Operand.Copy { Place: var place } => $"copy {place.Print(function)}",
            Operand.Ref { Place: var place } => $"ref {place.Print(function)}",
            Operand.Const { Value: var constValue } => $"{PrintConstValue(constValue)}",
            Operand.ConstEval { ConstSymbol: var constSymbol } => $"consteval {constSymbol.FullName}",

            Operand.Unreachable => "unreachable",
            Operand.Error => "???",
        };

    private static string PrintConstValue(ConstValue value) => value switch
    {
        ConstStructValue structValue => PrintConstStruct(structValue),
        ConstUnsafeMutBufferU8Value s => PrintConstBuffer(s),
        ConstVariantValue variant => PrintConstVariant(variant),
        
        bool b => b ? "true" : "false",
        byte b => b.ToString(),
        double d => d.ToString(CultureInfo.InvariantCulture),
        float f => f.ToString(CultureInfo.InvariantCulture),
        int i => i.ToString(),
        long l => l.ToString(),
    };

    private static string PrintConstStruct(ConstStructValue structValue)
    {
        if (structValue.Struct.Name is "String" &&
            structValue.FieldValues.Values is [ConstUnsafeMutBufferU8Value utf8Buffer])
        {
            return '"' + Encoding.UTF8.GetString(utf8Buffer.Array).Replace("\n", "\\n").Replace("\r", "\\r") + '"';
        }

        var fields = structValue.FieldValues.Select(f => $"{f.Key.Name} = {PrintConstValue(f.Value)}");
        return $"const struct {structValue.Struct.FullName}({string.Join(", ", fields)})";
    }

    private static string PrintConstBuffer(ConstUnsafeMutBufferU8Value buffer)
        => "[" + string.Join(", ", buffer.Array) + "]";

    private static string PrintConstVariant(ConstVariantValue variant)
        => $"{variant.Variant.FullName}({PrintConstValue(variant.Payload)})";

    private static string Print(this Instruction instruction, MutMirFunction function)
        => instruction switch
        {
            Instruction.Assign assign => $"{assign.Target.Print(function)} = {assign.Value.Print(function)}",

            Instruction.Call call => $"{call.Target.Print(function)} = call {
                call.Fun.FullInternalName}({string.Join(", ", call.Arguments.Select(a => a.Print(function)))})",

            Instruction.Variant variant =>
                $"{variant.Target.Print(function)} = variant {variant.VariantSymbol.FullName}({
                    variant.Payload.Print(function)
                })",

            Instruction.Operator intrinsic => $"{intrinsic.Target.Print(function)} = op {
                intrinsic.Kind}({string.Join(", ", intrinsic.Arguments.Select(a => a.Print(function)))})",

            Instruction.OperatorWithOverflow op =>
                $"{op.ResultTarget.Print(function)}, {op.OverflowTarget.Print(function)} = op {
                    op.Kind}({op.Left.Print(function)}, {op.Right.Print(function)})",

            Instruction.VmCall vmCall => $"{vmCall.Target.Print(function)} = vmcall {
                vmCall.Kind}({string.Join(", ", vmCall.Arguments.Select(a => a.Print(function)))})",

            Instruction.NewClass newClass => $"{newClass.Target.Print(function)} = newclass {newClass.Class.FullName}",

            Instruction.PanicIf panic => $"panicif {panic.Condition.Print(function)}, {panic.Message.Print(function)}",
        };

    private static string Print(this Terminator terminator, MutMirFunction function)
        => terminator switch
        {
            Terminator.Branch branch =>
                $"branch {branch.Condition.Print(function)} -> [true: {branch.True.Id}, false: {branch.False.Id}]",
            Terminator.Goto @goto => $"goto {@goto.Block.Id}",
            Terminator.SwitchEnum switchEnum =>
                $"switchenum {switchEnum.Operand.Print(function)} -> [{ string.Join(", ", 
                    switchEnum.JumpPairs.Select(pair => $"{pair.Item1.Name}: {pair.Item2.Id}")) }]",
            Terminator.Return => "return",
            Terminator.MissingReturn => "missing return",
            Terminator.Unreachable => "unreachable",
        };

    private static string Print(this MutBasicBlock basicBlock, MutMirFunction function)
    {
        var debugLabel = basicBlock.DebugLabel.Length > 0 ? $"// {basicBlock.DebugLabel}" : "";
        return basicBlock.Instructions.Count > 0
            ? $"""
               {Indent}{basicBlock.Id}: {debugLabel}
               {string.Join('\n', basicBlock.Instructions.Select(i => $"{Indent}{Indent}" + i.Print(function)))}
               {Indent}{Indent}{basicBlock.Terminator?.Print(function) ?? "missing terminator"}
               """
            : $"""
               {Indent}{basicBlock.Id}: {debugLabel}
               {Indent}{Indent}{basicBlock.Terminator?.Print(function) ?? "missing terminator"}
               """;
    }
}