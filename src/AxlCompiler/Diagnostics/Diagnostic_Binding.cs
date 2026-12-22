using System.Collections.Immutable;
using System.Diagnostics;
using AxlCompiler.Binding;
using AxlCompiler.Binding.BoundTree;
using AxlCompiler.Symbols;
using AxlCompiler.Syntax;
using AxlCompiler.Syntax.Tree;
using AxlCompiler.Text;

namespace AxlCompiler.Diagnostics;

public partial record Diagnostic
{
    public sealed record TypeMismatch(BoundValue Value, TypeSymbol Expected) : Error
    {
        public override ImmutableArray<SourceLocation> Locations
            => [Value.Syntax!.Location];

        public override string Message
            => $"Expected type ‘{Expected.FullName}‘ but got ‘{Value.Type.FullName}‘.";
    }

    public sealed record CompoundAssignTypeMismatch(TypeSymbol TargetType, FunSymbol OperatorFun, Token Operator)
        : Error
    {
        public override ImmutableArray<SourceLocation> Locations
            => [Operator.Location];

        public override string Message
            =>
                $"Cannot use ‘{Operator.Text}‘ on ‘{TargetType.FullName}‘, because ‘{OperatorFun.Name}‘ returns ‘{OperatorFun.ReturnType.FullName}‘.";
    }

    public sealed record ArgumentTypeMismatch(BoundArgument Argument, ParameterSymbol Parameter) : Error
    {
        public override ImmutableArray<SourceLocation> Locations
            =>
            [
                Argument.Syntax!.MutKw is not null
                    ? SourceLocation.FromTo(Argument.Syntax!.MutKw.Location, Argument.Syntax!.Expr.Location)
                    : Argument.Syntax!.Expr.Location
            ];

        public override string Message => Parameter.IsMut
            ? $"Argument for ‘{Parameter.Name}‘ must be ‘mut {Parameter.Type.FullName}‘, but got ‘{Argument.ArgumentTypeFullDisplayText}‘."
            : $"Argument for ‘{Parameter.Name}‘ must be ‘{Parameter.Type.FullName}‘, but got ‘{Argument.ArgumentTypeFullDisplayText}‘.";
    }

    public sealed record MissingInitializer(VarDeclSyntax VarDeclSyntax) : Error
    {
        public override ImmutableArray<SourceLocation> Locations
            => [VarDeclSyntax.SyntaxElements().First().Location];

        public override string Message
            => "Initializer must be specified.";
    }

    public sealed record MissingTypeOrInitializer(VarDeclSyntax VarDeclSyntax) : Error
    {
        public override ImmutableArray<SourceLocation> Locations
            => [VarDeclSyntax.Name.Location];

        public override string Message
            => $"Cannot infer the type of ‘{VarDeclSyntax.Name.Text.ToString()}‘, because it has neither a type annotation nor an initializer.";

        public override string Hint
            => "Add a type annotation or an initializer.";
    }

    public sealed record UndefinedName(ExprSyntax Syntax) : Error
    {
        public override ImmutableArray<SourceLocation> Locations
            => [Syntax.Location];

        public override string Message
            => $"Cannot find name ‘{Syntax.Text.ToString()}‘ in this scope.";
    }

    public sealed record UndefinedOperator(
        SyntaxElement Syntax,
        string Operator,
        ImmutableArray<TypeSymbol> OperandTypes) : Error
    {
        public override ImmutableArray<SourceLocation> Locations => [Syntax.Location];

        public override string Message
            => $"Operator ‘{Operator}‘ is not defined for {GetTypeString()}.";

        private string GetTypeString()
        {
            return OperandTypes.Length == 1
                ? $"‘{OperandTypes[0].FullName}‘"
                : $"{string.Join(", ", OperandTypes[..^1].Select(expr => expr.FullName))} and {OperandTypes[^1].FullName}";
        }
    }

    public sealed record CannotAssign(BoundNode BoundTarget) : Error
    {
        public override ImmutableArray<SourceLocation> Locations
            => [BoundTarget.Syntax!.Location];

        public override string Message =>
            $"Cannot assign to '{BoundTarget.Syntax?.Text.ToString() ?? ""}', because {GetReasonText(BoundTarget)}.";

        internal static string GetReasonText(BoundNode node)
        {
            return node switch
            {
                BoundValue value => value.PlaceKind switch
                {
                    PlaceKind.Value => "it is a temporary value",
                    PlaceKind.ReadOnlyPlace => value.PlaceRoot switch
                    {
                        BoundLocal { Local: ParameterSymbol { IsSelf: true } selfParameter }
                            => selfParameter.Owner.Owner switch
                            {
                                NamedTypeSymbol => "'self' is read-only in a non-mut fun",
                                _ => "'self' is read-only here",
                            },

                        BoundLocal { Local: ParameterSymbol p } => $"parameter '{p.Name}' is not 'mut'",
                        BoundLocal { Local: IterationVariableSymbol itVar } =>
                            $"'{itVar.Name}' is an iteration variable.",
                        BoundLocal { Local: var v } => $"'{v.Name}' is declared with 'let'",
                        _ => "it is read-only",
                    },
                    _ => "it is not mutable",
                },
                BoundFunGroup => "it is a fun",
                BoundNamespace => "it is a namespace",
                
                BoundUnappliedVariant => "it is an enum variant",
                
                BoundType or BoundUnspecializedType => "it is a type",
                BoundPattern => "it is a pattern",
                BoundStmt => "it is a statement",
            };
        }
    }

    public sealed record CannotPassAsMut(BoundNode Node) : Error
    {
        public override ImmutableArray<SourceLocation> Locations
            => [Node.Syntax!.Location];

        public override string Message =>
            $"Cannot pass '{Node.Syntax?.Text.ToString() ?? ""}' as 'mut', because {CannotAssign.GetReasonText(Node)}.";
    }
    
    public sealed record CannotTakeReference(BoundNode Node) : Error
    {
        public override ImmutableArray<SourceLocation> Locations
            => [Node.Syntax!.Location];

