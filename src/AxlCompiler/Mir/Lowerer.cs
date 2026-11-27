using System.Collections.Frozen;
using System.Collections.Immutable;
using System.Diagnostics;
using AxlCompiler.Binding;
using AxlCompiler.Binding.BoundTree;
using AxlCompiler.Symbols;
using AxlCompiler.Syntax;

namespace AxlCompiler.Mir;

public class Lowerer
{
    private readonly MutMirFunction _mirFun;
    private readonly BaseLibrary _baseLibrary;

    private MutBasicBlock? _currentBlock;
    private readonly Dictionary<LocalSymbol, Place.Local> _locals = [];
    private readonly Stack<(MutBasicBlock Break, MutBasicBlock Continue)> _loopLabels = [];

    private TypeSymbol Unit => _baseLibrary.Unit;
    private TypeSymbol Never => _baseLibrary.Never;
    private TypeSymbol Error => _baseLibrary.Error;
    private TypeSymbol Bool => _baseLibrary.Bool;

    private ConstStructValue UnitValue
    {
        get
        {
            field ??= new ConstStructValue(Unit, []);
            return field;
        }
    }

    private Lowerer(BodyOwner body)
    {
        _baseLibrary = body.Compilation.BaseLibrary;
        _mirFun = body switch
        {
            FunSymbol fun => MakeMirFun(fun.Definition),
            ConstSymbol @const => MakeMirFun(@const.Definition),
        };

        _currentBlock = _mirFun.Entry;
    }

    public static MutMirFunction Lower(BodyOwner bodyOwner)
    {
        var lowerer = new Lowerer(bodyOwner);

        _ = bodyOwner switch
        {
            ConstSymbol @const => lowerer.LowerConst(@const.Definition),
            FunSymbol fun => lowerer.LowerFun(fun.Definition),
        };

        Janitor.Clean(lowerer._mirFun);
        return lowerer._mirFun;
    }

    private MutMirFunction MakeMirFun(FunDefinition fun)
    {
        var returnPlace = new Place.Local(new LocalId(0), LocalKind.Return,
            fun.IsReturnMut ? new RefTypeSymbol(fun.ReturnType) : fun.ReturnType);
        var nextLocal = 1;
        var paramPlaces = ImmutableArray.CreateBuilder<Place.Local>();
        foreach (var param in fun.SelfAndParameters)
        {
            var local = new Place.Local(new LocalId(nextLocal++),
                LocalKind.Parameter,
                param.IsMut
                    ? new RefTypeSymbol(param.Type)
                    : param.Type,
                param.DeclarationSyntax
            );
            _locals[param] = local;
            paramPlaces.Add(local);
        }

        return new MutMirFunction(MirFacts.MirFunName(fun.Identity), returnPlace, paramPlaces.DrainToImmutable());
    }

    private MutMirFunction MakeMirFun(ConstDefinition @const)
    {
        var returnPlace = new Place.Local(new LocalId(0), LocalKind.Return, @const.Type);
        return new MutMirFunction(MirFacts.MirFunName(@const.Identity), returnPlace, []);
    }

    private void Emit(Instruction instruction)
    {
        _currentBlock ??= _mirFun.AddBasicBlock();
        _currentBlock.Add(instruction);
    }

    private void Terminate(Terminator terminator)
    {
        _currentBlock ??= _mirFun.AddBasicBlock();
        _currentBlock.Terminator = terminator;
        _currentBlock = null;
    }

    private void Enter(MutBasicBlock block)
    {
        Debug.Assert(_currentBlock is null, "Current block must be terminated.");
        _currentBlock = block;
    }

    private Operand.Ref MakeRef(Place place, SyntaxNode? syntax = null)
        => new(place, syntax);


    private Void LowerFun(FunDefinition fun)
    {
        if (fun.Body is not BoundBlock body)
            throw new ArgumentException("Cannot lower funs without blocks.", nameof(fun));

        LowerStmt(body);

        if (_currentBlock is not null && _currentBlock.Terminator is null)
        {
            if (fun.ReturnType == Unit)
            {
                Emit(new Instruction.Assign(_mirFun.ReturnPlace,
                    new Operand.Const(UnitValue, Unit)));
                Terminate(new Terminator.Return());
            }
            else
                Terminate(new Terminator.MissingReturn());
        }

        return new Void();
    }

