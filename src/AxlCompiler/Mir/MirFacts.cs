using AxlCompiler.Symbols;

namespace AxlCompiler.Mir;

public static class MirFacts
{
    public static string MirFunName(BodyOwner instance) => instance switch
    {
        ConstSymbol constSymbol => constSymbol.FullInternalName + "<value>",
        FunSymbol funSymbol => funSymbol.FullInternalName,
    };
}