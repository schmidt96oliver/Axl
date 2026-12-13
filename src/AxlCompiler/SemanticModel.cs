using System.Collections.Immutable;
using System.Diagnostics;
using AxlCompiler.Binding;
using AxlCompiler.Binding.BoundTree;
using AxlCompiler.Binding.Scopes;
using AxlCompiler.Symbols;
using AxlCompiler.Syntax;
using AxlCompiler.Syntax.Tree;
using AxlCompiler.Text;

namespace AxlCompiler;

public sealed class SemanticModel(Compilation compilation)
{
    private readonly Dictionary<(SyntaxTree, int), BinderSideEffects?> _probes = [];

    /// <summary>
    /// On access, this completes the entire <see cref="Compilation"/>. For
    /// now, this is sufficient, but it might be better to complete
    /// more fine-grained in the future for performance.
    /// </summary>
    private BinderSideEffects CompilationSideEffects
    {
        get
        {
            if (field is null)
            {
                field = new BinderSideEffects();
                compilation.Complete(field);
            }

            return field;
        }
    }


    public Symbol EnclosingSymbolAt(SourceLocation location)
    {
        Symbol symbol = compilation.NamespaceOfFile(compilation.SyntaxTreeFor(location));

        while (true)
        {
            var next = symbol.MembersVisibleFrom(compilation).FirstOrDefault(member => member.DeclarationContains(location));
            if (next is null)
                return symbol;

            symbol = next;
        }
    }

    public BodyOwner? BodyAt(SourceLocation location)
    {
        // Comparing against syntax, leading and trailing trivia does not match,
        // but for scripts, they should match.
        var matchingOwners = compilation.BodyOwners.Where(owner => owner.Symbol.DeclarationContains(location));
        if (compilation.NamespaceOfFile(compilation.SyntaxTreeFor(location)) is ScriptSymbol script)
            matchingOwners = matchingOwners.Concat([script.Fun]);
        
        // Bodies might be overlapping when a script contains funs or whenever
        // I add local funs again or similar. In that case, take the most specific
        // one, i.e. the one with the smallest declaration.
        return matchingOwners
            .OrderBy(owner => owner.Symbol.DeclaringSyntax.Sum(s => s.Location.Length))
            .Select(BodyOwner? (owner) => owner)
            .FirstOrDefault();
    }

    public BoundNode BoundNodeFor(ExprSyntax syntax)
    {
        return TryBoundNodeFor(syntax) ?? new BoundError(compilation.BaseLibrary.Error, syntax);
    }

    internal BoundNode? TryBoundNodeFor(ExprSyntax syntax)
    {
        if (CompilationSideEffects.BoundNodes.TryGetValue(syntax, out var boundNodes))
            return boundNodes[^1];

        return null;
    }


    public SymbolReference SymbolFor(Token idToken)
    {
        if (idToken.Kind is not (TokenKind.Identifier or TokenKind.MagicIdentifier) || idToken.Text is "")
            return new SymbolReference.Unresolved([], idToken.Location);

        if (idToken.Parent is NameRefSyntax nameRef)
        {
            return TryReferencedSymbolFor(nameRef) ??
                   new SymbolReference.Unresolved([], idToken.Location);
        }

        return TryDeclaredSymbolFor(idToken) is { } symbol
            ? new SymbolReference.Resolved(symbol, IsDeclaration: true, idToken.Location)
            : new SymbolReference.Unresolved([], idToken.Location);
    }

    /// <summary>
    ///     Returns the referenced symbol, but <c>null</c> if it
    ///     could not be resolved due to an internal error. Used for
    ///     testing.
    /// </summary>
    internal SymbolReference? TryReferencedSymbolFor(NameRefSyntax syntax)
    {
        if (syntax.Parent is ArgSyntax arg && arg.Name == syntax)
            return ReferencedSymbolForNamedArgument(arg);

        ExprSyntax bindableSyntax = syntax.Parent switch
        {
            MemberAccessExprSyntax memberAccess when memberAccess.Member == syntax
                => memberAccess,
            ImplicitMemberAccessExprSyntax implicitMemberAccess when implicitMemberAccess.Member == syntax
                => implicitMemberAccess,

            _ => syntax
        };

        var boundNode = TryBoundNodeFor(bindableSyntax);
        if (boundNode is BoundUnspecializedTypeRef or BoundFunGroup &&
            bindableSyntax.Parent is SubscriptExprSyntax subscript &&
            subscript.Left == bindableSyntax)
        {
            bindableSyntax = subscript;
            boundNode = TryBoundNodeFor(subscript);
        }

        return boundNode switch
        {
            BoundUnspecializedTypeRef unspecializedTypeRef => ReferencedSymbolFor(unspecializedTypeRef, bindableSyntax,
                syntax),
            IBoundSymbolRef symbolRef => new SymbolReference.Resolved(symbolRef.Symbol, IsDeclaration: false, syntax.Location),
            BoundFunGroup funGroup => ReferencedSymbolFor(funGroup, bindableSyntax, syntax),
            BoundLookupError lookupError => new SymbolReference.Unresolved(lookupError.Candidates, syntax.Location),
            _ => null
        };
    }

