using System.Collections.Immutable;
using System.Diagnostics;
using AxlCompiler.Diagnostics;
using AxlCompiler.Mir.Analysis;
using AxlCompiler.Symbols;
using AxlCompiler.Syntax;

namespace AxlCompiler.Mir;

public sealed class MutMirFunction
{
    private readonly record struct CfgVersioned<T>(T Value, int CfgVersion);
    
    private readonly List<LocalDef> _locals;
    private readonly List<MutBasicBlock> _basicBlocks = [];
    private CfgVersioned<Dictionary<MutBasicBlock, HashSet<MutBasicBlock>>> _predecessors = new([], -1);

    /// <summary>
    /// Incremented each time the control flow graph changes. Same <see cref="CfgVersion"/>
    /// numbers mean, that the control flow graph is unchanged.
    /// </summary>
    public int CfgVersion
    {
        get;
        internal set
        {
            field = value;
            Version++;
        }
    } = 0;

    /// <summary>
    /// Incremented each time, the control flow graph or block instructions change.
    /// Same <see cref="Version"/> numbers mean, that the entire mir is unchanged.
    /// </summary>
    public int Version { get; internal set; } = 0;

    public string DisplayName { get; }

    public ImmutableArray<LocalDef> Parameters { get; }

    public LocalDef Return { get; }


    public IReadOnlyList<LocalDef> Locals => _locals.AsReadOnly();

    public IReadOnlyList<MutBasicBlock> BasicBlocks => _basicBlocks.AsReadOnly();

    public MutBasicBlock Entry
    {
        get;
        set
        {
            if (field != value)
                CfgVersion++;
            field = value;
        }
    }


    public MutMirFunction(string displayName, LocalDef @return, ImmutableArray<LocalDef> parameters)
        : this(displayName, [@return, ..parameters])
    {
    }

    public MutMirFunction(string displayName, ImmutableArray<LocalDef> locals)
    {
        Debug.Assert(locals.Length > 0);

        DisplayName = displayName;
        
        Return = locals[0];
        Debug.Assert(Return.Kind is LocalKind.Return);

        Parameters = [.. locals.Skip(1).TakeWhile(l => l.Kind is LocalKind.Parameter)];
        Debug.Assert(locals.Skip(1 + Parameters.Length).All(l => l.Kind is not (LocalKind.Return or LocalKind.Parameter)));

        _locals = [.. locals];
        Entry = AddBasicBlock();
    }

    /// <summary>
    /// Runs all checks that produce diagnostics.
    /// </summary>
    public void Analyze(BodyOwner body, DiagnosticBag diagnosticBag)
    {
        if (body is FunSymbol { Definition: SourceFunDefinition fun })
            DefiniteReturnCheck.Run(fun, this, diagnosticBag);
        if (body is FunSymbol { Definition: SourceInitFunDefinition initFun })
            DefiniteInitializationCheck.Run(initFun, this, diagnosticBag);

        DefiniteAssignmentSourceCheck.Run(this, diagnosticBag);
    }


    public IReadOnlySet<MutBasicBlock> PredecessorsOf(MutBasicBlock block)
    {
        EnsureCurrentPredecessors();
        return _predecessors.Value[block];
    }

    private void EnsureCurrentPredecessors()
    {
        if (_predecessors.CfgVersion == CfgVersion) return;

        var predecessors = _basicBlocks.ToDictionary(b => b, _ => new HashSet<MutBasicBlock>());
        foreach (var block in _basicBlocks)
        foreach (var successor in block.Successors)
            predecessors[successor].Add(block);

        _predecessors = new(predecessors, CfgVersion);
    }


    public MutBasicBlock AddBasicBlock(string debugLabel = "")
    {
        var block = new MutBasicBlock(this, debugLabel);

        CfgVersion++;
        _basicBlocks.Add(block);

        return block;
    }

    public int RemoveAllBasicBlocks(Predicate<MutBasicBlock> predicate)
    {
        var removed = _basicBlocks.RemoveAll(predicate);
        if (removed > 0)
            CfgVersion++;
        return removed;
    }

    public void RemoveBasicBlock(MutBasicBlock block)
    {
        if (_basicBlocks.Remove(block))
            CfgVersion++;
    }

    public LocalDef AddLocal(TypeSymbol type, string? name, LocalKind kind, SyntaxNode? syntax = null)
    {
        var local = new LocalDef(name, kind, type, syntax);

        Version++;
        _locals.Add(local);

        return local;
    }

    public LocalDef AddLocal(LocalSymbol symbol)
    {
        var local = LocalDef.From(symbol);

        Version++;
        _locals.Add(local);

        return local;
    }

    public LocalDef AddTemp(TypeSymbol type)
        => AddLocal(type, null, LocalKind.Temp);

    public int RemoveAllLocals(Predicate<LocalDef> predicate)
    {
        var removed = _locals.RemoveAll(predicate);
        if (removed > 0)
            Version++;
        return removed;
    }
}