    private Void LowerConst(ConstDefinition @const)
    {
        LowerInto(@const.BoundValue, _mirFun.ReturnPlace);
        Terminate(new Terminator.Return());

        return new Void();
    }


    private void LowerStmt(BoundStmt stmt)
    {
        switch (stmt)
        {
            case BoundValue value:
                LowerInto(value, new Place.Discard(Error));
                break;

            case BoundIfStmt ifStmt:
                LowerIfStmt(ifStmt);
                break;

            case BoundVarDecl varDecl:
                LowerVarDecl(varDecl);
                break;

            case BoundWhile @while:
                LowerWhile(@while);
                break;

            case BoundFor @for:
                LowerFor(@for);
                break;

            default:
                throw new UnreachableException();
        }
    }

    private void LowerVarDecl(BoundVarDecl varDecl)
    {
        if (!_locals.TryGetValue(varDecl.Variable, out var local))
        {
            local = _mirFun.AddLocal(varDecl.Variable.Type, LocalKind.Variable, varDecl.Syntax);
            _locals[varDecl.Variable] = local;
        }

        if (varDecl.Variable.Type == Never)
        {
            // A variable will be created, because it might be accessed during lowering.
            // But since this never returns, we can safely assign to a discard and 
            // leave the variable uninitialized.
            LowerInto(varDecl.Initializer, new Place.Discard(Error));
        }
        else
            LowerInto(varDecl.Initializer, local);
    }

    private void LowerWhile(BoundWhile @while)
    {
        var conditionBlock = _mirFun.AddBasicBlock("while condition");
        var blockBlock = _mirFun.AddBasicBlock("while body");
        var joinBlock = _mirFun.AddBasicBlock("while join");

        Terminate(new Terminator.Goto(conditionBlock));

        Enter(conditionBlock);
        Terminate(new Terminator.Branch(LowerOperand(@while.Condition), True: blockBlock, False: joinBlock));

        Enter(blockBlock);

        _loopLabels.Push((Break: joinBlock, Continue: conditionBlock));
        LowerStmt(@while.Body);
        _loopLabels.Pop();

        Terminate(new Terminator.Goto(conditionBlock));
        Enter(joinBlock);
    }

    private void LowerFor(BoundFor @for)
    {
        // --- Header
        var iterator = LowerPlace(@for.Iterator);

        var iterationVar = _mirFun.AddLocal(@for.IterationVariable.Type, LocalKind.Variable, @for.Syntax);
        _locals[@for.IterationVariable] = iterationVar;

        var start = new Operand.Copy(new Place.Field(iterator, @for.StartField));
        Emit(new Instruction.Assign(iterationVar, start));

        // Copy the end into a temp, because it might change during the body.
        var endTemp = _mirFun.AddLocal(@for.EndField.Type, LocalKind.Temp);
        Emit(new Instruction.Assign(endTemp, new Operand.Copy(new Place.Field(iterator, @for.EndField))));

        var conditionBlock = _mirFun.AddBasicBlock("for condition");
        var iteratorBlock = _mirFun.AddBasicBlock("for iterator");
        var bodyBlock = _mirFun.AddBasicBlock("for body");
        var joinBlock = _mirFun.AddBasicBlock("for join");

        Terminate(new Terminator.Goto(conditionBlock));

        // --- Iterator
        Enter(iteratorBlock);
        Emit(new Instruction.Operator(OperatorKind.AddWrappedI32, Target: iterationVar,
            [new Operand.Copy(iterationVar), new Operand.Const(1, _baseLibrary.I32)]));
        Terminate(new Terminator.Goto(conditionBlock));

        // --- Condition
        Enter(conditionBlock);
        var cmp = _mirFun.AddLocal(Bool, LocalKind.Temp);
        Emit(new Instruction.Operator(OperatorKind.LessThanI32, Target: cmp,
            [new Operand.Copy(iterationVar), new Operand.Copy(endTemp)]));
        Terminate(new Terminator.Branch(new Operand.Copy(cmp), True: bodyBlock, False: joinBlock));

        // --- Body
        Enter(bodyBlock);
        _loopLabels.Push((Break: joinBlock, Continue: iteratorBlock));
        LowerStmt(@for.Body);
        _loopLabels.Pop();

        Terminate(new Terminator.Goto(iteratorBlock));

        // --- Join
        Enter(joinBlock);
    }

