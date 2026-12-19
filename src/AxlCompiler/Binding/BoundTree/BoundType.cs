using System.Collections.Immutable;
using AxlCompiler.Symbols;
using AxlCompiler.Syntax;

namespace AxlCompiler.Binding.BoundTree;

public class BoundType : BoundNode, IBoundSymbol
{
    public BoundType(TypeSymbol type, ImmutableArray<BoundType> typeArguments, SyntaxNode? syntax = null) : base(syntax)
    {
        Guard.MustBe(typeArguments.Select(a => a.Type).SequenceEqual(type.TypeArguments));
        
        Type = type;
        TypeArguments = typeArguments;
    }

    /// <summary>
    /// Already specialized to <see cref="TypeArguments"/>.
    /// </summary>
    public virtual TypeSymbol Type { get; }
    
    public ImmutableArray<BoundType> TypeArguments { get; }

    /// <inheritdoc />
    public Symbol Symbol => Type;


    /// <summary>
    /// Returns a <see cref="BoundType"/> with type arguments filled in,
    /// all with syntax set to <c>null</c>.
    /// </summary>
    public static BoundType WithoutSyntax(TypeSymbol type) 
        => new(type, [.. type.TypeArguments.Select(WithoutSyntax)]);
}