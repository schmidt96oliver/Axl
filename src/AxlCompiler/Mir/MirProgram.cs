using AxlCompiler.Symbols;

namespace AxlCompiler.Mir;

public sealed class MirProgram(BodyOwner entryOwner, Dictionary<BodyOwner, MutMirFunction> mirFunctionsByInstance)
{
    public BodyOwner EntryOwner { get; } = entryOwner;
    
    public MutMirFunction Entry => GetMirFunction(EntryOwner);

    public IReadOnlyCollection<BodyOwner> BodyOwners { get; } = mirFunctionsByInstance.Keys;
    public IReadOnlyCollection<MutMirFunction> MirFunctions { get; } = mirFunctionsByInstance.Values;

    public MutMirFunction GetMirFunction(BodyOwner instance)
        => mirFunctionsByInstance[instance];

    public void Remove(BodyOwner owner)
    {
        mirFunctionsByInstance.Remove(owner);
    }
}