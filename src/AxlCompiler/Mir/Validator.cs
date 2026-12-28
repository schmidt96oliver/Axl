using System.Collections.Immutable;
using System.Diagnostics;
using System.Text;
using AxlCompiler.Mir.Analysis;
using AxlCompiler.Symbols;

namespace AxlCompiler.Mir;

/// <summary>
/// The pipeline stage a <see cref="MutMirFunction"/> has passed.
/// Each stage keeps all guarantees of the stages before it.
/// </summary>
public enum MirStage
{
    /// <summary>Fresh out of the <see cref="Lowerer"/>: may be generic and may contain errors.</summary>
    Lowered,

    /// <summary>Instantiated by the <see cref="Monomorphizer"/>: concrete and free of errors.</summary>
    Monomorphized,

    /// <summary>The <see cref="ConstEvaluator"/> replaced every const with its value, might contain errors again.</summary>
    ConstEvaluated,
    
    /// <summary>Same as <see cref="ConstEvaluated"/> but free of errors. Used for optimization passes.</summary>
    BetweenOptimization,

    /// <summary>The <see cref="Janitor"/> cleaned up. Free of errors.</summary>
    Cleaned,
}

/// <summary>
/// Checks that MIR is well-formed for a given <see cref="MirStage"/>.
/// It never fixes anything; it only reports.
/// </summary>
public sealed class Validator
{
    private readonly MutMirFunction _function;
    private readonly MirStage _stage;
    private readonly List<string> _errors = [];
    private readonly HashSet<MutBasicBlock> _listedBlocks;
    private readonly HashSet<LocalDef> _listedLocals;

    // Names blocks and locals exactly like the MIR printed below the errors.
    private readonly MirFormatter _formatter;

    private Validator(MutMirFunction function, MirStage stage)
    {
        _function = function;
        _stage = stage;
        _listedBlocks = [.. function.BasicBlocks];
        _listedLocals = [.. function.Locals];
        _formatter = new MirFormatter(function);
    }


    #region Entry points

    /// <summary>
    /// Validates a single function. Returns <c>false</c> and describes all problems in
    /// <paramref name="error"/>, if <paramref name="function"/> is invalid for <paramref name="stage"/>.
    /// </summary>
    public static bool Validate(MutMirFunction function, MirStage stage, out string error)
    {
        error = new Validator(function, stage).ValidateFunction() ?? string.Empty;
        return error.Length == 0;
    }

    /// <summary>
    /// Validates every function of <paramref name="program"/> and additionally the
    /// rules that span the whole program.
    /// </summary>
    public static bool Validate(MirProgram program, MirStage stage, out string error)
    {
        List<string> reports = [];

        foreach (var function in program.MirFunctions)
        {
            if (new Validator(function, stage).ValidateFunction() is { } report)
                reports.Add(report);
        }

        if (ValidateProgram(program, stage) is { } programReport)
            reports.Add(programReport);

        error = string.Join("\n\n", reports);
        return reports.Count == 0;
    }

    [Conditional("DEBUG")]
    public static void AssertValid(MutMirFunction function, MirStage stage)
    {
        var isValid = Validate(function, stage, out var error);
        Debug.Assert(isValid, error);
    }

    [Conditional("DEBUG")]
    public static void AssertValid(MirProgram program, MirStage stage)
    {
        var isValid = Validate(program, stage, out var error);
        Debug.Assert(isValid, error);
    }

    #endregion


    #region Function rules

