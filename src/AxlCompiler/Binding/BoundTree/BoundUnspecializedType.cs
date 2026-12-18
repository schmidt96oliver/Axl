using System.Collections.Immutable;
using AxlCompiler.Symbols;
using AxlCompiler.Syntax;

namespace AxlCompiler.Binding.BoundTree;

/// <summary>
/// A reference to a <see cref="TypeSymbol"/> which still requires type arguments.
/// </summary>
public sealed class BoundUnspecializedType : BoundNode, IBoundSymbol
{
    /// <summary>
    /// A reference to a <see cref="TypeSymbol"/> which still requires type arguments.
    /// </summary>
    public BoundUnspecializedType(TypeSymbol type, SyntaxNode? syntax) : base(syntax)
    {
        Guard.MustBe(type.TypeParameters.Length > 0 && type.TypeArguments.SequenceEqual(type.TypeParameters));
        Type = type;
    }

    public TypeSymbol Type { get; }

    /// <inheritdoc />
    public Symbol Symbol => Type;
}