using System.Collections.Immutable;
using System.Diagnostics;
using AxlCompiler.Binding;
using AxlCompiler.Binding.Scopes;
using AxlCompiler.Diagnostics;
using AxlCompiler.Mir;
using AxlCompiler.Optimization;
using AxlCompiler.Symbols;
using AxlCompiler.Syntax;
using AxlCompiler.Taxl;
using AxlCompiler.Text;
using AnnotationKind = AxlCompiler.Taxl.AnnotationKind;
using Binder = AxlCompiler.Binding.Binder;

namespace AxlCompiler;

public sealed record LoweredBody(MutMirFunction MirFunction, ImmutableArray<Diagnostic> Diagnostics);

/// <param name="RunJanitor">
/// Decides whether mir is cleaned after constant evaluation and after every
/// optimization pass that wants it.
/// </param>
public record BuildOptions(bool RunJanitor, bool Optimize)
{
    public static readonly BuildOptions BareBones = new(false, false);
    public static readonly BuildOptions Cleaned = new(true, false);
    public static readonly BuildOptions Optimized = new(true, true);
    
    public static readonly BuildOptions Default = Optimized;
}

public class Compilation
{
    private readonly Dictionary<BodyOwner, LoweredBody> _loweredBodies = [];


    private Compilation(ImmutableArray<SyntaxTree> syntaxTrees, ImmutableArray<Compilation> referencedCompilations, bool canSeeInternals)
    {
        SyntaxTrees = syntaxTrees;
        ReferencedCompilations = referencedCompilations;
        CanSeeInternals = canSeeInternals;
    }

    public static string BaseLibraryDirectory
        => Path.Combine(AppContext.BaseDirectory, "BaseLib");


    /// <summary>
    ///     Whether this compilation can see internal symbols of referenced compilations.
    /// </summary>
    public bool CanSeeInternals { get; }

    /// <summary>
    ///     All dependencies of this compilation. All namespaces inside referenced
    ///     compilations will be visible to this one.
    /// </summary>
    public ImmutableArray<Compilation> ReferencedCompilations { get; }

    public ImmutableArray<SyntaxTree> SyntaxTrees { get; }

    public ImmutableArray<Diagnostic> Diagnostics
    {
        get
        {
            if (field.IsDefault)
                Complete();
            return field;
        }
        private set;
    }

    public ImmutableArray<ScriptSymbol> Scripts
    {
        get
        {
            if (field.IsDefault)
                field = Binder.BindScripts(this);
            return field;
        }
    }

    public SourceNamespaceSymbol RootNamespace
    {
        get
        {
            field ??= Binder.BindRootNamespace(this);
            return field;
        }
    }

    /// <summary>
    ///     Scripts and top-level namespaces declared in this <see cref="Compilation" />. Every
    ///     <see cref="SyntaxTree" /> is represented in exactly one of them.
    /// </summary>
    public IEnumerable<NamespaceSymbol> TopLevelSymbols
        => Scripts.Concat(RootNamespace.DeclaredMembers.OfType<NamespaceSymbol>());

    internal ScopeFactory ScopeFactory
    {
        get
        {
            field ??= new ScopeFactory(this);
            return field;
        }
    }

    public BaseLibrary BaseLibrary
    {
        get
        {
            field ??= new BaseLibrary(this);
            return field;
        }
    }

    /// <summary>
    ///     Enumerates all symbols contained in this compilation that have a body, excluding
    ///     those in <see cref="ReferencedCompilations" /> and excluding anything magic.
    /// </summary>
    public IEnumerable<BodyOwner> BodyOwners
    {
        get
        {
            return [.. Inner(RootNamespace), .. Scripts.SelectMany(Inner)];

            IEnumerable<BodyOwner> Inner(Symbol symbol)
            {
                return symbol switch
                {
                    FunSymbol { IsIdentity: true } funSymbol => funSymbol.Definition.HasBody ? [funSymbol] : [],
                    FunSymbol => throw new UnreachableException("Specialized funs should not be on compilation."),
                    ScriptSymbol script => [.. Inner(script.Fun), .. script.DeclaredMembers.SelectMany(Inner)],
                    ConstSymbol @const => [@const],

                    NamespaceSymbol or TypeSymbol => symbol.DeclaredMembers.SelectMany(Inner),
                    LocalSymbol or FieldSymbol  or VariantSymbol => []
                };
            }
        }
    }

    /// <summary>
    ///     A token used for extracting information from the binder through its
    ///     side effects. E.g. used by the SemanticModel to get visible symbols.
    /// </summary>
    public Token? Probe { get; init; }

    public SemanticModel SemanticModel
    {
        get
        {
            field ??= new SemanticModel(this);
            return field;
        }
    }

    public static Compilation From(ImmutableArray<SyntaxTree> syntaxTrees)
    {
        return new Compilation([.. syntaxTrees], [], canSeeInternals: false);
    }

    public static Compilation From(IEnumerable<SourceText> texts)
    {
        return From([.. texts.Select(Parser.Parse)]);
    }

    public static Compilation From(SourceText text)
    {
        return From([text]);
    }

    public static Compilation From(TaxlFile taxlFile)
    {
        var compilation = From(taxlFile.Fragments.Select(f => f.SourceText));
        var canSeeInternals = taxlFile.Annotations.Any(a => a.Kind is AnnotationKind.InternalsVisibleDirective);
        if (canSeeInternals)
            compilation = compilation.WithVisibleInternals();
        
        return compilation;
    }