    /// <summary>
    /// Runs all function rules for the stage. Returns the report, or <c>null</c> if the function is valid.
    /// </summary>
    private string? ValidateFunction()
    {
        // Rules for every stage
        CheckNoDuplicateBlocks();
        CheckNoDuplicateLocals();
        CheckEntryIsListed();
        CheckBlocksBelongToFunction();
        CheckEveryBlockHasTerminator();
        CheckSuccessorsAreListed();
        CheckReturnAndParametersAreListed();
        CheckUsedLocalsAreListed();
        CheckMovePlace();

        // Errors are a little special
        var errorsAllowed = _stage is MirStage.Lowered or MirStage.ConstEvaluated;
        if (!errorsAllowed) CheckNoErrors();
        
        // Rules per stage
        if (_stage <= MirStage.ConstEvaluated)
        {
            CheckNoBorrowBeforeOptimization();
        }
        
        if (_stage >= MirStage.Monomorphized)
        {
            CheckEverythingIsConcrete();
            if (DefiniteAssignmentValidation.Check(_function, _formatter) is { } error)
                Fail(error);
        }

        if (_stage >= MirStage.ConstEvaluated)
        {
            CheckNoConstEvals();
        }

        if (_stage >= MirStage.Cleaned)
        {
            CheckAllBlocksAreReachable();
            CheckNoMissingReturns();
            CheckNoUnreachableOperands();
        }

        return _errors.Count > 0 ? FunctionReport() : null;
    }

    private void CheckNoDuplicateBlocks()
    {
        foreach (var group in _function.BasicBlocks.GroupBy(b => b).Where(g => g.Count() > 1))
            Fail($"{_formatter.FormatBlockName(group.Key)} is listed {group.Count()} times.");
    }

    private void CheckNoDuplicateLocals()
    {
        foreach (var group in _function.Locals.GroupBy(l => l).Where(g => g.Count() > 1))
            Fail($"{_formatter.FormatLocalName(group.Key)} is listed {group.Count()} times.");
    }

    private void CheckEntryIsListed()
    {
        if (!_listedBlocks.Contains(_function.Entry))
            Fail("The entry block is not listed in the function.");
    }

    private void CheckBlocksBelongToFunction()
    {
        foreach (var block in _function.BasicBlocks)
        {
            if (block.MirFunction != _function)
                Fail($"{_formatter.FormatBlockName(block)} belongs to function '{block.MirFunction.DisplayName}'.");
        }
    }

    private void CheckEveryBlockHasTerminator()
    {
        foreach (var block in _function.BasicBlocks)
        {
            if (block.Terminator is null)
                Fail($"{_formatter.FormatBlockName(block)} has no terminator.");
        }
    }

    private void CheckSuccessorsAreListed()
    {
        foreach (var block in _function.BasicBlocks)
        foreach (var successor in block.Terminator?.Successors ?? [])
        {
            if (!_listedBlocks.Contains(successor))
                Fail($"{_formatter.FormatBlockName(block)} jumps to {_formatter.FormatBlockName(successor)}, which is not listed in the function.");
        }
    }

    private void CheckReturnAndParametersAreListed()
    {
        foreach (var local in _function.Parameters.Prepend(_function.Return))
        {
            if (!_listedLocals.Contains(local))
                Fail($"The {local.Kind.ToString().ToLowerInvariant()} {_formatter.FormatLocalName(local)} is not listed in the function.");
        }
    }

    private void CheckUsedLocalsAreListed()
    {
        foreach (var (location, place) in Places())
        {
            if (place is Place.Local local && !_listedLocals.Contains(local.Def))
                Fail($"{location}: Uses {_formatter.FormatLocalName(local.Def)}, which is not listed in the function.");
        }
    }

    private void CheckNoErrors()
    {
        foreach (var (location, operand) in Operands())
        {
            if (operand is Operand.Error)
                Fail($"{location}: Contains an error operand.");
        }

        foreach (var (location, place) in Places())
        {
            if (place is Place.Error)
                Fail($"{location}: Contains an error place.");
        }
    }

    private void CheckEverythingIsConcrete()
    {
        foreach (var local in _function.Locals)
        {
            if (!local.Type.IsConcrete)
                Fail($"{_formatter.FormatLocalName(local)} has the generic type '{local.Type.FullInternalName}'.");
        }

        foreach (var site in Sites())
        {
            if (site.Instruction is Instruction.Call { Fun: { IsConcrete: false } fun })
                Fail($"{site.Location}: Calls the generic fun '{fun.FullInternalName}'.");
        }
    }

    private void CheckNoConstEvals()
    {
        foreach (var (location, operand) in Operands())
        {
            if (operand is Operand.ConstEval constEval)
                Fail($"{location}: Still evaluates const '{constEval.ConstSymbol.FullName}'.");
        }
    }

