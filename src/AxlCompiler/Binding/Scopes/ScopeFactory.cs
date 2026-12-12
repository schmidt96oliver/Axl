using System.Collections.Immutable;
using System.Diagnostics;
using AxlCompiler.Symbols;
using AxlCompiler.Syntax;
using AxlCompiler.Syntax.Tree;

namespace AxlCompiler.Binding.Scopes;

/// <summary>
/// Single source of truth for scopes. It feeds both <see cref="Binder"/> and <see cref="SemanticModel"/>.
/// Requests from the language server should go through <see cref="SemanticModel"/>.
/// <para>
/// Note: The factory creates <see cref="LocalSymbol"/>s that go into a local scope
/// directly. They are not finalized, meaning that they have no type. The completion
/// of locals is dependent on the Binder running on the block that declared them. That
/// is why public requests cannot go through the factory directly.
/// </para>
/// </summary>
internal sealed class ScopeFactory(Compilation compilation)
{
    /// <summary>
    /// Which part of a scope-introducing node a child lives in.
    /// Used to cache scopes by (parent node, region).
    /// </summary>
    private enum Region
    {
        /// <summary>
        /// Usings bind here. Namespace or script member scope.
        /// </summary>
        FileOuter,
        
        /// <summary>
        /// Script/namespace members bind here. Members of a file, usings are visible. 
        /// </summary>
        FileMembers,
        
        /// <summary>
        /// Statements of a script bind here. Script members and usings are visible.
        /// </summary>
        ScriptBody,

        /// <summary>
        /// Owner is switched to the member. Type parameters and type annotations
        /// are bound here.
        /// </summary>
        MemberHeader,
        
        /// <summary>
        /// Body of a type. Its members bind here.
        /// </summary>
        TypeMembers,
        
        /// <summary>
        /// Fun signature binds here. Type parameters visible.
        /// </summary>
        FunSignature,
        
        /// <summary>
        /// Fun bodies bind here. Parameters visible.
        /// </summary>
        FunBody,
        
        // ---- Local scopes ----
        // We need many scopes here, because all expressions can introduce locals
        // through pattern bindings. These need to be visible in the entire construct
        // and might not be handled by a block directly.
        
        FunExprBody,
        ConstValue,

        /// <summary>
        /// Declared locals are visible all over the block.
        /// </summary>
        Block,
        
        WhileCondition,
        
        /// <summary>
        /// Locals declared in <see cref="WhileCondition"/> are visible.
        /// </summary>
        WhileBody,
        
        ForIterable,
        
        /// <summary>
        /// Locals declared in <see cref="ForIterable"/> and the iteration
        /// variable are visible.
        /// </summary>
        ForBody,
        
        SwitchSubject,
        
        /// <summary>
        /// Locals declared in <see cref="SwitchSubject"/> are visible.
        /// </summary>
        SwitchArmLabel,
        
        /// <summary>
        /// Locals declared in <see cref="SwitchSubject"/> and <see cref="SwitchArmLabel"/>
        /// are visible. Including the locals declared on the body.
        /// </summary>
        SwitchArmBody,
    }

    private readonly Dictionary<(SyntaxNode, Region), Scope> _scopes = [];
    private readonly Dictionary<SyntaxNode, Symbol> _declaredSymbols = [];
    private readonly HashSet<Symbol> _indexedOwners = [];
    private readonly Dictionary<SourceNamespaceSymbol, Scope> _namespaceScopes = [];

    public GlobalScope GlobalScope
    {
        get
        {
            field ??= new GlobalScope(compilation);
            return field;
        }
    }

    
    /// <summary>
    /// The scope <paramref name="element"/> binds in.
    /// </summary>
    public Scope ScopeFor(SyntaxElement element)
    {
        for (var child = element; child.Parent is { } parent; child = parent)
        {
            if (RegionFor(parent, child) is { } region)
                return GetOrCreate(parent, region);
        }

        // Only the file itself lands here.
        return element is FileSyntax file
            ? GetOrCreate(file, Region.FileOuter)
            : throw new InvalidOperationException("Element is not part of a file.");
    }

