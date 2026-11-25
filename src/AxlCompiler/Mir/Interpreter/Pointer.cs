using System.Collections.Immutable;
using AxlCompiler.Symbols;

namespace AxlCompiler.Mir.Interpreter;

/// <summary>
/// A pointer is a root plus the struct fields to follow. Conceptually, this
/// represents root + offset. It is the closest thing to pointers we can get in C#.
/// </summary>
public sealed class Pointer(PointerRoot root)
{
    public PointerRoot Root { get; } = root;
    public ImmutableArray<FieldSymbol> Path { get; private init; } = [];

    public Pointer Extend(FieldSymbol field)
    {
        Guard.MustBe(field.Owner is NamedTypeSymbol { Definition: StructDefinition });
        return new Pointer(Root) { Path = [.. Path, field] };
    }
}