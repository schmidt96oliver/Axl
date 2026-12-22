using System.Collections.Immutable;
using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using AxlCompiler.Binding.BoundTree;
using AxlCompiler.Binding.Scopes;
using AxlCompiler.Diagnostics;
using AxlCompiler.Mir;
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
    /// The value will not be used.
    /// </summary>
    None = 1 << 0,

    /// <summary>
    /// The user of this value will take ownership.
    /// </summary>
    Own = 1 << 1,
    
    /// <summary>
    /// The user of this value will only read.
    /// </summary>
    Borrow = 1 << 2,

    /// <summary>
    /// The value will be assigned to.
    /// </summary>
    Assign = 1 << 3,

    /// <summary>
    /// Value will be passed through "mut" to a mut fun parameter.
    /// </summary>
    PassAsMut = 1 << 4,

    /// <summary>
    /// Value will be returned from a mut-returning fun.
    /// </summary>
    ReturnAsMut = 1 << 5,
}

/// <summary>
/// Resolves names and runs type-checking.
/// <para>
/// Can be thought of as a collection of functions that take <paramref name="compilation"/> and
/// <paramref name="sideEffects"/> as additional arguments. These functions do not mutate any
/// state other than <paramref name="sideEffects"/>.
/// </para>
/// <para>
/// Scopes are data retrieved through <see cref="ScopeFactory"/> on <paramref name="compilation"/>
/// where a scope is needed. <see cref="ScopeFactory"/> is the single source of truth for scopes.
/// The binder does not model scoping on its own and does not depend on agreed points where scope
/// changes.
/// </para>
/// </summary>
public sealed class Binder(Compilation compilation, BinderSideEffects sideEffects)
{
    #region Comfort Stuff

    private BaseLibrary Base => compilation.BaseLibrary;
    
    private TypeSymbol Bool => Base.Bool;

    private TypeSymbol I32 => Base.I32;

    private TypeSymbol String => Base.String;

    private TypeSymbol Unit => Base.Unit;

    private ConstValue UnitConst => new ConstStructValue(Unit, []);

    private ErrorTypeSymbol ErrorType => Base.Error;

    private TypeSymbol NeverType => Base.Never;

    /// <summary>
    /// The scope <paramref name="syntax"/> is bound in, see <see cref="ScopeFactory.ScopeFor"/>.
    /// </summary>
    private Scope Scope(SyntaxElement syntax) => compilation.ScopeFactory.ScopeFor(syntax);
    
    #endregion
    
    
    private bool IsAssignableTo(TypeSymbol source, TypeSymbol target)
    {
        if (source is MagicTypeSymbol || target is MagicTypeSymbol)
            throw new UnreachableException("Magic types should be handled separately!");
        
        // Errors are silent
        if (source is ErrorTypeSymbol || target is ErrorTypeSymbol) return true;

        // Never assigns to anything
        if (source == NeverType) return true;

        return source == target;
    }

    private TypeSymbol? TryFindCommonType(params TypeSymbol[] types)
    {
        Debug.Assert(types.Length > 0);
        
        // Error if all are errors
        // Never if all are nevers
        // The first concrete type that shows up

        var best = types[0];
        for (var i = 1; i < types.Length; i++)
        {
            if (best is ErrorTypeSymbol)
                best = types[i];
            else if (best == NeverType)
            {
                if (types[i] is not ErrorTypeSymbol)
                    best = types[i];
            }
            else
            {
                // Best is already a concrete type here
                if (!IsAssignableTo(types[i], best))
                    return null;
            }
        }

        return best;
    }

    private bool CheckType(BoundValue value, TypeSymbol expected)
    {
        if (!IsAssignableTo(value.Type, expected))
        {
            sideEffects.ReportError(new Diagnostic.TypeMismatch(
                value,
                expected));
            return false;
        }

        return true;
    }

    private BoundError BindError(SyntaxNode syntax, Diagnostic.Error? error)
    {
        sideEffects.ReportError(error);
        return new BoundError(ErrorType, syntax);
    }


    public BoundNode BindExpr(ExprSyntax syntax, LookupOptions lookupOptions, ValueUsage usage, TypeSymbol? expectedType = null)
    {
        var node = syntax switch
        {
            MemberAccessExprSyntax memberAccessExprSyntax => BindMemberAccess(memberAccessExprSyntax, implicitBase: expectedType, usage, lookupOptions),
            ImplicitMemberAccessExprSyntax implicitMemberAccess => BindImplicitMemberAccess(implicitMemberAccess, expectedType, lookupOptions),
            DerefExprSyntax deref => BindDeref(deref, expectedType),
            NameRefSyntax nameRefSyntax => BindNameRef(nameRefSyntax, lookupOptions),
            SelfSyntax selfSyntax => BindSelf(selfSyntax),
            CallExprSyntax callExprSyntax => BindCall(callExprSyntax, implicitBase: expectedType),
            SubscriptExprSyntax subscriptExprSyntax => BindSubscript(subscriptExprSyntax, usage, lookupOptions),
            
            // Patterns
            IsPatternExprSyntax isPatternSyntax => BindIsPattern(isPatternSyntax),
            
            // Strings and Literals
            NumberLiteralSyntax numberLiteralSyntax => BindNumberLiteral(numberLiteralSyntax, expectedType),
            TrueLiteralSyntax => new BoundConstLiteral(true, Bool, syntax),
            FalseLiteralSyntax => new BoundConstLiteral(false, Bool, syntax),
            StringExprSyntax stringExprSyntax => BindString(stringExprSyntax),

            // Operators
            BinaryExprSyntax binaryExprSyntax => BindBinary(binaryExprSyntax),
            UnaryExprSyntax unaryExprSyntax => BindUnary(unaryExprSyntax, lookupOptions, expectedType),

            // Blocks and Control Flow
            BlockExprSyntax blockExprSyntax => BindBlock(blockExprSyntax),
            IfExprSyntax ifExprSyntax => BindIf(ifExprSyntax, expectedType, usage),
            SwitchExprSyntax switchExprSyntax => BindSwitch(switchExprSyntax, expectedType, usage),
            GroupExprSyntax groupExprSyntax => BindGroup(groupExprSyntax, usage, expectedType),
            BreakExprSyntax breakExprSyntax => BindBreakOrContinue(breakExprSyntax),
            ContinueExprSyntax or BreakExprSyntax => BindBreakOrContinue(syntax),
            ReturnExprSyntax returnExprSyntax => BindReturn(returnExprSyntax),

            // Error
            ErrorExprSyntax errorExprSyntax => new BoundError(ErrorType, errorExprSyntax),
        };

        sideEffects.ResolveBoundNode(node);
        return node;
    }

    /// <summary>
    /// Binds an expression and pushes the implicit base for <see cref="ImplicitMemberAccessExprSyntax"/>
    /// down the chain.
    /// </summary>
    private BoundNode BindExprWithImplicitBase(ExprSyntax syntax, TypeSymbol? implicitBase, ValueUsage usage, LookupOptions lookupOptions)
    {
        var bound = syntax switch
        {
            MemberAccessExprSyntax memberAccess => BindMemberAccess(memberAccess, implicitBase, usage, lookupOptions),
            ImplicitMemberAccessExprSyntax implicitMemberAccess => BindImplicitMemberAccess(implicitMemberAccess, implicitBase, lookupOptions),
            DerefExprSyntax deref => BindDeref(deref, implicitBase),
            CallExprSyntax call => BindCall(call, implicitBase),
            UnaryExprSyntax { Operator.Kind: TokenKind.Ampersand } reference => BindReference(reference, implicitBase, lookupOptions),
            _ => null,
        };
        
        if (bound is { })
            sideEffects.ResolveBoundNode(bound);
        return bound ?? BindExpr(syntax, lookupOptions, usage, expectedType: null);
    }
    
    
    private BoundValue BindGroup(GroupExprSyntax groupExprSyntax, ValueUsage usage, TypeSymbol? expectedType)
    {
        var bound = BindValue(groupExprSyntax.Inner, expectedType, usage);
        sideEffects.ResolveBoundNode(bound, groupExprSyntax);
        return bound;
    }

    public BoundValue BindValue(ExprSyntax syntax, TypeSymbol? expectedType, ValueUsage usage)
    {
        var bound = BindExpr(syntax, LookupOptions.Any, usage, expectedType);
        bound = ReplaceBoundValueOrTypeRef(bound, null);

        if (bound is BoundUnappliedVariant unappliedVariant)
            return BindError(bound.Syntax!, new Diagnostic.MissingPayload(unappliedVariant.Variant, bound.Syntax!));
        if (bound is not BoundValue value)
            return BindError(bound.Syntax!, new Diagnostic.NotAValue(bound));

        if (value is BoundError)
            return value;

        // If the values user wants to take ownership, this must
        // either be a move or a copy. Temporaries move implicitly
        // during lowering. So places which are not explicitly moved
        // need to be copied.
        if ((usage & ValueUsage.Own) != 0 && value is not BoundMove && value.PlaceKind is not PlaceKind.Value)
        {
            // We must insert a copy!
            if (!value.Type.IsCopyable)
                return BindError(syntax, new Diagnostic.CannotCopy(value));

            return new BoundCopy(value, syntax);
        }
        
        if (!CheckValueUsage(value, usage))
            return new BoundError(ErrorType, bound.Syntax!);

        return value;
    }

    private bool CheckValueUsage(BoundValue value, ValueUsage usage)
    {
        if ((usage & ValueUsage.Assign) != 0 && value.PlaceKind is not PlaceKind.MutPlace)
        {
            sideEffects.ReportError(new Diagnostic.CannotAssign(value));
            return false;
        }

        if ((usage & ValueUsage.PassAsMut) != 0 && value.PlaceKind is not PlaceKind.MutPlace)
        {
            sideEffects.ReportError(new Diagnostic.CannotPassAsMut(value));
            return false;
        }

        if ((usage & ValueUsage.ReturnAsMut) != 0)
        {
            if (value.PlaceKind is not PlaceKind.MutPlace)
            {
                sideEffects.ReportError(new Diagnostic.CannotReturnAsMut(value));
                return false;
            }

            if (!CanMutReturnValueEscape(value))
            {
                sideEffects.ReportError(new Diagnostic.MutReturnEscapesScope(value));
                return false;
            }
        }

        return true;
    }