    public Compilation With(Compilation referencedCompilation)
    {
        return new Compilation(SyntaxTrees, [referencedCompilation, .. ReferencedCompilations], CanSeeInternals);
    }

    public Compilation Without(Compilation referencedCompilation)
    {
        return new Compilation(SyntaxTrees, [.. ReferencedCompilations.Where(c => c != referencedCompilation)],
            CanSeeInternals);
    }

    public Compilation Without(SyntaxTree tree)
    {
        return new Compilation([.. SyntaxTrees.Except([tree])], ReferencedCompilations, CanSeeInternals);
    }

    public Compilation With(SyntaxTree tree)
    {
        return new Compilation([.. SyntaxTrees, tree], ReferencedCompilations, CanSeeInternals);
    }

    public Compilation WithProbe(Token probe)
    {
        var compilation = new Compilation(SyntaxTrees, ReferencedCompilations, CanSeeInternals)
        {
            Probe = probe
        };
        return compilation;
    }

    public Compilation WithVisibleInternals()
        => new(SyntaxTrees, ReferencedCompilations, canSeeInternals: true);
    
    public Compilation Replace(SyntaxTree tree, SyntaxTree with)
    {
        return Without(tree).With(with);
    }

    public Compilation WithBaseLibrary()
    {
        return With(LoadBaseLibrary());
    }


    public static Compilation LoadBaseLibrary()
    {
        var fileNames = Directory.EnumerateFiles(BaseLibraryDirectory, "*.axl", SearchOption.AllDirectories);
        return From(fileNames.Select(SourceText.LoadFile));
    }


    private void Complete()
    {
        var sideEffects = new BinderSideEffects();
        Complete(sideEffects);
    
        Diagnostics = sideEffects.DiagnosticBag.Drain();
    }

    public void Complete(BinderSideEffects sideEffects)
    {
        sideEffects.DiagnosticBag.AddRange(SyntaxTrees.SelectMany(tree => tree.Diagnostics));

        BaseLibrary.Complete(sideEffects.DiagnosticBag);
        RootNamespace.Complete(sideEffects);
        foreach (var script in Scripts)
            script.Complete(sideEffects);
        ScopeFactory.Complete(sideEffects);

        sideEffects.DiagnosticBag.AddRange(BodyOwners
            .SelectMany(fun => LoweredBodyFor(fun).Diagnostics));
    }

    public LoweredBody LoweredBodyFor(BodyOwner body)
    {
        if (body.Compilation != this)
            return body.Compilation.LoweredBodyFor(body);
        if (_loweredBodies.TryGetValue(body, out var loweredFun))
            return loweredFun;

        var mirFun = Lowerer.Lower(body);
        var bag = new DiagnosticBag();
        mirFun.Analyze(body, bag);

        var loweredBody = new LoweredBody(mirFun, bag.Drain());
        _loweredBodies[body] = loweredBody;
        return loweredBody;
    }

    public BuildResult Build(ScriptSymbol entryScript, BuildOptions? options = null, DecisionLog? decisionLog = null)
    {
        if (entryScript.Compilation != this || !Scripts.Contains(entryScript))
            throw new ArgumentException("The given script is not part of this compilation.", nameof(entryScript));
        options ??= BuildOptions.Default;

        // --- Complete this and referenced compilations
        var globalSideEffects = new BinderSideEffects();

        foreach (var referencedCompilation in ReferencedCompilations)
            referencedCompilation.Complete(globalSideEffects);
        Complete(globalSideEffects);

        if (globalSideEffects.DiagnosticBag.HasError)
            return new BuildResult(null, globalSideEffects.DiagnosticBag.Drain());

        // --- Monomorphize and evaluate constants
        var program = Monomorphizer.TryMonomorphize(entryScript.Fun,
            body => LoweredBodyFor(body).MirFunction,
            globalSideEffects.DiagnosticBag);
        if (program is null)
            return new BuildResult(null, globalSideEffects.DiagnosticBag.Drain());

        if (!ConstEvaluator.EvaluateAll(program, this, globalSideEffects.DiagnosticBag))
            return new BuildResult(null, globalSideEffects.DiagnosticBag.Drain());

        // From now on, things don't report errors anymore :)
        if (options.RunJanitor) Janitor.Clean(program);
        if (options.Optimize) new Optimizer(decisionLog).Run(program);
        
        return new BuildResult(program, globalSideEffects.DiagnosticBag.Drain());
    }


    public SyntaxTree SyntaxTreeFor(SourceText text)
    {
        return SyntaxTrees.FirstOrDefault(tree => tree.SourceText == text)
               ?? throw new ArgumentException($"Syntax tree for given {nameof(text)} does not exit.", nameof(text));
    }

    public SyntaxTree SyntaxTreeFor(SourceLocation location)
    {
        return SyntaxTreeFor(location.SourceText);
    }

    public NamespaceSymbol NamespaceOfFile(SyntaxTree tree)
    {
        Guard.MustBe(SyntaxTrees.Contains(tree));

        // Only walk down namespaces declared in this file, never asking a namespace
        // for its members before it was asked by someone else.
        var start = TopLevelSymbols.Single(s => s.IsDeclaredIn(tree));
        if (start is not SourceNamespaceSymbol current)
            return start;
        
        while (!current.Declaration.MemberRoots.Contains(tree.FileSyntax))
        {
            current = current.DeclaredMembers.OfType<SourceNamespaceSymbol>()
                .First(ns => ns.Declaration.SyntaxTrees.Contains(tree));
        }

        return current;
    }
}