        public override string Message => $"Cannot take reference of '{Node.Syntax?.Text.ToString() ?? ""}', because " + Node switch
        {
            BoundValue value => value.PlaceKind switch
            {
                PlaceKind.Value => "it is a temporary value",
                _ => value.PlaceRoot switch
                {
                    BoundLocal { Local: ParameterSymbol { IsSelf: true } }
                        => "it is rooted in 'self', which is not local to this function.",
                    BoundLocal { Local: ParameterSymbol } 
                        => "it is rooted in a parameter, which is not local to this function.",
                    BoundLocal { Local: IterationVariableSymbol } 
                        => "it is rooted in an iteration variable, which is read-only.",
                    BoundLocal { Local: var v } => $"'{v.Name}' is declared with 'let'.",
                    BoundCall => "it is rooted in a call return variable, which is not local to this function.",
                    
                    _ => "it is read-only.",
                },
            },
            BoundFunGroup => "it is a fun.",
            BoundNamespace => "it is a namespace.",

            BoundUnappliedVariant => "it is an enum variant.",

            BoundType or BoundUnspecializedType => "it is a type.",
            BoundPattern => "it is a pattern.",
            BoundStmt => "it is a statement.",
        };
    }

    public sealed record CannotReturnAsMut(BoundNode Node) : Error
    {
        public override ImmutableArray<SourceLocation> Locations
            => [Node.Syntax!.Location];

        public override string Message =>
            $"Cannot return '{Node.Syntax?.Text.ToString() ?? ""}' as 'mut', because {CannotAssign.GetReasonText(Node)}.";
    }

    public sealed record MutReturnEscapesScope(BoundValue Value) : Error
    {
        public override ImmutableArray<SourceLocation> Locations
            => [Value.Syntax!.Location];

        public override string Message =>
            $"Cannot return '{Value.Syntax?.Text.ToString() ?? ""}' as 'mut', because it only lives until the end of the function.";
    }

    public sealed record CannotMutateReceiver(BoundValue Receiver, FunSymbol Fun, SyntaxNode FunSyntax) : Error
    {
        public override ImmutableArray<SourceLocation> Locations => [SyntaxLocations.RightmostName(FunSyntax)];

        public override string Message =>
            $"Cannot call 'mut' fun '{Fun.FullName}' on '{Receiver.Syntax?.Text.ToString() ?? "self"}', because {CannotAssign.GetReasonText(Receiver)}.";
    }

    public sealed record BreakOrContinueOutsideLoop(ExprSyntax Syntax) : Error
    {
        public override ImmutableArray<SourceLocation> Locations => [Syntax.SyntaxElements().First().Location];

        public override string Message => Syntax is BreakExprSyntax
            ? "Break is only valid inside loops."
            : "Continue is only valid inside loops.";
    }

    public sealed record MissingElse(IfExprSyntax Syntax) : Error
    {
        public override ImmutableArray<SourceLocation> Locations
            => [Syntax.SyntaxElements().First().Location];

        public override string Message
            => "‘if‘ must have an ‘else‘ branch if used as an expression.";
    }

    public sealed record IncompatibleBranches(BoundValue First, BoundValue Second) : Error
    {
        public override ImmutableArray<SourceLocation> Locations
            => [First.Syntax!.Location, Second.Syntax!.Location];

        public override string Message
            =>
                $"Both ‘if‘ and ‘else‘ branches must have the same type. Got ‘{First.Type.FullName}‘ and ‘{Second.Type.FullName}‘.";
    }

    /// <summary>
    /// The arms of a switch have no common type. All <paramref name="Arms" />
    /// determine the type together, so all are at fault. Only pass arms that
    /// determine the type, not those of type <c>Never</c> or with errors.
    /// </summary>
    public sealed record IncompatibleArms(ImmutableArray<BoundValue> Arms) : Error
    {
        public override ImmutableArray<SourceLocation> Locations
            => [.. Arms.Select(arm => arm.Syntax!.Location)];

        public override string Message
            => $"All ‘switch‘ arms must have the same type, but got {GetTypesString()}.";

        private string GetTypesString()
        {
            var types = Arms.Select(arm => $"‘{arm.Type.FullName}‘").Distinct().ToArray();
            return $"{string.Join(", ", types[..^1])} and {types[^1]}";
        }
    }

    public sealed record UndefinedMember(BoundNode Left, SyntaxNode Syntax) : Error
    {
        public override ImmutableArray<SourceLocation> Locations => [MemberLocation];

        public override string Message => Left switch
        {
            BoundValue value => $"‘{value.Type.FullName}‘ has no member ‘{MemberLocation.Text.ToString()}‘.",
            BoundType type => $"‘{type.Type.FullName}‘ has no member ‘{MemberLocation.Text.ToString()}‘.",
            BoundNamespace ns => $"‘{ns.Namespace.FullName}‘ has no member ‘{MemberLocation.Text.ToString()}‘.",

            _ => $"Cannot find member ‘{MemberLocation.Text.ToString()}‘.",
        };

        private SourceLocation MemberLocation => SyntaxLocations.RightmostName(Syntax);
    }

    public sealed record CannotConvertToString(BoundValue Node) : Error
    {
        public override ImmutableArray<SourceLocation> Locations => [Node.Syntax!.Location];

        public override string Message
            =>
                $"Cannot use ‘{Node.Type.FullName}‘ in a string, because it has no ‘fun ToString()‘ returning ‘String‘.";
    }

    public sealed record WrongArgumentCount(ImmutableArray<FunSymbol> Candidates, int ArgumentCount, SyntaxNode Syntax)
        : Error
    {
        public override ImmutableArray<SourceLocation> Locations
            => [SyntaxLocations.InsideArgList(Syntax)];

        public override string Message => (Candidates[0].Role, Candidates.Length) switch
            {
                (FunRole.Init, 1) =>
                    $"Initializer of ‘{Candidates[0].FullName}‘ takes {GetArgCountText(Candidates[0].Parameters.Length)}, but {ArgCountWasOrWere(ArgumentCount)} given.",

                (FunRole.Init, _) =>
                    $"No initializer for ‘{Candidates[0].FullName}‘ takes {GetArgCountText(ArgumentCount)}.",

                (_, 1) =>
                    $"‘{Candidates[0].FullName}‘ takes {GetArgCountText(Candidates[0].Parameters.Length)}, but {ArgCountWasOrWere(ArgumentCount)} given.",

                (_, _) => $"No overload of ‘{Candidates[0].FullName}‘ takes {GetArgCountText(ArgumentCount)}.",
            };

        private static string GetArgCountText(int number)
        {
            return number == 1 ? "1 argument" : $"{number} arguments";
        }

        private static string ArgCountWasOrWere(int number)
        {
            return number == 1 ? "1 was" : $"{number} were";
        }
    }

