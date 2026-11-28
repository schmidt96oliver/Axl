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
            Place.Field { Receiver: var receiver, FieldSymbol: var field } => $"{receiver.Print(function)}.{field.Name}",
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
            Operand.Const { Value: var constValue } => $"const { PrintConstValue(constValue) }",
            Operand.ConstEval { ConstSymbol: var constSymbol } => $"consteval {constSymbol.FullName}",
            
            Operand.Unreachable => "unreachable",
            Operand.Error => "???",
        };

    private static string PrintConstValue(ConstValue value) => value switch
    {
        ConstStructValue structValue => PrintConstStruct(structValue),
        ConstUnsafeMutBufferU8Value s => PrintConstBuffer(s),
            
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
        return $"struct {structValue.Struct.FullName}({string.Join(", ", fields)})";
    }

    private static string PrintConstBuffer(ConstUnsafeMutBufferU8Value buffer) 
        => "[" + string.Join(", ", buffer.Array) + "]";

    private static string Print(this Instruction instruction, MutMirFunction function)
        => instruction switch
        {
            Instruction.Assign assign => $"{assign.Target.Print(function)} = {assign.Value.Print(function)}",
            Instruction.Call call => $"{call.Target.Print(function)} = call {
                call.Fun.FullInternalName}({ string.Join(", ", call.Arguments.Select(a => a.Print(function))) })",
            Instruction.Operator intrinsic => $"{intrinsic.Target.Print(function)} = intrinsic {
                intrinsic.Kind}({string.Join(", ", intrinsic.Arguments.Select(a => a.Print(function)))})",
            Instruction.VmCall vmCall => $"{vmCall.Target.Print(function)} = vmcall {
                vmCall.Kind}({string.Join(", ", vmCall.Arguments.Select(a => a.Print(function)))})",
            Instruction.StructInit structInit => $"{structInit.Target.Print(function)} = struct {structInit.Struct.FullName}({ string.Join(", ", structInit.FieldValues.Select(
                fieldInit => $"{fieldInit.Key.Name} = {fieldInit.Value.Print(function)}")) })",
            Instruction.ClassInit classInit => $"{classInit.Target.Print(function)} = class {classInit.Class.FullName}({ string.Join(", ", classInit.FieldValues.Select(
                fieldInit => $"{fieldInit.Key.Name} = {fieldInit.Value.Print(function)}")) })",
            Instruction.Allocate allocate => $"{allocate.Target.Print(function)} = allocate {allocate.Class.FullName}",
        };

    private static string Print(this Terminator terminator, MutMirFunction function)
        => terminator switch
        {
            Terminator.Branch branch => $"branch {branch.Condition.Print(function)} - True: {branch.True.Id} False: {branch.False.Id}",
            Terminator.Goto @goto => $"goto {@goto.Block.Id}",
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