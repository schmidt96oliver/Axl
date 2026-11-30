using System.Collections.Frozen;
using System.Collections.Immutable;
using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using System.Text;
using AxlCompiler.Binding.BoundTree;
using AxlCompiler.Binding.Scopes;
using AxlCompiler.Diagnostics;
using AxlCompiler.Symbols;
using AxlCompiler.Syntax;
using AxlCompiler.Syntax.Tree;
using AxlCompiler.Text;

namespace AxlCompiler.Binding;

public enum TypeUsage
{
    /// <summary>
    ///     The type will not be visible outside the current owner.
    /// </summary>
    Local,

    /// <summary>
    ///     The type will be visible outside the current owner, so
    ///     the type must at least be as visible as owner.
    /// </summary>
    Signature,
}

[Flags]
public enum ValueUsage
{
    /// <summary>
    ///     The value will not be used.
    /// </summary>
    None = 0,

    /// <summary>
    ///     Value will be read as a value.
    /// </summary>
    Read = 1 << 1,

    /// <summary>
    ///     Value will be assigned to.
    /// </summary>
    Assign = 1 << 2,

    /// <summary>
    ///     Value will be passed through "mut" to a mut fun parameter.
    /// </summary>
    PassAsMut = 1 << 3,

    /// <summary>
    ///     Value will be returned from a mut-returning fun.
    /// </summary>
    ReturnAsMut = 1 << 4,
}

public sealed class Binder(Scope scope, BinderSideEffects sideEffects)
{
    public Scope Scope { get; } = scope;
    public BinderSideEffects SideEffects { get; } = sideEffects;


    private bool IsAssignableTo(TypeSymbol source, TypeSymbol target)
    {
        // Errors are silent
        if (source is ErrorTypeSymbol || target is ErrorTypeSymbol) return true;

        // Never assigns to anything
        if (source == NeverType) return true;

        return source == target;
    }

    private bool CheckType(BoundValue value, TypeSymbol expected)
    {
        if (!IsAssignableTo(value.Type, expected))
        {
            SideEffects.ReportError(new Diagnostic.TypeMismatch(
                value,
                expected));
            return false;
        }

        return true;
    }

    private BoundError BindError(SyntaxNode syntax, Diagnostic.Error? error)
    {
        SideEffects.ReportError(error);
        return new BoundError(ErrorType, syntax);
    }


    private BoundNode BindExpr(ExprSyntax syntax, LookupOptions lookupOptions)
    {
        var node = syntax switch
        {
            MemberAccessExprSyntax memberAccessExprSyntax => BindMemberAccess(memberAccessExprSyntax, lookupOptions),
            NameRefSyntax nameRefSyntax => BindNameRef(nameRefSyntax, lookupOptions),
            SelfSyntax selfSyntax => BindSelf(selfSyntax),
            CallExprSyntax callExprSyntax => BindCall(callExprSyntax),
            SubscriptExprSyntax subscriptExprSyntax => BindSubscript(subscriptExprSyntax, lookupOptions),

            // Strings and Literals
            NumberLiteralSyntax numberLiteralSyntax => BindNumberLiteral(numberLiteralSyntax),
            TrueLiteralSyntax => new BoundConstLiteral(true, Bool, syntax),
            FalseLiteralSyntax => new BoundConstLiteral(false, Bool, syntax),
            StringExprSyntax stringExprSyntax => BindString(stringExprSyntax),

            // Operators
            BinaryExprSyntax binaryExprSyntax => BindBinary(binaryExprSyntax),
            UnaryExprSyntax unaryExprSyntax => BindUnary(unaryExprSyntax),

            // Blocks and Control Flow
            BlockExprSyntax blockExprSyntax => BindBlock(blockExprSyntax),
            IfExprSyntax ifExprSyntax => BindIfExpr(ifExprSyntax),
            GroupExprSyntax groupExprSyntax => BindGroup(groupExprSyntax),
            BreakExprSyntax breakExprSyntax => BindBreakOrContinue(breakExprSyntax),
            ContinueExprSyntax or BreakExprSyntax => BindBreakOrContinue(syntax),
            ReturnExprSyntax returnExprSyntax => BindReturn(returnExprSyntax),

            // Error
            ErrorExprSyntax errorExprSyntax => new BoundError(ErrorType, errorExprSyntax),
        };

        SideEffects.ResolveBoundNode(node);
        return node;
    }

    private BoundValue BindGroup(GroupExprSyntax groupExprSyntax)
    {
        var bound = BindValue(groupExprSyntax.Inner, ValueUsage.Read);
        SideEffects.ResolveBoundNode(bound, groupExprSyntax);
        return bound;
    }

    public BoundValue BindValue(ExprSyntax syntax, ValueUsage usage)
    {
        var bound = BindExpr(syntax, LookupOptions.Any);
        bound = ReplaceBoundValueOrTypeRef(bound, null);

        if (bound is not BoundValue value)
            return BindError(syntax, new Diagnostic.NotAValue(bound));

        if (value is BoundError)
            return value;

        if (!CheckValueUsage(value, usage))
            return new BoundError(ErrorType, syntax);

        return value;
    }

    private bool CheckValueUsage(BoundValue value, ValueUsage usage)
    {
        if ((usage & ValueUsage.Assign) != 0 && value.PlaceKind is not PlaceKind.MutPlace)
        {
            SideEffects.ReportError(new Diagnostic.CannotAssign(value));
            return false;
        }

        if ((usage & ValueUsage.PassAsMut) != 0 && value.PlaceKind is not PlaceKind.MutPlace)
        {
            // + BindCall will do an exclusivity check on the arguments.
            SideEffects.ReportError(new Diagnostic.CannotPassAsMut(value));
            return false;
        }

        if ((usage & ValueUsage.ReturnAsMut) != 0)
        {
            if (value.PlaceKind is not PlaceKind.MutPlace)
            {
                SideEffects.ReportError(new Diagnostic.CannotReturnAsMut(value));
                return false;
            }

            if (!CanMutReturnValueEscape(value))
            {
                SideEffects.ReportError(new Diagnostic.MutReturnEscapesScope(value));
                return false;
            }
        }

        return true;
    }

    private static bool CanMutReturnValueEscape(BoundValue root)
    {
        // Stay silent on errors.
        if (root is BoundError)
            return true;

        // If the place is reached through a reference type, it may
        // escape, because memory management will keep it alive.
        // So even fields of reference typed locals may escape.
        // The local or the field itself must not escape though, because it will
        // not be kept alive.
        if (root.PlacePath.Length > 1 && root.PlacePath[..^1].Any(v => v.Type.IsReferenceType))
            return true;

        // The place is only reached through value types, so what can escape is:
        //    - Parameters
        //    - mut return values of calls, where every argument (including receiver) can escape.
        return root.PlaceRoot switch
        {
            BoundLocal
            {
                Local: ParameterSymbol { IsMut: true },
            } => true, // Includes mut self, since that is a parameter
            BoundCall { IsMutReturn: true } call => call.ReceiverAndArguments
                .Where(arg => arg.IsMut)
                .All(arg => CanMutReturnValueEscape(arg.Value)),

            _ => false,
        };
    }

    public BoundTypeRef BindType(ExprSyntax syntax, TypeUsage usage)
    {
        var bound = BindExpr(syntax, LookupOptions.OnlyType);
        if (bound is BoundUnspecializedTypeRef unspecializedTypeRef)
        {
            SideEffects.ReportError(new Diagnostic.MissingTypeArguments(unspecializedTypeRef.Type, syntax));
            return new BoundTypeRef(ErrorType, [], syntax);
        }

        var typeRef = bound as BoundTypeRef;
        if (bound is BoundValueOrTypeRef valueOrType)
            typeRef = valueOrType.AsTypeRef;

        if (typeRef is null)
        {
            if (bound is not BoundError)
            {
                // Only values land here, because normal name and member lookups
                // check the lookup options and return an error.
                SideEffects.ReportError(new Diagnostic.NotAType([], syntax));
            }

            return new BoundTypeRef(ErrorType, [], syntax);
        }

        if (!CheckTypeUsage(typeRef, usage))
            return new BoundTypeRef(ErrorType, [], syntax);

        return typeRef;
    }

    private bool CheckTypeUsage(BoundTypeRef typeRef, TypeUsage usage)
    {
        if (usage is TypeUsage.Local)
            return true;

        // If this symbol is public, it cannot show something internal from
        // its signature.

        if (Scope.Owner.IsInternal || Scope.Compilation.CanSeeInternals)
            return true;

        return CheckRecursive(typeRef);

        bool CheckRecursive(BoundTypeRef currentRef)
        {
            if (currentRef.Type.IsInternal)
            {
                SideEffects.DiagnosticBag.ReportError(
                    new Diagnostic.InconsistentVisibility(currentRef, Scope.Owner));
                return false;
            }

            return currentRef.TypeArguments.All(CheckRecursive);
        }
    }

    #region Subscripts

    private BoundNode BindSubscript(SubscriptExprSyntax syntax, LookupOptions lookupOptions)
    {
        var left = BindExpr(syntax.Left, lookupOptions);
        var typeArgs = syntax.ArgList.Arguments
            .Select(arg => BindType(arg, TypeUsage.Local))
            .ToImmutableArray();

        if (left is BoundError)
            return new BoundError(ErrorType, syntax);

        switch (left)
        {
            case BoundFunGroup { HasTypeArguments: false } funGroup:
                return funGroup.WithTypeArguments(typeArgs, syntax);

            case BoundUnspecializedTypeRef unspecializedTypeRef:
            {
                if (typeArgs.Any(a => a.Type is ErrorTypeSymbol))
                {
                    return new BoundLookupError([unspecializedTypeRef.Type],
                        ErrorType, syntax);
                }

                if (unspecializedTypeRef.Type.TypeParameters.Length != typeArgs.Length)
                {
                    SideEffects.ReportError(new Diagnostic.WrongTypeArgumentCount(
                        unspecializedTypeRef.Type, typeArgs.Length, syntax));
                    return new BoundLookupError([unspecializedTypeRef.Type],
                        ErrorType, syntax);
                }

                var specializedType = unspecializedTypeRef.Type.Specialize([.. typeArgs.Select(a => a.Type)]);
                return new BoundTypeRef(specializedType, typeArgs, syntax);
            }

            case BoundTypeRef { Type.TypeParameters.Length: 0 } nonGenericTypeRef:
                return BindError(syntax, new Diagnostic.NotGeneric(nonGenericTypeRef.Type, syntax));

            default:
                return BindError(syntax, new Diagnostic.SubscriptNotAllowed(syntax));
        }
    }

    #endregion

    #region Comfort Stuff

    private TypeSymbol Bool => Scope.Compilation.BaseLibrary.Bool;

    private TypeSymbol I32 => Scope.Compilation.BaseLibrary.I32;

    private TypeSymbol String => Scope.Compilation.BaseLibrary.String;

    private TypeSymbol Unit => Scope.Compilation.BaseLibrary.Unit;

    private ErrorTypeSymbol ErrorType => Scope.Compilation.BaseLibrary.Error;

    private TypeSymbol NeverType => Scope.Compilation.BaseLibrary.Never;


    public Binder WithSideEffects(BinderSideEffects sideEffects)
    {
        return new Binder(Scope, sideEffects);
    }

