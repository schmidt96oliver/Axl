using System.Collections.Immutable;
using System.Globalization;
using System.Text;
using AxlCompiler.Binding;
using AxlCompiler.Symbols;
using AxlCompiler.Syntax.Tree;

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
        var localPadding = locals.Select(l => l.Print()).Max(l => l.Length) + Indent.Length + 2;
        var localLines = locals.OrderBy(l => l.Id.Value)
            .Select(l => $"{Indent}{l.Print()}:".PadRight(localPadding) + l.Type.Print());
        var parameters = function.Locals.Where(l => l.Kind is LocalKind.Parameter).Select(l => $"{l.Print()}: {l.Type.Print()}");
        
        return $"""
                fun {function.DisplayName}({string.Join(", ", parameters)})
                {string.Join('\n', localLines)}

                {string.Join("\n\n", function.BasicBlocks.Select(Print))}
                """;
    }

    public static string Print(this Place place)
        => place switch
        {
            Place.Local { Id: var id, Kind: var kind } => kind switch
            {
                LocalKind.Return => $"{id}[ret]",
                LocalKind.Parameter => $"{id}[{(place.Syntax as ParamSyntax)?.Name.Text.ToString() ?? "self"}]",
                LocalKind.Variable => $"{id}[{
                    (place.Syntax as VarDeclSyntax)?.Name.Text.ToString() ??
                    (place.Syntax as ForStmtSyntax)?.IterationVariableName.Text.ToString() ?? ""
                }]",
                _ => $"{id}",
            },
            Place.Field { Receiver: var receiver, FieldSymbol: var field } => $"{receiver.Print()}.{field.Name}",
            Place.Deref { Reference: var reference } => $"(deref {reference.Print()})",
            Place.Discard => "_",
            Place.Error => "???",
        };

    public static string Print(this TypeSymbol type) => type is RefTypeSymbol refType
        ? $"ref {refType.Inner.Print()}"
        : type.FullInternalName;

    public static string Print(this Operand operand)
        => operand switch
        {
            Operand.Copy { Place: var place } => $"copy {place.Print()}",
            Operand.Ref { Place: var place } => $"ref {place.Print()}",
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

    public static string Print(this Instruction instruction)
        => instruction switch
        {
            Instruction.Assign assign => $"{assign.Target.Print()} = {assign.Value.Print()}",
            Instruction.Call call => $"{call.Target.Print()} = call {
                call.Fun.FullInternalName}({ string.Join(", ", call.Arguments.Select(Print)) })",
            Instruction.Operator intrinsic => $"{intrinsic.Target.Print()} = intrinsic {
                intrinsic.Kind}({string.Join(", ", intrinsic.Arguments.Select(Print))})",
            Instruction.VmCall vmCall => $"{vmCall.Target.Print()} = vmcall {
                vmCall.Kind}({string.Join(", ", vmCall.Arguments.Select(Print))})",
            Instruction.StructInit structInit => $"{structInit.Target.Print()} = struct {structInit.Struct.FullName}({ string.Join(", ", structInit.FieldValues.Select(
                fieldInit => $"{fieldInit.Key.Name} = {fieldInit.Value.Print()}")) })",
            Instruction.ClassInit classInit => $"{classInit.Target.Print()} = class {classInit.Class.FullName}({ string.Join(", ", classInit.FieldValues.Select(
                fieldInit => $"{fieldInit.Key.Name} = {fieldInit.Value.Print()}")) })",
            Instruction.Allocate allocate => $"{allocate.Target.Print()} = allocate {allocate.Class.FullName}",
        };

    public static string Print(this Terminator terminator)
        => terminator switch
        {
            Terminator.Branch branch => $"branch {branch.Condition.Print()} - True: {branch.True.Id} False: {branch.False.Id}",
            Terminator.Goto @goto => $"goto {@goto.Block.Id}",
            Terminator.Return => "return",
            Terminator.MissingReturn => "missing return",
            Terminator.Unreachable => "unreachable",
        };

    public static string Print(this MutBasicBlock basicBlock)
    {
        var debugLabel = basicBlock.DebugLabel.Length > 0 ? $"// {basicBlock.DebugLabel}" : "";
        return basicBlock.Instructions.Count > 0
            ? $"""
               {Indent}{basicBlock.Id}: {debugLabel}
               {string.Join('\n', basicBlock.Instructions.Select(i => $"{Indent}{Indent}" + i.Print()))}
               {Indent}{Indent}{basicBlock.Terminator?.Print() ?? "missing terminator"}
               """
            : $"""
               {Indent}{basicBlock.Id}: {debugLabel}
               {Indent}{Indent}{basicBlock.Terminator?.Print() ?? "missing terminator"}
               """;
    }
}