    /// <summary>
    /// The local declared by <paramref name="declaringSyntax"/>. Locals are created by
    /// the factory unfinalized, the binder finalizes them.
    /// </summary>
    internal LocalSymbol DeclaredLocal(SyntaxNode declaringSyntax)
    {
        var scope = declaringSyntax is ForStmtSyntax
            ? GetOrCreate(declaringSyntax, Region.ForBody)
            : ScopeFor(declaringSyntax);

        return (scope as LocalScope)?.DeclaredLocal(declaringSyntax)
               ?? throw new UnreachableException("Local was not created on the given scope.");
    }
    
    
    /// <summary>
    /// Completes all lazy using scopes of this compilation and merges their
    /// side effects.
    /// </summary>
    public void Complete(BinderSideEffects sideEffects)
    {
        foreach (var tree in compilation.SyntaxTrees)
            ((LazyUsingsScope)GetOrCreate(tree.FileSyntax, Region.FileMembers)).Complete(sideEffects);

        // Everything is bound now, so the binder must have finalized every local we created.
        var unfinalized = _scopes.Values.OfType<LocalScope>().SelectMany(s => s.Locals).Where(l => !l.IsFinalized).ToList();
        if (unfinalized.Count > 0)
            throw new UnreachableException($"Locals {string.Join(", ", unfinalized.Select(l => l.Name))} were never finalized by the binder.");
    }

    
    private static Region? RegionFor(SyntaxNode parent, SyntaxElement child) => parent switch
    {
        FileSyntax => child switch
        {
            UsingDirectiveSyntax => Region.FileOuter,
            StmtSyntax => Region.ScriptBody,
            _ => Region.FileMembers,
        },

        StructOrClassDeclSyntax or EnumDeclSyntax => child switch
        {
            TypeParamListSyntax => Region.MemberHeader,
            StructOrClassBodySyntax or EnumBodySyntax => Region.TypeMembers,
            _ => null,
        },

        FunDeclSyntax => child switch
        {
            TypeParamListSyntax => Region.MemberHeader,
            ParamListSyntax or ReturnTypeAnnotationSyntax => Region.FunSignature,
            FunBodySyntax => Region.FunBody,
            _ => null,
        },
        InitDeclSyntax => child switch
        {
            ParamListSyntax => Region.FunSignature,
            BlockExprSyntax => Region.FunBody,
            _ => null,
        },
        FunBodySyntax => child is ExprSyntax ? Region.FunExprBody : null,

        ConstDeclSyntax => child switch
        {
            TypeAnnotationClauseSyntax => Region.MemberHeader,
            ExprSyntax => Region.ConstValue,
            _ => null,
        },
        FieldDeclSyntax => child is TypeAnnotationClauseSyntax ? Region.MemberHeader : null,

        BlockExprSyntax => child is StmtSyntax ? Region.Block : null,
        WhileStmtSyntax => child switch
        {
            ConditionClauseSyntax => Region.WhileCondition,
            StmtSyntax => Region.WhileBody,
            _ => null,
        },
        ForStmtSyntax => child switch
        {
            ExprSyntax => Region.ForIterable,
            StmtSyntax => Region.ForBody,
            _ => null,
        },
        SwitchExprSyntax => child is SwitchSubjectSyntax or SwitchBodySyntax ? Region.SwitchSubject : null,
        SwitchArmSyntax => child switch
        {
            SwitchArmLabelSyntax => Region.SwitchArmLabel,
            ExprSyntax => Region.SwitchArmBody,
            _ => null,
        },

        _ => null,
    };

    private Scope GetOrCreate(SyntaxNode node, Region region)
    {
        if (_scopes.TryGetValue((node, region), out var scope))
            return scope;

        scope = Create(node, region);
        _scopes[(node, region)] = scope;
        return scope;
    }

    
    private Scope Create(SyntaxNode node, Region region) => region switch
    {
        Region.FileOuter => CreateFileOuterScope((FileSyntax)node),
        Region.FileMembers => CreateUsingsScope((FileSyntax)node),
        Region.ScriptBody => CreateScriptBodyScope((FileSyntax)node),

        Region.MemberHeader => ScopeFor(node).WithOwner(DeclaredSymbolFor(node)),
        Region.TypeMembers => new MemberScope(ScopeFor(node), DeclaredSymbolFor(node)),
        Region.FunSignature => new FunSignatureScope(GetOrCreate(node, Region.MemberHeader)),
        Region.FunBody => new FunBodyScope(GetOrCreate(node, Region.FunSignature)),
        Region.FunExprBody => CreateExprScope(ScopeFor(node), ((FunBodySyntax)node).Expr!),
        Region.ConstValue => CreateExprScope(GetOrCreate(node, Region.MemberHeader), ((ConstDeclSyntax)node).ValueExpr),

        Region.Block => CreateBlockScope(ScopeFor(node), node),
        Region.WhileCondition => CreateExprScope(ScopeFor(node), ((WhileStmtSyntax)node).Condition),
        Region.WhileBody => CreateWhileBodyScope((WhileStmtSyntax)node),
        Region.ForIterable => CreateExprScope(ScopeFor(node), ((ForStmtSyntax)node).IterableExpr),
        Region.ForBody => CreateForBodyScope((ForStmtSyntax)node),
        Region.SwitchSubject => CreateExprScope(ScopeFor(node), ((SwitchExprSyntax)node).Subject),
        Region.SwitchArmLabel => CreateSwitchArmLabelScope(((SwitchArmSyntax)node).Label),
        Region.SwitchArmBody => CreateExprScope(GetOrCreate(node, Region.SwitchArmLabel), ((SwitchArmSyntax)node).Body),
    };

