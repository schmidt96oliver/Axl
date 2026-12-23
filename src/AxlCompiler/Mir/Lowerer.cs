using System.Collections.Immutable;
using System.Diagnostics;
using AxlCompiler.Binding;
using AxlCompiler.Binding.BoundTree;
using AxlCompiler.Symbols;
using AxlCompiler.Syntax;
using AxlCompiler.Syntax.Tree;

namespace AxlCompiler.Mir;

public class Lowerer
{
    private readonly MutMirFunction _mirFun;
    private readonly BaseLibrary _baseLibrary;

    private MutBasicBlock? _currentBlock;
    private readonly Dictionary<LocalSymbol, LocalDef> _localDefsBySymbol = [];
    private HashSet<LocalSymbol>? _boxedLocals;
    private readonly HashSet<LocalDef> _boxedLocalDefs = [];
    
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
            null => throw new UnreachableException(),
        };

        _currentBlock = _mirFun.Entry;
    }

    public static MutMirFunction Lower(BodyOwner bodyOwner)
    {
        var lowerer = new Lowerer(bodyOwner);

        _ = bodyOwner switch
        {
            ConstSymbol @const => lowerer.LowerConstBody(@const.Definition),
            FunSymbol fun => lowerer.LowerFunBody(fun.Definition),
        };

        Validator.AssertValid(lowerer._mirFun, MirStage.Lowered);
        return lowerer._mirFun;
    }

    private Void LowerFunBody(FunDefinition fun)
    {
        if (fun.Body is not { } body)
            throw new ArgumentException("Cannot lower funs without body.", nameof(fun));

        PrepareBody(body);
        LowerStmt(body.Value);

        if (_currentBlock is not null && _currentBlock.Terminator is null)
        {
            if (fun.ReturnType == Unit)
            {
                Emit(new Instruction.Assign(new Place.Local(_mirFun.Return), new Operand.Const(UnitValue, Unit)));
                Terminate(new Terminator.Return());
            }
            else
                Terminate(new Terminator.MissingReturn());
        }

        return new Void();
    }

    private MutMirFunction MakeMirFun(FunDefinition fun)
    {
        var returnPlace = new LocalDef("ret", LocalKind.Return,
            fun.IsReturnMut ? new RefTypeSymbol(fun.ReturnType) : fun.ReturnType);
        var paramPlaces = ImmutableArray.CreateBuilder<LocalDef>();
        foreach (var param in fun.SelfAndParameters)
        {
            var local = LocalDef.From(param);
            _localDefsBySymbol[param] = local;
            paramPlaces.Add(local);
        }

        return new MutMirFunction(MirFacts.MirFunName(fun.Identity), returnPlace, paramPlaces.DrainToImmutable());
    }
    
    private Void LowerConstBody(ConstDefinition @const)
    {
        PrepareBody(@const.Body);
        LowerInto(@const.Body.Value, new Place.Local(_mirFun.Return));
        Terminate(new Terminator.Return());

        return new Void();
    }
    
    private MutMirFunction MakeMirFun(ConstDefinition @const)
    {
        var returnPlace = new LocalDef("ret", LocalKind.Return, @const.Type);
        return new MutMirFunction(MirFacts.MirFunName(@const.Identity), returnPlace, []);
    }

    private void PrepareBody(BoundBody body)
    {
        _boxedLocals = FindBoxedLocals(body.Value);
    }
    
    private HashSet<LocalSymbol> FindBoxedLocals(BoundValue value)
    {
        var boxedLocals = new HashSet<LocalSymbol>();
        Walk(value, false);
        return boxedLocals;

        void Walk(BoundValue current, bool mustBox)
        {
            if (mustBox && current is BoundLocal { Local: var local })
            {
                // Can only box variables
                Debug.Assert(local is VariableSymbol or PatternVariableSymbol);
                boxedLocals.Add(local);
            }

            // Don't walk into value with a ref type, because the roots of that
            // don't need to be boxed.
            
            if (current is BoundPlaceRef placeRef)
                Walk(placeRef.PlaceValue, mustBox: true);
            else if (current is not BoundDeref)
            {
                foreach (var child in current.GetChildren().OfType<BoundValue>())
                    Walk(child, mustBox);
            }
        }
    }
    
    
    private Void Emit(Instruction instruction)
    {
        _currentBlock ??= _mirFun.AddBasicBlock();
        _currentBlock.Add(instruction);
        return new Void();
    }

    private Void Terminate(Terminator terminator)
    {
        _currentBlock ??= _mirFun.AddBasicBlock();
        _currentBlock.Terminator = terminator;
        _currentBlock = null;
        return new Void();
    }

    private void Enter(MutBasicBlock block, bool acceptUnterminatedPreviousBlock = false)
    {
        Debug.Assert(acceptUnterminatedPreviousBlock || _currentBlock is null, "Current block must be terminated.");
        _currentBlock = block;
    }

    private Place.Local MakeTempPlace(TypeSymbol type) => new(_mirFun.AddTemp(type));


    private LocalDef DeclareLocal(LocalSymbol local, out bool isBoxed)
    {
        isBoxed = _boxedLocals!.Contains(local);

        if (!_localDefsBySymbol.TryGetValue(local, out var localDef))
        {
            var isMutParam = local is ParameterSymbol { IsMut: true };
            var type = isBoxed || isMutParam ? new RefTypeSymbol(local.Type) : local.Type;

            localDef = local switch
            {
                IterationVariableSymbol itVar => _mirFun.AddLocal(type, local.Name, LocalKind.Variable, itVar.ForStmtSyntax.IterationVariableName),
                ParameterSymbol param => _mirFun.AddLocal(type, local.Name, LocalKind.Parameter, param.DeclarationSyntax),
                PatternVariableSymbol patternVariable => _mirFun.AddLocal(type, local.Name, LocalKind.Variable, patternVariable.PatternSyntax),
                VariableSymbol variable => _mirFun.AddLocal(type, local.Name, LocalKind.Variable, variable.DeclarationSyntax),
            };

            if (isBoxed)
                _boxedLocalDefs.Add(localDef);

            _localDefsBySymbol[local] = localDef;
        }

        Debug.Assert(!isBoxed || _boxedLocalDefs.Contains(localDef));
        return localDef;
    }
    
    
    private Place LowerPlace(BoundValue value)
    {
        switch (value)
        {
            case BoundLocal variable:
            {
                if (!_localDefsBySymbol.TryGetValue(variable.Local, out var localDef))
                {
                    // The local has not been seen yet. Which means, that it was probably
                    // declared in an expression that became a bound error.
                    return new Place.Error(Error);
                }

                // Anything that came in as a mut parameter or that is boxed.
                if (localDef.ParameterMode is ParameterMode.Mut || _boxedLocalDefs.Contains(localDef))
                    return new Place.Deref(localDef, value.Syntax);
                
                return new Place.Local(localDef, value.Syntax);
            }
            
            case BoundDeref deref:
                return new Place.Deref(LowerPlace(deref.RefPlace));
                
            case BoundField field:
                return new Place.Field(LowerPlace(field.Receiver), field.Field, field.Syntax);
            case BoundCall { IsMutReturn: true } call:
                // Lower the call target into a temp with ref type
                // and hand over the deref.
                var refTemp = _mirFun.AddTemp(new RefTypeSymbol(call.Type));
                LowerCallExprInstruction(call, new Place.Local(refTemp));

                return new Place.Deref(refTemp, call.Syntax);

            case BoundError:
                return new Place.Error(Error);

            default:
                var temp = MakeTempPlace(value.Type);
                LowerInto(value, temp);
                return temp;
        }
    }

    private Operand.Owned LowerOwnedOperand(BoundValue value)
        => (Operand.Owned)LowerOperandCore(value, isOwned: true);

    private Operand LowerBorrowedOperand(BoundValue value)
        => LowerOperandCore(value, isOwned: false);
    
    private Operand LowerOperandCore(BoundValue value, bool isOwned)
    {
        return value switch
        {
            BoundMove move => new Operand.Move(LowerPlace(move.Place)),

            BoundPlaceRef placeRef => new Operand.Ref(LowerPlace(placeRef.PlaceValue)),
            BoundDeref deref => PlaceOperand(deref),
            BoundLocal variable => PlaceOperand(variable),
            BoundField field => PlaceOperand(field),

            BoundConstLiteral @const => new Operand.Const(@const.Value, @const.Type, @const.Syntax),
            BoundConstAccess constAccess => new Operand.ConstEval(constAccess.ConstSymbol, constAccess.Syntax),

            BoundError => new Operand.Error(Error),
            BoundValueOrType => throw new UnreachableException(),
            
            // --- Lower into temps
            BoundIsPattern or BoundLogicAnd or BoundLogicOr => IntoTemp(value, LowerConditionOperandInto),
            BoundIf ifExpr => IntoTemp(ifExpr, LowerIfInto), 
            BoundSwitch switchExpr => IntoTemp(switchExpr, LowerSwitchInto),

            BoundCall boundCall => IntoTemp(boundCall, LowerCallExprInto),
            
            BoundVariant variant => IntoTemp(variant, (v, target) => LowerVariantInto(v, target, box: false)),
            BoundVariantRef variantRef => IntoTemp(variantRef.Variant, (v, target) => LowerVariantInto(v, target, box: true)),

            BoundStructInit structInit => IntoTemp(structInit, (v, target) => LowerStructInitInto(v, target, box: false)),
            BoundStructInitRef structInitRef => IntoTemp(structInitRef.StructInit, (v, target) => LowerStructInitInto(v, target, box: true)),
            
            // --- Unit / Unreachable return
            BoundBlock boundBlock => LowerBlock(boundBlock).Return(new Operand.Const(UnitValue, Unit)),
            BoundAssign boundAssign => LowerAssign(boundAssign).Return(new Operand.Const(UnitValue, Unit)),
            BoundCompoundAssign boundCompoundAssign => LowerCompoundAssign(boundCompoundAssign).Return(new Operand.Const(UnitValue, Unit)),
            
            BoundBreak => LowerBreak().Return(new Operand.Unreachable(Never)),
            BoundContinue => LowerContinue().Return(new Operand.Unreachable(Never)),
            BoundReturn boundReturn => LowerReturn(boundReturn).Return(new Operand.Unreachable(Never)),
        };

        Operand IntoTemp<T>(T val, Action<T, Place> lowerInto)
            where T : BoundValue
        {
            var temp = MakeTempPlace(val.Type);
            lowerInto(val, temp);
            return new Operand.Move(temp);
        }

        Operand PlaceOperand(BoundValue place)
        {
            var lowered = LowerPlace(place);
            return isOwned
                ? place.PlaceKind is PlaceKind.Value ? new Operand.Move(lowered) : new Operand.Copy(lowered)
                : new Operand.Borrow(lowered);
        }
    }

    private void LowerInto(BoundValue value, Place target)
    {
        switch (value)
        {
            case BoundIf ifExpr:
                LowerIfInto(ifExpr, target);
                return;
            
            case BoundSwitch switchExpr:
                LowerSwitchInto(switchExpr, target);
                return;
            
            case BoundLogicAnd:
            case BoundLogicOr:
            case BoundIsPattern:
                LowerConditionOperandInto(value, target);
                return;
            
            case BoundCall call:
                LowerCallExprInto(call, target);
                return;
            
            case BoundVariant variant:
                LowerVariantInto(variant, target, box: false);
                return;
            
            case BoundVariantRef variantRef:
                LowerVariantInto(variantRef.Variant, target, box: true);
                return;
            
            case BoundStructInit structInit:
                LowerStructInitInto(structInit, target, box: false);
                return;
            
            case BoundStructInitRef structInitRef:
                LowerStructInitInto(structInitRef.StructInit, target, box: true);
                return;
        }

        // All others need to lower to a temp and explicitly assigned to the target.

        var operand = LowerOwnedOperand(value);
        if (operand is not Operand.Unreachable && target is not Place.Discard)
            Emit(new Instruction.Assign(target, operand, value.Syntax));
    }

    
    
    
    #region Jumping Code

    private void LowerConditionOperandInto(BoundValue condition, Place target)
    {
        var setTrue = _mirFun.AddBasicBlock();
        var setFalse = _mirFun.AddBasicBlock();
        var join = _mirFun.AddBasicBlock();
        BranchOn(condition, setTrue, setFalse);

        Enter(setTrue);
        Emit(new Instruction.Assign(target, new Operand.Const(true, Bool)));
        Terminate(new Terminator.Goto(join));

        Enter(setFalse);
        Emit(new Instruction.Assign(target, new Operand.Const(false, Bool)));
        Terminate(new Terminator.Goto(join));

        Enter(join);
    }
    
    private Void BranchOn(BoundValue condition, MutBasicBlock onTrue, MutBasicBlock onFalse, SyntaxNode? syntax = null)
        => condition switch
        {
            BoundLogicAnd logicAnd => BranchOn(logicAnd, onTrue, onFalse),
            BoundLogicOr logicOr => BranchOn(logicOr, onTrue, onFalse),
            BoundIsPattern isPattern => BranchOn(isPattern, onTrue, onFalse),
            
            // Consts jump directly
            BoundConstLiteral { Value: true } => Terminate(new Terminator.Goto(onTrue, syntax)),
            BoundConstLiteral { Value: false } => Terminate(new Terminator.Goto(onFalse, syntax)),
            
            // `!a` flips the target blocks
            BoundCall { Fun: var fun } call when TryGetInlinableMagic(fun) is OperatorKind.NotBool
                    => BranchOn(call.ReceiverAndArguments[0].Value, onTrue: onFalse, onFalse: onTrue, syntax),

            _ => Terminate(new Terminator.Branch(LowerBorrowedOperand(condition), onTrue, onFalse, syntax))
        };

    private Void BranchOn(BoundLogicAnd logicAnd, MutBasicBlock onTrue, MutBasicBlock onFalse)
    {
        // false && r => onFalse
        // true && r => branches on r
        
        var leftTrue = _mirFun.AddBasicBlock();
        BranchOn(logicAnd.Left, onTrue: leftTrue, onFalse: onFalse, logicAnd.Syntax);
        
        Enter(leftTrue);
        return BranchOn(logicAnd.Right, onTrue: onTrue, onFalse: onFalse, logicAnd.Syntax);
    }
    
    private Void BranchOn(BoundLogicOr logicOr, MutBasicBlock onTrue, MutBasicBlock onFalse)
    {
        // true || r => onTrue
        // false || r => branches on r
        
        var leftFalse = _mirFun.AddBasicBlock();
        BranchOn(logicOr.Left, onTrue: onTrue, onFalse: leftFalse, logicOr.Syntax);
        
        Enter(leftFalse);
        return BranchOn(logicOr.Right, onTrue: onTrue, onFalse: onFalse, logicOr.Syntax);
    }
    
    private Void BranchOn(BoundIsPattern isPattern, MutBasicBlock onMatch, MutBasicBlock onFail)
    {
        var input = LowerPlace(isPattern.Input);
        var moveInput = isPattern.Input is BoundMove || isPattern.Input.PlaceKind is PlaceKind.Value;
        return BranchOnPattern(isPattern.Pattern, input, moveInput, onMatch, onFail);
    }

    private Void BranchOnPattern(BoundPattern pattern, Place input, bool moveInput, MutBasicBlock onMatch, MutBasicBlock onFail) =>
        pattern switch
        {
            BoundVariantPattern variantPattern => BranchOnVariantPattern(variantPattern, input, moveInput, onMatch, onFail),
            BoundLetPattern letPattern => BranchOnLetPattern(letPattern, input, moveInput, onMatch),
            BoundErrorPattern => Terminate(new Terminator.Goto(onFail)),
        };

    private Void BranchOnVariantPattern(BoundVariantPattern pattern, Place input, bool moveInput, MutBasicBlock onMatch,
        MutBasicBlock onFail)
    {
        var failJumpPairs = pattern.Variant.Owner.DeclaredMembers
            .OfType<VariantSymbol>()
            .Except([pattern.Variant])
            .Select(variant => (variant, onFail));

        if (pattern.PayloadPattern is { })
        {
            // There is a nested pattern. So on a match, we jump into a
            // mid-block which branches on the nested pattern.
            
            var variantMatched = _mirFun.AddBasicBlock();

            Terminate(new Terminator.SwitchEnum(new Operand.Borrow(input),
                JumpPairs: [(pattern.Variant, variantMatched), .. failJumpPairs],
                pattern.Syntax));

            Enter(variantMatched);
            var projection = new Place.Payload(input, pattern.Variant);
            BranchOnPattern(pattern.PayloadPattern, input: projection, moveInput, onMatch, onFail);
        }
        else
        {
            Terminate(new Terminator.SwitchEnum(new Operand.Borrow(input),
                JumpPairs: [(pattern.Variant, onMatch), .. failJumpPairs],
                pattern.Syntax));
        }
        
        return new Void();
    }

    private Void BranchOnLetPattern(BoundLetPattern letPattern, Place input, bool moveInput, MutBasicBlock onMatch)
    {
        var localDef = DeclareLocal(letPattern.Binding, out var isBoxed);
        Debug.Assert(!isBoxed, "Let patterns cannot be referenced.");
        
        Emit(new Instruction.Assign(
            Target: new Place.Local(localDef), 
            Value: moveInput ? new Operand.Move(input) : new Operand.Copy(input), 
            Syntax:letPattern.Syntax));
        Terminate(new Terminator.Goto(onMatch));
        return new Void();
    }
    
    #endregion
    
    #region Stmts / Exprs
    
    private void LowerStmt(BoundStmt stmt)
    {
        switch (stmt)
        {
            case BoundValue value:
                LowerInto(value, new Place.Discard(Error));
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
        var localDef = DeclareLocal(varDecl.Variable, out var isBoxed);

        // A variable will be created, because it might be accessed during lowering.
        // But since this never returns, we can safely assign to a discard and 
        // leave the variable uninitialized.
        Place localPlace = varDecl.Variable.Type != Never
            ? new Place.Local(localDef, varDecl.Syntax)
            : new Place.Discard(Error);
        
        if (isBoxed)
            Emit(new Instruction.NewBox(localPlace, varDecl.Variable.Type, varDecl.Syntax));
        
        if (varDecl.Initializer is null) return;
        LowerInto(varDecl.Initializer, isBoxed ? new Place.Deref(localPlace) : localPlace);
    }

    private void LowerWhile(BoundWhile @while)
    {
        var conditionBlock = _mirFun.AddBasicBlock("while condition");
        var blockBlock = _mirFun.AddBasicBlock("while body");
        var joinBlock = _mirFun.AddBasicBlock("while join");

        Terminate(new Terminator.Goto(conditionBlock));

        Enter(conditionBlock);
        BranchOn(@while.Condition, onTrue: blockBlock, onFalse: joinBlock);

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

        var varDef = _mirFun.AddLocal(@for.IterationVariable);
        _localDefsBySymbol[@for.IterationVariable] = varDef;

        var start = new Operand.Copy(new Place.Field(iterator, @for.StartField));
        Emit(new Instruction.Assign(new Place.Local(varDef), start));

        // Copy the end into a temp, because it might change during the body.
        var endTemp = MakeTempPlace(@for.EndField.Type);
        Emit(new Instruction.Assign(endTemp, new Operand.Copy(new Place.Field(iterator, @for.EndField))));

        var conditionBlock = _mirFun.AddBasicBlock("for condition");
        var iteratorBlock = _mirFun.AddBasicBlock("for iterator");
        var bodyBlock = _mirFun.AddBasicBlock("for body");
        var joinBlock = _mirFun.AddBasicBlock("for join");

        Terminate(new Terminator.Goto(conditionBlock));

        // --- Iterator
        Enter(iteratorBlock);
        Emit(new Instruction.Operator(OperatorKind.AddI32Wrap, Target: new Place.Local(varDef),
            [new Operand.Borrow(varDef), new Operand.Const(1, _baseLibrary.I32)]));
        Terminate(new Terminator.Goto(conditionBlock));

        // --- Condition
        Enter(conditionBlock);
        var cmp = MakeTempPlace(Bool);
        Emit(new Instruction.Operator(OperatorKind.LessThanI32, Target: cmp,
            [new Operand.Borrow(varDef), new Operand.Borrow(endTemp)]));
        Terminate(new Terminator.Branch(new Operand.Move(cmp), True: bodyBlock, False: joinBlock));

        // --- Body
        Enter(bodyBlock);
        _loopLabels.Push((Break: joinBlock, Continue: iteratorBlock));
        LowerStmt(@for.Body);
        _loopLabels.Pop();

        Terminate(new Terminator.Goto(iteratorBlock));

        // --- Join
        Enter(joinBlock);
    }

    
    private Void LowerBlock(BoundBlock block)
    {
        foreach (var stmt in block.Stmts)
            LowerStmt(stmt);

        return new Void();
    }

    private Void LowerAssign(BoundAssign assign)
    {
        // If the target is a call returning a mut value,
        // it may have side effects. These must be evaluated
        // after the arguments because of
        //    `buffer.At(0) = buffer.ReallocateAndMutReturn(0)`
        // The reference must be directly used.

        if (assign.Target is BoundCall)
        {
            var valueTemp = MakeTempPlace(assign.Value.Type);
            LowerInto(assign.Value, valueTemp);
            var place = LowerPlace(assign.Target);
            Emit(new Instruction.Assign(place, new Operand.Move(valueTemp), assign.Syntax));
        }
        else
            LowerInto(assign.Value, LowerPlace(assign.Target));

        return new Void();
    }

    private Void LowerCompoundAssign(BoundCompoundAssign compoundAssign)
    {
        // If the target is call, we must evaluate the right side into
        // a temp first to make sure the left side does not modify the
        // targets variable. This is not necessary when the right side
        // is not a place, since only places could be modified by the call.
        // For that, we need a copy type. If it isn't copy, we have to lower
        // normally and accept weirdness. Same procedure for argument lowering.
        if (compoundAssign is { Target: BoundCall, Right: { PlaceKind: not PlaceKind.Value, Type.IsCopyable: true } })
        {
            var rightTemp = MakeTempPlace(compoundAssign.Right.Type);
            LowerInto(compoundAssign.Right, rightTemp);

            var targetPlace = LowerPlace(compoundAssign.Target);

            LowerCallTo(compoundAssign.OperatorFun,
                targetPlace,
                arguments: [new Operand.Borrow(targetPlace), new Operand.Move(rightTemp)], 
                syntax: compoundAssign.Syntax);
        }
        else
        {
            var target = LowerPlace(compoundAssign.Target);
            LowerCallTo(compoundAssign.OperatorFun,
                target,
                arguments: [new Operand.Borrow(target), LowerBorrowedOperand(compoundAssign.Right)],
                syntax: compoundAssign.Syntax);
        }

        return new Void();
    }

    private void LowerIfInto(BoundIf ifExpr, Place target)
    {
        var trueBlock = _mirFun.AddBasicBlock("if true");
        var falseBlock = _mirFun.AddBasicBlock("if false");
        var joinBlock = _mirFun.AddBasicBlock("if join");

        BranchOn(ifExpr.Condition, trueBlock, falseBlock, ifExpr.Syntax);

        Enter(trueBlock);
        LowerInto(ifExpr.Then, target);
        Terminate(new Terminator.Goto(joinBlock));

        Enter(falseBlock);
        LowerInto(ifExpr.Else, target);
        Terminate(new Terminator.Goto(joinBlock));

        Enter(joinBlock);
    }

    private void LowerSwitchInto(BoundSwitch switchExpr, Place target)
    {
        var subject = LowerPlace(switchExpr.Subject);
        var moveSubject = switchExpr.Subject is BoundMove || switchExpr.Subject.PlaceKind is PlaceKind.Value;
        
        var start = _currentBlock;
        var join = _mirFun.AddBasicBlock("switch join");

        var remainingVariants = subject.Type.DeclaredMembers.OfType<VariantSymbol>().ToHashSet();
        var jumpPairs = ImmutableArray.CreateBuilder<(VariantSymbol, MutBasicBlock)>();

        foreach (var arm in switchExpr.Arms)
        {
            //TODO: Implement proper let patterns here.
            var variants = remainingVariants.Where(remainingVariant => arm.Label.Pattern switch
            {
                BoundVariantPattern variantPattern => remainingVariant == variantPattern.Variant,
                null or BoundLetPattern => true,
                BoundErrorPattern => false,
            }).ToImmutableArray();
            if (variants.Length == 0) continue;

            var block = _mirFun.AddBasicBlock("variant(s) " + string.Join(", ", variants.Select(v => v.Name)));
            Enter(block, acceptUnterminatedPreviousBlock: true);
            LowerSwitchEnumArm(arm, subject, moveSubject, target);
            Terminate(new Terminator.Goto(join));

            foreach (var variant in variants)
            {
                remainingVariants.Remove(variant);
                jumpPairs.Add((variant, block));
            }
        }

        _currentBlock = start;

        Debug.Assert(remainingVariants.Count == 0);
        if (jumpPairs.Count > 0)
            Terminate(new Terminator.SwitchEnum(new Operand.Borrow(subject), jumpPairs.DrainToImmutable(), switchExpr.Syntax));
        else
        {
            // No jump pairs means, the enum was empty. So it must produce an unreachable terminator.
            Terminate(new Terminator.Unreachable(switchExpr.Syntax));
        }

        Enter(join);
    }

    private void LowerSwitchEnumArm(BoundSwitchArm arm, Place subject, bool moveSubject, Place target)
    {
        _ = arm.Label.Pattern switch
        {
            BoundVariantPattern { PayloadPattern: BoundLetPattern variantLet, Variant: var variant } 
                => AssignPatternVariable(variantLet.Binding, new Place.Payload(subject, variant)),
            BoundVariantPattern { PayloadPattern: null or BoundErrorPattern } => new Void(),
            BoundVariantPattern => throw new UnreachableException("Unknown inner variant pattern."),
            BoundLetPattern letPattern => AssignPatternVariable(letPattern.Binding, subject),
            
            null or BoundErrorPattern => new Void(),
        };
        
        LowerInto(arm.Value, target);
        return;

        Void AssignPatternVariable(LocalSymbol variable, Place input)
        {
            if (!_localDefsBySymbol.TryGetValue(variable, out var localDef))
            {
                localDef = _mirFun.AddLocal(variable);
                _localDefsBySymbol[variable] = localDef;
            }

            Emit(new Instruction.Assign(
                Target: new Place.Local(localDef),
                Value: moveSubject ? new Operand.Move(input) : new Operand.Copy(input)));
            return new Void();
        }
    }

    private Void LowerBreak()
    {
        Debug.Assert(_loopLabels.Count > 0);
        Terminate(new Terminator.Goto(_loopLabels.Peek().Break));
        return new Void();
    }

    private Void LowerContinue()
    {
        Debug.Assert(_loopLabels.Count > 0);
        Terminate(new Terminator.Goto(_loopLabels.Peek().Continue));
        return new Void();
    }

    private Void LowerReturn(BoundReturn @return)
    {
        if (@return.Value is not null)
        {
            if (@return.IsMut)
            {
                var place = LowerPlace(@return.Value);
                Emit(new Instruction.Assign(new Place.Local(_mirFun.Return), new Operand.Ref(place), @return.Syntax));
            }
            else
                LowerInto(@return.Value, new Place.Local(_mirFun.Return));
        }
        else
            Emit(new Instruction.Assign(new Place.Local(_mirFun.Return), new Operand.Const(UnitValue, Unit), @return.Syntax));

        Terminate(new Terminator.Return(@return.Syntax));
        return new Void();
    }

    #endregion

    #region Magic, Call, Type/Variant Init

    /// <summary>
    /// If <paramref name="fun"/> only calls a magic fun, returns that magic.
    /// Otherwise <c>null</c>. Useful for inlining calls to operators/vm calls.
    /// <see cref="LowererMagic"/> is excluded.
    /// <para>
    /// For <paramref name="fun"/> to match, parameters must be passed verbatim to the magic
    /// and in the same order they appear in the parameter list.
    /// </para>
    /// </summary>
    private Magic? TryGetInlinableMagic(FunSymbol fun)
    {
        if (fun.Definition is MagicFunDefinition { Magic: var directMagic })
            return IsInlinable(directMagic) ? directMagic : null;

        if (fun.Definition.Body?.Value is not BoundBlock { Stmts: [BoundReturn { Value: BoundCall { Fun.Definition: MagicFunDefinition { Magic: var magic } } call }] })
            return null;

        if (!IsInlinable(magic))
            return null;

        if (!call.ReceiverAndArguments.Select(a => a.Value is BoundLocal { Local: ParameterSymbol p } ? p : null).SequenceEqual(fun.SelfAndParameters))
            return null;

        if (fun.Parameters.Any(p => p.IsMut) || call.Arguments.Any(a => a.IsMut))
            return null;

        return magic;

        bool IsInlinable(Magic i) => i is OperatorKind or OperatorWithOverflowKind or VmCallKind;
    }
    
    
    private void LowerCallExprInto(BoundCall call, Place target)
    {
        if (call.IsMutReturn)
        {
            // Call returns a reference. We need to store the ref
            // into a temp and deref it into target, since we are
            // in value position.
            var refTarget = MakeTempPlace(new RefTypeSymbol(call.Type));
            LowerCallExprInstruction(call, refTarget);
            Emit(new Instruction.Assign(target, new Operand.Copy(new Place.Deref(refTarget))));
        }
        else
            LowerCallExprInstruction(call, target);
    }
    
    private void LowerCallExprInstruction(BoundCall call, Place target)
    {
        var arguments = LowerArguments(call.ReceiverAndArguments, call.Fun.SelfAndParameters);
        LowerCallTo(call.Fun, target, arguments, call.Syntax);
    }

    private void LowerCallTo(FunSymbol fun, Place target, ImmutableArray<Operand> arguments, SyntaxNode? syntax)
    {
        if (TryGetInlinableMagic(fun) is { } inlinableMagic)
            LowerMagic(inlinableMagic, target, arguments, syntax);
        else if (fun.Definition is MagicFunDefinition { Magic: var magic })
            LowerMagic(magic, target, arguments, syntax);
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
        // Without side effects, this is not necessary. Note that this
        // is only possible for places (temporaries don't mutate) and
        // for types that allow copies. If they don't, we have to borrow
        // them normally, accepting weird evaluation order.

        // Bound arguments are in the order there were written in source code.
        // Now, we bring them in the order of the given parameters.

        var mightHaveSideEffect = boundArguments.Any(arg => MightHaveSideEffects(arg.Value));
        var arguments = new Operand?[boundArguments.Length];
        foreach (var boundArg in boundArguments)
        {

            Debug.Assert(boundArg.Parameter is not null, "Error arguments should not reach lowering.");

            var param = boundArg.Parameter;
            var paramIndex = parameters.IndexOf(param);

            if (param.IsMut)
            {
                Debug.Assert(boundArg.IsMut);
                arguments[paramIndex] = new Operand.Ref(LowerPlace(boundArg.Value));
            }
            else if (boundArg.Value.PlaceKind is PlaceKind.Value || !mightHaveSideEffect || !boundArg.Value.Type.IsCopyable)
            {
                Debug.Assert(!boundArg.IsMut);
                arguments[paramIndex] = param.Mode switch
                {
                    ParameterMode.Borrowed => LowerBorrowedOperand(boundArg.Value),
                    ParameterMode.Owned => LowerOwnedOperand(boundArg.Value),
                    ParameterMode.Mut => throw new UnreachableException()
                };
            }
            else
            {
                Debug.Assert(!boundArg.IsMut);
                var temp = MakeTempPlace(boundArg.Type);
                LowerInto(boundArg.Value, temp);
                arguments[paramIndex] = new Operand.Move(temp);
            }
        }

        Debug.Assert(!arguments.Any(a => a is null), "Bound arguments must initialize all parameters.");
        return [.. arguments!];
    }
    

    private Void LowerMagic(Magic magic, Place target, ImmutableArray<Operand> arguments,
        SyntaxNode? syntax) => magic switch
    {
        OperatorKind op => Emit(new Instruction.Operator(op, target, arguments, syntax)),
        VmCallKind vmCall => Emit(new Instruction.VmCall(vmCall, target, arguments, syntax)),
        LowererMagic lowererMagic => LowerMagic(lowererMagic, target, arguments, syntax),
        OperatorWithOverflowKind opWithOvf => LowerOperatorWithOverflow(opWithOvf, target, arguments, syntax),
        
        BinderMagic => throw new UnreachableException(),
    };

    private Void LowerMagic(LowererMagic magic, Place target, ImmutableArray<Operand> arguments,
        SyntaxNode? syntax)
    {
        return magic switch
        {
            LowererMagic.Panic => LowerPanic(),
            LowererMagic.Assert => LowerAssertOrRequire(isAssert: true),
            LowererMagic.Require => LowerAssertOrRequire(isAssert: false),
        };

        Void LowerPanic()
        {
            Debug.Assert(arguments.Length == 1);
            Emit(new Instruction.PanicIf(
                Condition: new Operand.Const(true, Bool),
                Message: arguments[0],
                syntax));
            // No assignment to target needed
            return new Void();
        }

        Void LowerAssertOrRequire(bool isAssert)
        {
            Debug.Assert(arguments.Length == 1);
            var plainArgText = (syntax as CallExprSyntax)?.ArgList.Arguments.FirstOrDefault()?.Expr.Text.ToString();
            var message = (argumentSyntax: plainArgText, isAssert) switch
            {
                (null, true) => "Assertion failed.",
                (null, false) => "Requirement not met.",
                (var exprText, true) => $"Assertion '{exprText}' failed.",
                (var exprText, false) => $"Requirement '{exprText}' not met.",
            };

            Operand condition;
            if (arguments[0].Type is ErrorTypeSymbol)
                condition = arguments[0];
            else
            {
                Debug.Assert(arguments[0].Type == Bool);
                var notCondition = MakeTempPlace(Bool);
                Emit(new Instruction.Operator(OperatorKind.NotBool, notCondition, [arguments[0]]));
                condition = new Operand.Copy(notCondition);
            }

            if (_baseLibrary.StringInfo is {})
            {
                Emit(new Instruction.PanicIf(
                    Condition: condition,
                    Message: new Operand.Const(_baseLibrary.StringInfo.MakeConst(message), _baseLibrary.String),
                    syntax));
            }
            
            Emit(new Instruction.Assign(target, new Operand.Const(UnitValue, Unit)));
            return new Void();
        }
    }

    private Void LowerOperatorWithOverflow(OperatorWithOverflowKind op, Place target, ImmutableArray<Operand> arguments,
        SyntaxNode? syntax)
    {
        Debug.Assert(arguments.Length == 2);

        var ovfTarget = MakeTempPlace(Bool);
        Emit(new Instruction.OperatorWithOverflow(op,
            ResultTarget: target,
            OverflowTarget: ovfTarget,
            Left: arguments[0],
            Right: arguments[1], syntax));
        if (_baseLibrary.StringInfo is {})
        {
            Emit(new Instruction.PanicIf(
                Condition: new Operand.Copy(ovfTarget),
                Message: new Operand.Const(_baseLibrary.StringInfo.MakeConst("Integer overflow."),
                    _baseLibrary.String),
                syntax));
        }
        return new Void();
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
        
        BoundMove move => MightHaveSideEffects(move.Place),
        BoundPlaceRef placeRef => MightHaveSideEffects(placeRef.PlaceValue),
        BoundDeref deref => MightHaveSideEffects(deref.RefPlace),
        BoundVariant or BoundVariantRef => false,

        BoundIf or BoundSwitch => true, // Lowers to temp anyway
        BoundStructInit or BoundStructInitRef => true, // Lowers to temp anyway
        BoundIsPattern isPattern => MightHaveSideEffects(isPattern.Input), 

        BoundConstLiteral => false,
        BoundLocal => false,
        BoundError => false,
        BoundConstAccess => false,
        BoundField => false,
        BoundLogicAnd boundLogicAnd => MightHaveSideEffects(boundLogicAnd.Left) ||
                                       MightHaveSideEffects(boundLogicAnd.Right),
        BoundLogicOr boundLogicOr => MightHaveSideEffects(boundLogicOr.Left) ||
                                     MightHaveSideEffects(boundLogicOr.Right),

        BoundValueOrType => throw new UnreachableException(),
    };

    
    private void LowerStructInitInto(BoundStructInit structInit, Place target, bool box)
    {
        Debug.Assert(structInit.Type is NamedTypeSymbol { Definition: StructDefinition });

        var arguments = LowerArguments(structInit.Arguments, structInit.InitFun.Parameters);

        if (box)
        {
            Emit(new Instruction.NewBox(target, structInit.Type));
            arguments = [new Operand.Copy(target), .. arguments];
        }
        else if (target is Place.Deref { Reference: Place.Local { Def: var localDef } localRef } && _boxedLocalDefs.Contains(localDef))
        {
            // The local has been boxed at the declaration site, so we don't need
            // to emit newstruct or newbox.
            arguments = [new Operand.Copy(localRef), .. arguments];
        }
        else
        {
            Emit(new Instruction.NewStruct(target, structInit.Type));
            arguments = [new Operand.Ref(target), .. arguments];
        }

        LowerCallTo(structInit.InitFun, new Place.Discard(Never), arguments, structInit.Syntax);
    }

    private void LowerVariantInto(BoundVariant variant, Place target, bool box)
    {
        var variantTarget = target;
        if (box)
        {
            Emit(new Instruction.NewBox(target, variant.Type));
            variantTarget = new Place.Deref(target);
        }
        
        Emit(new Instruction.Variant(variantTarget,
            variant.Variant,
            Payload: LowerOwnedOperand(variant.Payload),
            variant.Syntax));
    }
    
    #endregion
}