    private void LowerIfStmt(BoundIfStmt ifStmt)
    {
        var trueBlock = _mirFun.AddBasicBlock("if true");
        var joinBlock = _mirFun.AddBasicBlock("if join");
        var falseBlock = ifStmt.Else is not null ? _mirFun.AddBasicBlock("if false") : joinBlock;

        Terminate(new Terminator.Branch(
            LowerOperand(ifStmt.Condition),
            trueBlock,
            falseBlock,
            ifStmt.Syntax));

        Enter(trueBlock);
        LowerStmt(ifStmt.Then);
        Terminate(new Terminator.Goto(joinBlock));

        Enter(falseBlock);

        if (ifStmt.Else is not null)
        {
            LowerStmt(ifStmt.Else);
            Terminate(new Terminator.Goto(joinBlock));

            Enter(joinBlock);
        }
    }


    private Place LowerPlace(BoundValue value)
    {
        switch (value)
        {
            case BoundLocal variable:
            {
                Place place = _locals[variable.Local];

                // Anything that came in as a ref needs to be dereferenced.
                if (place.Type is RefTypeSymbol)
                    place = new Place.Deref(place);
                return place;
            }
            case BoundField field:
                return new Place.Field(LowerPlace(field.Receiver), field.Field, field.Syntax);
            case BoundCall { IsMutReturn: true } call:
                // Lower the call target into a temp with ref type
                // and hand over the deref.
                var refTemp = _mirFun.AddTemp(new RefTypeSymbol(call.Type));
                LowerCallInstruction(call, refTemp);

                return new Place.Deref(refTemp);

            case BoundError:
                return new Place.Error(Error);

            default:
                var temp = _mirFun.AddTemp(value.Type);
                LowerInto(value, temp);
                return temp;
        }
    }

    private Operand LowerOperand(BoundValue value) => value switch
    {
        BoundBlock boundBlock => LowerBlock(boundBlock),

        BoundLocal boundVariable => new Operand.Copy(LowerPlace(boundVariable), boundVariable.Syntax),
        BoundConstLiteral boundConst => new Operand.Const(boundConst.Value, boundConst.Type, boundConst.Syntax),
        BoundField boundField => new Operand.Copy(LowerPlace(boundField), boundField.Syntax),
        BoundConstAccess boundConstAccess => new Operand.ConstEval(boundConstAccess.ConstSymbol,
            boundConstAccess.Syntax),

        BoundIfExpr boundIfExpr => LowerIfExpr(boundIfExpr, _mirFun.AddTemp(boundIfExpr.Type)),

        BoundLogicAnd boundLogicAnd => LowerLogicOperator(boundLogicAnd, _mirFun.AddTemp(boundLogicAnd.Type)),
        BoundLogicOr boundLogicOr => LowerLogicOperator(boundLogicOr, _mirFun.AddTemp(boundLogicOr.Type)),
        BoundAssign boundAssign => LowerAssign(boundAssign),
        BoundCompoundAssign boundCompoundAssign => LowerCompoundAssign(boundCompoundAssign),

        BoundBreak => LowerBreak(),
        BoundReturn boundReturn => LowerReturn(boundReturn),
        BoundContinue => LowerContinue(),

        BoundCall boundCall => LowerCallOperand(boundCall, _mirFun.AddTemp(boundCall.Type)),
        BoundStructInit boundStructInit => LowerStructInit(boundStructInit, _mirFun.AddTemp(boundStructInit.Type)),
        BoundClassInit boundClassInit => LowerClassInit(boundClassInit, _mirFun.AddTemp(boundClassInit.Type)),

        BoundNewStructInit boundNewStructInit => LowerNewStructInit(boundNewStructInit),
        BoundNewClassInit boundNewClassInit => LowerNewClassInit(boundNewClassInit),

        BoundError => new Operand.Error(Error),

        BoundValueOrTypeRef => throw new UnreachableException(),
    };

