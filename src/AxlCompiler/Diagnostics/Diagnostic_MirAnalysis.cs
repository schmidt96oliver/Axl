using System.Collections.Immutable;
using AxlCompiler.Symbols;
using AxlCompiler.Syntax;
using AxlCompiler.Syntax.Tree;
using AxlCompiler.Text;

namespace AxlCompiler.Diagnostics;

public partial record Diagnostic
{
    public sealed record MissingReturn(SourceFunDefinition Fun) : Error
    {
        public override ImmutableArray<SourceLocation> Locations
        {
            get
            {
                // Report on '}', then '{' then on return annotation, then on entire declaration
                // Same as NeverFunReachesEnd.

                var syntax = Fun.DeclarationSyntax;
                
                if (syntax.Body.Expr is BlockExprSyntax blockExprSyntax)
                {
                    if (blockExprSyntax.SyntaxElements().First(el => el is Token { Kind: TokenKind.CloseBrace })
                        is Token { IsMissing: false } closeBraceToken)
                    {
                        return [closeBraceToken.Location];
                    }
                    
                    if (blockExprSyntax.SyntaxElements().First(el => el is Token { Kind: TokenKind.OpenBrace })
                        is Token { IsMissing: false } openBraceToken)
                    {
                        return [openBraceToken.Location];
                    }
                }

                if (syntax.ReturnTypeAnnotation is not null)
                    return [syntax.ReturnTypeAnnotation.Location];
                    
                return [syntax.Location];
            }
        }

        public override string Message => Fun.ReturnType == Fun.Compilation.BaseLibrary.Never
            ? $"{Fun.Identity.ShortDisplayText.Capitalize()} is declared to never return, but can reach the end of its body."
            : "Not all code-paths return a value.";
    }

    public sealed record FunNeverReturns(SourceFunDefinition Fun) : Lint
    {
        public override ImmutableArray<SourceLocation> Locations
        {
            get
            {
                var syntax = Fun.DeclarationSyntax;
                return syntax.ReturnTypeAnnotation is { }
                    ? [syntax.ReturnTypeAnnotation.TypeExpr.Location]
                    : [syntax.Children.First(c => c is Token { Kind: TokenKind.FunKw }).Location];
            }
        }

        /// <inheritdoc />
        public override DiagnosticSeverity DefaultSeverity => DiagnosticSeverity.Warning;
        public override string Message => $"{Fun.Identity.ShortDisplayText.Capitalize()} never returns. Declare its return type as ‘Never‘.";
    }

    public sealed record InitMissingFields(
        SourceInitFunDefinition Init,
        ImmutableArray<FieldSymbol> MissingFields,
        SyntaxNode? ReturnSyntax) : Error
    {
        public override ImmutableArray<SourceLocation> Locations
        {
            get
            {
                // Report on an explicit 'return', else on '}', then '{', then on 'init'.
                // Same fallback as MissingReturn.
                if (ReturnSyntax is not null)
                    return [ReturnSyntax.Location];

                var body = Init.DeclarationSyntax.Body;
                if (body!.SyntaxElements().First(el => el is Token { Kind: TokenKind.CloseBrace })
                    is Token { IsMissing: false } closeBraceToken)
                {
                    return [closeBraceToken.Location];
                }

                if (body.SyntaxElements().First(el => el is Token { Kind: TokenKind.OpenBrace })
                    is Token { IsMissing: false } openBraceToken)
                {
                    return [openBraceToken.Location];
                }

                return [Init.DeclarationSyntax.InitToken.Location];
            }
        }

        public override string Message => $"Not all fields are initialized. Missing: {FieldListText()}.";

        public override ImmutableArray<LabeledSourceLocation> Related =>
        [
            .. MissingFields.Select(@field =>
                new LabeledSourceLocation(@field.Definition.DeclarationSyntax.Name.Location, "Not initialized."))
        ];

        private string FieldListText()
        {
            return MissingFields.Length == 1
                ? $"‘{MissingFields[0].Name}‘"
                : $"{string.Join(", ", MissingFields[..^1].Select(f => $"‘{f.Name}‘"))} and ‘{MissingFields[^1].Name}‘";
        }
    }

    public sealed record FieldUsedBeforeInit(FieldSymbol Field, SyntaxNode Syntax) : Error
    {
        public override ImmutableArray<SourceLocation> Locations => [SyntaxLocations.RightmostName(Syntax)];

        public override string Message => $"Field ‘{Field.Name}‘ is used before it is initialized.";