    public sealed record CannotCall(SyntaxNode Syntax) : Error
    {
        public override ImmutableArray<SourceLocation> Locations => [SyntaxLocations.RightmostName(Syntax)];

        public override string Message => $"'{Syntax.Text}' cannot be called.";
    }

    public sealed record InvalidNumber(TypeSymbol TargetType, SyntaxNode Syntax) : Error
    {
        public override ImmutableArray<SourceLocation> Locations => [Syntax.Location];

        public override string Message
            => $"‘{Syntax.Text}‘ is not a valid ‘{TargetType.FullName}‘.";
    }

    public sealed record DuplicateFunDeclarations(ImmutableArray<SourceFunDefinition> Duplicates) : Error
    {
        public override ImmutableArray<SourceLocation> Locations
            // Squiggle the name and parameter list, since they are at fault.
            =>
            [
                .. Duplicates.Select(fun =>
                    SourceLocation.FromTo(fun.DeclarationSyntax.Name.Location,
                        fun.DeclarationSyntax.ParameterList.Location)),
            ];

        public override string LocationLabel => "Also declared here.";

        public override string Message =>
            $"‘{Duplicates[0].Identity.FullNameWithoutOwnTypeArgs}‘ with the same number of parameters is already declared.";
    }

    public sealed record DuplicateInitDeclarations(ImmutableArray<InitFunDefinition> Duplicates) : Error
    {
        public override ImmutableArray<SourceLocation> Locations
            // Squiggle the name and parameter list, since they are at fault.
            =>
            [
                .. Duplicates.Select(fun => fun switch
                {
                    SourceInitFunDefinition source  => SourceLocation.FromTo(
                        source.DeclarationSyntax.InitToken.Location, source.DeclarationSyntax.ParameterList!.Location),
                    SyntheticInitFunDefinition synthetic => synthetic.DeclarationSyntax.InitToken.Location,
                })
            ];

        public override string LocationLabel => "Also declared here.";

        public override string Message =>
            "Another init with the same number of parameters is already declared.";

        // The arity of a synthesized init is invisible in source, so spell it out.
        public override string? Hint
            => Duplicates.OfType<SyntheticInitFunDefinition>().FirstOrDefault() is { } synthetic
                ? synthetic.Parameters.IsEmpty
                    ? $"‘{synthetic.DeclarationSyntax.InitToken.Text};‘ takes no parameters, because there are no fields."
                    : $"‘{synthetic.DeclarationSyntax.InitToken.Text};‘ takes one parameter per field: " +
                      $"{string.Join(", ", synthetic.Parameters.Select(p => $"‘{p.Name}‘"))}."
                : null;
    }

    public sealed record InitExposesInternalFields(
        SyntheticInitFunDefinition Init,
        ImmutableArray<FieldSymbol> InternalFields) : Error
    {
        // The `init` token is at fault: `_init;` would be fine with the same fields.
        public override ImmutableArray<SourceLocation> Locations => [Init.DeclarationSyntax.InitToken.Location];

        public override string Message => InternalFields.Length == 1
            ? $"Cannot synthesize a visible init, because {FieldListText()} is internal."
            : $"Cannot synthesize a visible init, because {FieldListText()} are internal.";

        public override string Hint => "Use ‘_init;‘ instead, or write the init yourself.";

        public override ImmutableArray<LabeledSourceLocation> Related =>
        [
            .. InternalFields.Select(@field =>
                new LabeledSourceLocation(@field.Definition.DeclarationSyntax.Name.Location, "Internal field.")),
        ];

        private string FieldListText()
        {
            return InternalFields.Length == 1
                ? $"‘{InternalFields[0].Name}‘"
                : $"{string.Join(", ", InternalFields[..^1].Select(f => $"‘{f.Name}‘"))} and ‘{InternalFields[^1].Name}‘";
        }
    }

    public sealed record DuplicateParameters(ImmutableArray<ParameterSymbol> Duplicates) : Error
    {
        public override ImmutableArray<SourceLocation> Locations
            // Squiggle all parameter names
            =>
            [
                .. Duplicates.Where(param => param.DeclarationSyntax is not null)
                    .Select(param => param.DeclarationSyntax!.Name.Location),
            ];

        public override string LocationLabel => "Also declared here.";

        public override string Message => $"Duplicate parameter ‘{Duplicates[0].Name}‘.";
    }

    public sealed record AmbiguousCall(
        ImmutableArray<FunSymbol> Candidates,
        SyntaxNode Syntax) : Error
    {
        public override ImmutableArray<SourceLocation> Locations =>
            [SyntaxLocations.Callee(Syntax)];

        public override string Message => $"""
                                           Call to ‘{SyntaxLocations.Callee(Syntax).Text}‘ is ambiguous between:
                                           {CandidateString}
                                           """;

        private string CandidateString =>
            string.Join('\n', Candidates
                .Take(5)
                .Select(fun => fun.ShortDisplayTextWithParameterTypes))
            + (Candidates.Length > 5 ? $"... and {Candidates.Length - 5} more." : "");
    }

    public sealed record MissingReturnValue(FunSymbol Fun, SyntaxNode Syntax) : Error
    {
        public override ImmutableArray<SourceLocation> Locations => [Syntax.Location];
        public override string Message => $"‘{Fun.Name}‘ must return a value of type ‘{Fun.ReturnType.FullName}‘.";
    }

    public sealed record StaticMemberThroughInstance(Symbol Symbol, SyntaxNode Syntax) : Error
    {
        public override ImmutableArray<SourceLocation> Locations => [SyntaxLocations.RightmostName(Syntax)];