    private Operand LowerInto(BoundValue value, Place target)
    {
        switch (value)
        {
            case BoundIfExpr ifExpr:
                return LowerIfExpr(ifExpr, target);
            case BoundLogicAnd logicAnd:
                return LowerLogicOperator(logicAnd, target);
            case BoundLogicOr logicOr:
                return LowerLogicOperator(logicOr, target);
            case BoundCall call:
                return LowerCallOperand(call, target);
            case BoundStructInit structInit:
                return LowerStructInit(structInit, target);
        }

        // All others need to be assigned to the target.

        var operand = LowerOperand(value);
        if (operand is not Operand.Unreachable && target is not Place.Discard)
            Emit(new Instruction.Assign(target, operand, value.Syntax));
        return new Operand.Copy(target);
    }


    private Operand LowerBlock(BoundBlock block)
    {
        foreach (var stmt in block.Stmts)
            LowerStmt(stmt);

        return new Operand.Const(UnitValue, Unit);
    }

    private Operand LowerAssign(BoundAssign assign)
    {
        // If the target is a call returning a mut value,
        // it may have side effects. These must be evaluated
        // after the arguments because of
        //    `buffer.At(0) = buffer.ReallocateAndMutReturn(0)`
        // The reference must be directly used.

        if (assign.Target is BoundCall)
        {
            var valueTemp = _mirFun.AddTemp(assign.Value.Type);
            LowerInto(assign.Value, valueTemp);
            var place = LowerPlace(assign.Target);
            Emit(new Instruction.Assign(place, new Operand.Copy(valueTemp), assign.Syntax));
        }
        else
            LowerInto(assign.Value, LowerPlace(assign.Target));

        return new Operand.Const(UnitValue, Unit);
    }

    private Operand LowerCompoundAssign(BoundCompoundAssign compoundAssign)
    {
        if (compoundAssign.Target is BoundCall)
        {
            var rightTemp = _mirFun.AddTemp(compoundAssign.Right.Type);
            LowerInto(compoundAssign.Right, rightTemp);

            var targetPlace = LowerPlace(compoundAssign.Target);

            LowerCallTo(compoundAssign.OperatorFun,
                targetPlace,
                arguments: [new Operand.Copy(targetPlace), new Operand.Copy(rightTemp)], syntax: compoundAssign.Syntax);
        }
        else
        {
            // We don't have to emit the target into a temp, because
            // it cannot change anyway.
            LowerCallTo(compoundAssign.OperatorFun,
                target: LowerPlace(compoundAssign.Target),
                arguments: [LowerOperand(compoundAssign.Target), LowerOperand(compoundAssign.Right)],
                syntax: compoundAssign.Syntax);
        }

        return new Operand.Const(UnitValue, Unit);
    }


    private Operand LowerCallOperand(BoundCall call, Place target)
    {
        if (call.IsMutReturn)
        {
            // Call returns a reference. We need to store the ref
            // into a temp and deref it into target, since we are
            // in value position.
            var refTarget = _mirFun.AddTemp(new RefTypeSymbol(call.Type));
            LowerCallInstruction(call, refTarget);
            Emit(new Instruction.Assign(target, new Operand.Copy(new Place.Deref(refTarget))));
        }
        else
            LowerCallInstruction(call, target);

        return new Operand.Copy(target);
    }

    private void LowerCallInstruction(BoundCall call, Place target)
    {
        var arguments = LowerArguments(call.ReceiverAndArguments, call.Fun.SelfAndParameters);
        LowerCallTo(call.Fun, target, arguments, call.Syntax);
    }