    public Binder WithScope(Scope scope)
    {
        return new Binder(scope, SideEffects);
    }

    public Binder EnterFunSignature(FunSymbol fun)
    {
        return WithScope(Scope.WithOwner(fun));
    }

    public Binder EnterFunBody()
    {
        Guard.IsState(Scope.Owner is FunSymbol);
        return WithScope(new FunBodyScope(Scope));
    }

    public Binder EnterBlock()
    {
        return WithScope(new BlockScope(Scope));
    }

    public Binder WithAdditionalFlags(BindingFlags flags)
    {
        return WithScope(new FlagsScope(Scope, Scope.Flags | flags));
    }

    #endregion


    #region Lookup

    private LookupViability GetViability(Symbol symbol, LookupOptions options)
    {
        return options switch
        {
            LookupOptions.Any => LookupViability.Viable,

            LookupOptions.OnlyType
                => symbol is TypeSymbol ? LookupViability.Viable : LookupViability.WrongKind,
            LookupOptions.OnlyNamespace
                => symbol is NamespaceSymbol ? LookupViability.Viable : LookupViability.WrongKind,
            LookupOptions.OnlyTypeOrNamespace
                => symbol is TypeSymbol or NamespaceSymbol ? LookupViability.Viable : LookupViability.WrongKind,

            LookupOptions.OnlyCallable
                => symbol is TypeSymbol or FunSymbol ? LookupViability.Viable : LookupViability.WrongKind,
        };
    }

    public LookupResult LookupName(string name, LookupOptions options)
    {
        var result = new LookupResult(options);

        for (var scope = Scope; scope != null; scope = scope.EnclosingScope)
        {
            var here = new LookupResult(options);
            foreach (var s in scope.Lookup(name))
                here.MergeSingle(s, GetViability(s, options));

            result.MergeWith(here);

            if (result.Viability == LookupViability.Viable)
                break;
        }

        return result;
    }

    private ImmutableArray<Symbol> LookupVisibleSymbols(LookupOptions options)
    {
        // Mirror the lookup by name exactly, but lookup all visible
        // symbols.

        var lookupByName = new Dictionary<string, LookupResult>();

        for (var scope = Scope; scope != null; scope = scope.EnclosingScope)
        {
            var byName = scope.VisibleSymbols.Where(s => s.Name is not "").GroupBy(s => s.Name);

            foreach (var grp in byName)
            {
                if (!lookupByName.TryGetValue(grp.Key, out var result))
                {
                    result = new LookupResult(options);
                    lookupByName.Add(grp.Key, result);
                }

                if (result.Viability is LookupViability.Viable)
                    continue;

                var here = new LookupResult(options);
                foreach (var s in grp)
                    here.MergeSingle(s, GetViability(s, options));

                result.MergeWith(here);
            }
        }

        return [.. lookupByName.SelectMany(kvp => kvp.Value.Symbols)];
    }

    public LookupResult LookupMembers(Symbol parent, string name, LookupOptions options)
    {
        var result = new LookupResult(options);

        foreach (var s in parent.LookupMembers(name, Scope.Compilation))
            result.MergeSingle(s, GetViability(s, options));

        return result;
    }

    #endregion


    #region Namespaces and Scripts

    public static NamespaceSymbol BindRootNamespace(Compilation compilation)
    {
        var decl = GetRootNamespaceDeclaration([
            .. compilation.SyntaxTrees.Where(tree =>
                tree.FileSyntax.NamespaceDecl is not null),
        ]);
        return new SourceNamespaceSymbol(compilation, decl, null, compilation.GlobalScope, true);
    }

    public static ImmutableArray<ScriptSymbol> BindScripts(Compilation compilation)
    {
        return
        [
            .. compilation.SyntaxTrees.Where(tree => tree.FileSyntax.NamespaceDecl is null)
                .Select(tree => new ScriptSymbol(tree, compilation.GlobalScope)),
        ];
    }

    private static NamespaceDeclaration GetRootNamespaceDeclaration(ImmutableArray<SyntaxTree> trees)
    {
        var rootNamespaceDeclaration = new NamespaceDeclarationBuilder("");

        foreach (var tree in trees)
        {
            if (tree.FileSyntax.NamespaceDecl is not NamespaceDeclSyntax syntax)
                continue;

            // Namespace names have multiple parts "A.B.C" and each part needs
            // to declare a new namespace. "A" and "A.B" are seen as declared
            // inside this file too.

            var decl = rootNamespaceDeclaration;
            foreach (var namePart in syntax.Name.Parts)
            {
                // For an empty name, always insert a new namespace,
                // don't group them together.
                var name = namePart.Text.ToString();

                var child = decl.TryGetChild(name);
                if (child is null || name is "")
                    child = decl.AddChild(name);
                child.AddSyntaxRef(tree, namePart);

                decl = child;
            }

            // Only the rightmost namespace gets the members declared in this file.

            decl.AddMemberRoot(tree.FileSyntax);
        }

        return rootNamespaceDeclaration.ToNamespaceDeclaration();
    }


    public BoundBlock BindScriptBody(FileSyntax syntax)
    {
        var inBlockBinder = EnterBlock();

        var stmts = inBlockBinder.BindStmts([.. syntax.SyntaxNodes()]);
        return new BoundBlock(stmts, Unit, syntax);
    }

    public ImmutableArray<Symbol> BindScriptMembers(FileSyntax syntax, out LazyUsingsScope usingsScope)
    {
        usingsScope = new LazyUsingsScope(Scope, [.. syntax.UsingDirectives]);
        var usingsBinder = WithScope(usingsScope);

        return
        [
            .. syntax.Children.OfType<StructOrClassDeclSyntax>().Select(usingsBinder.BindStructOrClassDeclaration),
            .. syntax.Children.OfType<FunDeclSyntax>().Select(usingsBinder.BindSourceFunDeclaration),
            .. syntax.Children.OfType<ConstDeclSyntax>().Select(usingsBinder.BindConstDeclaration),
        ];
    }

    public NamespaceSymbol BindNamespaceDeclaration(NamespaceDeclaration declaration)
    {
        if (Scope.Owner.Owner is null &&
            Scope.Compilation.ReferencedCompilations.Any(c =>
                c.RootNamespace.LookupMembers(declaration.Name, Scope.Compilation).Length > 0))
        {
            // The namespace is being declared on global or root namespace
            // but is already declared in a referenced compilation.
            SideEffects.ReportError(new Diagnostic.NamespaceAlreadyDeclared(declaration));
        }

        return new SourceNamespaceSymbol(Scope.Compilation, declaration, Scope.Owner, Scope, false);
    }

    public ImmutableArray<Symbol> BindNamespaceFile(FileSyntax memberRoot, out LazyUsingsScope usingsScope)
    {
        // In a namespace file, the first declaration must be the namespace
        // syntax.
        var syntaxNodes = memberRoot.SyntaxNodes().ToImmutableArray();
        Debug.Assert(syntaxNodes[0] is NamespaceDeclSyntax);

        // The scope is lazy and will be completed by the caller.
        // We cannot complete it here, because it might look up inside this namespace's members.
        usingsScope = new LazyUsingsScope(Scope, [.. memberRoot.UsingDirectives]);
        var usingsBinder = WithScope(usingsScope);

        // Declarations
        var symbols = ImmutableArray.CreateBuilder<Symbol>();
        foreach (var node in memberRoot.SyntaxNodes())
            switch (node)
            {
                case FunDeclSyntax funDecl:
                    symbols.Add(usingsBinder.BindSourceFunDeclaration(funDecl));
                    break;

                case StructOrClassDeclSyntax structDecl:
                    symbols.Add(usingsBinder.BindStructOrClassDeclaration(structDecl));
                    break;

                case ConstDeclSyntax constDecl:
                    symbols.Add(usingsBinder.BindConstDeclaration(constDecl));
                    break;

                case NamespaceDeclSyntax:
                case UsingDirectiveSyntax:
                    break;

                case StmtSyntax:
                    throw new UnreachableException($"{nameof(StmtSyntax)} cannot be inside a namespace file.");

                default:
                    SideEffects.ReportError(new Diagnostic.UnsupportedFeature(node));
                    break;
            }

        return symbols.DrainToImmutable();
    }

    private NamespaceSymbol? BindUsingDirective(UsingDirectiveSyntax syntax)
    {
        var boundExpr = BindExpr(syntax.NameExpr, LookupOptions.OnlyNamespace);
        if (boundExpr is not BoundNamespaceRef nsRef)
        {
            if (boundExpr is not BoundError)
            {
                // Nothing really lands here but if so, these would be values, because
                // name and member lookup checks the lookup options.
                SideEffects.ReportError(new Diagnostic.NotANamespace([], syntax));
            }

            return null;
        }

        return nsRef.Namespace;
    }

    public ImmutableArray<NamespaceSymbol> BindUsingDirectives(ImmutableArray<UsingDirectiveSyntax> syntaxes)
    {
        var namespaces = ImmutableArray.CreateBuilder<NamespaceSymbol>();
        foreach (var syntax in syntaxes)
        {
            var bound = BindUsingDirective(syntax);
            if (bound is null) continue;
            if (namespaces.Contains(bound) ||
                Scope.Owner?.SelfAndOwners().Contains(bound) == true ||
                bound == Scope.Compilation.BaseLibrary.BaseNamespace)
            {
                SideEffects.ReportLint(new Diagnostic.UnnecessaryUsing(syntax));
                continue;
            }

            namespaces.Add(bound);
        }

        return namespaces.DrainToImmutable();
    }

    #endregion

    #region Declarations

    public FunSymbol BindSourceFunDeclaration(FunDeclSyntax syntax)
    {
        Debug.Assert(Scope.Owner is TypeSymbol or NamespaceSymbol);

        var annotations = syntax.Annotations.Select(BindAnnotation);
        BoundAnnotation? intrinsicAnnotation = null;
        foreach (var annotation in annotations)
        {
            if (annotation is null) continue;
            if (annotation.Kind is AnnotationKind.Intrinsic)
                intrinsicAnnotation = annotation;
            else
                SideEffects.ReportError(new Diagnostic.InvalidFunAnnotation(annotation));
        }

        var role = SyntaxFacts.IsDeclarableOperator(syntax.Name.Token.Kind)
            ? FunRole.Operator
            : FunRole.None;

        if (role is FunRole.Operator && Scope.OwnerAsType is null)
            SideEffects.ReportError(new Diagnostic.OperatorOutsideType(syntax.Name));

        var funSymbol = new SourceFunDefinition(syntax, Scope, role, intrinsicAnnotation).Identity;

        return funSymbol;
    }

    public ParameterSymbol? BindFunSelfParameter(FunDeclSyntax syntax, FunDefinition fun)
    {
        // In namespaces or scripts, `static` is allowed to be written, even
        // if it has no meaning there.
        var isStatic = syntax.StaticKw is not null;
        if (syntax.StaticKw is not null && fun.Role is FunRole.Operator)
        {
            SideEffects.ReportError(new Diagnostic.OperatorCannotBeStatic(fun.Name, syntax.StaticKw));
            isStatic = false;
        }

        var type = isStatic ? null : fun.Owner as TypeSymbol;
        isStatic = type is null;

        var isMut = syntax.MutKw is not null;

        if (syntax.MutKw is not null && fun.Role is FunRole.Operator)
        {
            SideEffects.ReportError(new Diagnostic.OperatorCannotBeMut(fun.Name, syntax.MutKw));
            isMut = false;
        }

        if (syntax.MutKw is not null && fun.Owner is NamedTypeSymbol { Definition: not StructDefinition })
        {
            SideEffects.ReportError(new Diagnostic.ClassFunCannotBeMut(syntax.MutKw, fun.Name));
            isMut = false;
        }
        else if (syntax.MutKw is not null && isStatic)
        {
            SideEffects.ReportError(new Diagnostic.StaticFunCannotBeMut(syntax.MutKw, fun.Name));
            isMut = false;
        }

        return type is not null
            ? new ParameterDefinition(Names.Self, fun.Identity, type, isMut, true).Identity
            : null;
    }