        public override string Message => Symbol switch
        {
            FunSymbol =>
                $"{Symbol.ShortDisplayText.Capitalize()} is static. Call it as ‘{Symbol.FullName}(...)‘ instead.",
            ConstSymbol =>
                $"{Symbol.ShortDisplayText.Capitalize()} is a const. Access it through ‘{Symbol.FullName}‘ instead.",
            VariantSymbol =>
                $"{Symbol.ShortDisplayText.Capitalize()} is an enum member. Access it through ‘{Symbol.FullName}‘ instead.",
            _ =>
                $"{Symbol.ShortDisplayText.Capitalize()} is static and cannot be accessed through an instance.",
        };
    }

    public sealed record NotAValue(BoundNode BoundNode) : Error
    {
        public override ImmutableArray<SourceLocation> Locations => [SyntaxLocations.RightmostName(BoundNode.Syntax!)];

        public override string Message => BoundNode switch
        {
            BoundType type => $"‘{type.Type.FullName}‘ is a type, not a value.",
            BoundUnappliedVariant variant => $"‘{variant.Variant.FullName}‘ is an enum variant, not a value.",
            BoundUnspecializedType type => $"‘{type.Type.FullName}‘ is a type, not a value.",
            BoundNamespace ns => $"‘{ns.Namespace.FullName}‘ is a namespace, not a value.",
            BoundFunGroup funGroup =>
                $"‘{funGroup.Candidates[0].FullNameWithoutOwnTypeArgs}‘ is a fun, not a value. Did you mean to call it?",
            
            // Value should of course not report. To be resilient, just include it.
            BoundValue value => $"‘{value.Type.FullName}‘ is a value, _not_? a value.",
            BoundPattern => "Expected a value, got a pattern.",
            BoundStmt => "Expected a value, got a statement.",
        };
    }

    public sealed record NotAType(ImmutableArray<Symbol> Candidates, SyntaxNode Syntax) : Error
    {
        public override ImmutableArray<SourceLocation> Locations => [SyntaxLocations.RightmostName(Syntax)];

        public override string Message => Candidates.Length >= 1
            ? $"{Candidates[0].ShortDisplayText.Capitalize()} is not a type."
            : "Expected a type, got a value.";
    }

    public sealed record NotANamespace(ImmutableArray<Symbol> Candidates, SyntaxNode Syntax) : Error
    {
        public override ImmutableArray<SourceLocation> Locations => [SyntaxLocations.RightmostName(Syntax)];

        public override string Message => Candidates.Length >= 1
            ? $"{Candidates[0].ShortDisplayText.Capitalize()} is not a namespace."
            : "Expected a namespace, got a value.";
    }

    public sealed record NotATypeOrNamespace(ImmutableArray<Symbol> Candidates, SyntaxNode Syntax) : Error
    {
        public override ImmutableArray<SourceLocation> Locations => [SyntaxLocations.RightmostName(Syntax)];

        public override string Message => Candidates.Length >= 1
            ? $"{Candidates[0].ShortDisplayText.Capitalize()} is not a type or namespace."
            : "Expected a type or namespace, got a value.";
    }
    
    public sealed record NotAVariant(ImmutableArray<Symbol> Candidates, SyntaxNode Syntax) : Error
    {
        public override ImmutableArray<SourceLocation> Locations => [SyntaxLocations.RightmostName(Syntax)];

        public override string Message => Candidates.Length >= 1
            ? $"{Candidates[0].ShortDisplayText.Capitalize()} is not an enum variant."
            : "Expected an enum variant, got a value.";
    }

    public sealed record AlreadyDeclared(ImmutableArray<Symbol> OffendingSymbols) : Error
    {
        public override ImmutableArray<SourceLocation> Locations
            // Squiggle the name and parameter list, since they are at fault.
            =>
            [
                .. OffendingSymbols.SelectMany(symbol => symbol.NameSyntax.Select(s => s.Location)),
            ];

        public override string LocationLabel => "Also declared here.";

        public override string Message => $"‘{OffendingSymbols[0].Name}‘ is already declared in this scope.";
    }

    public sealed record RecursiveStructLayout(TypeSymbol StructSymbol, ImmutableArray<FieldSymbol> FieldPath) : Error
    {
        public override ImmutableArray<SourceLocation> Locations =>
            [FieldPath[0].Definition.DeclarationSyntax.TypeExpr.Location];

        public override string Message =>
            $"Type ‘{StructSymbol.FullName}‘ has a cycle in its layout. The cycle is through fields {GetCycleString()}";

        private string GetCycleString()
        {
            return string.Join(" -> ", FieldPath.Select(field => $"‘{field.FullName}: {field.Type.FullName}‘"));
        }
    }

    public sealed record DuplicateArgumentNames(ImmutableArray<ArgSyntax> DuplicateNameSyntax) : Error
    {
        public override ImmutableArray<SourceLocation> Locations =>
            [.. DuplicateNameSyntax.Select(a => a.Name!.Location)];

        /// <inheritdoc />
        public override string LocationLabel => "Also named here.";

        public override string Message =>
            $"Duplicate argument name ‘{DuplicateNameSyntax[0].Name!.Text}‘.";
    }

    public sealed record CannotInitialize(TypeSymbol Type, SyntaxNode Syntax) : Error
    {
        public override ImmutableArray<SourceLocation> Locations
            => [SyntaxLocations.Callee(Syntax)];

        public override string Message => Type switch
        {
            TypeParameterSymbol => $"‘{Type.FullName}‘ cannot be initialized, because it is a type parameter.",
            _ => $"‘{Type.FullName}‘ cannot be initialized.",
        };
    }

    public sealed record StaticFunCannotBeMut(Token Syntax, string FunName) : Error
    {
        public override ImmutableArray<SourceLocation> Locations => [Syntax.Location];

        public override string Message =>
            $"‘{FunName}‘ cannot be ‘{Syntax.Text}‘, because it is static.";
    }

    public sealed record InvalidSelfRef(SyntaxNode Syntax) : Error
    {
        public override ImmutableArray<SourceLocation> Locations => [Syntax.Location];

        public override string Message => "‘self‘ is only available inside non-static funs of a type.";
    }