    private void LowerCallTo(FunSymbol fun, Place target, ImmutableArray<Operand> arguments, SyntaxNode? syntax)
    {
        if (fun.Definition.Body is Intrinsic intrinsic)
        {
            if (OperatorKind.TryFrom(intrinsic) is { } opKind)
                Emit(new Instruction.Operator(opKind, target, arguments, syntax));
            else if (VmCallKind.TryFrom(intrinsic) is { } vmCallKind)
                Emit(new Instruction.VmCall(vmCallKind, target, arguments, syntax));
            else
                throw new UnreachableException($"Unknown intrinsic {intrinsic}");
        }
        else
            Emit(new Instruction.Call(fun, target, arguments, syntax));

        if (fun.ReturnType == Never)
            Terminate(new Terminator.Unreachable());
    }

    private ImmutableArray<Operand> LowerArguments(ImmutableArray<BoundArgument> boundArguments,
        ImmutableArray<ParameterSymbol> parameters)
    {
        Debug.Assert(boundArguments.Length == parameters.Length);

        // If any argument might have a side effect, we need to lower
        // every argument into a temp to respect evaluation order.
        // Without side effects, this is not necessary.

        var mightHaveSideEffect = boundArguments.Any(arg => MightHaveSideEffects(arg.Value));
        var arguments = ImmutableArray.CreateBuilder<Operand>(boundArguments.Length);
        for (var i = 0; i < boundArguments.Length; i++)
        {
            if (parameters[i].IsMut)
            {
                Debug.Assert(boundArguments[i].IsMut);
                arguments.Add(MakeRef(LowerPlace(boundArguments[i].Value)));
            }
            else if (boundArguments[i].Value is BoundConstLiteral || !mightHaveSideEffect)
            {
                Debug.Assert(!boundArguments[i].IsMut);
                arguments.Add(LowerOperand(boundArguments[i].Value));
            }
            else
            {
                Debug.Assert(!boundArguments[i].IsMut);
                arguments.Add(LowerInto(boundArguments[i].Value, _mirFun.AddTemp(boundArguments[i].Type)));
            }
        }

        return arguments.MoveToImmutable();
    }

    private static bool MightHaveSideEffects(BoundValue value) => value switch
    {
        BoundAssign => true,
        BoundCompoundAssign => true,
        BoundBlock => true,
        BoundBreak => true,
        BoundCall => true,
        BoundContinue => true,
        BoundReturn => true,

        BoundIfExpr => true, // Lowers to temp anyway
        BoundStructInit or BoundClassInit or BoundNewStructInit or BoundNewClassInit => true, // Lowers to temp anyway

        BoundConstLiteral => false,
        BoundLocal => false,
        BoundError => false,
        BoundConstAccess => false,
        BoundField => false,
        BoundLogicAnd boundLogicAnd => MightHaveSideEffects(boundLogicAnd.Left) ||
                                       MightHaveSideEffects(boundLogicAnd.Right),
        BoundLogicOr boundLogicOr => MightHaveSideEffects(boundLogicOr.Left) ||
                                     MightHaveSideEffects(boundLogicOr.Right),

        BoundValueOrTypeRef => throw new UnreachableException(),
    };


    private Operand LowerStructInit(BoundStructInit structInit, Place target)
    {
        var fields = Enumerable.ToDictionary(structInit.FieldInits, boundFieldInit =>
            boundFieldInit.Field, boundFieldInit => LowerOperand(boundFieldInit.Value));

        Emit(new Instruction.StructInit(structInit.Type, target, fields.ToFrozenDictionary(), structInit.Syntax));
        return new Operand.Copy(target);
    }

    private Operand LowerNewStructInit(BoundNewStructInit structInit)
    {
        var temp = _mirFun.AddTemp(structInit.Struct);
        var arguments = LowerArguments(structInit.Arguments, structInit.InitFun.Parameters);

        // Add the receiver as ref in front
        arguments = [new Operand.Ref(temp), .. arguments];

        LowerCallTo(structInit.InitFun, new Place.Discard(Never), arguments, structInit.Syntax);
        return new Operand.Copy(temp);
    }