    public TypeSymbol BindStructOrClassDeclaration(StructOrClassDeclSyntax syntax)
    {
        // Primitive annotation
        var annotations = syntax.Annotations.Select(BindAnnotation);
        var isPrimitive = false;
        foreach (var annotation in annotations)
        {
            if (annotation is null) continue;
            if (annotation.Kind is AnnotationKind.Primitive)
                isPrimitive = true;
            else
                SideEffects.ReportError(new Diagnostic.InvalidTypeAnnotation(annotation));
        }

        var fullName = $"{Scope.Owner.FullName}.{syntax.Name.Text}{syntax.TypeParameterList?.Text.ToString() ?? ""}";
        if (isPrimitive && !BaseLibrary.KnownPrimitives.Contains(fullName))
            SideEffects.ReportError(new Diagnostic.UnknownPrimitive(syntax, fullName));

        return syntax.StructOrClassKw.Kind is TokenKind.ClassKw
            ? new ClassDefinition(syntax, Scope, isPrimitive).Identity
            : new StructDefinition(syntax, Scope, isPrimitive).Identity;
    }

    public FieldSymbol BindFieldDeclaration(FieldDeclSyntax syntax)
    {
        if (Scope.Owner is not NamedTypeSymbol { Definition: SourceStructOrClassDefinition })
            throw new InvalidOperationException("Can only bind fields inside structs/classes.");
        var typeOwner = (TypeSymbol)Scope.Owner;

        if (typeOwner.IsPrimitive)
            SideEffects.ReportError(new Diagnostic.FieldDeclarationOnPrimitive(syntax, typeOwner));

        return new FieldDefinition(syntax, Scope, typeOwner).Identity;
    }

    public Symbol BindConstDeclaration(ConstDeclSyntax constDecl)
    {
        // Reject annotations
        var annotations = constDecl.Annotations.Select(BindAnnotation);
        foreach (var annotation in annotations)
            if (annotation is not null)
                SideEffects.ReportError(new Diagnostic.InvalidConstAnnotation(annotation));

        return new ConstDefinition(constDecl, Scope, Scope.Owner).Identity;
    }

    public BoundValue BindConstValue(ExprSyntax syntax)
    {
        if (Scope.Owner is not ConstSymbol constOwner)
            throw new InvalidOperationException("Const value fun can only be bound on consts.");

        var value = BindValue(syntax, ValueUsage.Read);
        if (!CheckType(value, constOwner.Type))
            value = new BoundError(ErrorType, syntax);

        return value;
    }

    public BoundAnnotation? BindAnnotation(AnnotationSyntax syntax)
    {
        if (syntax.NameRef.Text is "")
            return null;

        if (Enum.TryParse(syntax.NameRef.Text, out AnnotationKind kind))
            return new BoundAnnotation(kind, syntax);

        SideEffects.ReportError(new Diagnostic.UnknownAnnotation(syntax));
        return null;
    }

    public FunSymbol BindInitDeclaration(InitDeclSyntax initDecl)
    {
        return initDecl.Body is not null
            ? new SourceInitFunDefinition(Scope, initDecl).Identity
            : new SyntheticInitFunDefinition(Scope.OwnerAsType!, initDecl).Identity;
    }


    public void CheckDuplicateDeclarations(ImmutableArray<Symbol> declared)
    {
        var symbolsByName = declared
            .Where(symbol => symbol.Name is not "")
            .GroupBy(symbol => symbol.Name)
            .Select(duplicates => duplicates.ToImmutableArray())
            .ToImmutableArray();

        foreach (var duplicateArray in symbolsByName.Where(duplicates => duplicates.Length > 1))
        {
            if (duplicateArray.All(s => s is FunSymbol))
            {
                // Funs can have different arity.
                // They can either be normal funs or inits.
                // Init funs match by role, not by name (they could be `init` or `_init`)
                var funsWithSameArity = duplicateArray.OfType<FunSymbol>()
                    .Where(f => f.Definition is SourceFunDefinition)
                    .Select(f => (SourceFunDefinition)f.Definition)
                    .GroupBy(f => f.Arity)
                    .Select(grp => grp.ToImmutableArray())
                    .Where(grp => grp.Length > 1);
                foreach (var sameArityGroup in funsWithSameArity)
                    SideEffects.ReportError(new Diagnostic.DuplicateFunDeclarations(sameArityGroup));
            }

            // Anything mixed-type is an error
            else
                SideEffects.ReportError(new Diagnostic.AlreadyDeclared(duplicateArray));
        }

        // Check init separately, because they can have different names (`init`, `_init`) and
        // still be duplicate declarations.
        var initsWithSameArity = declared.OfType<FunSymbol>()
            .Where(f => f.Definition is InitFunDefinition)
            .Select(f => (InitFunDefinition)f.Definition)
            .GroupBy(f => f.Arity)
            .Select(grp => grp.ToImmutableArray())
            .Where(grp => grp.Length > 1);
        foreach (var sameArityGroup in initsWithSameArity)
            SideEffects.ReportError(new Diagnostic.DuplicateInitDeclarations(sameArityGroup));
    }

    public void CheckRecursiveStructLayout(NamedTypeSymbol symbol)
    {
        if (symbol.LayoutGraphNode.TryGetCyclicPath() is { } cyclePath)
            SideEffects.ReportError(new Diagnostic.RecursiveStructLayout(symbol, cyclePath));
    }

    #endregion

    #region Fun Signature/Body

    public BoundBlock BindSourceFunBody(FunBodySyntax syntax)
    {
        if (Scope.OwnerAsFun is not { Definition: SourceFunDefinition funDefinition } fun)
            throw new InvalidOperationException($"{nameof(BindSourceFunBody)} only valid on funs.");

        var bodyBinder = EnterFunBody();

        // --- Empty body
        if (syntax.Expr is null)
        {
            SideEffects.ReportError(new Diagnostic.MissingFunBody(fun, funDefinition.DeclarationSyntax));
            return new BoundBlock([], Unit);
        }

        // --- Expression body
        if (syntax.IsExpressionBodied)
        {
            var value = bodyBinder.BindReturnValue(syntax.Expr, syntax.MutKw);
            return new BoundBlock([new BoundReturn(value, syntax.MutKw is not null, NeverType)], Unit);
        }

        // --- Block body
        Debug.Assert(syntax.Expr is BlockExprSyntax);
        return bodyBinder.BindBlock((BlockExprSyntax)syntax.Expr);
    }

    public FunBody BindIntrinsicFunBody(FunBodySyntax syntax)
    {
        if (Scope.OwnerAsFun is not { Definition: SourceFunDefinition definition } fun)
            throw new InvalidOperationException($"{nameof(BindSourceFunBody)} only valid on funs.");

        if (syntax.IsExpressionBodied || syntax.Expr is not null)
            SideEffects.DiagnosticBag.ReportError(new Diagnostic.IntrinsicFunWithBody(fun, syntax));

        if (!BaseLibrary.KnownIntrinsics.TryGetValue(fun.FullName, out var intrinsic))
        {
            SideEffects.DiagnosticBag.ReportError(new Diagnostic.UnknownIntrinsic(definition));
            return new BoundBlock([], Unit);
        }

        return intrinsic;
    }

    public (TypeSymbol Type, bool IsMut) BindFunReturnType(ReturnTypeAnnotationSyntax? returnTypeAnnotation)
    {
        return returnTypeAnnotation is not null
            ? (BindType(returnTypeAnnotation.TypeExpr, TypeUsage.Signature).Type,
                returnTypeAnnotation.MutKw is not null)
            : (Unit, false);
    }

    public ImmutableArray<ParameterSymbol> BindParameters(ParamListSyntax syntax)
    {
        var parameters = syntax.Parameters
            .Select(BindParameter)
            .ToImmutableArray();

        // Report duplicate parameter errors only on parameters
        // with a non-empty name.
        var duplicateParamGroups = parameters
            .Where(param => param.Name is not "")
            .GroupBy(param => param.Name)
            .Select(grp => grp.ToImmutableArray())
            .Where(grp => grp.Length > 1);
        foreach (var duplicateGroup in duplicateParamGroups)
            SideEffects.ReportError(new Diagnostic.DuplicateParameters(duplicateGroup));

        return parameters;
    }

    private ParameterSymbol BindParameter(ParamSyntax syntax)
    {
        if (Scope.OwnerAsFun is null)
            throw new InvalidOperationException($"{nameof(BindParameter)} only valid on funs.");

        var type = BindType(syntax.TypeAnnotation, TypeUsage.Signature).Type;
        return new ParameterDefinition(syntax.Name.Identifier,
            Scope.OwnerAsFun!,
            type,
            syntax.MutKw is not null,
            false,
            syntax).Identity;
    }

    public ImmutableArray<TypeParameterSymbol> BindTypeParameters(TypeParamListSyntax syntax)
    {
        if (Scope.OwnerAsFun?.Role is FunRole.Operator)
        {
            SideEffects.ReportError(new Diagnostic.OperatorCannotDeclareTypeParameters(
                Scope.OwnerAsFun.Name, syntax));
        }

        var typeParameters = syntax.TypeParameters
            .Select(BindTypeParameter)
            .ToImmutableArray();

        // Note: Duplication will be reported by Member duplication check.
        return typeParameters;
    }

    private TypeParameterSymbol BindTypeParameter(TypeParamSyntax syntax, int ordinal)
    {
        var symbol = new TypeParameterSymbol(syntax.Name.Text.ToString(), Scope.Owner, ordinal, syntax);

        // Type Parameter must not
        // (a) have the same name as its owner
        // (b) hide type parameter of outer type
        // (c) hide a visible type (lint)
        // Only one of those should be reported.
        if (symbol.Name == Scope.Owner.Name)
            SideEffects.ReportError(new Diagnostic.TypeParameterHasOwnerName(symbol, Scope.Owner));
        else if (symbol.Name is not "" &&
                 Scope.Owner.Owners()
                     .SelectMany(s => s switch
                     {
                         TypeSymbol type => type.TypeParameters.Where(t => t.Name == symbol.Name),
                         FunSymbol fun => fun.TypeParameters.Where(t => t.Name == symbol.Name),
                         _ => [],
                     })
                     .FirstOrDefault() is { } hiddenTypeParameter)
            SideEffects.ReportError(new Diagnostic.TypeParametersHideOuterTypeParameter(syntax, hiddenTypeParameter));
        else if (symbol.Name is not "" && LookupName(symbol.Name, LookupOptions.OnlyType) is
                     { Viability: LookupViability.Viable, Symbols: [TypeSymbol hiddenType, ..] })
            SideEffects.ReportLint(new Diagnostic.TypeParameterHidesType(symbol, hiddenType));

        return symbol;
    }