    private void CheckAllBlocksAreReachable()
    {
        var reachable = new HashSet<MutBasicBlock>();
        var worklist = new Queue<MutBasicBlock>([_function.Entry]);
        while (worklist.TryDequeue(out var block))
        {
            if (!reachable.Add(block))
                continue;
            foreach (var successor in block.Terminator?.Successors ?? [])
                worklist.Enqueue(successor);
        }

        foreach (var block in _function.BasicBlocks)
        {
            if (!reachable.Contains(block))
                Fail($"{_formatter.FormatBlockName(block)} is unreachable.");
        }
    }

    private void CheckNoMissingReturns()
    {
        foreach (var block in _function.BasicBlocks)
        {
            if (block.Terminator is Terminator.MissingReturn)
                Fail($"{_formatter.FormatBlockName(block)} ends in a missing return.");
        }
    }

    private void CheckNoUnreachableOperands()
    {
        foreach (var (location, operand) in Operands())
        {
            if (operand is Operand.Unreachable)
                Fail($"{location}: Contains an unreachable operand.");
        }
    }

    private void CheckMovePlace()
    {
        foreach (var (location, operand) in Operands())
        {
            if (operand is not Operand.Move move) continue;

            var fail = move.Place.Root switch
            {
                Place.Deref => $"{location}: Move rooted in a deref.",
                Place.Discard => $"{location}: Move rooted in a discard.",
                Place.Local local => local.Def.Kind switch
                {
                    LocalKind.Return => $"{location}: Move rooted in a return place.",
                    LocalKind.Parameter => local.Def.ParameterMode is not ParameterLocalMode.Owned
                        ? $"{location}: Move rooted in a borrowed or mut parameter."
                        : null,
                    LocalKind.Variable or LocalKind.Temp => null,
                },
                Place.Error => null,
                Place.Field => $"{location}: Move rooted in a class field.",
                Place.Payload => throw new UnreachableException("Payload is not a root."),
            };
            
            if (fail is { })
                Fail(fail);
        }
    }

    private void CheckNoBorrowBeforeOptimization()
    {
        // Borrows are an optimization, lowering should not emit it.
        foreach (var (location, operand) in Operands())
        {
            if (operand is Operand.Borrow)
                Fail($"{location}: Borrow operand before optimizer.");
        }
    }
    
    #endregion


    #region Program rules

    /// <summary>
    /// Runs the rules that span the whole program. Returns the report, or <c>null</c> if the program is valid.
    /// </summary>
    private static string? ValidateProgram(MirProgram program, MirStage stage)
    {
        List<string> errors = [];

        // Rules for every stage
        CheckEntryHasFunction(program, errors);
        CheckCalledFunsHaveFunctions(program, errors);
        CheckNoBorrowsIntoOwnedParameters(program, errors);

        // No stage specific program rules yet. Add them like in ValidateFunction.

        if (errors.Count == 0)
            return null;

        var builder = new StringBuilder();
        builder.AppendLine($"The MIR program is invalid at stage {stage}:");
        foreach (var error in errors)
            builder.AppendLine($"  - {error}");
        return builder.ToString();
    }

    private static void CheckEntryHasFunction(MirProgram program, List<string> errors)
    {
        if (!program.BodyOwners.Contains(program.EntryOwner))
            errors.Add("The entry has no function in the program.");
    }

    private static void CheckCalledFunsHaveFunctions(MirProgram program, List<string> errors)
    {
        foreach (var function in program.MirFunctions)
        foreach (var block in function.BasicBlocks)
        foreach (var instruction in block.Instructions)
        {
            if (instruction is Instruction.Call call && !program.BodyOwners.Contains(call.Fun))
                errors.Add($"'{function.DisplayName}' calls '{call.Fun.FullInternalName}', which has no function in the program.");
        }
    }