    private Operand LowerNewClassInit(BoundNewClassInit classInit)
    {
        var temp = _mirFun.AddTemp(classInit.Class);
        var arguments = LowerArguments(classInit.Arguments, classInit.InitFun.Parameters);

        Emit(new Instruction.Allocate(temp, classInit.Class));

        arguments = [new Operand.Copy(temp), .. arguments];

        LowerCallTo(classInit.InitFun, new Place.Discard(Never), arguments, classInit.Syntax);
        return new Operand.Copy(temp);
    }

    private Operand LowerClassInit(BoundClassInit classInit, Place target)
    {
        var fields = Enumerable.ToDictionary(classInit.FieldInits, boundFieldInit =>
            boundFieldInit.Field, boundFieldInit => LowerOperand(boundFieldInit.Value));

        Emit(new Instruction.ClassInit(classInit.Type, target, fields.ToFrozenDictionary(), classInit.Syntax));
        return new Operand.Copy(target);
    }

    private Operand LowerIfExpr(BoundIfExpr ifExpr, Place target)
    {
        var trueBlock = _mirFun.AddBasicBlock("if true");
        var falseBlock = _mirFun.AddBasicBlock("if false");
        var joinBlock = _mirFun.AddBasicBlock("if join");

        Terminate(new Terminator.Branch(LowerOperand(ifExpr.Condition),
            trueBlock,
            falseBlock,
            ifExpr.Syntax));

        Enter(trueBlock);
        LowerInto(ifExpr.Then, target);
        Terminate(new Terminator.Goto(joinBlock));

        Enter(falseBlock);
        LowerInto(ifExpr.Else, target);
        Terminate(new Terminator.Goto(joinBlock));

        Enter(joinBlock);
        return new Operand.Copy(target);
    }

    private Operand LowerLogicOperator(BoundValue logic, Place target)
    {
        var (boundLeft, boundRight) = logic switch
        {
            BoundLogicAnd a => (a.Left, a.Right),
            BoundLogicOr o => (o.Left, o.Right),
            _ => throw new ArgumentException($"{nameof(logic)} is not a logic operator.", nameof(logic)),
        };

        var assignLeftBlock = _mirFun.AddBasicBlock();
        var assignRightBlock = _mirFun.AddBasicBlock();
        var joinBlock = _mirFun.AddBasicBlock();

        var left = LowerInto(boundLeft, _mirFun.AddTemp(boundLeft.Type));
        Terminate(new Terminator.Branch(
            left,
            True: logic is BoundLogicAnd ? assignRightBlock : assignLeftBlock,
            False: logic is BoundLogicAnd ? assignLeftBlock : assignRightBlock,
            logic.Syntax));

        Enter(assignLeftBlock);
        Emit(new Instruction.Assign(target,
            new Operand.Const(logic is not BoundLogicAnd, Bool)));
        Terminate(new Terminator.Goto(joinBlock));

        Enter(assignRightBlock);
        LowerInto(boundRight, target);
        Terminate(new Terminator.Goto(joinBlock));

        Enter(joinBlock);
        return new Operand.Copy(target);
    }

    private Operand LowerBreak()
    {
        Debug.Assert(_loopLabels.Count > 0);
        Terminate(new Terminator.Goto(_loopLabels.Peek().Break));
        return new Operand.Unreachable(Never);
    }

    private Operand LowerContinue()
    {
        Debug.Assert(_loopLabels.Count > 0);
        Terminate(new Terminator.Goto(_loopLabels.Peek().Continue));
        return new Operand.Unreachable(Never);
    }

    private Operand LowerReturn(BoundReturn @return)
    {
        if (@return.Value is not null)
        {
            if (@return.IsMut)
            {
                var place = LowerPlace(@return.Value);
                Emit(new Instruction.Assign(_mirFun.ReturnPlace, MakeRef(place)));
            }
            else
                LowerInto(@return.Value, _mirFun.ReturnPlace);
        }
        else
            Emit(new Instruction.Assign(_mirFun.ReturnPlace, new Operand.Const(UnitValue, Unit)));

        Terminate(new Terminator.Return(@return.Syntax));
        return new Operand.Unreachable(Never);
    }
}