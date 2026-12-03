using System.Collections.Immutable;
using AxlCompiler;
using AxlCompiler.Diagnostics;

namespace Axl.Tests;

public static class BaseLibHealth
{
    public static readonly Lazy<ImmutableArray<Diagnostic>> Diagnostics 
        = new(() => Compilation.LoadBaseLibrary().Diagnostics);

    public static bool HasErrors => Diagnostics.Value.OfType<Diagnostic.Error>().Any();
}