    private static void CheckNoBorrowsIntoOwnedParameters(MirProgram program, List<string> errors)
    {
        // Parameters in mir can either be owned or borrowed.
        // Calls must never borrow into an owned parameter.
        
        foreach (var function in program.MirFunctions)
        foreach (var site in Sites(function))
        {
            if (site.Instruction is Instruction.Call call)
            {
                for (var i = 0; i < call.Arguments.Length; i++)
                {
                    var callee = program.GetMirFunction(call.Fun);
                    if (call.Arguments[i] is Operand.Borrow && callee.Parameters[i].IsOwned)
                        errors.Add($"{site.Location}: Borrow into owned fun parameter {call.Fun.Parameters[i].Name}.");
                }
            }
            else if (site.Instruction is Instruction.VmCall vmCall)
            {
                for (var i = 0; i < vmCall.Arguments.Length; i++)
                {
                    if (vmCall.Arguments[i] is Operand.Borrow && vmCall.Kind.IsParameterOwned(i))
                        errors.Add($"{site.Location}: Borrow into owned parameter {i} of vmcall {vmCall.Kind}.");
                }
            }
            
            // Operators are always borrowed.
        }
    }
    
    #endregion


    #region Walking the function

    /// <summary>
    /// An instruction or a terminator, together with a readable location like <c>bb2, instruction 1</c>.
    /// </summary>
    private readonly record struct Site(string Location, Instruction? Instruction, Terminator? Terminator)
    {
        public ImmutableArray<Place> Targets => Instruction?.Targets ?? [];

        public ImmutableArray<Operand> Operands => Instruction?.Operands ?? Terminator?.Operands ?? [];
    }

    /// <summary>
    /// Every instruction and terminator of every listed block.
    /// </summary>
    private static IEnumerable<Site> Sites(MutMirFunction function, MirFormatter? formatter = null)
    {
        formatter ??= new(function);
        foreach (var block in function.BasicBlocks)
        {
            for (var i = 0; i < block.Instructions.Count; i++)
                yield return new Site($"{formatter.FormatBlockName(block)}, instruction {i}", block.Instructions[i], null);

            if (block.Terminator is { })
                yield return new Site($"{formatter.FormatBlockName(block)}, terminator", null, block.Terminator);
        }
    }

    private IEnumerable<Site> Sites()
        => Sites(_function, _formatter);

    /// <summary>
    /// Every operand of every instruction and terminator.
    /// </summary>
    private IEnumerable<(string Location, Operand Operand)> Operands()
        => Sites().SelectMany(site => site.Operands.Select(operand => (site.Location, operand)));

    /// <summary>
    /// Every place, including targets, places inside operands and nested places
    /// (the receiver of a field, the reference of a deref).
    /// </summary>
    private IEnumerable<(string Location, Place Place)> Places()
        => Sites().SelectMany(site => site.Targets
            .SelectMany(WithNestedPlaces)
            .Concat(site.Operands.SelectMany(PlacesIn))
            .Select(place => (site.Location, place)));

    private static IEnumerable<Place> PlacesIn(Operand operand) => operand switch
    {
        Operand.Copy copy => WithNestedPlaces(copy.Place),
        Operand.Move move => WithNestedPlaces(move.Place),
        Operand.Borrow borrow => WithNestedPlaces(borrow.Place),
        Operand.Ref @ref => WithNestedPlaces(@ref.Place),
        Operand.Const or Operand.ConstEval or Operand.Unreachable or Operand.Error => [],
    };

    private static IEnumerable<Place> WithNestedPlaces(Place place) => place switch
    {
        Place.Field field => [place, .. WithNestedPlaces(field.Receiver)],
        Place.Deref deref => [place, .. WithNestedPlaces(deref.Reference)],
        Place.Payload payload => [place, .. WithNestedPlaces(payload.Subject)],
        Place.Local or Place.Discard or Place.Error => [place],
    };

    #endregion


    #region Reporting

    private void Fail(string message)
        => _errors.Add(message);

    private string FunctionReport()
    {
        var builder = new StringBuilder();
        builder.AppendLine($"The MIR of '{_function.DisplayName}' is invalid at stage {_stage}:");
        foreach (var error in _errors)
            builder.AppendLine($"  - {error}");

        builder.AppendLine().Append(_formatter.FormatFunction());
        return builder.ToString();
    }

    #endregion
}