    private SymbolReference ReferencedSymbolFor(BoundUnspecializedTypeRef unspecializedTypeRef,
        ExprSyntax bindableSyntax, NameRefSyntax nameSyntax)
    {
        // Types can still be specialized through or through a call (inferred type args). Subscripts are handled above already.

        if (bindableSyntax.Parent is CallExprSyntax callExprSyntax && callExprSyntax.Callee == bindableSyntax)
        {
            var boundCall = BoundNodeFor(callExprSyntax);
            if (boundCall is BoundTypeInit typeInit)
                return new SymbolReference.Resolved(typeInit.Type, IsDeclaration: false, nameSyntax.Location);
            if (boundCall is BoundCallError { Candidates.Length: > 0 } error && error.Candidates.All(c => c.Role is FunRole.Init))
            {
                var types = error.Candidates.Select(f => (TypeSymbol)f.Owner!).Distinct();
                return new SymbolReference.Unresolved([.. types], nameSyntax.Location);
            }
        }

        return new SymbolReference.Unresolved([unspecializedTypeRef.Type], nameSyntax.Location);
    }

    private SymbolReference ReferencedSymbolFor(BoundFunGroup funGroup, ExprSyntax bindableSyntax, NameRefSyntax nameSyntax)
    {
        var callSyntax = bindableSyntax.Ancestors().OfType<CallExprSyntax>().FirstOrDefault();
        if (callSyntax is null || callSyntax.Callee != bindableSyntax)
        {
            return new SymbolReference.Unresolved(funGroup.Candidates.CastArray<Symbol>(),
                nameSyntax.Location);
        }

        return BoundNodeFor(callSyntax) switch
        {
            BoundCall boundCall
                => new SymbolReference.Resolved(boundCall.Fun, IsDeclaration: false, nameSyntax.Location),
            BoundCallError error
                => new SymbolReference.Unresolved(error.Candidates.CastArray<Symbol>(), nameSyntax.Location),
            
            _ when funGroup.Candidates.Length == 1
                => new SymbolReference.Resolved(funGroup.Candidates[0], IsDeclaration: false, nameSyntax.Location),
            
            _ => new SymbolReference.Unresolved(funGroup.Candidates.CastArray<Symbol>(), nameSyntax.Location),
        };
    }

    private SymbolReference? ReferencedSymbolForNamedArgument(ArgSyntax syntax)
    {
        // Arg must be part of ArgList, which must be part of CallExpr.

        Debug.Assert(syntax.Parent is ArgListSyntax argList && argList.Arguments.Contains(syntax));
        Debug.Assert(syntax.Parent.Parent is CallExprSyntax);

        var callSyntax = (CallExprSyntax)syntax.Parent.Parent;
        Debug.Assert(callSyntax.ArgList == syntax.Parent);

        var arguments = BoundNodeFor(callSyntax) switch
        {
            BoundCall call => call.Arguments,
            BoundTypeInit typeInit => typeInit.Arguments,
            BoundCallError error => error.Arguments,
            _ => []
        };

        var parameter = arguments.FirstOrDefault(a => a.Syntax == syntax)?.Parameter;
        if (parameter is null)
            return new SymbolReference.Unresolved([], syntax.Location);
        
        // Generated init funs should give the field, not the parameter
        if (parameter.Owner is { Definition: SyntheticInitFunDefinition, Owner: TypeSymbol type })
        {
            var field = type.DeclaredMembers.OfType<FieldSymbol>().FirstOrDefault(m => m.Name == parameter.Name);
            if (field is null) return null;     // Not finding anything is an error.
            return new SymbolReference.Resolved(field, IsDeclaration: false, syntax.Location);
        }

        return new SymbolReference.Resolved(parameter, IsDeclaration: false, syntax.Location);
    }

