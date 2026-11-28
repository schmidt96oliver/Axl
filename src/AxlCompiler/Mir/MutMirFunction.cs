using System.Collections.Immutable;
using AxlCompiler.Diagnostics;
using AxlCompiler.Mir.Analysis;
using AxlCompiler.Symbols;
using AxlCompiler.Syntax;

namespace AxlCompiler.Mir;

public sealed class MutMirFunction
{
    private int _nextLocal = 0;
    private int _nextBasicBlock = 0;

    private readonly List<LocalDef> _locals;
    private readonly List<MutBasicBlock> _basicBlocks = [];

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

    public MutBasicBlock Entry => BasicBlocks[0];

    /// <summary>
    /// Amount of slots an interpreter must reserve for locals. This might be
    /// higher than the count of <see cref="Locals"/> when locals have been removed but
    /// not renumbered. E.g. when it has _0 and _2 (because _1 has been removed),
    /// this return 3.
    /// </summary>
    public int SlotCount => _nextLocal;


    public MutMirFunction(string displayName, LocalDef @return, ImmutableArray<LocalDef> parameters)
    {
        DisplayName = displayName;

        Guard.MustBe(@return.Id.Value == 0, $"{nameof(@return)} must be first local.");
        Guard.MustBe(@return.Kind is LocalKind.Return);
        Guard.MustBe(Enumerable.Range(0, parameters.Length).All(i => parameters[i].Id.Value == i + 1),
            $"{nameof(parameters)} must follow each other directly after {nameof(@return)}");
        Guard.MustBe(parameters.All(p => p.Kind is LocalKind.Parameter));

        Return = @return;
        Parameters = parameters;
        _locals = [Return, .. Parameters];
        _nextLocal = Parameters.Length > 0 ? Parameters[^1].Id.Value + 1 : 1;

        AddBasicBlock();
    }

    /// <summary>
    /// Runs all checks that produce diagnostics.
    /// </summary>
    public void Analyze(BodyOwner body, DiagnosticBag diagnosticBag)
    {
        if (body is FunSymbol { Definition: SourceFunDefinition fun })
            DefiniteReturnCheck.Check(fun, this, diagnosticBag);
        if (body is FunSymbol { Definition: SourceInitFunDefinition initFun })
            DefiniteInitializationCheck.Check(initFun, this, diagnosticBag);
    }


    public MutBasicBlock AddBasicBlock(string debugLabel = "")
    {
        var id = new BasicBlockId(_nextBasicBlock);
        _nextBasicBlock++;
        var block = new MutBasicBlock(id, this, debugLabel);

        CfgVersion++;
        _basicBlocks.Add(block);

        return block;
    }

    public void AddBasicBlock(MutBasicBlock block)
    {
        Guard.MustBe(block.MirFunction == this);
        Guard.MustBe(_basicBlocks.All(b => b.Id != block.Id));
        _basicBlocks.Add(block);
        _nextBasicBlock = _basicBlocks.Max(b => b.Id.Value) + 1;
    }

    public int RemoveAllBasicBlocks(Predicate<MutBasicBlock> predicate)
    {
        var removed = _basicBlocks.RemoveAll(predicate);
        if (removed > 0)
            CfgVersion++;
        return removed;
    }

    public MutBasicBlock BasicBlockAt(BasicBlockId id)
    {
        return _basicBlocks.First(b => b.Id == id);
    }

    public LocalDef LocalDefAt(LocalId id)
    {
        return _locals.First(l => l.Id == id);
    }
    
    public LocalDef AddLocal(TypeSymbol type, string? name, LocalKind kind, SyntaxNode? syntax = null)
    {
        var id = new LocalId(_nextLocal);
        _nextLocal++;
        var local = new LocalDef(id, name, kind, type, syntax);

        Version++;
        _locals.Add(local);

        return local;
    }

    public LocalDef AddLocal(LocalSymbol symbol)
    {
        var id = new LocalId(_nextLocal);
        _nextLocal++;
        var local = LocalDef.From(id, symbol);

        Version++;
        _locals.Add(local);

        return local;
    }

    public void AddLocal(LocalDef local)
    {
        Guard.MustBe(_locals.All(l => l.Id != local.Id));
        _locals.Add(local);
        _nextLocal = Math.Max(local.Id.Value, _nextLocal) + 1;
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