    public sealed record InstanceMemberInStaticContext(Symbol InstanceMember, Symbol? Context, SyntaxNode Syntax)
        : Error
    {
        public override ImmutableArray<SourceLocation> Locations => [SyntaxLocations.RightmostName(Syntax)];

        public override string Message =>
            $"{InstanceMember.ShortDisplayText.Capitalize()} needs an instance of ‘{InstanceMember.OwningType?.FullName ?? "???"}‘, but there is no ‘self‘ here{GetReasonText()}.";

        private FunSymbol? GetOutermostFun()
        {
            return (FunSymbol?)Context?.SelfAndOwners().TakeWhile(s => s is FunSymbol).LastOrDefault();
        }

        private string GetReasonText()
        {
            return GetOutermostFun() is { } outermostFun
                ? $", because {outermostFun.ShortDisplayText} is declared ‘static‘"
                : "";
        }
    }

    public sealed record InstanceMemberThroughType(Symbol InstanceMember, SyntaxNode Syntax) : Error
    {
        public override ImmutableArray<SourceLocation> Locations => [SyntaxLocations.RightmostName(Syntax)];

        public override string Message =>
            $"{InstanceMember.ShortDisplayText.Capitalize()} needs an instance of ‘{InstanceMember.OwningType?.FullName ?? "???"}‘. It can not be accessed through the type.";
    }

    public sealed record AmbiguousReference(ImmutableArray<Symbol> Candidates, SyntaxNode Syntax) : Error
    {
        public AmbiguousReference(LookupResult lookupResult, SyntaxNode Syntax)
            : this(lookupResult.Symbols, Syntax)
        {
        }

        public override ImmutableArray<SourceLocation> Locations => [SyntaxLocations.RightmostName(Syntax)];

        public override string Message =>
            $"‘{SyntaxLocations.RightmostName(Syntax).Text}‘ is ambiguous. It could refer to {GetSymbolsText()}.";

        private string GetSymbolsText()
        {
            return Candidates.Length switch
            {
                0 => "no symbol",
                1 => Candidates[0].ShortDisplayText,
                _ => string.Join(", ", Candidates[..^1].Select(s => s.ShortDisplayText))
                     + " or "
                     + Candidates[^1].ShortDisplayText,
            };
        }
    }

    public sealed record FunHasNoMembers(BoundFunGroup FunGroup, SyntaxNode Syntax) : Error
    {
        public override ImmutableArray<SourceLocation> Locations => [SyntaxLocations.RightmostName(Syntax)];
        public override string Message => $"‘{FunGroup.Candidates[0].FullName}‘ is a fun and has no members.";
    }


    public record MemberOfEnclosingType(Symbol Member, TypeSymbol SelfType, SyntaxNode Syntax) : Error
    {
        public override ImmutableArray<SourceLocation> Locations => [SyntaxLocations.RightmostName(Syntax)];

        public override string Message =>
            $"Cannot access non-static member {Member.Name} of outer type ‘{Member.OwningType?.FullName ?? "???"}‘ via nested type ‘{SelfType.Name}‘.";
    }


    public sealed record OperatorOutsideType(SyntaxNode Syntax) : Error
    {
        /// <inheritdoc />
        public override ImmutableArray<SourceLocation> Locations => [Syntax.Location];

        /// <inheritdoc />
        public override string Message => $"Operator ‘{Syntax.Text}’ can only be declared outside a type.";
    }

    public sealed record OperatorCannotBeStatic(string FunName, Token Syntax) : Error
    {
        /// <inheritdoc />
        public override ImmutableArray<SourceLocation> Locations => [Syntax.Location];

        /// <inheritdoc />
        public override string Message =>
            $"Operator ‘{FunName}’ cannot be ‘static’. It is called on a value and uses ‘self’ as its left operand.";
    }

    public sealed record OperatorCannotBeMut(string FunName, Token Syntax) : Error
    {
        /// <inheritdoc />
        public override ImmutableArray<SourceLocation> Locations => [Syntax.Location];

        /// <inheritdoc />
        public override string Message =>
            $"Operator ‘{FunName}’ cannot be ‘mut’.";
    }

    public sealed record OperatorCannotDeclareTypeParameters(string FunName, SyntaxNode Syntax) : Error
    {
        /// <inheritdoc />
        public override ImmutableArray<SourceLocation> Locations => [Syntax.Location];

        /// <inheritdoc />
        public override string Message =>
            $"Operator ‘{FunName}’ cannot declare type parameters.";
    }

    public sealed record OperatorParameterCannotBeMut(string FunName, Token Syntax) : Error
    {
        /// <inheritdoc />
        public override ImmutableArray<SourceLocation> Locations => [Syntax.Location];

        /// <inheritdoc />
        public override string Message =>
            $"Operator ‘{FunName}’ cannot declare ‘mut‘ parameters.";
    }

    public sealed record OperatorReturnTypeCannotBeMut(string FunName, Token Syntax) : Error
    {
        /// <inheritdoc />
        public override ImmutableArray<SourceLocation> Locations => [Syntax.Location];

        /// <inheritdoc />
        public override string Message =>
            $"Operator ‘{FunName}’ cannot declare a ‘mut‘ return type.";
    }

    public sealed record WrongOperatorParameterCount(SourceFunDefinition Fun) : Error
    {
        /// <inheritdoc />
        public override ImmutableArray<SourceLocation> Locations => [Fun.DeclarationSyntax.ParameterList.Location];

        /// <inheritdoc />
        public override string Message
        {
            get
            {
                var isUnary = SyntaxFacts.IsUnaryOperator(Fun.DeclarationSyntax.Name.Token.Kind);
                var isBinary = SyntaxFacts.IsBinaryOperator(Fun.DeclarationSyntax.Name.Token.Kind);
                return (isUnary, isBinary) switch
                {
                    (true, true) =>
                        $"Operator ‘{Fun.Name}’ must take 0 parameters (unary) or 1 parameter (binary), but takes {Fun.Parameters.Length}.",
                    (true, false) =>
                        $"Unary operator ‘{Fun.Name}’ must take 0 parameters, but takes {Fun.Parameters.Length}.",
                    (false, true) =>
                        $"Binary operator ‘{Fun.Name}’ must take 1 parameter, but takes {Fun.Parameters.Length}.",
                    _ => $"Wrong parameter count for operator ‘{Fun.Name}’.",
                };
            }
        }
    }