    private static bool CanMutReturnValueEscape(BoundValue value)
    {
        // Stay silent on errors.
        if (value is BoundError)
            return true;

        return value.PlaceRoot switch
        {
            // Reference types are derefed and the bound deref will be the root.
            // Those types are kept alive by memory management and can escape.
            BoundDeref => true,

            // The place is only reached through value types, so what can escape is:
            //    - Parameters
            //    - mut return values of calls, where every argument (including receiver) can escape.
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

    public BoundType BindType(ExprSyntax syntax, TypeUsage usage)
    {
        var bound = BindExpr(syntax, LookupOptions.OnlyType, ValueUsage.None, expectedType: null);
            
        if (bound is BoundUnspecializedType unspecializedTypeRef)
        {
            sideEffects.ReportError(new Diagnostic.MissingTypeArguments(unspecializedTypeRef.Type, syntax));
            return new BoundType(ErrorType, [], syntax);
        }

        var typeRef = bound as BoundType;
        if (bound is BoundValueOrType valueOrType)
            typeRef = valueOrType.AsType;

        if (typeRef is null)
        {
            if (bound is not BoundError)
            {
                // Only values land here, because normal name and member lookups
                // check the lookup options and return an error.
                sideEffects.ReportError(new Diagnostic.NotAType([], syntax));
            }

            return new BoundType(ErrorType, [], syntax);
        }
        
        if (!CheckTypeUsage(typeRef, usage, syntax))
            return new BoundType(ErrorType, [], syntax);

        return typeRef;
    }

    private bool CheckTypeUsage(BoundType type, TypeUsage usage, ExprSyntax syntax)
    {
        if (usage is TypeUsage.Local)
            return true;

        // If this symbol is public, it cannot show something internal from
        // its signature.

        var owner = Scope(syntax).Owner;
        if (owner.IsInternal || compilation.CanSeeInternals)
            return true;

        return CheckRecursive(type);

        bool CheckRecursive(BoundType current)
        {
            if (current is BoundRefType refType)
                return CheckRecursive(refType.Inner);
            
            if (current.Type.IsInternal)
            {
                sideEffects.DiagnosticBag.ReportError(
                    new Diagnostic.InconsistentVisibility(current, owner));
                return false;
            }

            return current.TypeArguments.All(CheckRecursive);
        }
    }


    private FunSymbol? FindMethod(BoundValue receiver, string methodName, int arity)
    {
        if (receiver.Type is ErrorTypeSymbol)
            return null;

        var lookup = LookupMembers(receiver.Type, methodName, LookupOptions.Any);
        if (lookup.Viability is not LookupViability.Viable)
            return null;

        var candidates = lookup.Symbols.OfType<FunSymbol>().Where(f => f.Arity == arity).ToImmutableArray();
        return candidates is [{ TypeParameters.Length: 0, SelfParameter.IsMut: false } fun] &&
               IsAssignableTo(receiver.Type, fun.SelfParameter.Type) &&
               fun.Parameters.All(p => !p.IsMut)
            ? fun
            : null;
    }

    
    #region Lookup

    private static LookupViability GetViability(Symbol symbol, LookupOptions options)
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
                => symbol is TypeSymbol or FunSymbol or VariantSymbol ? LookupViability.Viable : LookupViability.WrongKind,
            
            LookupOptions.OnlyVariant
                => symbol is VariantSymbol ? LookupViability.Viable : LookupViability.WrongKind,
        };
    }

    public LookupResult LookupName(SyntaxElement nameSyntax, LookupOptions options)
        => LookupName(Scope(nameSyntax), nameSyntax.Text.ToString(), nameSyntax.Location, options);

    public LookupResult LookupName(string name, SourceLocation at, LookupOptions options)
        => LookupName(Scope(compilation.SyntaxTreeFor(at).TokenAt(at.Start)), name, at, options);

    /// <summary>
    /// Looks up <paramref name="name"/> starting at <paramref name="startScope"/>. For
    /// callers that have a scope, but no syntax inside this compilation.
    /// </summary>
    public static LookupResult LookupName(Scope startScope, string name, SourceLocation at, LookupOptions options)
    {
        var result = new LookupResult(options);

        for (var scope = startScope; scope != null; scope = scope.EnclosingScope)
        {
            var here = new LookupResult(options);
            foreach (var s in scope.Lookup(name, at))
                here.MergeSingle(s, GetViability(s, options));

            result.MergeWith(here);

            if (result.Viability == LookupViability.Viable)
                break;
        }

        return result;
    }