    private Scope CreateExprScope(Scope enclosing, ExprSyntax syntax)
    {
        var locals = CreateExprLocals(enclosing.Owner, syntax);
        return locals.Length > 0 ? new LocalScope(enclosing, locals) : enclosing;
    }

    private Scope CreateBlockScope(Scope enclosing, SyntaxNode syntax)
    {
        var locals = syntax.Children.OfType<StmtSyntax>()
            .SelectMany(stmt => CreateStmtLocals(enclosing.Owner, stmt))
            .ToImmutableArray();
            
        return new LocalScope(enclosing, locals);
    }

    private Scope CreateWhileBodyScope(WhileStmtSyntax node)
    {
        // Body is a stmt, so it could be an ExprStmt that contains a block or
        // any other statement.
        
        var whileCondition = GetOrCreate(node, Region.WhileCondition);
        var locals = CreateStmtLocals(whileCondition.Owner, node.Body);
        return new LocalScope(whileCondition, locals, BindingFlags.InsideLoop);
    }

    private Scope CreateForBodyScope(ForStmtSyntax syntax)
    {
        var iterableScope = GetOrCreate(syntax, Region.ForIterable);
        var iterationVariable = new IterationVariableSymbol(iterableScope.Owner, syntax);
        var locals = CreateStmtLocals(iterableScope.Owner, syntax.Body);

        return new LocalScope(iterableScope, [iterationVariable, .. locals], BindingFlags.InsideLoop);
    }

    private Scope CreateSwitchArmLabelScope(SwitchArmLabelSyntax node)
    {
        var subjectScope = ScopeFor(node.Parent!);
        return node switch
        {
            SwitchArmPatternLabelSyntax patternLabel
                => CreatePatternLocals(subjectScope.Owner, patternLabel.Pattern) is { Length: > 0 } locals
                    ? new LocalScope(subjectScope, locals)
                    : subjectScope,

            SwitchArmElseLabelSyntax => subjectScope,
        };
    }

    
    private Scope CreateFileOuterScope(FileSyntax file)
    {
        var ns = compilation.NamespaceOfFile(file.Tree);
        return ns switch
        {
            MissingBaseNamespaceSymbol => throw new UnreachableException(),
            ScriptSymbol script => new MemberScope(GlobalScope, script),
            SourceNamespaceSymbol sourceNs => GetOrCreateNamespaceScope(sourceNs),
        };
    }

    private Scope GetOrCreateNamespaceScope(SourceNamespaceSymbol ns)
    {
        // Namespaces are declared across files and thus have no single syntax node.
        
        if (_namespaceScopes.TryGetValue(ns, out var scope))
            return scope;

        scope = ns.Owner is not SourceNamespaceSymbol owner
            ? GlobalScope.WithOwner(ns)
            : new MemberScope(GetOrCreateNamespaceScope(owner), ns);
        _namespaceScopes[ns] = scope;
        return scope;
    }

    private Scope CreateUsingsScope(FileSyntax file) 
        => new LazyUsingsScope(GetOrCreate(file, Region.FileOuter), [.. file.UsingDirectives]);

    private Scope CreateScriptBodyScope(FileSyntax file)
    {
        var fileMembers = GetOrCreate(file, Region.FileMembers);
        
        if (fileMembers.Owner is not ScriptSymbol script)
            return fileMembers;     // Statements in a namespace file. They are not bound anyway.
        
        var signatureScope = new FunSignatureScope(fileMembers.WithOwner(script.Fun));

        var locals = file.Children.OfType<StmtSyntax>()
            .SelectMany(stmt => CreateStmtLocals(signatureScope.Owner, stmt))
            .ToImmutableArray();
        return new LocalScope(signatureScope, locals);
    }
    
