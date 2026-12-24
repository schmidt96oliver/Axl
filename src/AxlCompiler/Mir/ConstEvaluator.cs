using System.Diagnostics;
using AxlCompiler.Binding;
using AxlCompiler.Diagnostics;
using AxlCompiler.Mir.Interpreter;
using AxlCompiler.Symbols;

namespace AxlCompiler.Mir;

public sealed class ConstEvaluator
{
    private readonly Dictionary<ConstSymbol, ConstValue?> _values = [];
    private readonly Stack<ConstSymbol> _inProgress = [];
    private readonly MirProgram _program;
    private readonly Compilation _compilation;
    private readonly DiagnosticBag _diagnosticBag;

    private ConstEvaluator(MirProgram program, Compilation compilation, DiagnosticBag diagnosticBag)
    {
        _program = program;
        _compilation = compilation;
        _diagnosticBag = diagnosticBag;
    }
    
    public static bool EvaluateAll(MirProgram program, Compilation compilation, DiagnosticBag diagnosticBag)
    {
        var diagnosticCount = diagnosticBag.DiagnosticCount;
        
        var evaluator = new ConstEvaluator(program, compilation, diagnosticBag);
        foreach (var function in program.MirFunctions)
            evaluator.Evaluate(function);
        Validator.AssertValid(program, MirStage.ConstEvaluated);

        return diagnosticBag.DiagnosticCount == diagnosticCount;
    }

    private ConstValue? EvaluateConst(ConstSymbol symbol)
    {
        if (_values.TryGetValue(symbol, out var cachedValue))
            return cachedValue;

        if (_inProgress.Contains(symbol))
        {
            _diagnosticBag.ReportError(new Diagnostic.ConstEvaluationCycle(symbol, [
                symbol,
                .. _inProgress.TakeWhile(s => s != symbol).Reverse(),
                symbol
            ]));
            _values[symbol] = null;
            return null;
        }
        
        _inProgress.Push(symbol);

        var stderr = new MemoryStream();
        var miriContext = new MiriContext(_compilation.BaseLibrary.Unit, 
            StdIn: Stream.Null,
            StdOut: Stream.Null, 
            stderr,
            Fuel: 1000, 
            EvaluateConst);
        var result = Miri.Run(_program.GetMirFunction(symbol), _program, miriContext);
        
        // If result is cannot evaluate const, that means we have already reported an 
        // error, because we handed it null for a const.
        
        if (result is MiriResult.OutOfFuel)
            _diagnosticBag.ReportError(new Diagnostic.ConstEvaluationOutOfFuel(symbol));
        else if (result is MiriResult.Panicked)
            _diagnosticBag.ReportError(new Diagnostic.ConstEvaluationPanic(symbol, stderr.Utf8String()));
        else if (result is MiriResult.HeapAllocatedConst)
            _diagnosticBag.ReportError(new Diagnostic.ConstValueIsHeapAllocated(symbol));
        
        var value = result switch
        {
            MiriResult.Ok(var val) => val,
            MiriResult.CannotEvaluateConst or
                MiriResult.OutOfFuel or
                MiriResult.Panicked or
                MiriResult.HeapAllocatedConst => (ConstValue?)null
        };
        
        var popped = _inProgress.Pop();
        Debug.Assert(popped == symbol);

        _values[symbol] = value;
        return value;
    }
    
    
    private void Evaluate(MutMirFunction mirFunction)
    {
        foreach (var block in mirFunction.BasicBlocks)
        {
            for (var i = 0; i < block.Instructions.Count; i++)
                block.ReplaceAt(i, ReplaceInstruction(block.Instructions[i]));
            block.Terminator = block.Terminator is not null ? ReplaceTerminator(block.Terminator) : null;
        }
    }

    private Instruction ReplaceInstruction(Instruction original) => original switch
    {
        Instruction.Assign assign => new Instruction.Assign(assign.Target, (Operand.Owned)ReplaceOperand(assign.Value), assign.Syntax),
        Instruction.Call call => new Instruction.Call(call.Fun, call.Target, [.. call.Arguments.Select(ReplaceOperand)],
            call.Syntax),
        Instruction.Operator op => new Instruction.Operator(op.Kind, op.Target,
            [.. op.Arguments.Select(ReplaceOperand)], op.Syntax),
        Instruction.VmCall vmCall => new Instruction.VmCall(vmCall.Kind, vmCall.Target,
            [.. vmCall.Arguments.Select(ReplaceOperand)], vmCall.Syntax),
        Instruction.NewClass or Instruction.NewStruct => original,
        Instruction.OperatorWithOverflow op => new Instruction.OperatorWithOverflow(op.Kind, op.ResultTarget,
            op.OverflowTarget,
            ReplaceOperand(op.Left), ReplaceOperand(op.Right), op.Syntax),
        Instruction.PanicIf panic => new Instruction.PanicIf(ReplaceOperand(panic.Condition),
            ReplaceOperand(panic.Message), panic.Syntax),
        
        Instruction.Variant variant => new Instruction.Variant(variant.Target, 
            variant.VariantSymbol,
            (Operand.Owned)ReplaceOperand(variant.Payload),
            variant.Syntax),
    };

    private Terminator ReplaceTerminator(Terminator original) => original switch
    {
        Terminator.Branch branch => new Terminator.Branch(ReplaceOperand(branch.Condition),
            branch.True, branch.False, branch.Syntax),
        Terminator.SwitchEnum switchEnum => new Terminator.SwitchEnum(
            ReplaceOperand(switchEnum.Operand), switchEnum.JumpPairs, switchEnum.Syntax),
        Terminator.Goto or Terminator.Unreachable or
            Terminator.Return or Terminator.MissingReturn
            => original,
    };

    private Operand ReplaceOperand(Operand original)
    {
        if (original is not Operand.ConstEval constEval)
            return original;
        
        if (EvaluateConst(constEval.ConstSymbol) is not { } value)
            return new Operand.Error(_compilation.BaseLibrary.Error);
        
        return new Operand.Const(value, constEval.Type, constEval.Syntax);
    }
}