    public void CheckOperatorSignature(SourceFunDefinition funSymbol)
    {
        // Be silent, if the operator is not declared on a type.
        if (Scope.Owner.Owner is not TypeSymbol)
            return;

        var opToken = funSymbol.DeclarationSyntax.Name.Token;
        var isUnary = SyntaxFacts.IsUnaryOperator(opToken.Kind);
        var isBinary = SyntaxFacts.IsBinaryOperator(opToken.Kind);
        Debug.Assert(isUnary || isBinary);

        // Declared operator must match unary/binary
        var isParamCountValid = (isUnary, isBinary, funSymbol.Parameters.Length) is
            (true, true, 0 or 1) or (true, false, 0) or (false, true, 1);

        if (!isParamCountValid)
            SideEffects.ReportError(new Diagnostic.WrongOperatorParameterCount(funSymbol));

        // Comparison operators must return bool
        if (SyntaxFacts.IsComparisonOperator(opToken.Kind) &&
            funSymbol.ReturnType != Bool && funSymbol.ReturnType is not ErrorTypeSymbol)
            SideEffects.ReportError(new Diagnostic.WrongOperatorReturnType(funSymbol, Bool));

        // Parameters and return type cannot be `mut`
        foreach (var mutParam in funSymbol.Parameters.Where(p => p.IsMut))
            SideEffects.ReportError(new Diagnostic.OperatorParameterCannotBeMut(funSymbol.Name,
                mutParam.DeclarationSyntax!.MutKw!));

        if (funSymbol.IsReturnMut)
        {
            SideEffects.ReportError(new Diagnostic.OperatorReturnTypeCannotBeMut(funSymbol.Name,
                funSymbol.DeclarationSyntax.ReturnTypeAnnotation!.MutKw!));
        }
    }

    #endregion

    #region Stmts

    private BoundStmt BindStmt(StmtSyntax syntax)
    {
        var boundStmt = syntax switch
        {
            VarDeclSyntax varDeclSyntax => BindVarDecl(varDeclSyntax),
            ExprStmtSyntax exprStmt => BindExprStmt(exprStmt.Expr),
            WhileStmtSyntax whileStmtSyntax => BindWhile(whileStmtSyntax),
            ForStmtSyntax forStmtSyntax => BindForStmt(forStmtSyntax),
        };

        if (syntax is not ExprStmtSyntax)
        {
            // Expressions are already recorded by BindExpr
            SideEffects.ResolveBoundNode(boundStmt);
        }

        return boundStmt;
    }

    private BoundStmt BindExprStmt(ExprSyntax exprSyntax)
    {
        if (exprSyntax is IfExprSyntax ifExprSyntax)
            return BindIfStmt(ifExprSyntax);

        return BindValue(exprSyntax, ValueUsage.None);
    }

    private BoundStmt BindVarDecl(VarDeclSyntax syntax)
    {
        var variableType = syntax.TypeAnnotation is not null
            ? BindType(syntax.TypeAnnotation, TypeUsage.Local).Type
            : null;

        var boundInitializer = BindVarDeclInitializer(syntax);

        if (variableType is null)
        {
            // Infer type
            variableType = boundInitializer.Type;
        }
        else
        {
            // Check type
            CheckType(boundInitializer, variableType);
        }

        var variable = new VariableSymbol(
            syntax.Name.Identifier,
            Scope.Owner,
            syntax.VarOrLetKwToken.Kind is TokenKind.LetKw ? VariableKind.Let : VariableKind.Var,
            variableType,
            syntax);

        return new BoundVarDecl(variable, boundInitializer, syntax);
    }

    private BoundValue BindVarDeclInitializer(VarDeclSyntax syntax)
    {
        if (syntax.Initializer is null)
            return BindError(syntax, new Diagnostic.MissingInitializer(syntax));

        return BindValue(syntax.Initializer, ValueUsage.Read);
    }

    private BoundStmt BindWhile(WhileStmtSyntax syntax)
    {
        var condition = BindCondition(syntax.Condition);
        var body = WithAdditionalFlags(BindingFlags.InsideLoop).BindStmt(syntax.Body);

        return new BoundWhile(condition, body, syntax);
    }

    private BoundStmt BindForStmt(ForStmtSyntax syntax)
    {
        var iterator = BindValue(syntax.IterableExpr, ValueUsage.Read);
        var iterationItemType = CheckType(iterator, Scope.Compilation.BaseLibrary.Range)
            ? I32
            : ErrorType;

        var iterationVariable = new IterationVariableSymbol(
            Scope.Owner,
            iterationItemType,
            syntax);

        var loopBinder = WithAdditionalFlags(BindingFlags.InsideLoop);
        var body = loopBinder
            .WithScope(new BlockScope(loopBinder.Scope).WithLocal(iterationVariable))
            .BindStmt(syntax.Body);

        if (Scope.Compilation.BaseLibrary.RangeInfo is not { } rangeInfo)
            return new BoundError(ErrorType, syntax);

        return new BoundFor(iterationVariable, iterator, rangeInfo.StartField, rangeInfo.EndField, body, syntax);
    }

    #endregion

    #region Literals and Strings and Self

    private BoundNode BindSelf(SelfSyntax syntax)
    {
        if (Scope.OwnerAsFun?.SelfParameter is null)
            return BindError(syntax, new Diagnostic.InvalidSelfRef(syntax));

        return new BoundLocal(Scope.OwnerAsFun.SelfParameter, syntax);
    }

    private union ParsedNumberLiteral(BigInteger, string);

    private BoundValue CompleteNumberLiteral(ParsedNumberLiteral literal, TypeSymbol target, SyntaxNode syntax,
        bool isNegated = false)
    {
        if (target == Scope.Compilation.BaseLibrary.U8)
        {
            if (literal is not BigInteger bigInt || bigInt < byte.MinValue || bigInt > byte.MaxValue)
                return BindError(syntax, new Diagnostic.InvalidNumber(target, syntax));
            return new BoundConstLiteral((byte)bigInt, target, syntax);
        }

        if (target == Scope.Compilation.BaseLibrary.I32)
        {
            if (literal is not BigInteger bigInt || bigInt < int.MinValue || bigInt > int.MaxValue)
                return BindError(syntax, new Diagnostic.InvalidNumber(target, syntax));
            return new BoundConstLiteral((int)bigInt, target, syntax);
        }

        if (target == Scope.Compilation.BaseLibrary.I64)
        {
            if (literal is not BigInteger bigInt || bigInt < long.MinValue || bigInt > long.MaxValue)
                return BindError(syntax, new Diagnostic.InvalidNumber(target, syntax));
            return new BoundConstLiteral((long)bigInt, target, syntax);
        }

        if (target == Scope.Compilation.BaseLibrary.F32)
        {
            return new BoundConstLiteral(literal switch
            {
                BigInteger bigInt => bigInt == 0 && isNegated ? -.0f : (float)bigInt,
                string text => float.Parse(text, CultureInfo.InvariantCulture),
            }, target, syntax);
        }

        if (target == Scope.Compilation.BaseLibrary.F64)
        {
            return new BoundConstLiteral(literal switch
            {
                BigInteger bigInt => bigInt == 0 && isNegated ? -.0d : (double)bigInt,
                string text => double.Parse(text, CultureInfo.InvariantCulture),
            }, target, syntax);
        }

        throw new UnreachableException($"Unknown number type {target.FullName}");
    }

    private ParsedNumberLiteral ParseNumberLiteral(NumberLiteralSyntax syntax)
    {
        var token = syntax.Token;
        if (token.HasDecimalPoint)
        {
            Debug.Assert(token.Base is NumberLiteralBase.Decimal);
            return token.Body;
        }

        // Prepend a zero, because a leading 1 bit would cause BigInteger to
        // be parsed as negative.
        return BigInteger.Parse("0" + token.Body, token.Base switch
        {
            NumberLiteralBase.Decimal => NumberStyles.Integer,
            NumberLiteralBase.Binary => NumberStyles.BinaryNumber,
            NumberLiteralBase.HexaDecimal => NumberStyles.HexNumber,
        });
    }

    private TypeSymbol GetNumberLiteralTargetType(NumberLiteralSyntax syntax)
    {
        return syntax.Token.Suffix switch
        {
            NumberLiteralSuffix.I32 => Scope.Compilation.BaseLibrary.I32,
            NumberLiteralSuffix.I64 => Scope.Compilation.BaseLibrary.I64,
            NumberLiteralSuffix.F32 => Scope.Compilation.BaseLibrary.F32,
            NumberLiteralSuffix.F64 => Scope.Compilation.BaseLibrary.F64,
            NumberLiteralSuffix.U8 => Scope.Compilation.BaseLibrary.U8,

            NumberLiteralSuffix.None => syntax.Token.HasDecimalPoint
                ? Scope.Compilation.BaseLibrary.DefaultFloatType
                : Scope.Compilation.BaseLibrary.DefaultIntType,
        };
    }


    private BoundValue BindNumberLiteral(NumberLiteralSyntax syntax)
    {
        return CompleteNumberLiteral(ParseNumberLiteral(syntax), GetNumberLiteralTargetType(syntax), syntax);
    }


    private BoundValue BindString(StringExprSyntax syntax)
    {
        var parts = syntax.Parts.Select(BindStringPart).ToImmutableArray();

        if (parts.Length == 0)
            return BindStringConst("", syntax);
        if (parts.Length == 1)
        {
            SideEffects.ResolveBoundNode(parts[0], syntax);
            return parts[0];
        }

        if (parts.OfType<BoundError>().Any())
            return new BoundError(ErrorType, syntax);

        var concatCall = TryBindMethodCall(parts[0], Names.StringConcatMethod, [parts[1]], syntax);
        if (concatCall is null)
            return BindError(syntax, new Diagnostic.CannotConcatString(syntax, String));

        for (var i = 2; i < parts.Length; i++)
        {
            concatCall = TryBindMethodCall(concatCall, Names.StringConcatMethod, [parts[i]], syntax);
            if (concatCall is null)
                return BindError(syntax, new Diagnostic.CannotConcatString(syntax, String));
        }

        return concatCall;
    }

    private BoundValue BindStringPart(StringPartSyntax syntax)
    {
        return syntax switch
        {
            StringTextSyntax textSyntax => BindStringConst(textSyntax.TextToken.ProcessedText, syntax),
            StringInterpolationSyntax interpolationSyntax => BindStringInterpolation(interpolationSyntax),
        };
    }

    private BoundValue BindStringInterpolation(StringInterpolationSyntax syntax)
    {
        if (syntax.Expr is null)
        {
            // Empty interpolation means nothing will be added, which is equivalent
            // to an empty text const.
            return BindStringConst("", syntax);
        }

        var boundExpr = BindValue(syntax.Expr, ValueUsage.Read);

        if (IsAssignableTo(boundExpr.Type, String))
            return boundExpr;

        if (TryBindMethodCall(boundExpr, Names.ToStringMethod, [], syntax) is not BoundCall boundCall
            || boundCall.Type != String)
            return BindError(syntax, new Diagnostic.CannotConvertToString(boundExpr));

        return boundCall;
    }