    private Symbol DeclaredSymbolFor(SyntaxNode declarationSyntax)
    {
        // Note: This is different from the logic the semantic model has.
        // Here, we only need to find member declarations, not (type) parameters
        // or similar.
        
        if (_declaredSymbols.TryGetValue(declarationSyntax, out var symbol))
            return symbol;

        var owner = ScopeFor(declarationSyntax).Owner;
        if (_indexedOwners.Add(owner))
        {
            foreach (var member in owner.DeclaredMembers)
            foreach (var syntax in member.DeclaringSyntax) 
                _declaredSymbols.TryAdd(syntax, member);
        }

        return _declaredSymbols[declarationSyntax];
    }

    
    private static ImmutableArray<LocalSymbol> CreateStmtLocals(Symbol owner, StmtSyntax syntax) => syntax switch
    {
        VarDeclSyntax varDecl =>
        [
            // The order is important here, since a local scope expects declarations in source order.
            // Initializer locals come _before_ the actual variable is declared.

            .. varDecl.Initializer is { } ? CreateExprLocals(owner, varDecl.Initializer) : [],
            new VariableSymbol(owner,
                varDecl.VarOrLetKwToken.Kind is TokenKind.LetKw ? VariableKind.Let : VariableKind.Var,
                varDecl),
        ],

        // For and while introduce variables on their own.
        ForStmtSyntax => [],
        WhileStmtSyntax => [],

        // Expressions contribute pattern variables recursively
        ExprStmtSyntax exprStmt => CreateExprLocals(owner, exprStmt.Expr),
    };

    private static ImmutableArray<LocalSymbol> CreateExprLocals(Symbol owner, ExprSyntax syntax)
        =>
        [
            // The only thing we care about here are expressions that could contain a pattern
            // (these can bind variables). We must filter all syntax that creates its own
            // scope.

            .. syntax.Traverse(descendInto: element => element switch
            {
                // Descend into everything that does not create a scope on its own.
                ArgListSyntax or ArgSyntax or BinaryExprSyntax or BreakExprSyntax or CallExprSyntax or
                    ConditionClauseSyntax or ContinueExprSyntax or ElseClauseSyntax or ErrorExprSyntax or
                    FalseLiteralSyntax or TrueLiteralSyntax or GroupExprSyntax or IfExprSyntax or ImplicitMemberAccessExprSyntax or
                    MemberAccessExprSyntax or NameRefSyntax or NumberLiteralSyntax or SelfSyntax or StringExprSyntax or
                    SubscriptArgListSyntax or SubscriptExprSyntax or UnaryExprSyntax or ReturnExprSyntax or
                    StringPartSyntax or IsPatternExprSyntax => true,

                // Don't descend into the pattern, because that is our leaf for here. It
                // is descended using CreatePatternLocals.
                PatternSyntax => false,

                // Don't descend into syntax that creates their own scope or syntax that belongs to that.
                BlockExprSyntax or SwitchExprSyntax or SwitchSubjectSyntax or SwitchArmSyntax or
                    SwitchArmLabelSyntax or SwitchBodySyntax => false,

                // Don't descend into statements or syntax that belongs to them.
                // They shouldn't even be here.
                StmtSyntax or TypeAnnotationClauseSyntax or InitializerClauseSyntax => false,

                // Don't descend into garbage.
                GarbageSyntax => false,

                // Don't descend into syntax that declares or belongs to declarations.
                // They shouldn't even be here.
                FileSyntax or MemberDeclSyntax or EnumBodySyntax or FunBodySyntax or StructOrClassBodySyntax
                    or NamespaceDeclSyntax or NamespaceNameSyntax or ParamListSyntax or ParamSyntax
                    or TypeParamListSyntax or ReturnTypeAnnotationSyntax or UsingDirectiveSyntax or FunNameSyntax
                    or VariantPayloadSyntax or TypeParamSyntax => false,
            }).OfType<PatternSyntax>().SelectMany(p => CreatePatternLocals(owner, p)),
        ];

    private static ImmutableArray<LocalSymbol> CreatePatternLocals(Symbol owner, PatternSyntax syntax) => syntax switch
    {
        LetPatternSyntax letPattern => [new PatternVariableSymbol(owner, letPattern)],
        NamePatternSyntax namePattern => namePattern.SubPattern is { } ? CreatePatternLocals(owner, namePattern.SubPattern) : [],
    };
}