    internal Symbol? TryDeclaredSymbolFor(Token token)
    {
        if (token.Kind is not TokenKind.Identifier || token.Parent is NameRefSyntax)
            return null;

        Symbol? symbol = compilation.TopLevelSymbols.FirstOrDefault(s => s.DeclarationContains(token.Location));
        while (symbol is not null)
        {
            Debug.Assert(symbol.DeclarationContains(token.Location));

            if (symbol.NameSyntax.Contains(token))
                return symbol;

            switch (symbol)
            {
                // Structs and classes have type parameters
                case NamedTypeSymbol { Definition: SourceStructOrClassDefinition typeDefinition } when typeDefinition
                    .DeclarationSyntax
                    .TypeParameterList?.Location.Contains(token.Location) == true:
                {
                    if (token.Parent is not TypeParamSyntax) return null;

                    return typeDefinition.TypeParameters.FirstOrDefault(typeParam =>
                        typeParam.NameSyntax.Contains(token));
                }
                
                case NamedTypeSymbol { Definition: EnumDefinition typeDefinition } when typeDefinition
                    .DeclarationSyntax
                    .TypeParameterList?.Location.Contains(token.Location) == true:
                {
                    if (token.Parent is not TypeParamSyntax) return null;

                    return typeDefinition.TypeParameters.FirstOrDefault(typeParam =>
                        typeParam.NameSyntax.Contains(token));
                }

                // Scripts have members and a script fun. Note that the script fun
                // will span the entire script.
                case ScriptSymbol script:
                {
                    symbol = script.MembersVisibleFrom(compilation).FirstOrDefault(member => member.DeclarationContains(token.Location)) ??
                             script.Fun;
                    break;
                }

                // SourceFuns have type parameters and normal parameters
                case FunSymbol { Definition: SourceFunDefinition sourceFunDefinition } sourceFun:
                {
                    if (sourceFunDefinition.DeclarationSyntax.TypeParameterList?.Location.Contains(token.Location) ==
                        true)
                    {
                        if (token.Parent is not TypeParamSyntax) return null;
                        return sourceFunDefinition.TypeParameters.FirstOrDefault(typeParam =>
                            typeParam.NameSyntax.Contains(token));
                    }

                    if (sourceFunDefinition.DeclarationSyntax.ParameterList.Location.Contains(token.Location))
                    {
                        if (token.Parent is not ParamSyntax) return null;
                        return sourceFunDefinition.Parameters.FirstOrDefault(param => param.NameSyntax.Contains(token));
                    }

                    return TryDeclaredLocalInside(sourceFun, token);
                }

                case FunSymbol { Definition: SourceInitFunDefinition initFunDefinition } initFun:
                {
                    if (initFunDefinition.DeclarationSyntax.ParameterList?.Location.Contains(token.Location) == true)
                    {
                        if (token.Parent is not ParamSyntax) return null;
                        return initFunDefinition.Parameters.FirstOrDefault(param => param.NameSyntax.Contains(token));
                    }

                    return TryDeclaredLocalInside(initFun, token);
                }

                // Script funs only have a body
                case FunSymbol { Definition: ScriptFunDefinition } scriptFun:
                    return TryDeclaredLocalInside(scriptFun, token);

                // Constants have an expression
                case ConstSymbol constSymbol
                    when constSymbol.Definition.DeclarationSyntax.ValueExpr.Location.Contains(token.Location):
                {
                    // The value fun is bound through the symbol, so we must complete the constant.
                    return TryDeclaredLocalInside(constSymbol, token);
                }

                // Anything else (namespace e.g.), we can just search their members.
                default:
                    symbol = symbol.MembersVisibleFrom(compilation).FirstOrDefault(member => member.DeclarationContains(token.Location));
                    break;
            }
        }

        return null;
    }

    private static LocalSymbol? TryDeclaredLocalInside(Symbol symbol, Token idToken)
    {
        if ((idToken.Parent is not VarDeclSyntax varDeclSyntax || varDeclSyntax.Name != idToken) &&
            (idToken.Parent is not ForStmtSyntax forStmtSyntax || forStmtSyntax.IterationVariableName != idToken) &&
            (idToken.Parent is not LetPatternSyntax letPatternSyntax || letPatternSyntax.Name != idToken))
            return null;

        var sideEffects = new BinderSideEffects();
        symbol.Complete(sideEffects);
        if (!sideEffects.BoundNodes.TryGetValue(idToken.Parent, out var boundStmts) || boundStmts.Count == 0)
            return null;

        return boundStmts[^1] switch
        {
            BoundVarDecl varDecl => varDecl.Variable,
            BoundFor @for => @for.IterationVariable,
            BoundLetPattern letPattern => letPattern.Binding,
            _ => null
        };
    }


