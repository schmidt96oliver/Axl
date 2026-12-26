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
    public ImmutableArray<Projection> Path { get; private init; } = [];

    public Pointer ExtendByField(FieldSymbol field)
    {
        Guard.MustBe(field.Owner is NamedTypeSymbol { Definition: StructDefinition });
        return new Pointer(Root) { Path = [.. Path, new Projection.Field(field)] };
    }

    public Pointer ExtendByPayload(VariantSymbol asVariant)
        => new(Root) { Path = [.. Path, new Projection.Payload(asVariant)] };

    /// <inheritdoc />
    public override string ToString() => string.Join(".", Path.Select(projection => projection switch
    {
        Projection.Field (var symbol) => symbol.Name,
        Projection.Payload (var variant) => $"as {variant.Name}",
    }).Prepend(Root.ToString()));
}

public closed record Projection
{
    public sealed record Field(FieldSymbol FieldSymbol) : Projection;

    public sealed record Payload(VariantSymbol AsVariant) : Projection;
}