    public sealed record WrongOperatorReturnType(SourceFunDefinition Fun, TypeSymbol Expected) : Error
    {
        /// <inheritdoc />
        public override ImmutableArray<SourceLocation> Locations =>
        [
            Fun.DeclarationSyntax.ReturnTypeAnnotation?.Location ?? Fun.DeclarationSyntax.Name.Location,
        ];

        /// <inheritdoc />
        public override string Message =>
            $"Operator ‘{Fun.Name}’ must return ´{Expected.Name}´, but returns ’{Fun.ReturnType.Name}’.";
    }

    public sealed record NamespaceAlreadyDeclared(NamespaceDeclaration Declaration) : Error
    {
        /// <inheritdoc />
        public override ImmutableArray<SourceLocation> Locations =>
        [
            .. Declaration.NamespaceDeclSyntaxes.Select(s => s.Name.Location),
        ];

        /// <inheritdoc />
        public override string Message =>
            $"The namespace '{Declaration.Name}' is already declared in a dependency. Namespaces are only open across the same project.";
    }

    public sealed record InconsistentVisibility(BoundType Type, Symbol? Owner) : Error
    {
        /// <inheritdoc />
        public override ImmutableArray<SourceLocation> Locations => [SyntaxLocations.RightmostName(Type.Syntax!)];

        /// <inheritdoc />
        public override string Message => Owner is not null
            ? $"{Type.Type.ShortDisplayText} is less visible than {Owner.ShortDisplayText}."
            : $"{Type.Type.ShortDisplayText} is not globally visible.";
    }

    public sealed record UnnecessaryUsing(UsingDirectiveSyntax Syntax) : Lint
    {
        /// <inheritdoc />
        public override ImmutableArray<SourceLocation> Locations => [Syntax.Location];

        /// <inheritdoc />
        public override DiagnosticSeverity DefaultSeverity => DiagnosticSeverity.Info;

        /// <inheritdoc />
        public override string Message => "The using directive is not necessary and can safely be removed.";
    }
    
    public record MissingFunBody(FunSymbol Fun, FunDeclSyntax Syntax) : Error
    {
        /// <inheritdoc />
        public override ImmutableArray<SourceLocation> Locations =>
            [SourceLocation.FromTo(Syntax.Name.Location, Syntax.ParameterList.Location)];

        /// <inheritdoc />
        public override string Message => $"{Fun.ShortDisplayText} must declare a body.";
    }

    public sealed record UnexpectedMutReturn(Token MutKw, FunSymbol Fun) : Error
    {
        /// <inheritdoc />
        public override ImmutableArray<SourceLocation> Locations => [MutKw.Location];

        /// <inheritdoc />
        public override string Message =>
            $"‘{Fun.Name}’ does not return ‘mut’. Remove ‘mut’ or change the return type to ‘mut {Fun.ReturnType.Name}’.";
    }

    public sealed record MissingMutReturn(SyntaxNode Syntax, FunSymbol Fun) : Error
    {
        /// <inheritdoc />
        public override ImmutableArray<SourceLocation> Locations => [Syntax.Location];

        /// <inheritdoc />
        public override string Message =>
            $"‘{Fun.Name}’ returns ‘mut {Fun.ReturnType.FullName}’. Use ‘return mut ...’.";
    }

    public sealed record SubscriptNotAllowed(SubscriptExprSyntax Syntax) : Error
    {
        /// <inheritdoc />
        public override ImmutableArray<SourceLocation> Locations => [SyntaxLocations.TypeArgList(Syntax)];

        /// <inheritdoc />
        public override string Message
            => "Subscript is not allowed here. It can only be used to name type arguments.";
    }

    public sealed record TypeParametersHideOuterTypeParameter(
        SyntaxNode Syntax,
        TypeParameterSymbol HiddenParameter) : Error
    {
        /// <inheritdoc />
        public override ImmutableArray<SourceLocation> Locations => [Syntax.Location];

        /// <inheritdoc />
        public override string Message =>
            $"Type parameter ‘{HiddenParameter.Name}‘ hides the type parameter of ‘{HiddenParameter.Owner?.Name ?? "???"}‘.";
    }

    public sealed record WrongTypeArgumentCount(Symbol Symbol, int ArgCount, SyntaxNode Syntax) : Error
    {
        /// <inheritdoc />
        public override ImmutableArray<SourceLocation> Locations => [SyntaxLocations.TypeArgList(Syntax)];

        public override string Message
            => $"‘{Symbol.FullName}‘ takes {TypeArgCountText(Symbol)}, but {ArgCountWasOrWere(ArgCount)} given.";

        private static string GetArgCountText(int number)
        {
            return number == 1 ? "1 type argument" : $"{number} type arguments";
        }

        private static string ArgCountWasOrWere(int number)
        {
            return number == 1 ? "1 was" : $"{number} were";
        }

        private static int TypeArgCount(Symbol symbol)
        {
            return symbol switch
            {
                TypeSymbol type => type.TypeArguments.Length,
                FunSymbol fun => fun.TypeArguments.Length,
                _ => throw new UnreachableException(),
            };
        }

        private static string TypeArgCountText(Symbol symbol)
        {
            return GetArgCountText(TypeArgCount(symbol));
        }
    }

    public sealed record MissingTypeArguments(
        TypeSymbol Symbol,
        SyntaxNode Syntax) : Error
    {
        /// <inheritdoc />
        public override ImmutableArray<SourceLocation> Locations => [SyntaxLocations.Callee(Syntax)];

        public override string Message => $"‘{Symbol.FullName}‘ requires {TypeArgCountText(Symbol)}.";

        private static string TypeArgCountText(TypeSymbol symbol)
        {
            return symbol.TypeArguments.Length == 1
                ? "1 type argument"
                : $"{symbol.TypeArguments.Length} type arguments";
        }
    }

    public sealed record NotGeneric(Symbol Symbol, SyntaxNode Syntax) : Error
    {
        /// <inheritdoc />
        public override ImmutableArray<SourceLocation> Locations => [SyntaxLocations.TypeArgList(Syntax)];

        /// <inheritdoc />
        public override string Message => $"‘{Symbol.Name}‘ is not generic, so it cannot take type arguments.";
    }