    private ImmutableArray<Symbol> LookupVisibleSymbols(SyntaxElement at, LookupOptions options)
    {
        // Mirror the lookup by name exactly, but lookup all visible
        // symbols.

        var lookupByName = new Dictionary<string, LookupResult>();

        for (var scope = Scope(at); scope != null; scope = scope.EnclosingScope)
        {
            var byName = scope.VisibleSymbolsAt(at.Location).Where(s => s.Name is not "").GroupBy(s => s.Name);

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

        return [.. lookupByName.SelectMany(kvp => kvp.Value.Symbols), .. Base.MagicFuns.Where(f => f.IsVisibleFrom(compilation))];
    }

    public LookupResult LookupMembers(Symbol parent, string name, LookupOptions options)
    {
        var result = new LookupResult(options);

        foreach (var s in parent.LookupMembers(name, compilation))
            result.MergeSingle(s, GetViability(s, options));

        return result;
    }

    #endregion


    #region Namespaces and Scripts

    public static SourceNamespaceSymbol BindRootNamespace(Compilation compilation)
    {
        var decl = GetRootNamespaceDeclaration([
            .. compilation.SyntaxTrees.Where(tree =>
                tree.FileSyntax.NamespaceDecl is not null),
        ]);
        return new SourceNamespaceSymbol(compilation, decl, null, true);
    }

    public static ImmutableArray<ScriptSymbol> BindScripts(Compilation compilation)
    {
        return
        [
            .. compilation.SyntaxTrees.Where(tree => tree.FileSyntax.NamespaceDecl is null)
                .Select(tree => new ScriptSymbol(tree, compilation)),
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


    public ImmutableArray<Symbol> BindScriptMembers(ScriptSymbol script, FileSyntax syntax)
    {
        return BindAndCheckMemberDeclarations(script, syntax.Children.OfType<MemberDeclSyntax>(), typeParameters: []);
    }

    public NamespaceSymbol BindNamespaceDeclaration(NamespaceSymbol owner, NamespaceDeclaration declaration)
    {
        if (owner.Owner is null &&
            compilation.ReferencedCompilations.Any(c =>
                c.RootNamespace.LookupMembers(declaration.Name, compilation).Length > 0))
        {
            // The namespace is being declared on global or root namespace
            // but is already declared in a referenced compilation.
            sideEffects.ReportError(new Diagnostic.NamespaceAlreadyDeclared(declaration));
        }

        return new SourceNamespaceSymbol(compilation, declaration, owner, false);
    }

    public ImmutableArray<Symbol> BindNamespaceFile(NamespaceSymbol owner, FileSyntax memberRoot)
    {
        // In a namespace file, the first declaration must be the namespace
        // syntax.
        var syntaxNodes = memberRoot.SyntaxNodes().ToImmutableArray();
        Debug.Assert(syntaxNodes[0] is NamespaceDeclSyntax);

        // Do not check members yet. The symbol needs to do this, when it has collected all members
        // across multiple files.
        return BindMemberDeclarations(owner, memberRoot.SyntaxNodes().OfType<MemberDeclSyntax>());
    }

    private NamespaceSymbol? BindUsingDirective(UsingDirectiveSyntax syntax)
    {
        if (BindNamespace(syntax.NameExpr) is not BoundNamespace nsRef) 
            return null;

        return nsRef.Namespace;
    }

    public BoundNode BindNamespace(ExprSyntax syntax)
    {
        var boundExpr = BindExpr(syntax, LookupOptions.OnlyNamespace, ValueUsage.None);
        if (boundExpr is not BoundNamespace nsRef)
        {
            if (boundExpr is not BoundError)
            {
                // Nothing really lands here but if so, these would be values, because
                // name and member lookup checks the lookup options.
                sideEffects.ReportError(new Diagnostic.NotANamespace([], syntax));
            }

            return new BoundError(ErrorType, syntax);
        }

        return nsRef;
    }

    public ImmutableArray<NamespaceSymbol> BindUsingDirectives(ImmutableArray<UsingDirectiveSyntax> syntaxes)
    {
        var namespaces = ImmutableArray.CreateBuilder<NamespaceSymbol>();
        foreach (var syntax in syntaxes)
        {
            var bound = BindUsingDirective(syntax);
            if (bound is null) continue;
            if (namespaces.Contains(bound) || Scope(syntax).Owner.SelfAndOwners().Contains(bound) ||
                bound == Base.BaseNamespace)
            {
                sideEffects.ReportLint(new Diagnostic.UnnecessaryUsing(syntax));
                continue;
            }

            namespaces.Add(bound);
        }

        return namespaces.DrainToImmutable();
    }

    #endregion

    #region Declarations

    /// <summary>
    /// Binds the member declarations of <paramref name="owner"/>. The owner is passed, because
    /// the factory can only find declared symbols after this (it indexes the owner's members).
    /// </summary>
    public ImmutableArray<Symbol> BindMemberDeclarations(Symbol owner, IEnumerable<MemberDeclSyntax> syntax) =>
    [
        .. syntax.Select(member => BindMemberDeclaration(owner, member))
    ];

    private Symbol BindMemberDeclaration(Symbol owner, MemberDeclSyntax memberSyntax) => memberSyntax switch
        {
            FunDeclSyntax funDecl => BindSourceFunDeclaration(owner, funDecl),
            InitDeclSyntax initDecl => BindInitDeclaration(owner, initDecl),
            StructDeclSyntax @struct => BindStructDeclaration(owner, @struct),
            EnumDeclSyntax enumDecl => BindEnumDeclaration(owner, enumDecl),
            ConstDeclSyntax constDecl => BindConstDeclaration(owner, constDecl),

            FieldDeclSyntax fieldDecl => BindFieldDeclaration(owner, fieldDecl),
            VariantDeclSyntax variantDecl => BindVariantDeclaration(owner, variantDecl),
        };
    
    public ImmutableArray<Symbol> BindAndCheckMemberDeclarations(Symbol owner, IEnumerable<MemberDeclSyntax> syntax, ImmutableArray<TypeParameterSymbol> typeParameters)
    {
        var members = BindMemberDeclarations(owner, syntax);
        CheckDuplicateDeclarations([.. members, .. typeParameters]);
        return members;
    }

    private FunSymbol BindSourceFunDeclaration(Symbol owner, FunDeclSyntax syntax)
    {
        Debug.Assert(owner is TypeSymbol or NamespaceSymbol);

        var role = SyntaxFacts.IsDeclarableOperator(syntax.Name.Token.Kind)
            ? FunRole.Operator
            : FunRole.None;

        if (role is FunRole.Operator && owner is not TypeSymbol)
            sideEffects.ReportError(new Diagnostic.OperatorOutsideType(syntax.Name));

        var funSymbol = new SourceFunDefinition(syntax, owner, role).Identity;

        return funSymbol;
    }

    public ParameterSymbol? BindFunSelfParameter(FunDeclSyntax syntax, FunDefinition fun)
    {
        // In namespaces or scripts, `static` is allowed to be written, even
        // if it has no meaning there.
        var isStatic = syntax.StaticKw is not null;
        if (syntax.StaticKw is not null && fun.Role is FunRole.Operator)
        {
            sideEffects.ReportError(new Diagnostic.OperatorCannotBeStatic(fun.Name, syntax.StaticKw));
            isStatic = false;
        }

        var type = isStatic ? null : fun.Owner as TypeSymbol;
        isStatic = type is null;

        var isMut = syntax.MutKw is not null;

        if (syntax.MutKw is not null && fun.Role is FunRole.Operator)
        {
            sideEffects.ReportError(new Diagnostic.OperatorCannotBeMut(fun.Name, syntax.MutKw));
            isMut = false;
        }

        if (syntax.MutKw is not null && isStatic)
        {
            sideEffects.ReportError(new Diagnostic.StaticFunCannotBeMut(syntax.MutKw, fun.Name));
            isMut = false;
        }

        return type is not null
            ? new ParameterDefinition(Names.Self, fun.Identity, type, isMut ? ParameterMode.Mut : ParameterMode.Borrowed, true).Identity
            : null;
    }

    private TypeSymbol BindStructDeclaration(Symbol owner, StructDeclSyntax syntax)
    {
        return new StructDefinition(syntax, owner).Identity;
    }

    private FieldSymbol BindFieldDeclaration(Symbol owner, FieldDeclSyntax syntax)
    {
        if (owner is not NamedTypeSymbol { Definition: StructDefinition } structOwner)
            throw new InvalidOperationException("Can only bind fields inside structs.");

        return new FieldDefinition(syntax, structOwner).Identity;
    }

    public TypeSymbol BindFieldType(ExprSyntax syntax)
    {
        var type = BindType(syntax, TypeUsage.Signature);
        return type.Type;

    }

    public void CheckFieldType(FieldSymbol field)
    {
        if (field.Owner is not NamedTypeSymbol { Definition: StructDefinition } @struct)
            throw new UnreachableException("Fields must be defined on structs.");

        var type = field.Type;
        if (!@struct.Definition.IsNoCopy && type is not TypeParameterSymbol && !type.IsCopyable)
            sideEffects.ReportError(new Diagnostic.UncopyableFieldInCopyStruct(@struct, type, field.Definition.DeclarationSyntax));
    }
    
    private Symbol BindConstDeclaration(Symbol owner, ConstDeclSyntax constDecl)
    {
        return new ConstDefinition(constDecl, owner).Identity;
    }

    public BoundBody BindConstBody(ExprSyntax syntax)
        => BindBody(binder => binder.BindConstValueCore(syntax));

    private BoundValue BindConstValueCore(ExprSyntax syntax)
    {
        if (Scope(syntax).Owner is not ConstSymbol constOwner)
            throw new InvalidOperationException("Const value fun can only be bound on consts.");

        var value = BindValue(syntax, expectedType: constOwner.Type, ValueUsage.Own);
        if (!CheckType(value, constOwner.Type))
            value = new BoundError(ErrorType, syntax);

        return value;
    }


    private FunSymbol BindInitDeclaration(Symbol owner, InitDeclSyntax initDecl)
    {
        return initDecl.Body is not null
            ? new SourceInitFunDefinition(initDecl, owner).Identity
            : new SyntheticInitFunDefinition((TypeSymbol)owner, initDecl).Identity;
    }


    private TypeSymbol BindEnumDeclaration(Symbol owner, EnumDeclSyntax syntax)
    {
        return new EnumDefinition(syntax, owner).Identity;
    }

    private VariantSymbol BindVariantDeclaration(Symbol owner, VariantDeclSyntax syntax)
    {
        var enumType = owner as TypeSymbol;
        Guard.MustBe(enumType is NamedTypeSymbol { Definition: EnumDefinition });
        return new VariantDefinition(syntax, enumType).Identity;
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
                    sideEffects.ReportError(new Diagnostic.DuplicateFunDeclarations(sameArityGroup));
            }

            // Anything mixed-type is an error
            else
                sideEffects.ReportError(new Diagnostic.AlreadyDeclared(duplicateArray));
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
            sideEffects.ReportError(new Diagnostic.DuplicateInitDeclarations(sameArityGroup));
    }

    public void CheckRecursiveStructLayout(NamedTypeSymbol symbol)
    {
        if (symbol.LayoutGraphNode.TryGetCyclicPath() is { } cyclePath)
            sideEffects.ReportError(new Diagnostic.RecursiveStructLayout(symbol, cyclePath));
    }

    #endregion

    #region Fun Signature/Body

    public BoundBody BindSourceFunBody(FunBodySyntax syntax)
        => BindBody(binder => binder.BindSourceFunBodyCore(syntax));

    private BoundBlock BindSourceFunBodyCore(FunBodySyntax syntax)
    {
        if (Scope(syntax).OwnerAsFun is not { Definition: SourceFunDefinition funDefinition } fun)
            throw new InvalidOperationException($"{nameof(BindSourceFunBody)} only valid on funs.");

        // --- Empty body
        if (syntax.Expr is null)
        {
            sideEffects.ReportError(new Diagnostic.MissingFunBody(fun, funDefinition.DeclarationSyntax));
            return new BoundBlock([], Unit);
        }

        // --- Expression body
        if (syntax.IsExpressionBodied)
        {
            var value = BindValue(syntax.Expr,
                expectedType: fun.ReturnType,
                usage: syntax.MutKw is { } ? ValueUsage.ReturnAsMut : ValueUsage.Own);
            if (!CheckReturnValue(fun, value, syntax.MutKw))
                value = new BoundError(ErrorType, syntax.Expr);
            return new BoundBlock([new BoundReturn(value, syntax.MutKw is not null, NeverType)], Unit);
        }

        // --- Block body
        Debug.Assert(syntax.Expr is BlockExprSyntax);
        return BindBlock((BlockExprSyntax)syntax.Expr);
    }

    /// <summary>
    /// Binds the statements of <paramref name="syntax"/> as a body, e.g. of scripts or inits.
    /// </summary>
    public BoundBody BindBlockBody(SyntaxNode syntax)
        => BindBody(binder => binder.BindBlock(syntax));

    /// <summary>
    /// Binds a body with a binder on fresh side effects, so the body's map holds only the
    /// nodes bound for the body and nothing that was recorded before (e.g. signature types).
    /// Of each syntax, only the last (significant) bound node is kept. The side effects are
    /// merged into this binder's side effects afterwards. This is a workaround until I can
    /// pass only a <see cref="DiagnosticBag"/> into the binder. For now, <see cref="SemanticModel"/>
    /// still needs the full version.
    /// </summary>
    private BoundBody BindBody(Func<Binder, BoundValue> bind)
    {
        var bodySideEffects = new BinderSideEffects();
        var value = bind(new Binder(compilation, bodySideEffects));
        sideEffects.MergeWith(bodySideEffects);

        return new BoundBody(value, bodySideEffects.BoundNodes.ToDictionary(kvp => kvp.Key, kvp => kvp.Value[^1]));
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
            sideEffects.ReportError(new Diagnostic.DuplicateParameters(duplicateGroup));

        return parameters;
    }

    private ParameterSymbol BindParameter(ParamSyntax syntax)
    {
        if (Scope(syntax).OwnerAsFun is not { } fun)
            throw new InvalidOperationException($"{nameof(BindParameter)} only valid on funs.");

        var type = BindType(syntax.TypeAnnotation, TypeUsage.Signature).Type;
        return new ParameterDefinition(syntax.Name.Text.ToString(),
            fun,
            type,
            syntax.MutKw is not null ? ParameterMode.Mut : ParameterMode.Borrowed,
            false,
            syntax).Identity;
    }

    public ImmutableArray<TypeParameterSymbol> BindTypeParameters(TypeParamListSyntax syntax)
    {
        if (Scope(syntax).OwnerAsFun is { Role: FunRole.Operator } op)
        {
            sideEffects.ReportError(new Diagnostic.OperatorCannotDeclareTypeParameters(
                op.Name, syntax));
        }

        var typeParameters = syntax.TypeParameters
            .Select(BindTypeParameter)
            .ToImmutableArray();

        // Note: Duplication will be reported by Member duplication check.
        return typeParameters;
    }

    private TypeParameterSymbol BindTypeParameter(TypeParamSyntax syntax, int ordinal)
    {
        var owner = Scope(syntax).Owner;
        var symbol = new TypeParameterSymbol(syntax.Name.Text.ToString(),
            owner,
            ordinal,
            isCopyable: syntax.Restriction is TypeParamCopyRestrictionSyntax,
            syntax);

        // Type Parameter must not
        // (a) have the same name as its owner
        // (b) hide type parameter of outer type
        // (c) hide a visible type (lint)
        // Only one of those should be reported.
        if (symbol.Name == owner.Name)
            sideEffects.ReportError(new Diagnostic.TypeParameterHasOwnerName(symbol, owner));
        else if (symbol.Name is not "" &&
                 owner.Owners()
                     .SelectMany(s => s switch
                     {
                         TypeSymbol type => type.TypeParameters.Where(t => t.Name == symbol.Name),
                         FunSymbol fun => fun.TypeParameters.Where(t => t.Name == symbol.Name),
                         _ => [],
                     })
                     .FirstOrDefault() is { } hiddenTypeParameter)
        {
            sideEffects.ReportError(new Diagnostic.TypeParametersHideOuterTypeParameter(syntax, hiddenTypeParameter));
        }
        else if (symbol.Name is not "" && LookupName(symbol.Name, at: syntax.Location, LookupOptions.OnlyType) is
                     { Viability: LookupViability.Viable, Symbols: [TypeSymbol hiddenType, ..] })
        {
            sideEffects.ReportLint(new Diagnostic.TypeParameterHidesType(symbol, hiddenType));
        }

        return symbol;
    }

    public void CheckOperatorSignature(SourceFunDefinition funSymbol)
    {
        // Be silent, if the operator is not declared on a type.
        if (funSymbol.Owner is not TypeSymbol)
            return;

        var opToken = funSymbol.DeclarationSyntax.Name.Token;
        var isUnary = SyntaxFacts.IsUnaryOperator(opToken.Kind);
        var isBinary = SyntaxFacts.IsBinaryOperator(opToken.Kind);
        Debug.Assert(isUnary || isBinary);

        // Declared operator must match unary/binary
        var isParamCountValid = (isUnary, isBinary, funSymbol.Parameters.Length) is
            (true, true, 0 or 1) or (true, false, 0) or (false, true, 1);

        if (!isParamCountValid)
            sideEffects.ReportError(new Diagnostic.WrongOperatorParameterCount(funSymbol));

        // Comparison operators must return bool
        if (SyntaxFacts.IsComparisonOperator(opToken.Kind) &&
            funSymbol.ReturnType != Bool && funSymbol.ReturnType is not ErrorTypeSymbol)
            sideEffects.ReportError(new Diagnostic.WrongOperatorReturnType(funSymbol, Bool));

        // Parameters and return type cannot be `mut`
        foreach (var mutParam in funSymbol.Parameters.Where(p => p.IsMut))
            sideEffects.ReportError(new Diagnostic.OperatorParameterCannotBeMut(funSymbol.Name,
                mutParam.DeclarationSyntax!.MutKw!));

        if (funSymbol.IsReturnMut)
        {
            sideEffects.ReportError(new Diagnostic.OperatorReturnTypeCannotBeMut(funSymbol.Name,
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
            ExprStmtSyntax exprStmt => BindValue(exprStmt.Expr, expectedType: null, ValueUsage.None),
            WhileStmtSyntax whileStmtSyntax => BindWhile(whileStmtSyntax),
            ForStmtSyntax forStmtSyntax => BindForStmt(forStmtSyntax),
        };

        if (syntax is not ExprStmtSyntax)
        {
            // Expressions are already recorded by BindExpr
            sideEffects.ResolveBoundNode(boundStmt);
        }

        return boundStmt;
    }

    private BoundStmt BindVarDecl(VarDeclSyntax syntax)
    {
        var variable = (VariableSymbol)compilation.ScopeFactory.DeclaredLocal(syntax);
        
        var variableType = syntax.TypeAnnotation is not null
            ? BindType(syntax.TypeAnnotation, TypeUsage.Local).Type
            : null;

        var boundInitializer = BindVarDeclInitializer(syntax, expectedType: variableType);

        if (variableType is null)
        {
            if (boundInitializer is null)
            {
                sideEffects.ReportError(new Diagnostic.MissingTypeOrInitializer(syntax));
                variableType = ErrorType;
            }
            else
            {
                // Infer type
                variableType = boundInitializer.Type;
            }
        }
        else
        {
            // Check type
            if (boundInitializer is {})
                CheckType(boundInitializer, variableType);
        }

        variable.Finalize(variableType);
        return new BoundVarDecl(variable, boundInitializer, syntax);
    }

    private BoundValue? BindVarDeclInitializer(VarDeclSyntax syntax, TypeSymbol? expectedType)
    {
        if (syntax.Initializer is null && syntax.VarOrLetKwToken.Kind is TokenKind.LetKw)
                return BindError(syntax, new Diagnostic.MissingInitializer(syntax));

        return syntax.Initializer is { }
            ? BindValue(syntax.Initializer, expectedType, ValueUsage.Own)
            : null;
    }

    private BoundStmt BindWhile(WhileStmtSyntax syntax)
    {
        var condition = BindCondition(syntax.Condition);
        var body = BindStmt(syntax.Body);

        return new BoundWhile(condition, body, syntax);
    }

    private BoundStmt BindForStmt(ForStmtSyntax syntax)
    {
        var iterator = BindValue(syntax.IterableExpr, expectedType: null, ValueUsage.Borrow);
        var iterationItemType = CheckType(iterator, Base.Range)
            ? I32
            : ErrorType;

        var iterationVariable = (IterationVariableSymbol)compilation.ScopeFactory.DeclaredLocal(syntax);
        iterationVariable.Finalize(iterationItemType);

        var body = BindStmt(syntax.Body);

        if (Base.RangeInfo is not { } rangeInfo)
            return new BoundError(ErrorType, syntax);

        return new BoundFor(iterationVariable, iterator, rangeInfo.Start, rangeInfo.End, body, syntax);
    }

    #endregion

    #region Literals and Strings and Self

    private BoundNode BindSelf(SelfSyntax syntax)
    {
        if (Scope(syntax).OwnerAsFun?.SelfParameter is not { } self)
            return BindError(syntax, new Diagnostic.InvalidSelfRef(syntax));

        return new BoundLocal(self, syntax);
    }

    private union ParsedNumberLiteral(BigInteger, string);

    private BoundValue CompleteNumberLiteral(ParsedNumberLiteral literal, bool negate, TypeSymbol target, SyntaxNode syntax)
    {
        if (Base.IsIntegerType(target))
        {
            if (literal is not BigInteger bigInt)
                return BindError(syntax, new Diagnostic.InvalidNumber(target, syntax));

            if (negate) bigInt = -bigInt;

            if (target == Base.U8)
            {
                if (bigInt < byte.MinValue || bigInt > byte.MaxValue)
                    return BindError(syntax, new Diagnostic.InvalidNumber(target, syntax));

                return new BoundConstLiteral((byte)bigInt, target, syntax);
            }
            if (target == Base.I32)
            {
                if (bigInt < int.MinValue || bigInt > int.MaxValue)
                    return BindError(syntax, new Diagnostic.InvalidNumber(target, syntax));
                return new BoundConstLiteral((int)bigInt, target, syntax);
            }
            if (target == Base.I64)
            {
                if (bigInt < long.MinValue || bigInt > long.MaxValue)
                    return BindError(syntax, new Diagnostic.InvalidNumber(target, syntax));
                return new BoundConstLiteral((long)bigInt, target, syntax);
            }
        }

        if (target == Base.F32)
        {
            if (literal is BigInteger bigInt)
            {
                if (negate) bigInt = -bigInt;
                var f = negate && bigInt == 0
                    ? -0.0f
                    : (float)bigInt;
                var fits = float.IsFinite(f) && bigInt == new BigInteger(f);
                if (!fits)
                    return BindError(syntax, new Diagnostic.InvalidNumber(target, syntax));
                return new BoundConstLiteral(f, target, syntax);
            }

            if (literal is not string text)
                throw new UnreachableException();
            return new BoundConstLiteral(float.Parse(negate
                ? "-" + text
                : text, CultureInfo.InvariantCulture), target, syntax);
        }

        if (target == Base.F64)
        {
            if (literal is BigInteger bigInt)
            {
                if (negate) bigInt = -bigInt;
                var d = negate && bigInt == 0
                    ? -0.0d
                    : (double)bigInt;
                var fits = double.IsFinite(d) && bigInt == new BigInteger(d);
                if (!fits) return BindError(syntax, new Diagnostic.InvalidNumber(target, syntax));
                return new BoundConstLiteral(d, target, syntax);
            }

            if (literal is not string text)
                throw new UnreachableException();
            return new BoundConstLiteral(double.Parse(negate
                ? "-" + text
                : text, CultureInfo.InvariantCulture), target, syntax);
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

    private TypeSymbol GetNumberLiteralTargetType(NumberLiteralSyntax syntax, TypeSymbol? expectedType)
    {
        return syntax.Token.Suffix switch
        {
            NumberLiteralSuffix.I32 => Base.I32,
            NumberLiteralSuffix.I64 => Base.I64,
            NumberLiteralSuffix.F32 => Base.F32,
            NumberLiteralSuffix.F64 => Base.F64,
            NumberLiteralSuffix.U8 => Base.U8,

            NumberLiteralSuffix.None => syntax.Token.HasDecimalPoint
                ? expectedType is not null && Base.IsFloatType(expectedType) 
                    ? expectedType 
                    : Base.DefaultFloatType
                : expectedType is not null && (Base.IsIntegerType(expectedType) || Base.IsFloatType(expectedType))
                    ? expectedType
                    : Base.DefaultIntType,
        };
    }


    private BoundValue BindNumberLiteral(NumberLiteralSyntax syntax, TypeSymbol? expectedType) 
        => CompleteNumberLiteral(ParseNumberLiteral(syntax), 
            negate: false,
            GetNumberLiteralTargetType(syntax, expectedType), 
            syntax);


    private BoundValue BindString(StringExprSyntax syntax)
    {
        var parts = syntax.Parts.Select(BindStringPart).ToImmutableArray();

        if (parts.Length == 0)
            return BindStringConst("", syntax);
        if (parts.Length == 1)
        {
            sideEffects.ResolveBoundNode(parts[0], syntax);
            return parts[0];
        }

        if (parts.OfType<BoundError>().Any() || Base.StringInfo is null)
            return new BoundError(ErrorType, syntax);

        var currentBound = parts[0];
        for (var i = 1; i < parts.Length; i++)
        {
            currentBound = new BoundCall(Base.StringInfo.Concat,
                receiver: new BoundArgument(currentBound, Base.StringInfo.Concat.SelfParameter, isMut: false, null),
                arguments: [new BoundArgument(parts[i], Base.StringInfo.Concat.Parameters[0], isMut: false, null)],
                syntax);
        }

        return currentBound;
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

        var boundExpr = BindValue(syntax.Expr, expectedType: String, ValueUsage.Borrow);

        if (IsAssignableTo(boundExpr.Type, String))
            return boundExpr;

        var toString = FindMethod(boundExpr, Names.ToStringMethod, arity: 0);
        if (toString is null || toString.ReturnType != String)
            return BindError(syntax, new Diagnostic.CannotConvertToString(boundExpr));

        return new BoundCall(toString,
            receiver: new BoundArgument(boundExpr, toString.SelfParameter, isMut: false, null),
            [], syntax);
    }

    private BoundValue BindStringConst(string text, SyntaxNode syntax)
    {
        if (Base.StringInfo is not { } stringInfo)
            return new BoundError(ErrorType, syntax);

        return new BoundConstLiteral(stringInfo.MakeConst(text), stringInfo.Type, syntax);
    }

    #endregion

    #region Operators and Assignment

    private BoundNode BindUnary(UnaryExprSyntax syntax, LookupOptions lookupOptions, TypeSymbol? expectedType)
    {
        if (syntax.Operator.Kind is TokenKind.Ampersand)
            return BindReference(syntax, expectedType, lookupOptions);
        
        // Special case "-10" to go into number literal binding directly,
        // because "2147483648" is too big, but "-2147483648" isn't.
        if (syntax.Operator.Kind is TokenKind.Minus &&
            syntax.Operand is NumberLiteralSyntax numberOperand)
        {
            var boundLiteral = CompleteNumberLiteral(ParseNumberLiteral(numberOperand),
                negate: true,
                GetNumberLiteralTargetType(numberOperand, expectedType), 
                syntax);
            sideEffects.ResolveBoundNode(boundLiteral, numberOperand);
            return boundLiteral;
        }

        var left = BindValue(syntax.Operand, expectedType: null, ValueUsage.Borrow);

        var opName = syntax.Operator.Text.ToString();
        if (FindMethod(left, opName, arity: 0) is not { } op)
        {
            if (left.Type is ErrorTypeSymbol)
                return new BoundError(ErrorType, syntax);

            return BindError(syntax, new Diagnostic.UndefinedOperator(syntax.Operator, opName, [left.Type]));
        }

        Debug.Assert(op.Arity == 0);
        return new BoundCall(op,
            receiver: new BoundArgument(left, op.SelfParameter, isMut: false, syntax: null),
            arguments: [],
            syntax);
    }

    private BoundNode BindReference(UnaryExprSyntax syntax, TypeSymbol? implicitBase, LookupOptions lookupOptions)
    {
        var derefImplicitBase = (implicitBase as RefTypeSymbol)?.Inner;
        var bound = BindExprWithImplicitBase(syntax.Operand, derefImplicitBase, ValueUsage.Own, lookupOptions);

        if (bound is BoundUnappliedVariant unappliedVariant)
            return BindError(syntax, new Diagnostic.MissingPayload(unappliedVariant.Variant, bound.Syntax!));
        if (bound is BoundUnspecializedType unspecializedType)
            return BindError(syntax, new Diagnostic.MissingTypeArguments(unspecializedType.Type, bound.Syntax!));
        
        if (bound is BoundStructInit structInit)
            return new BoundStructInitRef(structInit, syntax);
        if (bound is BoundType type) 
            return new BoundRefType(new RefTypeSymbol(type.Type), type, syntax);
        if (bound is BoundVariant variant)
            return new BoundVariantRef(variant, syntax);

        if (bound is BoundValue { PlaceKind: PlaceKind.MutPlace } value)
        {
            // If we take a reference, we must ensure that the value lives on the heap.
            // Lowering boxes every local which gets referenced and references are already
            // ensure to live on the heap. Otherwise (i.e. self, mut parameters, mut returns)
            // must be rejected.
            if (value.PlaceRoot is BoundDeref or BoundLocal { Local: VariableSymbol } ||
                value.PlacePath.Any(p => p.Type is RefTypeSymbol))
            {
                return new BoundPlaceRef(value, syntax);
            }

            // Fall through to error path.
        }


        if (bound is not BoundError)
            sideEffects.ReportError(new Diagnostic.CannotTakeReference(bound));
        return new BoundError(ErrorType, syntax);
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

            _ => BindBinaryDeclaredOperator(syntax),
        };
    }

    private BoundValue BindBinaryDeclaredOperator(BinaryExprSyntax syntax)
    {
        // The right side must be bound with correct expected type.
        
        var left = BindValue(syntax.Left, expectedType: null, ValueUsage.Borrow);

        var opName = syntax.Operator.Text.ToString();
        if (FindMethod(left, opName, arity: 1) is not { } op)
        {
            // Bind the right value for good error messages
            return Error(BindValue(syntax.Right, expectedType: null, ValueUsage.Borrow));
        }
        
        Debug.Assert(op.Arity == 1);
        var right = BindValue(syntax.Right, expectedType: op.Parameters[0].Type, ValueUsage.Borrow);

        if (!IsAssignableTo(right.Type, op.Parameters[0].Type))
            return Error(right);

        return new BoundCall(op,
            receiver: new BoundArgument(left, op.SelfParameter, isMut: false, syntax: null),
            arguments: [new BoundArgument(right, op.Parameters[0], isMut: false, syntax: null)],
            syntax);
        
        BoundValue Error(BoundValue boundRight)
        {
            if (left.Type is ErrorTypeSymbol || boundRight.Type is ErrorTypeSymbol)
                return new BoundError(ErrorType, syntax);

            return BindError(syntax,
                new Diagnostic.UndefinedOperator(syntax.Operator, opName, [left.Type, boundRight.Type]));
        }
    }

    private BoundValue BindLogicOperator(BinaryExprSyntax syntax)
    {
        Debug.Assert(syntax.Operator.Kind is TokenKind.DoubleAmpersand or TokenKind.DoubleVerticalBar);

        var left = BindValue(syntax.Left, expectedType: Bool, ValueUsage.Borrow);
        var right = BindValue(syntax.Right, expectedType: Bool, ValueUsage.Borrow);
        
        // Type-check against bool
        if (!CheckType(left, Bool))
            left = new BoundError(ErrorType, syntax);
        if (!CheckType(right, Bool))
            right = new BoundError(ErrorType, syntax);

        if (syntax.Operator.Kind is TokenKind.DoubleAmpersand)
            return new BoundLogicAnd(left, right, Bool, syntax);
        if (syntax.Operator.Kind is TokenKind.DoubleVerticalBar)
            return new BoundLogicOr(left, right, Bool, syntax);

        throw new UnreachableException();
    }

    private BoundValue BindAssign(BinaryExprSyntax syntax)
    {
        Debug.Assert(syntax.Operator.Kind is TokenKind.Equal);

        var target = BindValue(syntax.Left, expectedType: null, ValueUsage.Assign);
        var value = BindValue(syntax.Right, expectedType: target.Type, ValueUsage.Own);

        if (target is BoundError)
            return new BoundError(ErrorType, syntax);
        if (value.Type is ErrorTypeSymbol)
            return new BoundAssign(target, value, ErrorType, syntax);

        var type = CheckType(value, target.Type) ? Unit : ErrorType;
        return new BoundAssign(target, value, type, syntax);
    }

    private BoundValue BindCompoundAssign(BinaryExprSyntax syntax)
    {
        var target = BindValue(syntax.Left, expectedType: null, ValueUsage.Assign | ValueUsage.Borrow);

        Debug.Assert(syntax.Operator.Text.Length >= 2 && syntax.Operator.Text[^1] is '=');
        var opName = syntax.Operator.Text[..^1].ToString();
        if (FindMethod(target, opName, arity: 1) is not { } op)
        {
            // Bind the right value for good error messages
            return Error(BindValue(syntax.Right, expectedType: null, ValueUsage.Borrow));
        }

        Debug.Assert(op.Arity == 1);
        var right = BindValue(syntax.Right, expectedType: op.Parameters[0].Type, ValueUsage.Borrow);
        
        if (!IsAssignableTo(right.Type, op.Parameters[0].Type))
            return Error(right);
        
        if (!IsAssignableTo(op.ReturnType, target.Type))
            return BindError(syntax, new Diagnostic.CompoundAssignTypeMismatch(target.Type, op, syntax.Operator));

        return new BoundCompoundAssign(target, right, op, Unit, syntax);

        BoundValue Error(BoundValue boundRight)
        {
            if (target.Type is ErrorTypeSymbol || boundRight.Type is ErrorTypeSymbol)
                return new BoundError(ErrorType, syntax);

            return BindError(syntax,
                new Diagnostic.UndefinedOperator(syntax.Operator, opName, [target.Type, boundRight.Type]));
        }
    }

    private BoundValue BindRange(BinaryExprSyntax syntax)
    {
        var left = BindValue(syntax.Left, expectedType: Base.I32, ValueUsage.Own);
        var right = BindValue(syntax.Right, expectedType: Base.I32, ValueUsage.Own);
        if (!CheckType(left, I32) | !CheckType(right, I32))
            return new BoundError(ErrorType, syntax);

        if (Base.RangeInfo is not { } range)
            return new BoundError(ErrorType, syntax);

        return new BoundStructInit(range.Type, range.StartAndEndInit, [
            new BoundArgument(left, range.StartAndEndInit.Parameters[0], false, null),
            new BoundArgument(right, range.StartAndEndInit.Parameters[1], false, null),
        ], syntax);
    }

    #endregion

    #region Blocks, Control Flow

    public BoundBlock BindBlock(SyntaxNode syntax)
    {
        var stmts = syntax.Children.OfType<StmtSyntax>()
            .Select(BindStmt)
            .ToImmutableArray();
        
        return new BoundBlock(stmts, Unit, syntax);
    }

    private BoundValue BindCondition(ExprSyntax syntax)
    {
        var condition = BindValue(syntax, expectedType: Bool, ValueUsage.Borrow);
        if (!CheckType(condition, Bool))
            condition = new BoundError(ErrorType, syntax);

        return condition;
    }

    private BoundValue BindIf(IfExprSyntax syntax, TypeSymbol? expectedType, ValueUsage usage)
    {
        // If evaluates into a temp, so that temp wants to own each branch.
        usage = usage is ValueUsage.None ? ValueUsage.None : ValueUsage.Own;
        
        var condition = BindCondition(syntax.Condition);
        var body = BindValue(syntax.Body, expectedType, usage);
        var @else = syntax.ElseBody is { }
            ? BindValue(syntax.ElseBody, expectedType, usage)
            : null;

        if (usage is ValueUsage.None)
        {
            // The ifs value will be discarded. Branches are not type-checked
            // against each other and it returns unit.
            body = new BoundBlock([body], Unit);
            @else = new BoundBlock(@else is not null ? [@else] : [], Unit);
            return new BoundIf(condition, body, @else, Unit, syntax);
        }

        // Allow missing else, if the then branch has type Unit or Never.
        @else ??= body.Type == Unit || body.Type == NeverType
            ? new BoundBlock([], Unit) 
            : BindError(syntax, new Diagnostic.MissingElse(syntax));
        
        var type = TryFindCommonType(body.Type, @else.Type);
        if (type is null)
        {
            sideEffects.ReportError(new Diagnostic.IncompatibleBranches(body, @else));
            type = ErrorType;
        }

        return new BoundIf(condition, body, @else, type, syntax);
    }

    private BoundValue BindSwitch(SwitchExprSyntax syntax, TypeSymbol? expectedType, ValueUsage usage)
    {
        // Switch evaluates into a temp, so that temp wants to own each branch.
        usage = usage is ValueUsage.None ? ValueUsage.None : ValueUsage.Own;
        
        var subject = BindValue(syntax.Subject, expectedType: null, ValueUsage.Borrow);
        var arms = syntax.Arms
            .Select(arm => BindSwitchArm(arm, subject, expectedType: expectedType, usage))
            .ToImmutableArray();

        var type = arms.Length > 0
            ? TryFindCommonType([.. arms.Select(a => a.Value.Type)])
            : NeverType;    // A switch without arms (that is valid) will never produce a value
        if (type is null)
        {
            // Only report arms that are not error and not never, because those are never at fault.
            sideEffects.ReportError(new Diagnostic.IncompatibleArms([
                .. arms.Select(a => a.Value).Where(a => a.Type is not ErrorTypeSymbol && a.Type != NeverType)
            ]));
            type = ErrorType; 
        }
        
        if (!CheckSwitchCoverage(subject.Type, [.. arms.Select(a => a.Label)], syntax) ||
            arms.Any(a => a.Value.Type is ErrorTypeSymbol || a.Label.Pattern is BoundErrorPattern))
        {
            return new BoundError(ErrorType, syntax);
        }
        
        return new BoundSwitch(subject, arms, type, syntax);
    }

    private BoundSwitchArmLabel BindSwitchArmLabel(SwitchArmLabelSyntax syntax, BoundValue subject)
    {
        var pattern = syntax switch
        {
            SwitchArmPatternLabelSyntax patternLabel => BindPattern(patternLabel.Pattern, subject.Type, subject),
            SwitchArmElseLabelSyntax => null,
        };
        return new BoundSwitchArmLabel(pattern, syntax);
    }

    private BoundSwitchArm BindSwitchArm(SwitchArmSyntax syntax, BoundValue subject, TypeSymbol? expectedType, ValueUsage usage)
    {
        var label = BindSwitchArmLabel(syntax.Label, subject);
        var value = BindValue(syntax.Body, expectedType, usage);
        
        if (usage is ValueUsage.None)
            value = new BoundBlock([value], Unit);
        
        return new BoundSwitchArm(label, value, syntax);
    }

    /// <summary>
    /// <c>true</c>, if the switch is exhaustive. <c>false</c>, otherwise. Also reports
    /// unreachable arms.
    /// </summary>
    private bool CheckSwitchCoverage(TypeSymbol subjectType, ImmutableArray<BoundSwitchArmLabel> labels, SwitchExprSyntax syntax)
    {
        if (subjectType is ErrorTypeSymbol || subjectType == NeverType || labels.Any(l => l.Pattern is BoundErrorPattern))
            return true;

        if (subjectType is not NamedTypeSymbol { Definition: EnumDefinition })
        {
            sideEffects.ReportError(new Diagnostic.UnsupportedFeature(syntax.Subject, "Switch for non-enums not supported."));
            return false;
        }

        var allVariants = subjectType.DeclaredMembers.OfType<VariantSymbol>().ToHashSet();
        var seenVariants = new HashSet<VariantSymbol>();
        foreach (var label in labels)
        {
            _ = label.Pattern switch
            {
                BoundVariantPattern variantPattern => CheckVariantPattern(variantPattern),
                null => CheckElse(label),
                
                // A let binds everything and thus acts like an else arm
                BoundLetPattern => CheckElse(label),
                
                BoundErrorPattern => throw new UnreachableException(),
            };
        }

        var missing = allVariants.Except(seenVariants).ToImmutableArray();
        if (missing.Length > 0)
        {
            sideEffects.ReportError(new Diagnostic.NonExhaustiveSwitch(syntax, missing));
            return false;
        }

        return true;

        Void CheckVariantPattern(BoundVariantPattern pattern)
        {
            // Nested patterns that could match negatively don't contribute to
            // coverage check (yet).
            if (pattern.PayloadPattern?.IsIrrefutable == false)
                return new Void();
            
            var variant = pattern.Variant;
            if (!seenVariants.Add(variant) && pattern.PayloadPattern is not BoundErrorPattern)
                sideEffects.ReportError(new Diagnostic.UnreachableArm(pattern.Syntax!));
            return new Void();
        }

        Void CheckElse(BoundSwitchArmLabel label)
        {
            var anyAdded = false;
            foreach (var variant in allVariants)
                anyAdded |= seenVariants.Add(variant);
            
            if (!anyAdded)
                sideEffects.ReportError(new Diagnostic.UnreachableArm(label.Syntax));
            return new Void();
        }
    }
    
    
    private BoundValue BindBreakOrContinue(ExprSyntax syntax)
    {
        Debug.Assert(syntax is BreakExprSyntax or ContinueExprSyntax);

        if (!Scope(syntax).IsInsideLoop)
            return BindError(syntax, new Diagnostic.BreakOrContinueOutsideLoop(syntax));

        return syntax is BreakExprSyntax
            ? new BoundBreak(NeverType, syntax)
            : new BoundContinue(NeverType, syntax);
    }

    private BoundValue BindReturn(ReturnExprSyntax syntax)
    {
        if (Scope(syntax).OwnerAsFun is not FunSymbol fun)
        {
            // Still bind the return value, so that everything gets a bound node.
            if (syntax.Expr is not null)
                BindValue(syntax.Expr, expectedType: null, ValueUsage.Own);
            sideEffects.ReportError(new Diagnostic.ReturnOutsideFun(syntax));
            return new BoundError(ErrorType, syntax);
        }

        if (syntax.Expr is null)
        {
            if (fun.ReturnType != Unit)
            {
                sideEffects.ReportError(new Diagnostic.MissingReturnValue(fun, syntax));
                return new BoundReturn(new BoundError(ErrorType), false, NeverType, syntax);
            }

            return new BoundReturn(null, false, NeverType, syntax);
        }

        var value = BindValue(syntax.Expr, expectedType: fun.ReturnType, syntax.MutKw is { } ? ValueUsage.ReturnAsMut : ValueUsage.Own);
        if (!CheckReturnValue(fun, value, syntax.MutKw))
            value = new BoundError(ErrorType, syntax);
        return new BoundReturn(value, syntax.MutKw is not null, NeverType, syntax);
    }

    private bool CheckReturnValue(FunSymbol fun, BoundValue value, Token? mutKw)
    {
        if (mutKw is not null && !fun.IsReturnMut)
        {
            sideEffects.ReportError(new Diagnostic.UnexpectedMutReturn(mutKw, fun));
            return false;
        }

        if (value is BoundError)
            return false;

        if (mutKw is null && fun.IsReturnMut)
        {
            sideEffects.ReportError(new Diagnostic.MissingMutReturn(value.Syntax!, fun));
            return false;
        }

        return CheckType(value, fun.ReturnType);
    }
    
    #endregion

    #region Names, Member access and Subscript

    private void ResolveProbe(IEnumerable<Symbol> visible, BoundNode? left, LookupOptions lookupOptions,
        ExprSyntax probeSyntax)
    {
        // We need to filter all symbols that would not make it through binding
        // and filter as well as possible.

        var symbols = ImmutableArray.CreateBuilder<Symbol>();
        var binder = new Binder(compilation, new BinderSideEffects());
        foreach (var symbol in visible)
        {
            if (!SyntaxFacts.IsIdentifierOrMagicIdentifier(symbol.Name))
                continue;
            if (GetViability(symbol, lookupOptions) < LookupViability.Viable)
                continue;

            var lookupResult = new LookupResult(LookupOptions.Any);
            lookupResult.MergeSingle(symbol, LookupViability.Viable);

            var bound = binder.BindLookupResult(lookupResult, left, probeSyntax);
            if (bound is BoundError)
                continue;

            if (bound is IBoundSymbol symbolRef)
                symbols.Add(symbolRef.Symbol);
            else if (bound is BoundFunGroup funGroup)
            {
                Debug.Assert(funGroup.Candidates.Length == 1);
                if (funGroup.Candidates[0].Role is FunRole.None or FunRole.Magic &&
                    binder.BindFunReceiver(funGroup.Candidates[0], funGroup.Receiver, funGroup.Syntax!) is not
                        BoundError)
                {
                    symbols.Add(funGroup.Candidates[0]);
                }
            }
        }

        sideEffects.ResolveProbe(symbols.DrainToImmutable());
    }

    /// <summary>
    ///     Binds the result of looking up a plain name or a member. <paramref name="syntax" />
    ///     is the entire reference, so the name ref or the member access.
    /// </summary>
    private BoundNode BindLookupResult(LookupResult result, BoundNode? left, ExprSyntax syntax)
    {
        if (result.Viability is LookupViability.NotFound)
        {
            sideEffects.ReportError(left is null
                ? new Diagnostic.UndefinedName(syntax)
                : new Diagnostic.UndefinedMember(left, syntax));
            return new BoundLookupError([.. result.Symbols], ErrorType, syntax);
        }

        if (result.Viability is LookupViability.WrongKind)
        {
            sideEffects.ReportError(result.Options switch
            {
                LookupOptions.OnlyCallable => new Diagnostic.CannotCall(syntax),
                LookupOptions.OnlyType => new Diagnostic.NotAType(result.Symbols, syntax),
                LookupOptions.OnlyNamespace => new Diagnostic.NotANamespace(result.Symbols, syntax),
                LookupOptions.OnlyTypeOrNamespace => new Diagnostic.NotATypeOrNamespace(result.Symbols, syntax),
                LookupOptions.OnlyVariant => new Diagnostic.NotAVariant(result.Symbols, syntax),
                LookupOptions.Any => throw new UnreachableException(),
            });
            return new BoundLookupError([.. result.Symbols], ErrorType, syntax);
        }

        Debug.Assert(result.Symbols.Length >= 1);

        if (result.Symbols.All(s => s is FunSymbol))
            return new BoundFunGroup([.. result.Symbols.Cast<FunSymbol>()], left, syntax);

        if (result.Symbols.Length > 1)
        {
            sideEffects.ReportError(new Diagnostic.AmbiguousReference(result, syntax));
            return new BoundLookupError([.. result.Symbols], ErrorType, syntax);
        }

        var symbol = result.Symbols[0];

        var receiver = left is not null ? ReplaceBoundValueOrTypeRef(left, symbol) : null;
        var boundSymbol = symbol switch
        {
            NamespaceSymbol @namespace => new BoundNamespace(@namespace, syntax),
            TypeSymbol type => type.TypeParameters.Length > 0
                ? new BoundUnspecializedType(type, syntax)
                : new BoundType(type, [], syntax),

            LocalSymbol local => new BoundLocal(local, syntax),
            FieldSymbol field => BindFieldAccess(field, receiver, syntax),
            ConstSymbol constSymbol => BindConstAccess(constSymbol, receiver, syntax),
            VariantSymbol variant => BindVariant(variant, receiver, syntax),
            FunSymbol => throw new UnreachableException("Handled above"),
        };

        return boundSymbol;
    }

    

    private BoundNode BindNameRef(NameRefSyntax syntax, LookupOptions lookupOptions)
    {
        if (syntax.Token.IsMissing)
            return new BoundLookupError([], ErrorType, syntax);

        if (syntax.Token == compilation.Probe)
        {
            // The probed symbol will for sure return nothing useful.
            ResolveProbe(LookupVisibleSymbols(at: syntax, lookupOptions), null, lookupOptions, syntax);
            return new BoundError(ErrorType, syntax);
        }

        LookupResult lookupResult;
        if (syntax.Token.Kind is TokenKind.MagicIdentifier)
        {
            var magic = Base.MagicFuns.FirstOrDefault(f => f.IsVisibleFrom(compilation) && f.Name ==
                syntax.Token.Text.ToString());

            lookupResult = new LookupResult(lookupOptions);
            if (magic is { })
                lookupResult.MergeSingle(magic, GetViability(magic, lookupOptions));
        }
        else
            lookupResult = LookupName(syntax.Token, lookupOptions);
        
        return BindLookupResult(lookupResult, null, syntax);
    }


    private BoundNode BindMemberAccess(MemberAccessExprSyntax syntax, TypeSymbol? implicitBase, ValueUsage valueUsage, LookupOptions options)
    {
        // Pass the lookup options on so only valid things can come out. Mainly, this
        // is to prevent nasty cycles where values get on the left side of a member
        // access in type position. Like in `const A: A.Something`.
        var left = BindMemberAccessLeftSide(syntax.Left, implicitBase, valueUsage, options switch
        {
            LookupOptions.Any or LookupOptions.OnlyCallable => LookupOptions.Any,

            LookupOptions.OnlyType or LookupOptions.OnlyTypeOrNamespace
                => LookupOptions.OnlyTypeOrNamespace,

            LookupOptions.OnlyNamespace => LookupOptions.OnlyNamespace,
            LookupOptions.OnlyVariant => LookupOptions.OnlyType,
        });
        if (left is BoundError)
            return new BoundLookupError([], ErrorType, syntax);
        if (left is BoundFunGroup funGroup)
        {
            sideEffects.ReportError(new Diagnostic.FunHasNoMembers(funGroup, syntax));
            return new BoundLookupError([], ErrorType, syntax);
        }
        
        // Insert implicit deref if possible
        if (left is BoundValue { Type: RefTypeSymbol } refValue)
            left = new BoundDeref(refValue);
        
        Symbol lookupOn = left switch
        {
            BoundType typeRef => typeRef.Type,
            BoundNamespace namespaceRef => namespaceRef.Namespace,
            BoundValue value => value.Type,
            _ => throw new UnreachableException(),
        };
        if (lookupOn is ErrorTypeSymbol)
            return new BoundLookupError([], ErrorType, syntax);

        if (syntax.Member.Token == compilation.Probe)
        {
            ResolveProbe(lookupOn.MembersVisibleFrom(compilation), left, LookupOptions.Any, syntax);
            return new BoundError(ErrorType, syntax);
        }

        var memberName = syntax.Member.Text.ToString();
        if (memberName is "")
            return new BoundLookupError([], ErrorType, syntax);

        var lookupResult = LookupMembers(lookupOn, memberName, options);

        return BindLookupResult(lookupResult, left, syntax);
    }

    private BoundNode BindMemberAccessLeftSide(ExprSyntax syntax, TypeSymbol? implicitBase, ValueUsage valueUsage, LookupOptions lookupOptions)
    {
        var left = BindExprWithImplicitBase(syntax, implicitBase, valueUsage, lookupOptions);

        return left switch
        {
            // Fun groups make no sense, but the caller must provide its own error,
            // since that error will be on the right side rather than the left side.
            BoundValue or BoundType or BoundNamespace or BoundFunGroup 
                => left,

            BoundUnspecializedType unspecializedTypeRef
                => BindError(syntax, new Diagnostic.MissingTypeArguments(unspecializedTypeRef.Type, syntax)),
            BoundUnappliedVariant unappliedVariant
                => BindError(syntax, new Diagnostic.MissingPayload(unappliedVariant.Variant, syntax)),

            BoundStmt => throw new UnreachableException("Stmt can never be the left side of member access."),
            BoundPattern => throw new UnreachableException("Pattern can never be the left side of member access."),
        };
    }

    private BoundNode BindImplicitMemberAccess(ImplicitMemberAccessExprSyntax syntax, TypeSymbol? implicitBase, LookupOptions options)
    {
        var memberName = syntax.Member.Text.ToString();
        if (memberName is "")
            return new BoundLookupError([], ErrorType, syntax);
        
        if (implicitBase is null)
        {
            sideEffects.ReportError(new Diagnostic.CannotInferMemberBase(syntax));
            return new BoundLookupError([], ErrorType, syntax);
        }

        if (implicitBase is ErrorTypeSymbol)
            return new BoundLookupError([], ErrorType, syntax);

        var boundLeft = BoundType.WithoutSyntax(implicitBase);
        
        if (syntax.Member.Token == compilation.Probe)
        {
            ResolveProbe(implicitBase.MembersVisibleFrom(compilation), boundLeft, LookupOptions.Any, syntax);
            return new BoundError(ErrorType, syntax);
        }
        
        var lookupResult = LookupMembers(implicitBase, memberName, options);
        return BindLookupResult(lookupResult, boundLeft, syntax);
    }

    private BoundNode BindDeref(DerefExprSyntax syntax, TypeSymbol? implicitBase)
    {
        var left = BindMemberAccessLeftSide(syntax.Left, implicitBase, ValueUsage.Borrow, LookupOptions.Any);
        if (left is BoundError) 
            return new BoundError(ErrorType, syntax);
        
        if (left is not BoundValue { Type: RefTypeSymbol } value)
            return BindError(syntax, new Diagnostic.CannotDeref(left, syntax));

        return new BoundDeref(value, syntax);
    }
    
    private BoundNode ReplaceBoundValueOrTypeRef(BoundNode node, Symbol? resolvedSymbol)
    {
        if (node is not BoundValueOrType valueOrType)
            return node;

        BoundNode replaced = resolvedSymbol switch
        {
            // Fields are instance members.
            // Variables should not be here, but for resilience, return as value anyway.
            FieldSymbol or VariableSymbol => valueOrType.AsValue,

            // Funs can be static or instance members.
            FunSymbol fun => fun.IsStatic ? valueOrType.AsType : valueOrType.AsValue,

            // Types/Namespaces/Consts are always accessed through the type.
            TypeSymbol or NamespaceSymbol or ConstSymbol => valueOrType.AsType,

            // No symbol access through it means it's a value
            _ => valueOrType.AsValue,
        };

        sideEffects.ResolveBoundNode(replaced);
        return replaced;
    }

    private BoundNode BindFieldAccess(FieldSymbol field, BoundNode? receiver, ExprSyntax syntax)
    {
        var nameSyntax = syntax as NameRefSyntax ?? 
                         (syntax as MemberAccessExprSyntax)?.Member ??
                         (syntax as ImplicitMemberAccessExprSyntax)?.Member ??
                         throw new UnreachableException();

        // A field name could still be interpreted as a type ref if
        // the field is named after its type.
        BoundType? asTypeRef = null;
        if (nameSyntax.Text.SequenceEqual(field.Type.Name))
        {
            // Try to bind it as type as well.
            var typeLookup = LookupName(nameSyntax, LookupOptions.OnlyType);
            if (typeLookup.SingleViable is TypeSymbol { TypeParameters.Length: 0 } type)
                asTypeRef = new BoundType(type, [], syntax);
        }

        if (receiver is null)
        {
            // Field was bound as a plain name.
            // It can be interpreted as type (if possible) or with an implicit self.
            var scope = Scope(syntax);
            if (scope.OwnerAsFun?.SelfParameter is not { } self)
            {
                if (asTypeRef is null)
                {
                    sideEffects.ReportError(new Diagnostic.InstanceMemberInStaticContext(field, scope.Owner, syntax));
                    return new BoundLookupError([field], ErrorType, syntax);
                }

                return asTypeRef;
            }

            if (!Equals(self.Type, field.OwningType))
            {
                if (asTypeRef is null)
                {
                    sideEffects.ReportError(
                        new Diagnostic.MemberOfEnclosingType(field, self.Type, syntax));
                    return new BoundLookupError([field], ErrorType, syntax);
                }

                return asTypeRef;
            }

            receiver = new BoundLocal(self);
        }

        if (receiver is not BoundValue valueReceiver)
        {
            sideEffects.ReportError(new Diagnostic.InstanceMemberThroughType(field, syntax));
            return new BoundLookupError([field], ErrorType, syntax);
        }

        var asField = new BoundField(valueReceiver, field, syntax);
        return asTypeRef is not null ? new BoundValueOrType(asField, asTypeRef) : asField;
    }

    private BoundNode BindConstAccess(ConstSymbol constSymbol, BoundNode? receiver, ExprSyntax syntax)
    {
        if (receiver is BoundValue)
        {
            sideEffects.ReportError(new Diagnostic.StaticMemberThroughInstance(constSymbol, syntax));
            return new BoundLookupError([constSymbol], ErrorType, syntax);
        }

        return new BoundConstAccess(constSymbol, syntax);
    }

    private BoundNode BindVariant(VariantSymbol variant, BoundNode? receiver, ExprSyntax syntax)
    {
        if (receiver is BoundValue)
        {
            sideEffects.ReportError(new Diagnostic.StaticMemberThroughInstance(variant, syntax));
            return new BoundLookupError([variant], ErrorType, syntax);
        }

        return variant.HasPayload
            ? new BoundUnappliedVariant(variant, syntax)
            : new BoundVariant(variant, new BoundConstLiteral(UnitConst, Unit), syntax);
    }

    private BoundNode BindSubscript(SubscriptExprSyntax syntax, ValueUsage valueUsage, LookupOptions lookupOptions)
    {
        var left = BindExpr(syntax.Left, lookupOptions, valueUsage);
        var typeArgs = syntax.ArgList.Arguments
            .Select(arg => BindType(arg, TypeUsage.Local))
            .ToImmutableArray();

        if (left is BoundError)
            return new BoundError(ErrorType, syntax);

        switch (left)
        {
            case BoundFunGroup { HasTypeArguments: false } funGroup:
                return funGroup.WithTypeArguments(typeArgs, syntax);

            case BoundUnspecializedType unspecializedTypeRef:
            {
                if (typeArgs.Any(a => a.Type is ErrorTypeSymbol))
                {
                    return new BoundLookupError([unspecializedTypeRef.Type],
                        ErrorType, syntax);
                }

                if (unspecializedTypeRef.Type.TypeParameters.Length != typeArgs.Length)
                {
                    sideEffects.ReportError(new Diagnostic.WrongTypeArgumentCount(
                        unspecializedTypeRef.Type, typeArgs.Length, syntax));
                    return new BoundLookupError([unspecializedTypeRef.Type],
                        ErrorType, syntax);
                }

                var specializedType = unspecializedTypeRef.Type.Specialize([.. typeArgs.Select(a => a.Type)]);
                return new BoundType(specializedType, typeArgs, syntax);
            }

            case BoundType { Type.TypeParameters.Length: 0 } nonGenericTypeRef:
                return BindError(syntax, new Diagnostic.NotGeneric(nonGenericTypeRef.Type, syntax));

            default:
                return BindError(syntax, new Diagnostic.SubscriptNotAllowed(syntax));
        }
    }

    #endregion

    #region Call and Type Initializer

    private BoundValue BindCall(CallExprSyntax syntax, TypeSymbol? implicitBase)
    {
        var callee = BindExprWithImplicitBase(syntax.Callee, implicitBase, ValueUsage.Borrow, LookupOptions.OnlyCallable);

        return callee switch
        {
            BoundFunGroup funGroup => BindFunCall(funGroup, syntax),

            BoundType typeRef => BindStructInit(typeRef, syntax),
            BoundUnspecializedType unspecializedTypeRef => BindStructInit(unspecializedTypeRef, syntax),
            
            BoundUnappliedVariant unappliedVariant => BindVariantInitializer(unappliedVariant, syntax),
            BoundVariant variant => Error(new Diagnostic.UnexpectedPayload(variant.Variant, syntax.ArgList)),
            
            BoundError => Error(null),
            _ => Error(new Diagnostic.CannotCall(callee.Syntax!)),
        };
        
        BoundCallError Error(Diagnostic.Error? error)
        {
            sideEffects.ReportError(error);
            return new BoundCallError([], BindArguments(null, syntax.ArgList), ErrorType, syntax);
        }
    }

    
    private FunSymbol? BindSingleCallCandidate(ImmutableArray<FunSymbol> candidates, CallExprSyntax syntax)
    {
        var argumentCount = syntax.ArgList.Arguments.Count();
        var matchingArity = candidates
            .Where(f => f.Arity == argumentCount)
            .ToImmutableArray();

        if (matchingArity.Length == 0)
        {
            sideEffects.ReportError(new Diagnostic.WrongArgumentCount(candidates, argumentCount, syntax));
            return null;
        }

        if (matchingArity.Length > 1)
        {
            sideEffects.ReportError(new Diagnostic.AmbiguousCall(matchingArity, syntax));
            return null;
        }

        return matchingArity[0];
    }
    
    private ImmutableArray<BoundArgument> BindArguments(FunSymbol? fun, ArgListSyntax syntax)
    {
        var argCount = syntax.Arguments.Count();
        
        Debug.Assert(fun is null || fun.Arity == argCount);
        var firstNamedArgIndex = syntax.Arguments.FindFirstIndex(a => a.Name is not null);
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
                sideEffects.ReportError(new Diagnostic.DuplicateArgumentNames(sameNameGroup));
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
            sideEffects.ReportError(new Diagnostic.PositionalAfterNamedArgument(syntax));
            return null;
        }

        var argName = syntax.Name.Text.ToString();
        var paramIndex = fun.Parameters.FindFirstIndex(p => p.Name == argName);
        if (paramIndex < 0)
        {
            sideEffects.ReportError(new Diagnostic.UndefinedParameter(fun, syntax.Name));
            return null;
        }

        if (paramIndex < firstNamedArgIndex)
        {
            sideEffects.ReportError(new Diagnostic.ParameterAlreadyGiven(syntax.Name));
            return null;
        }

        return fun.Parameters[paramIndex];
    }
    
    private BoundArgument BindArgument(ArgSyntax syntax, ParameterSymbol? parameter)
    {
        var usage = parameter?.Mode switch
        {
            _ when syntax.MutKw is { } => ValueUsage.PassAsMut,
            ParameterMode.Owned => ValueUsage.Own,
            ParameterMode.Mut => ValueUsage.PassAsMut,
            ParameterMode.Borrowed or null => ValueUsage.Borrow,
        };
        
        var value = BindValue(syntax.Expr, expectedType: ArgumentExpectedType(parameter), usage);
        return new BoundArgument(value, parameter, isMut: syntax.MutKw is { }, syntax);
    }

    private static TypeSymbol? ArgumentExpectedType(ParameterSymbol? parameter)
    {
        // The fun might not be specialized, then we are binding the argument to feed
        // type argument inference. So in this case, bind without expected type, when 
        // the parameter names that type argument. Otherwise, implicit member base might
        // use it to produce weird errors, like `Take(.From(1))` in `fun Take[T](...)`.

        if (parameter is null) return null;

        var isFunSpecialized = parameter.Owner.TypeParameters.Length == 0 ||
                               !parameter.Owner.TypeParameters.SequenceEqual(parameter.Owner.TypeArguments);
        if (isFunSpecialized) return parameter.Type;

        return NamesTypeParameter(parameter.Type) ? null : parameter.Type;

        bool NamesTypeParameter(TypeSymbol type)
        {
            if (type is TypeParameterSymbol typeParam && parameter.Owner.TypeParameters.Contains(typeParam))
                return true;

            return type.TypeArguments.Any(NamesTypeParameter);
        }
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
                sideEffects.ReportError(new Diagnostic.ArgumentTypeMismatch(arg, arg.Parameter));
                isValid = false;
            }
        }

        return isValid;
    }
    
    
    private BoundValue BindFunCall(BoundFunGroup callee, CallExprSyntax syntax)
    {
        if (BindSingleCallCandidate(callee.Candidates, syntax) is not { } fun)
            return new BoundCallError(callee.Candidates, BindArguments(null, syntax.ArgList), ErrorType, syntax);

        // --- Bind receiver
        var receiver = BindFunReceiver(fun, callee.Receiver, callee.Syntax!);
        if (receiver is BoundError)
            return new BoundCallError([fun], BindArguments(null, syntax.ArgList), ErrorType, syntax);

        var receiverArgument = receiver is not null
            ? new BoundArgument(receiver, fun.SelfParameter!, fun.SelfParameter!.IsMut, null)
            : null;

        // Specialize if type arguments are given, before arguments are bound, so they get the
        // correct expected types. Inference needs to run after arguments, because it depends
        // on them.

        var needsTypeArgumentInference = false;
        if (callee.TypeArguments.Length > 0)
        {
            if (fun.TypeParameters.Length == 0)
            {
                sideEffects.ReportError(new Diagnostic.NotGeneric(fun, syntax));
                return new BoundCallError([fun], BindArguments(null, syntax.ArgList), ErrorType, syntax);
            }
            if (fun.TypeParameters.Length != callee.TypeArguments.Length)
            {
                sideEffects.ReportError(new Diagnostic.WrongTypeArgumentCount(
                    fun, callee.TypeArguments.Length, syntax));
                return new BoundCallError([fun], BindArguments(null, syntax.ArgList), ErrorType, syntax);
            }

            fun = fun.Specialize([.. callee.TypeArguments.Select(a => a.Type)]);
            var typeMap = TypeMap.For(fun);
            receiverArgument = receiverArgument?.Substitute(typeMap);
        }
        else
            needsTypeArgumentInference = fun.TypeParameters.Length > 0;
        
        // --- Arguments
        // Binder magic might bind arguments differently
        if (fun.Definition is MagicFunDefinition { Magic: BinderMagic binderMagic })
            return BindBinderMagic(fun, binderMagic, syntax);
        
        var arguments = BindArguments(fun, syntax.ArgList);
        
        // --- Specialize and infer type arguments if necessary
        if (needsTypeArgumentInference)
        {
            if (InferTypeArguments(fun, arguments, syntax) is not FunSymbol specializedFun)
                return new BoundCallError([fun], arguments, ErrorType, syntax);
            
            fun = specializedFun;
            var typeMap = TypeMap.For(fun);
            arguments = [.. arguments.Select(a => a.Substitute(typeMap))];
            receiverArgument = receiverArgument?.Substitute(typeMap);
        }

        // --- Type-check arguments
        if (!CheckArguments(arguments))
            return new BoundCallError([fun], arguments, ErrorType, syntax);
            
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
        var scope = Scope(calleeSyntax);
        var valueReceiver = !fun.IsStatic && receiverNode is null &&
                            scope.OwnerAsFun?.SelfParameter is { } self
            ? new BoundLocal(self)
            : receiverNode as BoundValue;

        if (valueReceiver is null != fun.IsStatic)
        {
            // Switch on the original receiver node to get more
            // specific errors.
            sideEffects.ReportError(receiverNode switch
            {
                null => new Diagnostic.InstanceMemberInStaticContext(
                    fun,
                    scope.Owner,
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
            sideEffects.ReportError(new Diagnostic.MemberOfEnclosingType(fun, scope.InstanceType!, calleeSyntax));
            return new BoundError(ErrorType);
        }

        if (fun.SelfParameter.IsMut && valueReceiver.PlaceKind is not PlaceKind.MutPlace)
        {
            sideEffects.ReportError(new Diagnostic.CannotMutateReceiver(valueReceiver, fun, calleeSyntax));
            return new BoundError(ErrorType);
        }

        return valueReceiver;
    }


    private union BoundMaybeUnspecializedTypeRef(BoundType, BoundUnspecializedType)
    {
        public TypeSymbol Type => this switch
        {
            BoundType typeRef => typeRef.Type,
            BoundUnspecializedType unsp => unsp.Type,
        };
    }

    private BoundValue BindStructInit(BoundMaybeUnspecializedTypeRef typeRef, CallExprSyntax syntax)
    {
        var type = typeRef.Type;
        var initializers = type.MembersVisibleFrom(compilation).OfType<FunSymbol>()
            .Where(f => f.Role is FunRole.Init).ToImmutableArray();
        if (initializers.Length == 0 || type is not NamedTypeSymbol { Definition: StructDefinition })
        {
            sideEffects.ReportError(new Diagnostic.CannotInitialize(type, syntax));
            return new BoundCallError([], BindArguments(null, syntax.ArgList), ErrorType, syntax);
        }

        if (BindSingleCallCandidate(initializers, syntax) is not { } init)
            return new BoundCallError(initializers, BindArguments(null, syntax.ArgList), ErrorType, syntax);

        var arguments = BindArguments(init, syntax.ArgList);
            
        // --- Specialize and infer type arguments if necessary
        if (typeRef is BoundUnspecializedType)
        {
            if (InferTypeArguments(type, arguments, syntax) is not TypeSymbol specializedType)
                return new BoundCallError([init], arguments, ErrorType, syntax);
            
            type = specializedType;
            var typeMap = TypeMap.For(type);
            init = init.Substitute(typeMap);
            arguments = [.. arguments.Select(a => a.Substitute(typeMap))];
            Debug.Assert(arguments.All(a => a.Parameter is null || a.Parameter.Owner == init));
        }
        
        // --- Type-check arguments
        if (!CheckArguments(arguments))
            return new BoundCallError([init], arguments, ErrorType, syntax);
        
        return new BoundStructInit(type, init, arguments, syntax);
    }
    
    private GenericSymbol? InferTypeArguments(
        GenericSymbol unspecialized,
        ImmutableArray<BoundArgument> arguments,
        CallExprSyntax syntax)
    {
        // Don't infer from arguments that have not matched to a parameter.
        var hints = arguments.SelectMany(a => a.Parameter is not null
            ? CollectTypeArgumentHints(a.Parameter.Type, a.Type)
            : []);

        var hintsByParam = new Dictionary<TypeParameterSymbol, TypeSymbol>();
        foreach (var hint in hints)
        {
            if (!unspecialized.TypeParameters.Contains(hint.Param))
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
                    return Error();
            }
        }

        var typeArgs = ImmutableArray.CreateBuilder<TypeSymbol>();
        foreach (var param in unspecialized.TypeParameters)
        {
            if (!hintsByParam.TryGetValue(param, out var argumentHint))
                return Error();
            typeArgs.Add(argumentHint);
        }

        return unspecialized.Specialize(typeArgs.DrainToImmutable());

        GenericSymbol? Error()
        {
            // Only report an error, if arguments had no errors already.
            if (arguments.All(a => a.Type is not ErrorTypeSymbol && a.Parameter is not null))
                sideEffects.ReportError(new Diagnostic.CannotInferTypeArguments(unspecialized, syntax));
            return null;
        }
    }

    private IEnumerable<(TypeParameterSymbol Param, TypeSymbol Type)> CollectTypeArgumentHints(
        TypeSymbol target, TypeSymbol argument)
    {
        // These could be T <- I32, Pair[T, U] <- Pair[I32, F64]
        // or don't match at all.
        if (target is TypeParameterSymbol targetParam)
            return [(targetParam, argument)];

        if (target is RefTypeSymbol refTarget && argument is RefTypeSymbol refArgument)
            return CollectTypeArgumentHints(refTarget.Inner, refArgument.Inner);
        
        if (Equals(target.OriginalDefinition, argument.OriginalDefinition))
        {
            return Enumerable.Range(0, target.TypeArguments.Length)
                .SelectMany(i => CollectTypeArgumentHints(target.TypeArguments[i], argument.TypeArguments[i]));
        }

        return [];
    }


    private BoundValue BindVariantInitializer(BoundUnappliedVariant unappliedVariant, CallExprSyntax syntax)
    {
        var variant = unappliedVariant.Variant;
        
        if (syntax.ArgList.Arguments.ToArray() is not [var payloadSyntax])
        {
            BindArguments(null, syntax.ArgList);
            return BindError(syntax, new Diagnostic.WrongPayloadArgumentCount(variant, syntax));
        }
        
        if (payloadSyntax.MutKw is { })
            sideEffects.ReportError(new Diagnostic.PayloadCannotBeMut(variant, payloadSyntax.MutKw));
        
        if (payloadSyntax.Name is { })
            sideEffects.ReportError(new Diagnostic.PayloadCannotBeNamed(variant, payloadSyntax.Name));

        Debug.Assert(variant.HasPayload);
        var payload = BindValue(payloadSyntax.Expr, expectedType: variant.PayloadType, ValueUsage.Own);
        if (!CheckType(payload, variant.PayloadType))
            payload = new BoundError(ErrorType, payloadSyntax.Expr);

        return new BoundVariant(variant, payload, syntax);
    }
    
    #endregion
    
    #region Patterns

    private BoundValue BindIsPattern(IsPatternExprSyntax syntax)
    {
        var left = BindValue(syntax.Left, expectedType: null, ValueUsage.Borrow);
        var pattern = BindPattern(syntax: syntax.Pattern, left.Type, left);

        return new BoundIsPattern(left, pattern, Bool, syntax);
    }

    private BoundPattern BindPattern(PatternSyntax syntax, TypeSymbol inputType, BoundValue subject)
    {
        var bound = syntax switch
        {
            NamePatternSyntax namePattern => BindNamePattern(namePattern, inputType, subject),
            LetPatternSyntax letPattern => BindLetPattern(letPattern, inputType, subject),
        };
        sideEffects.ResolveBoundNode(bound);
        return bound;
    }

    private BoundPattern BindNamePattern(NamePatternSyntax syntax, TypeSymbol inputType, BoundValue subject)
    {
        var bound = BindExpr(syntax.Name, LookupOptions.OnlyVariant, ValueUsage.None, expectedType: inputType);
        var variant = bound switch
        {
            BoundVariant boundVariant => boundVariant.Variant,
            BoundUnappliedVariant boundUnappliedVariant => boundUnappliedVariant.Variant,
            _ => null,
        };
        
        if (variant is null)
        {
            return new BoundErrorPattern(recoveredPatterns:
                syntax.SubPattern is { } ? [BindPattern(syntax.SubPattern, ErrorType, subject)] : [],
                ErrorType, syntax);
        }

        if (!IsAssignableTo(inputType, variant.Owner))
        {
            sideEffects.ReportError(new Diagnostic.PatternTypeMismatch(inputType, variant, syntax));
            return new BoundErrorPattern(recoveredPatterns:
                syntax.SubPattern is { } ? [BindPattern(syntax.SubPattern, ErrorType, subject)] : [],
                ErrorType, syntax);
        }
        
        var payloadPattern = syntax.SubPattern is { } 
            ? BindVariantPayloadPattern(syntax.SubPattern, variant, subject) 
            : null;
        
        return new BoundVariantPattern(variant, payloadPattern, syntax);
    }

    private BoundPattern BindVariantPayloadPattern(PatternSyntax syntax, VariantSymbol variant, BoundValue subject)
    {
        if (!variant.HasPayload)
        {
            sideEffects.ReportError(new Diagnostic.UnexpectedPayload(variant, syntax));
            
            // Bind the payload with an error type to provide good editor support
            // and still suppress cascades.
            return new BoundErrorPattern([BindPattern(syntax, ErrorType, subject)], 
                ErrorType, syntax);
        }

        var pattern = BindPattern(syntax, inputType: variant.HasPayload ? variant.PayloadType : ErrorType, subject);
        if (!pattern.IsIrrefutable)
        {
            if (pattern is not BoundErrorPattern)
                sideEffects.ReportError(new Diagnostic.UnsupportedFeature(syntax, "Refutable patterns can currently not be nested."));
            return new BoundErrorPattern([pattern], ErrorType, syntax);
        }

        return pattern;
    }
    
    private BoundPattern BindLetPattern(LetPatternSyntax syntax, TypeSymbol inputType, BoundValue subject)
    {
        var variable = (PatternVariableSymbol)compilation.ScopeFactory.DeclaredLocal(syntax);
        variable.Finalize(inputType);

        if (subject.PlaceKind is not PlaceKind.Value && !inputType.IsCopyable)
        {
            sideEffects.ReportError(new Diagnostic.CannotCopyIntoPattern(inputType, subject, syntax));
            return new BoundErrorPattern([], ErrorType, syntax);
        }
        
        return new BoundLetPattern(variable, syntax);
    }
    
    #endregion
    
    #region Magic

    private BoundValue BindBinderMagic(FunSymbol magicFun, BinderMagic magic, CallExprSyntax syntax)
    {
        if (magic is BinderMagic.TypeNameOf)
        {
            var argSyntax = syntax.ArgList.Arguments.ToImmutableArray();
            Debug.Assert(argSyntax.Length == 1, "Arity tested before.");
            
            var firstArg = argSyntax[0].Expr;
            var bound = BindExpr(firstArg, LookupOptions.Any, ValueUsage.None, expectedType: null);
            var typeName = bound switch
            {
                BoundValue value => TypeName(value.Type),
                BoundUnappliedVariant unappliedVariant => TypeName(unappliedVariant.Variant.Owner),
                BoundType typeRef => TypeName(typeRef.Type),
                BoundUnspecializedType typeRef => TypeName(typeRef.Type),
                BoundFunGroup => "fun",
                BoundNamespace => "namespace",
                BoundPattern => "pattern",
                BoundStmt => "stmt",
            };

            return Base.StringInfo is { } && typeName is { } 
                ? new BoundConstLiteral(Base.StringInfo.MakeConst(typeName), String, syntax)
                : new BoundError(ErrorType, syntax);

            string? TypeName(TypeSymbol type)
            {
                if (!type.IsConcrete)
                {
                    sideEffects.ReportError(new Diagnostic.MagicNeedsConcreteType(magicFun, type, firstArg));
                    return null;
                }

                return type.MinimalDisplayName(compilation, firstArg.Location);
            }
        }

        throw new UnreachableException();
    }
    
    #endregion
}