    private BoundValue BindStringConst(string text, SyntaxNode syntax)
    {
        if (Scope.Compilation.BaseLibrary.StringInfo is not { } stringInfo)
            return new BoundError(ErrorType, syntax);

        var utf8Bytes = Encoding.UTF8.GetBytes(text);
        var stringConst = new ConstStructValue(
            stringInfo.Type,
            new Dictionary<FieldSymbol, ConstValue>
                {
                    [stringInfo.Utf8Field] = new ConstUnsafeMutBufferU8Value(utf8Bytes),
                }
                .ToFrozenDictionary());

        return new BoundConstLiteral(stringConst, stringInfo.Type, syntax);
    }

    #endregion

    #region Operators and Assignment

    private BoundValue BindUnary(UnaryExprSyntax syntax)
    {
        // Special case "-10" to go into number literal binding directly,
        // because "2147483648" is too big, but "-2147483648" isn't.
        if (syntax.Operator.Kind is TokenKind.Minus &&
            syntax.Operand is NumberLiteralSyntax numberOperand &&
            SourceRange.Between(syntax.Operator.Location.Range, syntax.Operand.Location.Range).IsEmpty)
        {
            var parsed = ParseNumberLiteral(numberOperand);
            ParsedNumberLiteral negated = parsed switch
            {
                BigInteger bigInt => -bigInt,
                string text => "-" + text,
            };

            var boundLiteral = CompleteNumberLiteral(negated, GetNumberLiteralTargetType(numberOperand), syntax, true);
            SideEffects.ResolveBoundNode(boundLiteral, numberOperand);
            return boundLiteral;
        }

        return BindSynthesizedOperatorCall(BindValue(syntax.Operand, ValueUsage.Read), syntax.Operator, [], syntax);
    }

    private BoundValue BindBinary(BinaryExprSyntax syntax)
    {
        return syntax.Operator.Kind switch
        {
            TokenKind.DoubleAmpersand or TokenKind.DoubleVerticalBar
                => BindLogicOperator(syntax),
            TokenKind.Equal
                => BindAssign(syntax),
            TokenKind.PlusEqual or TokenKind.MinusEqual or TokenKind.StarEqual or TokenKind.SlashEqual
                => BindCompoundAssign(syntax),
            TokenKind.DoubleDot
                => BindRange(syntax),

            _ => BindSynthesizedOperatorCall(BindValue(syntax.Left, ValueUsage.Read),
                syntax.Operator,
                [BindValue(syntax.Right, ValueUsage.Read)],
                syntax),
        };
    }

    private BoundValue BindSynthesizedOperatorCall(BoundValue receiver, Token @operator,
        ImmutableArray<BoundValue> arguments, SyntaxNode syntax)
    {
        if (TryBindMethodCall(receiver, @operator.Text.ToString(), arguments, syntax) is not BoundCall boundCall)
        {
            // If any operand had an error, stay silent.
            if (receiver.Type is ErrorTypeSymbol || arguments.Any(arg => arg.Type is ErrorTypeSymbol))
                return new BoundError(ErrorType, syntax);

            return BindError(syntax, new Diagnostic.UndefinedOperator(
                @operator, @operator.Text.ToString(),
                [receiver.Type, .. arguments.Select(arg => arg.Type)]));
        }

        return boundCall;
    }

    private BoundValue BindLogicOperator(BinaryExprSyntax syntax)
    {
        Debug.Assert(syntax.Operator.Kind is TokenKind.DoubleAmpersand or TokenKind.DoubleVerticalBar);

        var left = BindValue(syntax.Left, ValueUsage.Read);
        var right = BindValue(syntax.Right, ValueUsage.Read);
        if (left.Type is ErrorTypeSymbol || right.Type is ErrorTypeSymbol)
        {
            // Some operands have an error. So don't type-check them
            // be silent and wrap in an error expression.
            return new BoundError(ErrorType, syntax);
        }

        // Type-check against bool
        if (!CheckType(left, Bool) ||
            !CheckType(right, Bool))
            return new BoundError(ErrorType, syntax);

        if (syntax.Operator.Kind is TokenKind.DoubleAmpersand)
            return new BoundLogicAnd(left, right, Bool, syntax);
        if (syntax.Operator.Kind is TokenKind.DoubleVerticalBar)
            return new BoundLogicOr(left, right, Bool, syntax);

        throw new UnreachableException();
    }

    private BoundValue BindAssign(BinaryExprSyntax syntax)
    {
        Debug.Assert(syntax.Operator.Kind is TokenKind.Equal);

        var target = BindValue(syntax.Left, ValueUsage.Assign);
        var value = BindValue(syntax.Right, ValueUsage.Read);

        if (target is BoundError)
            return new BoundError(ErrorType, syntax);
        if (value.Type is ErrorTypeSymbol)
            return new BoundAssign(target, value, ErrorType, syntax);

        var type = CheckType(value, target.Type) ? Unit : ErrorType;
        return new BoundAssign(target, value, type, syntax);
    }

    private BoundValue BindCompoundAssign(BinaryExprSyntax syntax)
    {
        var target = BindValue(syntax.Left, ValueUsage.Assign | ValueUsage.Read);
        var right = BindValue(syntax.Right, ValueUsage.Read);

        if (target.Type is ErrorTypeSymbol || right.Type is ErrorTypeSymbol)
            return new BoundError(ErrorType, syntax);

        Debug.Assert(syntax.Operator.Text.Length >= 2 && syntax.Operator.Text[^1] is '=');
        var operatorText = syntax.Operator.Text[..^1].ToString();

        // Lowering will write target into a temp, so it isn't evaluated
        // twice. So we throw away the bound call and keep only the fun.
        var boundOperator = TryBindMethodCall(target, operatorText, [right], syntax);
        if (boundOperator is not BoundCall opCall)
        {
            return BindError(syntax, new Diagnostic.UndefinedOperator(
                syntax.Operator, operatorText, [target.Type, right.Type]));
        }

        if (!IsAssignableTo(opCall.Type, target.Type))
        {
            return BindError(syntax, new Diagnostic.CompoundAssignTypeMismatch(target.Type,
                opCall.Fun, syntax.Operator));
        }

        return new BoundCompoundAssign(target, right, opCall.Fun, Unit, syntax);
    }

    private BoundValue BindRange(BinaryExprSyntax syntax)
    {
        var left = BindValue(syntax.Left, ValueUsage.Read);
        var right = BindValue(syntax.Right, ValueUsage.Read);
        if (!CheckType(left, I32) | !CheckType(right, I32))
            return new BoundError(ErrorType, syntax);

        if (Scope.Compilation.BaseLibrary.RangeInfo is not { } range)
            return new BoundError(ErrorType, syntax);

        return new BoundStructInit(range.Type,
            [
                new BoundFieldInit(range.StartField, left, left.Syntax),
                new BoundFieldInit(range.EndField, right, right.Syntax),
            ],
            syntax);
    }

    #endregion

    #region Blocks, Control Flow

    public BoundBlock BindBlock(SyntaxNode syntax)
    {
        var inBlockBinder = EnterBlock();

        var stmts = inBlockBinder.BindStmts([.. syntax.SyntaxNodes()]);
        return new BoundBlock(stmts, Unit, syntax);
    }

    private ImmutableArray<BoundStmt> BindStmts(ImmutableArray<SyntaxNode> childNodes)
    {
        if (Scope is not BlockScope blockScope)
            throw new InvalidOperationException("Must be on block scope.");

        var stmts = ImmutableArray.CreateBuilder<BoundStmt>();
        for (var i = 0; i < childNodes.Length; i++)
        {
            var node = childNodes[i];
            if (node is StmtSyntax stmtSyntax)
            {
                var boundStmt = BindStmt(stmtSyntax);
                stmts.Add(boundStmt);
                if (boundStmt is BoundVarDecl boundVarDecl)
                {
                    // Create an adjacent scope and continue from there.
                    if (i + 1 < childNodes.Length)
                    {
                        var adjacentBinder = WithScope(blockScope.WithLocal(boundVarDecl.Variable));
                        stmts.AddRange(adjacentBinder.BindStmts(childNodes[(i + 1)..]));
                    }

                    return stmts.DrainToImmutable();
                }
            }
            else if (node is StructOrClassDeclSyntax or FunDeclSyntax or UsingDirectiveSyntax or ConstDeclSyntax)
            {
                // This is only allowed on scripts and is handled separately.
            }
            else if (node is NamespaceDeclSyntax)
                throw new UnreachableException($"{nameof(NamespaceDeclSyntax)} cannot be inside script or block.");
            else
                SideEffects.ReportError(new Diagnostic.UnsupportedFeature(node));
        }

        return stmts.DrainToImmutable();
    }

    private BoundValue BindCondition(ExprSyntax syntax)
    {
        var condition = BindValue(syntax, ValueUsage.Read);
        if (!CheckType(condition, Bool))
            condition = new BoundError(ErrorType, syntax);

        return condition;
    }

    private BoundValue BindIfExpr(IfExprSyntax syntax)
    {
        var condition = BindCondition(syntax.Condition);
        var body = BindValue(syntax.Body, ValueUsage.Read);
        var @else = BindElseExpr(syntax);

        // In some cases (e.g. Never type), one branch is assignable to
        // the other but not vice versa. Pick the one that works.
        TypeSymbol type;
        if (IsAssignableTo(@else.Type, body.Type))
            type = body.Type;
        else if (IsAssignableTo(body.Type, @else.Type))
            type = @else.Type;
        else
        {
            SideEffects.ReportError(new Diagnostic.IncompatibleBranches(body, @else));
            type = ErrorType;
        }

        return new BoundIfExpr(condition, body, @else, type, syntax);
    }

    private BoundValue BindElseExpr(IfExprSyntax ifSyntax)
    {
        var elseSyntax = ifSyntax.ElseBody;
        if (elseSyntax is null)
            return BindError(ifSyntax, new Diagnostic.MissingElse(ifSyntax));

        return BindValue(elseSyntax, ValueUsage.Read);
    }

    private BoundStmt BindIfStmt(IfExprSyntax syntax)
    {
        // If in stmt position does not require matching arm types
        // and always evaluates to unit.

        var condition = BindCondition(syntax.Condition);
        var body = BindExprStmt(syntax.Body);
        var @else = syntax.ElseBody is not null ? BindExprStmt(syntax.ElseBody) : null;

        return new BoundIfStmt(condition, body, @else, syntax);
    }

    private BoundValue BindBreakOrContinue(ExprSyntax syntax)
    {
        Debug.Assert(syntax is BreakExprSyntax or ContinueExprSyntax);

        if (!Scope.IsInsideLoop)
            return BindError(syntax, new Diagnostic.BreakOrContinueOutsideLoop(syntax));

        return syntax is BreakExprSyntax
            ? new BoundBreak(NeverType, syntax)
            : new BoundContinue(NeverType, syntax);
    }

    private BoundValue BindReturn(ReturnExprSyntax syntax)
    {
        if (Scope.OwnerAsFun is not FunSymbol fun)
        {
            // Still bind the return value, so that everything gets a bound node.
            if (syntax.Expr is not null)
                BindValue(syntax.Expr, ValueUsage.Read);
            SideEffects.ReportError(new Diagnostic.ReturnOutsideFun(syntax));
            return new BoundError(ErrorType, syntax);
        }

        if (syntax.Expr is null)
        {
            if (fun.ReturnType != Unit)
            {
                SideEffects.ReportError(new Diagnostic.MissingReturnValue(fun, syntax));
                return new BoundReturn(new BoundError(ErrorType), false, NeverType, syntax);
            }

            return new BoundReturn(null, false, NeverType, syntax);
        }

        var value = BindReturnValue(syntax.Expr, syntax.MutKw);
        return new BoundReturn(value, syntax.MutKw is not null, NeverType, syntax);
    }