    public sealed record TypeParameterHasOwnerName(TypeParameterSymbol TypeParameter, Symbol Owner) : Error
    {
        /// <inheritdoc />
        public override ImmutableArray<SourceLocation> Locations => [TypeParameter.DeclarationSyntax!.Name.Location];

        /// <inheritdoc />
        public override string Message =>
            $"Type parameter ‘{TypeParameter.Name}‘ has the same name as its {Owner.ShortDisplayText}.";
    }

    public sealed record TypeParameterHidesType(TypeParameterSymbol TypeParameter, TypeSymbol Type) : Lint
    {
        /// <inheritdoc />
        public override DiagnosticSeverity DefaultSeverity => DiagnosticSeverity.Warning;

        /// <inheritdoc />
        public override ImmutableArray<SourceLocation> Locations => [TypeParameter.DeclarationSyntax!.Name.Location];

        /// <inheritdoc />
        public override string Message => $"Type parameter ‘{TypeParameter.Name}‘ hides the type ‘{Type.Name}‘.";
    }

    public sealed record CannotInferTypeArguments(GenericSymbol Symbol, SyntaxNode Syntax) : Error
    {
        /// <inheritdoc />
        public override ImmutableArray<SourceLocation> Locations => [SyntaxLocations.Callee(Syntax)];

        /// <inheritdoc />
        public override string Message =>
            $"Cannot infer type arguments for {Symbol.ShortDisplayText} from usage. Specify them explicitly.";
    }

    public sealed record CannotInferMemberBase(ImplicitMemberAccessExprSyntax Syntax) : Error
    {
        /// <inheritdoc />
        public override ImmutableArray<SourceLocation> Locations => [Syntax.Location];

        /// <inheritdoc />
        public override string Message =>
            $"Cannot infer which type ‘.{Syntax.Member.Text}‘ belongs to, because no type is expected here.";

        /// <inheritdoc />
        public override string Hint => $"Write the type in front of it, like ‘SomeType.{Syntax.Member.Text}‘.";
    }

    public sealed record MagicNeedsConcreteType(FunSymbol Magic, TypeSymbol Type, ExprSyntax Syntax) : Error
    {
        /// <inheritdoc />
        public override ImmutableArray<SourceLocation> Locations => [Syntax.Location];

        /// <inheritdoc />
        public override string Message =>
            $"Cannot use ‘{Magic.Name}‘ on ‘{Type.FullName}‘, because it depends on a type parameter.";

        /// <inheritdoc />
        public override string Hint => "Use it where the type is concrete, for example at the call site of the generic fun.";
    }


    public sealed record ReturnOutsideFun(ReturnExprSyntax Syntax) : Error
    {
        /// <inheritdoc />
        public override ImmutableArray<SourceLocation> Locations => [Syntax.Children.FirstNonTriviaToken().Location];

        /// <inheritdoc />
        public override string Message => "'return' is not outside of funs.";
    }

    public sealed record PositionalAfterNamedArgument(ArgSyntax Syntax) : Error
    {
        public override ImmutableArray<SourceLocation> Locations => [Syntax.Location];

        public override string Message => "Positional arguments must come before named arguments.";

        public override string Hint => "Name this argument too, or move it before the named ones.";
    }

    public sealed record UndefinedParameter(FunSymbol Fun, NameRefSyntax NameSyntax) : Error
    {
        public override ImmutableArray<SourceLocation> Locations => [NameSyntax.Location];

        public override string Message => Fun.Role is FunRole.Init
            ? $"Initializer of ‘{Fun.FullName}‘ has no parameter ‘{NameSyntax.Text}‘."
            : $"‘{Fun.FullName}‘ has no parameter ‘{NameSyntax.Text}‘.";
    }

    public sealed record ParameterAlreadyGiven(NameRefSyntax NameSyntax) : Error
    {
        public override ImmutableArray<SourceLocation> Locations => [NameSyntax.Location];

        public override string Message =>
            $"Parameter ‘{NameSyntax.Text}‘ is already given by a positional argument.";
    }

    public sealed record PatternTypeMismatch(TypeSymbol InputType, VariantSymbol Variant, SyntaxNode Syntax) : Error
    {
        public override ImmutableArray<SourceLocation> Locations => [Syntax.Location];

        public override string Message
            =>
                $"Cannot match ‘{InputType.FullName}‘ against ‘{Variant.FullName}‘, because it is a variant of ‘{Variant.Owner.FullName}‘.";
    }

    /// <summary>
    /// A variant with a payload that is used as a value without giving the payload.
    /// </summary>
    public sealed record MissingPayload(VariantSymbol Variant, SyntaxNode Syntax) : Error
    {
        public override ImmutableArray<SourceLocation> Locations => [SyntaxLocations.RightmostName(Syntax)];

        public override string Message
            => $"‘{Variant.FullName}‘ requires a payload of type ‘{Variant.PayloadType.FullName}‘.";
    }

    /// <summary>
    /// A payload given to a variant that was declared without one.
    /// <paramref name="PayloadSyntax" /> is the given payload.
    /// </summary>
    public sealed record UnexpectedPayload(VariantSymbol Variant, SyntaxNode PayloadSyntax) : Error
    {
        public override ImmutableArray<SourceLocation> Locations => [PayloadSyntax.Location];

        public override string Message => $"‘{Variant.FullName}‘ has no payload.";
    }

    /// <summary>
    /// A variant with a payload called with zero or more than one argument.
    /// </summary>
    public sealed record WrongPayloadArgumentCount(VariantSymbol Variant, CallExprSyntax Syntax) : Error
    {
        private ImmutableArray<ArgSyntax> Args => [.. Syntax.ArgList.Arguments];

        // None: the empty parentheses. Too many: only the extra ones, the first is a fine payload.
        public override ImmutableArray<SourceLocation> Locations => Args.Length == 0
            ? [SyntaxLocations.InsideArgList(Syntax)]
            : [SourceLocation.FromTo(Args[1].Location, Args[^1].Location)];

        public override string Message => Args.Length == 0
            ? $"‘{Variant.FullName}‘ takes a payload of type ‘{Variant.PayloadType.FullName}‘, but none was given."
            : $"‘{Variant.FullName}‘ takes a single payload, but {Args.Length} were given.";
    }