        public override string Hint => "Initialize it on every path that leads here.";
    }

    public sealed record VariableUsedBeforeAssignment(string Name, VarDeclSyntax? Declaration, SyntaxNode Syntax) : Error
    {
        public override ImmutableArray<SourceLocation> Locations => [Syntax.Location];

        public override string Message => $"Variable ‘{Name}‘ is used before it is assigned.";

        public override string Hint => "Assign it on every path that leads here.";

        public override ImmutableArray<LabeledSourceLocation> Related => Declaration is null
            ? []
            : [new LabeledSourceLocation(Declaration.Name.Location, "Declared without a value.")];
    }

    public sealed record SelfUsedBeforeInit(ImmutableArray<FieldSymbol> MissingFields, SyntaxNode Syntax) : Error
    {
        // Point at the callee, because syntax might be a call for implicit self.
        // Otherwise, it will be the self keyword.
        public override ImmutableArray<SourceLocation> Locations => [SyntaxLocations.Callee(Syntax)];

        public override string Message =>
            $"‘self‘ is used before all fields are initialized. Missing: {FieldListText()}.";

        private string FieldListText()
        {
            return MissingFields.Length == 1
                ? $"‘{MissingFields[0].Name}‘"
                : $"{string.Join(", ", MissingFields[..^1].Select(f => $"‘{f.Name}‘"))} and ‘{MissingFields[^1].Name}‘";
        }
    }

    public sealed record InfiniteInstantiation(FunSymbol Fun) : Error
    {
        // It's a global diagnostic.
        /// <inheritdoc />
        public override ImmutableArray<SourceLocation> Locations => 
            Fun.Definition is SourceFunDefinition { DeclarationSyntax: var declSyntax }
            ? [SourceLocation.FromTo(declSyntax.Name.Location, declSyntax.TypeParameterList!.Location)]
            : [];

        /// <inheritdoc />
        public override string Message => $"Reached the recursion limit while instantiating ‘{Fun.FullNameWithoutOwnTypeArgs}{TypeArgText}‘.";

        /// <inheritdoc />
        public override string Hint => $"‘{Fun.Name}‘ calls itself with a type argument that grows on every call.";

        private string TypeArgText =>
            $"[{string.Join(", ", Fun.TypeArguments.Select(arg => GetTypeText(arg, 0)))}]";

        private string GetTypeText(TypeSymbol symbol, int depth)
        {
            if (symbol.TypeArguments.Length == 0) return symbol.FullNameWithoutOwnTypeArgs;
            if (depth >= 3) return "...";
            return $"{symbol.FullNameWithoutOwnTypeArgs}[{ string.Join(", ", symbol.TypeArguments.Select(arg => GetTypeText(arg, depth + 1))) }]";
        }
    }

    public sealed record ConstEvaluationPanic(ConstSymbol Symbol, string ErrorText) : Error
    {
        /// <inheritdoc />
        public override ImmutableArray<SourceLocation> Locations =>
            [Symbol.Definition.DeclarationSyntax.ValueExpr.Location];

        /// <inheritdoc />
        public override string Message => $"Evaluation of const {Symbol.FullName} panicked:\n{ErrorText}";
    }

    public sealed record ConstEvaluationOutOfFuel(ConstSymbol Symbol) : Error
    {
        /// <inheritdoc />
        public override ImmutableArray<SourceLocation> Locations =>
            [Symbol.Definition.DeclarationSyntax.ValueExpr.Location];

        /// <inheritdoc />
        public override string Message => $"Evaluation of const {Symbol.FullName} hit the fuel limit.";
    }

    public sealed record ConstEvaluationCycle(ConstSymbol Symbol, ImmutableArray<ConstSymbol> Path) : Error
    {
        /// <inheritdoc />
        public override ImmutableArray<SourceLocation> Locations =>
            [Symbol.Definition.DeclarationSyntax.ValueExpr.Location];

        /// <inheritdoc />
        public override string Message => $"Evaluation of const {Symbol.FullName} hit a cycle: {CycleText}";

        private string CycleText => string.Join(" -> ", Path.Select(c => c.FullName));
    }

    public sealed record ConstValueIsHeapAllocated(ConstSymbol Symbol) : Error
    {
        /// <inheritdoc />
        public override ImmutableArray<SourceLocation> Locations =>
            [Symbol.Definition.DeclarationSyntax.ValueExpr.Location];

        /// <inheritdoc />
        public override string Message =>
            $"The value of const {Symbol.FullName} contains heap allocated values, which is not allowed.";
    }
}