    private BoundValue BindReturnValue(ExprSyntax syntax, Token? mutKw)
    {
        if (Scope.OwnerAsFun is not FunSymbol fun)
            throw new InvalidOperationException("Return values can only be bound on fun bodies.");

        var value = BindValue(syntax, mutKw is not null ? ValueUsage.ReturnAsMut : ValueUsage.Read);

        if (mutKw is not null && !fun.IsReturnMut)
            return BindError(syntax, new Diagnostic.UnexpectedMutReturn(mutKw, fun));

        if (value is BoundError)
            return new BoundError(ErrorType, syntax);

        if (mutKw is null && fun.IsReturnMut)
            return BindError(syntax, new Diagnostic.MissingMutReturn(syntax, fun));

        if (!CheckType(value, fun.ReturnType))
            return new BoundError(ErrorType, syntax);
        return value;
    }

    #endregion

    #region Names and Member access

    private void ResolveProbe(IEnumerable<Symbol> visible, BoundNode? left, LookupOptions lookupOptions,
        ExprSyntax probeSyntax)
    {
        // We need to filter all symbols that would not make it through binding
        // and filter as well as possible.

        var symbols = ImmutableArray.CreateBuilder<Symbol>();
        var binder = WithSideEffects(new BinderSideEffects());
        foreach (var symbol in visible)
        {
            if (!SyntaxFacts.IsIdentifier(symbol.Name))
                continue;
            if (GetViability(symbol, lookupOptions) < LookupViability.Viable)
                continue;

            var lookupResult = new LookupResult(LookupOptions.Any);
            lookupResult.MergeSingle(symbol, LookupViability.Viable);

            var bound = binder.BindLookupResult(lookupResult, left, probeSyntax);
            if (bound is BoundError)
                continue;

            if (bound is IBoundSymbolRef symbolRef)
                symbols.Add(symbolRef.Symbol);
            else if (bound is BoundFunGroup funGroup)
            {
                Debug.Assert(funGroup.Candidates.Length == 1);
                if (funGroup.Candidates[0].Role is FunRole.None &&
                    binder.BindFunReceiver(funGroup.Candidates[0], funGroup.Receiver, funGroup.Syntax!) is not
                        BoundError)
                {
                    symbols.Add(funGroup.Candidates[0]);
                }
            }
        }

        SideEffects.ResolveProbe(symbols.DrainToImmutable(), Scope);
    }

    /// <summary>
    ///     Binds the result of looking up a plain name or a member. <paramref name="syntax" />
    ///     is the entire reference, so the name ref or the member access.
    /// </summary>
    private BoundNode BindLookupResult(LookupResult result, BoundNode? left, ExprSyntax syntax)
    {
        if (result.Viability is LookupViability.NotFound)
        {
            SideEffects.ReportError(left is null
                ? new Diagnostic.UndefinedName(syntax)
                : new Diagnostic.UndefinedMember(left, syntax));
            return new BoundLookupError([.. result.Symbols], ErrorType, syntax);
        }

        if (result.Viability is LookupViability.WrongKind)
        {
            SideEffects.ReportError(result.Options switch
            {
                LookupOptions.OnlyCallable => new Diagnostic.CannotCall(syntax),
                LookupOptions.OnlyType => new Diagnostic.NotAType(result.Symbols, syntax),
                LookupOptions.OnlyNamespace => new Diagnostic.NotANamespace(result.Symbols, syntax),
                LookupOptions.OnlyTypeOrNamespace => new Diagnostic.NotATypeOrNamespace(result.Symbols, syntax),
                LookupOptions.Any => throw new UnreachableException(),
            });
            return new BoundLookupError([.. result.Symbols], ErrorType, syntax);
        }

        Debug.Assert(result.Symbols.Length >= 1);

        if (result.Symbols.All(s => s is FunSymbol))
            return new BoundFunGroup([.. result.Symbols.Cast<FunSymbol>()], left, syntax);

        if (result.Symbols.Length > 1)
        {
            SideEffects.ReportError(new Diagnostic.AmbiguousReference(result, syntax));
            return new BoundLookupError([.. result.Symbols], ErrorType, syntax);
        }

        var symbol = result.Symbols[0];

        var receiver = left is not null ? ReplaceBoundValueOrTypeRef(left, symbol) : null;
        var boundSymbol = symbol switch
        {
            NamespaceSymbol @namespace => new BoundNamespaceRef(@namespace, syntax),
            TypeSymbol type => type.TypeParameters.Length > 0
                ? new BoundUnspecializedTypeRef(type, syntax)
                : new BoundTypeRef(type, [], syntax),

            LocalSymbol local => new BoundLocal(local, syntax),
            FieldSymbol field => BindFieldAccess(field, receiver, syntax),
            ConstSymbol constSymbol => BindConstAccess(constSymbol, receiver, syntax),
            FunSymbol => throw new UnreachableException("Handled above"),
        };

        return boundSymbol;
    }

    private BoundNode BindNameRef(NameRefSyntax syntax, LookupOptions lookupOptions)
    {
        if (syntax.Token.IsMissing)
            return new BoundLookupError([], ErrorType, syntax);

        if (syntax.Token == Scope.Compilation.Probe)
        {
            // The probed symbol will for sure return nothing useful.
            ResolveProbe(LookupVisibleSymbols(lookupOptions), null, lookupOptions, syntax);
            return new BoundError(ErrorType, syntax);
        }

        var lookupResult = LookupName(syntax.Token.Identifier, lookupOptions);
        return BindLookupResult(lookupResult, null, syntax);
    }


    private BoundNode BindMemberAccess(MemberAccessExprSyntax syntax, LookupOptions options)
    {
        // Pass the lookup options on so only valid things can come out. Mainly, this
        // is to prevent nasty cycles where values get on the left side of a member
        // access in type position. Like in `const A: A.Something`.
        var left = BindMemberAccessLeftSide(syntax, options switch
        {
            LookupOptions.Any or LookupOptions.OnlyCallable
                => LookupOptions.Any,

            LookupOptions.OnlyType or LookupOptions.OnlyTypeOrNamespace
                => LookupOptions.OnlyTypeOrNamespace,

            LookupOptions.OnlyNamespace
                => LookupOptions.OnlyNamespace,
        });
        if (left is BoundError)
            return new BoundLookupError([], ErrorType, syntax);

        Symbol lookupOn = left switch
        {
            BoundTypeRef typeRef => typeRef.Type,
            BoundNamespaceRef namespaceRef => namespaceRef.Namespace,
            BoundValue value => value.Type,
            _ => throw new UnreachableException(),
        };
        if (lookupOn is ErrorTypeSymbol)
            return new BoundLookupError([], ErrorType, syntax);

        if (syntax.Member.Token == Scope.Compilation.Probe)
        {
            ResolveProbe(lookupOn.MembersVisibleFrom(Scope.Compilation), left, LookupOptions.Any, syntax);
            return new BoundError(ErrorType, syntax);
        }

        var memberName = syntax.Member.Text.ToString();
        if (memberName is "")
            return new BoundLookupError([], ErrorType, syntax);

        var lookupResult = LookupMembers(lookupOn, memberName, options);

        return BindLookupResult(lookupResult, left, syntax);
    }

    private BoundNode BindMemberAccessLeftSide(MemberAccessExprSyntax syntax, LookupOptions lookupOptions)
    {
        var left = BindExpr(syntax.Left, lookupOptions);

        return left switch
        {
            BoundValue or BoundTypeRef or BoundNamespaceRef => left,

            BoundUnspecializedTypeRef unspecializedTypeRef
                => BindError(syntax.Left, new Diagnostic.MissingTypeArguments(unspecializedTypeRef.Type, syntax.Left)),
            BoundFunGroup funGroup
                => BindError(syntax.Left, new Diagnostic.FunHasNoMembers(funGroup, syntax)),

            BoundStmt => throw new UnreachableException("Stmt can never be the left side of member access."),
        };
    }

    private BoundNode ReplaceBoundValueOrTypeRef(BoundNode node, Symbol? resolvedSymbol)
    {
        if (node is not BoundValueOrTypeRef valueOrType)
            return node;

        BoundNode replaced = resolvedSymbol switch
        {
            // Fields are instance members.
            // Variables should not be here, but for resilience, return as value anyway.
            FieldSymbol or VariableSymbol => valueOrType.AsValue,

            // Funs can be static or instance members.
            FunSymbol fun => fun.IsStatic ? valueOrType.AsTypeRef : valueOrType.AsValue,

            // Types/Namespaces/Consts are always accessed through the type.
            TypeSymbol or NamespaceSymbol or ConstSymbol => valueOrType.AsTypeRef,

            // No symbol access through it means it's a value
            _ => valueOrType.AsValue,
        };

        SideEffects.ResolveBoundNode(replaced);
        return replaced;
    }

    private BoundNode BindFieldAccess(FieldSymbol field, BoundNode? receiver, ExprSyntax syntax)
    {
        var nameSyntax = syntax as NameRefSyntax ?? ((MemberAccessExprSyntax)syntax).Member;

        // A field name could still be interpreted as a type ref if
        // the field is named after its type.
        BoundTypeRef? asTypeRef = null;
        if (nameSyntax.Text.SequenceEqual(field.Type.Name))
        {
            // Try to bind it as type as well.
            var typeLookup = LookupName(nameSyntax.Text.ToString(), LookupOptions.OnlyType);
            if (typeLookup.SingleViable is TypeSymbol { TypeParameters.Length: 0 } type)
                asTypeRef = new BoundTypeRef(type, [], syntax);
        }

        if (receiver is null)
        {
            // Field was bound as a plain name.
            // It can be interpreted as type (if possible) or with an implicit self.
            if (Scope.OwnerAsFun?.SelfParameter?.Type is null)
            {
                if (asTypeRef is null)
                {
                    SideEffects.ReportError(new Diagnostic.InstanceMemberInStaticContext(field, Scope.Owner, syntax));
                    return new BoundLookupError([field], ErrorType, syntax);
                }

                return asTypeRef;
            }

            if (!Equals(Scope.OwnerAsFun.SelfParameter.Type, field.OwningType))
            {
                if (asTypeRef is null)
                {
                    SideEffects.ReportError(
                        new Diagnostic.MemberOfEnclosingType(field, Scope.OwnerAsFun.SelfParameter.Type, syntax));
                    return new BoundLookupError([field], ErrorType, syntax);
                }

                return asTypeRef;
            }

            receiver = new BoundLocal(Scope.OwnerAsFun.SelfParameter);
        }

        if (receiver is not BoundValue valueReceiver)
        {
            SideEffects.ReportError(new Diagnostic.InstanceMemberThroughType(field, syntax));
            return new BoundLookupError([field], ErrorType, syntax);
        }

        var asField = new BoundField(valueReceiver, field, syntax);
        return asTypeRef is not null ? new BoundValueOrTypeRef(asField, asTypeRef) : asField;
    }