    public sealed record PayloadCannotBeMut(VariantSymbol Variant, Token MutKw) : Error
    {
        public override ImmutableArray<SourceLocation> Locations => [MutKw.Location];

        public override string Message
            => $"Cannot pass the payload of ‘{Variant.FullName}‘ as ‘mut‘, because it is stored in the variant.";
    }

    public sealed record PayloadCannotBeNamed(VariantSymbol Variant, NameRefSyntax NameSyntax) : Error
    {
        public override ImmutableArray<SourceLocation> Locations => [NameSyntax.Location];

        public override string Message
            => $"Cannot name the payload of ‘{Variant.FullName}‘, because payloads have no name.";
    }

    public sealed record UnreachableArm(SyntaxNode Label) : Error
    {
        public override ImmutableArray<SourceLocation> Locations => [Label.Location];

        public override string Message => "This arm is unreachable.";
    }

    /// <summary>
    /// A switch whose arms don't cover all variants of its subject's enum and
    /// that has no ‘else‘ arm. <paramref name="MissingVariants" /> is never empty.
    /// </summary>
    public sealed record NonExhaustiveSwitch(SwitchExprSyntax Syntax, ImmutableArray<VariantSymbol> MissingVariants)
        : Error
    {
        // The `switch` keyword, like ‘MissingElse‘ does for `if`.
        public override ImmutableArray<SourceLocation> Locations => [Syntax.SyntaxElements().First().Location];

        public override string Message
            => $"‘switch‘ does not cover all variants of ‘{MissingVariants[0].Owner.FullName}‘. Missing {GetVariantsString()}.";

        public override string Hint => "Add arms for the missing variants, or an ‘else‘ arm.";

        private string GetVariantsString()
        {
            return MissingVariants.Length == 1
                ? $"‘{MissingVariants[0].Name}‘"
                : $"{string.Join(", ", MissingVariants[..^1].Select(v => $"‘{v.Name}‘"))} and ‘{MissingVariants[^1].Name}‘";
        }
    }

    public sealed record CannotDeref(BoundNode Node, DerefExprSyntax Syntax) : Error
    {
        /// <inheritdoc />
        public override ImmutableArray<SourceLocation> Locations => [Syntax.Star.Location];

        /// <inheritdoc />
        public override string Message => $"Cannot deref ‘{Syntax.Left.Text}‘, because " + Node switch
        {
            BoundValue => "it does not have a reference type.",
            
            BoundType or BoundUnspecializedType => "it is a type.",
            BoundFunGroup => "it is a fun.",
            BoundUnappliedVariant => "it is a variant.",
            BoundNamespace => "it is a namespace.",
            
            BoundStmt => "it is a statement.",
            BoundPattern => "it is a pattern.",
        };
    }

    public sealed record UncopyableFieldInCopyStruct(NamedTypeSymbol Struct, TypeSymbol Type, FieldDeclSyntax FieldSyntax) : Error
    {
        /// <inheritdoc />
        public override ImmutableArray<SourceLocation> Locations => [FieldSyntax.TypeExpr.Location];

        /// <inheritdoc />
        public override string Message => $"Cannot use ‘nocopy‘ type ‘{Type.FullName}‘ as a field type, because ‘{Struct.FullName}‘ is not declared ‘nocopy‘.";

        /// <inheritdoc />
        public override string? Hint => $"Declare it as ‘nocopy struct {Struct.Name}‘.";

        /// <inheritdoc />
        public override ImmutableArray<LabeledSourceLocation> Related => Struct.Definition is StructDefinition { DeclarationSyntax: var declaration }
            ? [new LabeledSourceLocation(declaration.Name.Location, "Declared without ‘nocopy‘.")]
            : [];
    }

    public sealed record CannotCopy(BoundValue Value) : Error
    {
        /// <inheritdoc />
        public override ImmutableArray<SourceLocation> Locations => [Value.Syntax!.Location];

        /// <inheritdoc />
        public override string Message => $"Cannot copy ‘{Value.Syntax?.Text.ToString() ?? ""}‘, because " + Value.Type switch
        {
            TypeParameterSymbol typeParameter => $"type parameter ‘{typeParameter.Name}‘ is not ‘copy‘.",
            var type => $"its type ‘{type.FullName}‘ is ‘nocopy‘.",
        };

        /// <inheritdoc />
        public override string? Hint => Value switch
        {
            // Only whole local variables can be moved.
            BoundLocal { Local: VariableSymbol variable } => $"Move it with ‘^{variable.Name}‘.",
            { Type: TypeParameterSymbol typeParameter } => $"Declare it as ‘{typeParameter.Name}: copy‘.",
            _ => null,
        };
    }

    /// <summary>
    /// A ‘let‘ pattern that would have to copy a value which is not copyable out of a borrowed subject.
    /// <paramref name="Type" /> is the type of the bound value, which is only a part of 
    /// <paramref name="Subject" />, if the pattern is nested.
    /// </summary>
    public sealed record CannotCopyIntoPattern(TypeSymbol Type, BoundValue Subject, LetPatternSyntax Syntax) : Error
    {
        /// <inheritdoc />
        public override ImmutableArray<SourceLocation> Locations => [Syntax.Location];

        /// <inheritdoc />
        public override string Message => $"Cannot copy the matched value into ‘{Syntax.Name.Text}‘, because " + Type switch
        {
            TypeParameterSymbol typeParameter => $"type parameter ‘{typeParameter.Name}‘ is not ‘copy‘.",
            var type => $"its type ‘{type.FullName}‘ is ‘nocopy‘.",
        };

        /// <inheritdoc />
        public override string? Hint => (Subject, Type) switch
        {
            // Only whole local variables can be moved.
            (BoundLocal { Local: VariableSymbol variable }, _) => $"Move the whole ‘{variable.Name}‘ into the switch with ‘^{variable.Name}‘.",
            (_, TypeParameterSymbol typeParameter) => $"Declare it as ‘{typeParameter.Name}: copy‘.",
            _ => null,
        };

        /// <inheritdoc />
        public override ImmutableArray<LabeledSourceLocation> Related
            => [new LabeledSourceLocation(Subject.Syntax!.Location, "Only borrowed by the match.")];
    }
}