    public ImmutableArray<SymbolReference> FindReferences(Symbol symbol, SyntaxTree scope)
    {
        symbol = symbol.OriginalDefinition;

        // Narrow scope if possible
        var scopeLocation = symbol switch
        {
            LocalSymbol { Owner: not null } local
                => local.Owner!.DeclaringSyntax.FirstOrDefault(s => s.Tree == scope)?.Location,

            _ => new SourceLocation(scope.SourceText, scope.SourceText.Range)
        };
        if (scopeLocation is null)
            return [];

        return
        [
            .. scope.Tokens.Where(t =>
                    scopeLocation.Value.Contains(t.Location) && t.Kind is TokenKind.Identifier &&
                    t.Text.SequenceEqual(symbol.Name))
                .Select(SymbolFor)
                .Where(s => s.Symbols.Any(inner => Equals(inner.OriginalDefinition, symbol)))
        ];
    }


    /// <summary>
    ///     Returns all symbols that are visible at the start of the given
    ///     <paramref name="location" />. All symbols that are returned
    ///     will be bound correctly, given a valid continuation.
    /// </summary>
    public ImmutableArray<Symbol> VisibleSymbolsAtUnmapped(SourceLocation location)
    {
        return VisibleSymbolsAtUnmapped(compilation.SyntaxTreeFor(location.SourceText), location.Start);
    }

    /// <summary>
    ///     Returns representations of all symbols that are visible at the given
    ///     <paramref name="position" /> inside the given <paramref name="tree" />.
    ///     The returned symbols will not be part of the original compilation and
    ///     will not compare equal to their according symbols (hence, unmapped).
    ///     All symbols that are returned will be bound correctly, given a
    ///     valid continuation.
    /// </summary>
    public ImmutableArray<Symbol> VisibleSymbolsAtUnmapped(SyntaxTree tree, int position)
    {
        return ProbeAt(tree, position)?.VisibleSymbolsAtProbe ?? [];
    }

    public Scope ScopeAt(SourceLocation location)
    {
        var token = compilation.SyntaxTreeFor(location.SourceText).TokenAt(location.Start);
        var scope = compilation.ScopeFactory.ScopeFor(token);

        if (scope.IsCompletionRequired)
        {
            _ = CompilationSideEffects;
            Debug.Assert(!scope.IsCompletionRequired);
        }

        return scope;
    }
    
    private BinderSideEffects? ProbeAt(SyntaxTree tree, int position)
    {
        const string probeText = "__AXL_HOH_HOH_CARET__";

        if (_probes.TryGetValue((tree, position), out var probe))
            return probe;

        if (!tree.SourceText.Range.Contains(position) && position != tree.SourceText.Range.End)
        {
            _probes[(tree, position)] = null;
            return null;
        }

        // We work by forking the compilation and inserting a probe. The binder
        // cooperates and returns visible symbols through its side effects,
        // if it saw the probe.

        var textWithProbe = SourceText.From(tree.SourceText.Text.Insert(position, probeText));
        var treeWithProbe = Parser.Parse(textWithProbe);
        var probeToken = TryFindProbeToken(treeWithProbe.FileSyntax, position, probeText);
        if (probeToken is null)
        {
            // The probe did not parse as an identifier, which means that it would
            // not produce names anyway. E.g. in a comment or string.
            _probes[(tree, position)] = null;
            return null;
        }

        probe = new BinderSideEffects();
        var compilationWithProbe = compilation
            .Replace(tree, treeWithProbe)
            .WithProbe(probeToken);

        compilationWithProbe.SemanticModel.EnclosingSymbolAt(probeToken.Location).Complete(probe);

        _probes[(tree, position)] = probe;
        return probe;
    }

    private static Token? TryFindProbeToken(SyntaxNode node, int position, string probeText)
    {
        // The probe will start somewhere to the right of the given
        // position, but doesn't have to start exactly there. E.g.
        // it could be inside another identifier as in `abcPROBEdef`.

        foreach (var child in node.Children)
        {
            // Trivia is not relevant.
            if (child.Range is null) continue;
            if (!child.Range.Value.Contains(position))
                continue;
            
            // Probe might be after `@` which makes it a magic identifier
            if (child is Token { Kind: TokenKind.Identifier or TokenKind.MagicIdentifier } idToken &&
                idToken.Text.Contains(probeText, StringComparison.InvariantCulture))
            {
                return idToken;
            }

            if (child is SyntaxNode childNode && TryFindProbeToken(childNode, position, probeText) is { } probeToken)
                return probeToken;
        }

        return null;
    }
}