    private BoundNode BindConstAccess(ConstSymbol constSymbol, BoundNode? receiver, ExprSyntax syntax)
    {
        if (receiver is BoundValue)
        {
            SideEffects.ReportError(new Diagnostic.StaticMemberThroughInstance(constSymbol, syntax));
            return new BoundLookupError([constSymbol], ErrorType, syntax);
        }

        return new BoundConstAccess(constSymbol, syntax);
    }

    #endregion

    #region Call and Type Initializer

    private BoundValue BindCall(CallExprSyntax syntax)
    {
        var callee = BindExpr(syntax.Callee, LookupOptions.OnlyCallable);

        if (callee is BoundTypeRef typeRef)
        {
            return typeRef.Type.MembersVisibleFrom(Scope.Compilation).Any(s => s is FunSymbol { Role: FunRole.Init })
                ? BindStructOrClassInitCall(typeRef, syntax)
                : BindStructOrClassCall(typeRef, syntax);
        }

        if (callee is BoundUnspecializedTypeRef unspecializedTypeRef)
        {
            return unspecializedTypeRef.Type.MembersVisibleFrom(Scope.Compilation).Any(s => s is FunSymbol { Role: FunRole.Init })
                ? BindStructOrClassInitCall(unspecializedTypeRef, syntax)
                : BindStructOrClassCall(unspecializedTypeRef, syntax);
        }

        if (callee is BoundError)
        {
            BindArguments(null, syntax.ArgList);
            return new BoundError(ErrorType, syntax);
        }

        if (callee is not BoundFunGroup calleeFunGroup)
        {
            BindArguments(null, syntax.ArgList);
            return BindError(syntax, new Diagnostic.CannotCall(callee.Syntax!));
        }

        return BindFunCall(calleeFunGroup, syntax);
    }

    private ImmutableArray<BoundArgument> BindArguments(FunSymbol? fun, ArgListSyntax syntax)
    {
        var argCount = syntax.Arguments.Count();
        
        Debug.Assert(fun is null || fun.Arity == argCount);
        var firstNamedArgIndex = syntax.Arguments.FindIndex(a => a.Name is not null);
        if (firstNamedArgIndex < 0)
            firstNamedArgIndex = argCount;

        // Reject duplicates
        var duplicatesByName = syntax.Arguments.Where((a, i) => i >= firstNamedArgIndex && a.Name is not null)
            .GroupBy(a => a.Name!.Text.ToString())
            .Select(grp => grp.ToImmutableArray())
            .Where(grp => grp.Length > 1)
            .ToImmutableArray();
        if (duplicatesByName.Length > 0)
        {
            foreach (var sameNameGroup in duplicatesByName)
                SideEffects.ReportError(new Diagnostic.DuplicateArgumentNames(sameNameGroup));
        }

        var arguments = ImmutableArray.CreateBuilder<BoundArgument>(argCount);

        foreach (var (argIndex, argSyntax) in syntax.Arguments.Index())
        {
            // Don't bind parameter, if it has already reported a duplicate error.
            var parameter = duplicatesByName.Any(grp => grp.Contains(argSyntax))
                ? null
                : BindArgumentParameter(fun, argSyntax, argIndex, firstNamedArgIndex);
            
            var bound = BindArgument(argSyntax, parameter);
            arguments.Add(bound);
        }

        return arguments.MoveToImmutable();
    }

    private ParameterSymbol? BindArgumentParameter(FunSymbol? fun, ArgSyntax syntax, int ordinal, int firstNamedArgIndex)
    {
        if (fun is null) return null;
        
        if (ordinal < firstNamedArgIndex)
        {
            Debug.Assert(syntax.Name is null);
            return fun.Parameters[ordinal];
        }

        if (syntax.Name is null)
        {
            SideEffects.ReportError(new Diagnostic.PositionalAfterNamedArgument(syntax));
            return null;
        }

        var argName = syntax.Name.Text.ToString();
        var paramIndex = fun.Parameters.FindIndex(p => p.Name == argName);
        if (paramIndex < 0)
        {
            SideEffects.ReportError(new Diagnostic.UndefinedParameter(fun, syntax.Name));
            return null;
        }

        if (paramIndex < firstNamedArgIndex)
        {
            SideEffects.ReportError(new Diagnostic.ParameterAlreadyGiven(syntax.Name));
            return null;
        }

        return fun.Parameters[paramIndex];
    }
    
    private BoundArgument BindArgument(ArgSyntax syntax, ParameterSymbol? parameter)
    {
        if (syntax.MutKw is not null)
        {
            var value = BindValue(syntax.Expr, ValueUsage.PassAsMut);
            return new BoundArgument(syntax.Name, value, parameter, true, syntax);
        }

        return new BoundArgument(syntax.Name, BindValue(syntax.Expr, ValueUsage.Read), parameter, false, syntax);
    }


    private BoundValue BindFunCall(BoundFunGroup callee, CallExprSyntax syntax)
    {
        if (BindSingleCallCandidate(callee.Candidates, syntax) is not { } fun)
        {
            BindArguments(null, syntax.ArgList);
            return new BoundError(ErrorType, syntax);
        }
        
        // --- Bind receiver
        var receiver = BindFunReceiver(fun, callee.Receiver, callee.Syntax!);
        if (receiver is BoundError)
            return new BoundLookupError([fun], ErrorType, syntax);

        var receiverArgument = receiver is not null
            ? new BoundArgument(null, receiver, fun.SelfParameter!, fun.SelfParameter!.IsMut, null)
            : null;

        var arguments = BindArguments(fun, syntax.ArgList);
        
        // --- Specialize and infer type arguments if necessary
        if (!callee.HasTypeArguments && fun.TypeParameters.Length > 0)
        {
            var inferred = InferTypeArguments(fun.TypeParameters,
                [.. fun.Parameters.Select(p => p.Type)],
                [.. arguments.Select(a => a.Type)]);
            if (inferred is null)
            {
                // If any argument had an error, be silent.
                if (arguments.All(a => a.Type is not ErrorTypeSymbol || a.Parameter is null))
                    SideEffects.ReportError(new Diagnostic.CannotInferTypeArguments(fun, syntax));
                return new BoundLookupError([fun], ErrorType, syntax);
            }

            fun = fun.Specialize(inferred.Value);
            var typeMap = TypeMap.For(fun);
            arguments = [.. arguments.Select(a => a.Substitute(typeMap))];
            receiverArgument = receiverArgument?.Substitute(typeMap);
        }
        else if (callee.TypeArguments.Length != fun.TypeParameters.Length)
        {
            if (fun.TypeParameters.Length == 0)
            {
                SideEffects.ReportError(new Diagnostic.NotGeneric(fun, syntax));
                return new BoundLookupError([fun], ErrorType, syntax);
            }

            SideEffects.ReportError(new Diagnostic.WrongTypeArgumentCount(
                fun, callee.TypeArguments.Length, syntax));
            return new BoundLookupError([fun], ErrorType, syntax);
        }
        else
        {
            fun = fun.Specialize([.. callee.TypeArguments.Select(a => a.Type)]);
            var typeMap = TypeMap.For(fun);
            arguments = [.. arguments.Select(a => a.Substitute(typeMap))];
            receiverArgument = receiverArgument?.Substitute(typeMap);
        }

        // --- Type-check arguments
        if (!CheckArguments(arguments))
            return new BoundLookupError([fun], ErrorType, syntax);
            
        // --- Done :)
        return new BoundCall(fun, receiverArgument, arguments, syntax);
    }

    /// <summary>
    ///     Returns the value receiver for <paramref name="fun" />, <c>null</c> for static funs,
    ///     or a <see cref="BoundError" /> (after reporting) if the receiver doesn't fit.
    ///     Uses an implicit self if no receiver is given and the fun is an instance fun.
    /// </summary>
    private BoundValue? BindFunReceiver(FunSymbol fun, BoundNode? receiverNode, SyntaxNode calleeSyntax)
    {
        if (receiverNode is not null)
            receiverNode = ReplaceBoundValueOrTypeRef(receiverNode, fun);

        // Try an implicit self, if possible (fun is not static, no receiver specified, self available)
        var valueReceiver = !fun.IsStatic && receiverNode is null &&
                            Scope.OwnerAsFun?.SelfParameter is not null
            ? new BoundLocal(Scope.OwnerAsFun.SelfParameter)
            : receiverNode as BoundValue;

        if (valueReceiver is null != fun.IsStatic)
        {
            // Switch on the original receiver node to get more
            // specific errors.
            SideEffects.ReportError(receiverNode switch
            {
                null => new Diagnostic.InstanceMemberInStaticContext(
                    fun,
                    Scope.Owner,
                    calleeSyntax),
                not BoundValue => new Diagnostic.InstanceMemberThroughType(
                    fun,
                    calleeSyntax),
                BoundValue => new Diagnostic.StaticMemberThroughInstance(
                    fun,
                    calleeSyntax),
            });
            return new BoundError(ErrorType);
        }

        if (valueReceiver is null)
            return null;

        // See, if the receiver is valid
        if (!Equals(fun.SelfParameter!.Type, valueReceiver.Type))
        {
            SideEffects.ReportError(new Diagnostic.MemberOfEnclosingType(fun, Scope.InstanceType!, calleeSyntax));
            return new BoundError(ErrorType);
        }

        if (fun.SelfParameter.IsMut && valueReceiver.PlaceKind is not PlaceKind.MutPlace)
        {
            SideEffects.ReportError(new Diagnostic.CannotMutateReceiver(valueReceiver, fun, calleeSyntax));
            return new BoundError(ErrorType);
        }

        return valueReceiver;
    }


    private BoundValue BindStructOrClassInitCall(BoundMaybeUnspecializedTypeRef typeRef,
        CallExprSyntax syntax)
    {
        var type = typeRef.Type;
        var initializers = type.MembersVisibleFrom(Scope.Compilation).OfType<FunSymbol>()
            .Where(f => f.Role is FunRole.Init).ToImmutableArray();
        if (initializers.Length == 0 || type is not NamedTypeSymbol { Definition: SourceStructOrClassDefinition })
        {
            BindArguments(null, syntax.ArgList);
            SideEffects.ReportError(new Diagnostic.CannotInitialize(type, syntax));
            return new BoundError(ErrorType, syntax);
        }

        if (BindSingleCallCandidate(initializers, syntax) is not { } init)
        {
            BindArguments(null, syntax.ArgList);
            return new BoundError(ErrorType, syntax);
        }

        var arguments = BindArguments(init, syntax.ArgList);
            
        // --- Specialize and infer type arguments if necessary
        if (typeRef is BoundUnspecializedTypeRef unspecializedTypeRef)
        {
            var inferred = InferTypeArguments(unspecializedTypeRef.Type.TypeParameters,
                [.. init.Parameters.Select(p => p.Type)],
                [.. arguments.Select(a => a.Type)]);
            if (inferred is null)
            {
                // If any argument had an error, be silent.
                if (arguments.All(a => a.Type is not ErrorTypeSymbol || a.Parameter is null))
                    SideEffects.ReportError(new Diagnostic.CannotInferTypeArguments(unspecializedTypeRef.Type, syntax));
                return new BoundError(ErrorType, syntax);
            }

            var specializedRef = unspecializedTypeRef.Specialize([.. inferred.Value.Select(t => new BoundTypeRef(t, []))]);
            SideEffects.ResolveBoundNode(specializedRef);
            type = specializedRef.Type;
            var typeMap = TypeMap.For(type);
            init = init.Substitute(typeMap);
            arguments = [.. arguments.Select(a => a.Substitute(typeMap))];
            Debug.Assert(arguments.All(a => a.Parameter is null || a.Parameter.Owner == init));
        }
        
        // --- Type-check arguments
        if (!CheckArguments(arguments))
            return new BoundLookupError([init], ErrorType, syntax);
        
        return type is NamedTypeSymbol { Definition: StructDefinition }
            ? new BoundNewStructInit(type, init, arguments, syntax)
            : new BoundNewClassInit(type, init, arguments, syntax);
    }

    private FunSymbol? BindSingleCallCandidate(ImmutableArray<FunSymbol> candidates, CallExprSyntax syntax)
    {
        var argumentCount = syntax.ArgList.Arguments.Count();
        var matchingArity = candidates
            .Where(f => f.Arity == argumentCount)
            .ToImmutableArray();

        if (matchingArity.Length == 0)
        {
            SideEffects.ReportError(new Diagnostic.WrongArgumentCount(candidates, argumentCount, syntax));
            return null;
        }

        if (matchingArity.Length > 1)
        {
            SideEffects.ReportError(new Diagnostic.AmbiguousCall(matchingArity, syntax));
            return null;
        }

        return matchingArity[0];
    }

    private bool CheckArguments(ImmutableArray<BoundArgument> arguments)
    {
        var isValid = true;
        foreach (var arg in arguments)
        {
            if (arg.Parameter is null)
            {
                // The argument already has an error, so stay silent.
                isValid = false;
                continue;
            }
            
            if (!IsAssignableTo(arg.Type, arg.Parameter.Type) || arg.IsMut != arg.Parameter.IsMut)
            {
                SideEffects.ReportError(new Diagnostic.ArgumentTypeMismatch(arg, arg.Parameter));
                isValid = false;
            }
        }

        return isValid;
    }

    /// <summary>
    ///     Looks up <paramref name="methodName" /> on <paramref name="receiver" /> and tries
    ///     to bind a synthesized call to it (operators, string concat, ToString).
    ///     Returns <c>null</c> if it cannot, and does _not_ report any errors.
    /// </summary>
    private BoundCall? TryBindMethodCall(BoundValue receiver, string methodName,
        ImmutableArray<BoundValue> arguments,
        SyntaxNode syntax)
    {
        if (receiver.Type is ErrorTypeSymbol)
            return null;

        var lookup = LookupMembers(receiver.Type, methodName, LookupOptions.Any);
        if (lookup.Viability is not LookupViability.Viable)
            return null;

        if (lookup.Symbols.OfType<FunSymbol>().Where(f => f.Arity == arguments.Length).ToImmutableArray()
            is not [var fun])
            return null;

        if (fun.TypeParameters.Length > 0 ||
            fun.SelfParameter is null || fun.SelfParameter.IsMut ||
            !IsAssignableTo(receiver.Type, fun.SelfParameter.Type) ||
            fun.Parameters.Zip(arguments, (p, a) => p.IsMut || !IsAssignableTo(a.Type, p.Type)).Any(x => x))
            return null;

        return new BoundCall(fun,
            new BoundArgument(null, receiver, fun.SelfParameter, false, null),
            [.. arguments.Select((v, i) => new BoundArgument(null, v, fun.Parameters[i], false, null))],
            syntax);
    }


    private union BoundMaybeUnspecializedTypeRef(BoundTypeRef, BoundUnspecializedTypeRef)
    {
        public TypeSymbol Type => this switch
        {
            BoundTypeRef typeRef => typeRef.Type,
            BoundUnspecializedTypeRef unsp => unsp.Type,
        };
    }

    private BoundValue BindStructOrClassCall(BoundMaybeUnspecializedTypeRef maybeUnspecializedTypeRef,
        CallExprSyntax syntax)
    {
        var arguments = syntax.ArgList.Arguments.Select(a => BindArgument(a, null)).ToImmutableArray();
        
        var type = maybeUnspecializedTypeRef switch
        {
            BoundTypeRef typeRef => typeRef.Type,
            BoundUnspecializedTypeRef unspTypeRef => unspTypeRef.Type,
        };

        // Can it be initialized?
        if (type is not NamedTypeSymbol { Definition: SourceStructOrClassDefinition } || type.IsPrimitive)
        {
            SideEffects.ReportError(new Diagnostic.CannotInitialize(type, syntax));
            return new BoundTypeInitError(type, arguments, ErrorType, syntax);
        }

        // Bind arguments to fields
        if (BindTypeInitArgumentsToFields(arguments, type) is not { } fieldsByArg)
            return new BoundTypeInitError(type, arguments, ErrorType, syntax);

        var duplicateNames = arguments.Select(a => a.Syntax!)
            .GroupBy(a => a.Name!.Text.ToString())
            .Select(grp => grp.ToImmutableArray())
            .Where(grp => grp.Length > 1)
            .ToImmutableArray();
        if (duplicateNames.Length > 0)
        {
            foreach (var duplicates in duplicateNames)
                SideEffects.ReportError(new Diagnostic.DuplicateArgumentNames(duplicates));
            return new BoundTypeInitError(type, arguments, ErrorType, syntax);
        }

        var uninitializedFields = type.MembersVisibleFrom(Scope.Compilation).OfType<FieldSymbol>()
            .Where(f => !fieldsByArg.Contains(f))
            .ToImmutableArray();
        if (uninitializedFields.Length > 0)
        {
            SideEffects.ReportError(new Diagnostic.MissingFieldInitializers(uninitializedFields, syntax));
            return new BoundTypeInitError(type, arguments, ErrorType, syntax);
        }

        // Infer type arguments if necessary
        if (maybeUnspecializedTypeRef is BoundUnspecializedTypeRef)
        {
            var inferred = InferTypeArguments(
                type.TypeParameters,
                [.. fieldsByArg.Select(f => f.Type)],
                [.. arguments.Select(a => a.Type)]);
            if (inferred is null)
            {
                // If any argument had an error, be silent.
                if (arguments.All(a => a.Type is not ErrorTypeSymbol))
                    SideEffects.ReportError(new Diagnostic.CannotInferTypeArguments(type, syntax));
                return new BoundTypeInitError(type, arguments, ErrorType, syntax);
            }

            // Specialize the type and all fields
            type = type.Specialize(inferred.Value);
            fieldsByArg =
            [
                .. fieldsByArg.Select(f => type.MembersVisibleFrom(Scope.Compilation)
                    .OfType<FieldSymbol>()
                    .First(member => member.OriginalDefinition == f)),
            ];
        }

        // Bind field initializers
        var fieldInits = Enumerable.Range(0, arguments.Length)
            .Select(i => BindFieldInitializer(arguments[i], fieldsByArg[i]))
            .ToImmutableArray();
        if (fieldInits.Any(f => f is null))
            return new BoundTypeInitError(type, arguments, ErrorType, syntax);

        return type switch
        {
            NamedTypeSymbol { Definition: var definition } => definition switch
            {
                StructDefinition => new BoundStructInit(type, [.. fieldInits!], syntax),
                ClassDefinition => new BoundClassInit(type, [.. fieldInits!], syntax),
            },

            TypeParameterSymbol or
                ErrorTypeSymbol or
                RefTypeSymbol => throw new UnreachableException(),
        };
    }

    private ImmutableArray<FieldSymbol>? BindTypeInitArgumentsToFields(ImmutableArray<BoundArgument> arguments,
        TypeSymbol type)
    {
        var fields = ImmutableArray.CreateBuilder<FieldSymbol?>();

        var hadError = false;
        foreach (var argument in arguments)
        {
            if (argument.NameSyntax is null)
            {
                SideEffects.ReportError(new Diagnostic.MissingFieldName(argument.Syntax!));
                hadError = true;
                continue;
            }

            var fieldName = argument.NameSyntax.Text.ToString();
            var field = type.LookupSingleMember<FieldSymbol>(fieldName, Scope.Compilation);

            if (field is null)
            {
                SideEffects.ReportError(new Diagnostic.UndefinedField(type, argument.NameSyntax));
                hadError = true;
            }

            fields.Add(field);
        }

        if (hadError)
            return null;

        return fields.DrainToImmutable()!;
    }

    private BoundFieldInit? BindFieldInitializer(BoundArgument argument, FieldSymbol field)
    {
        if (argument.IsMut) SideEffects.ReportError(new Diagnostic.UnexpectedMutInTypeInit(argument.Syntax!));

        if (!CheckType(argument.Value, field.Type)) return null;

        return new BoundFieldInit(field, argument.Value, argument.Syntax);
    }


    /// <summary>
    ///     Tries to fill all <paramref name="typeParameters" /> by collecting hints from
    ///     <paramref name="arguments" /> that are assigned to <paramref name="parameters" />.
    ///     Expected that <paramref name="arguments" /> and <paramref name="parameters" /> have
    ///     the same length. Returns an array of same length as <paramref name="typeParameters" />
    ///     if inference was successful, otherwise <c>null</c>.
    /// </summary>
    private ImmutableArray<TypeSymbol>? InferTypeArguments(
        ImmutableArray<TypeParameterSymbol> typeParameters,
        ImmutableArray<TypeSymbol> parameters,
        ImmutableArray<TypeSymbol> arguments)
    {
        Debug.Assert(parameters.Length == arguments.Length);
        var hints = Enumerable
            .Range(0, parameters.Length)
            .SelectMany(i =>
                CollectTypeArgumentHints(
                    parameters[i],
                    arguments[i]));

        var hintsByParam = new Dictionary<TypeParameterSymbol, TypeSymbol>();
        foreach (var hint in hints)
        {
            if (!typeParameters.Contains(hint.Param))
            {
                // The hint belongs to a different type param.
                continue;
            }

            // Don't infer never or error
            if (hint.Type is ErrorTypeSymbol || hint.Type == NeverType)
                continue;

            if (!hintsByParam.TryAdd(hint.Param, hint.Type))
            {
                // It's already there, they must be assignable.
                // Swap if this hint is better.
                var lastHintArgument = hintsByParam[hint.Param];
                if (IsAssignableTo(hint.Type, lastHintArgument))
                    continue;
                if (IsAssignableTo(lastHintArgument, hint.Type))
                    hintsByParam[hint.Param] = hint.Type;
                else
                    return null;
            }
        }

        var typeArgs = ImmutableArray.CreateBuilder<TypeSymbol>();
        foreach (var param in typeParameters)
        {
            if (!hintsByParam.TryGetValue(param, out var argumentHint))
                return null;
            typeArgs.Add(argumentHint);
        }

        return typeArgs.DrainToImmutable();
    }

    private IEnumerable<(TypeParameterSymbol Param, TypeSymbol Type)> CollectTypeArgumentHints(
        TypeSymbol target, TypeSymbol argument)
    {
        // These could be T <- I32, Pair[T, U] <- Pair[I32, F64]
        // or don't match at all.
        if (target is TypeParameterSymbol targetParam)
            return [(targetParam, argument)];

        if (Equals(target.OriginalDefinition, argument.OriginalDefinition))
        {
            return Enumerable.Range(0, target.TypeArguments.Length)
                .SelectMany(i => CollectTypeArgumentHints(target.TypeArguments[i], argument.TypeArguments[i]));
        }

        return [];
    }

    #endregion
}