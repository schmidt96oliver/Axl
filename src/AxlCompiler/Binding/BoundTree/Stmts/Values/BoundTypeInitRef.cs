using AxlCompiler.Symbols;
using AxlCompiler.Syntax;

namespace AxlCompiler.Binding.BoundTree;

/// <summary>
/// The taken reference of a type init.
/// </summary>
public sealed class BoundTypeInitRef(BoundTypeInit typeInit, SyntaxNode? syntax = null) 
    : BoundValue(syntax)
{
    public BoundTypeInit TypeInit { get; } = typeInit;

    /// <inheritdoc />
    public override IEnumerable<BoundStmt> GetChildren()
        => [TypeInit];

    /// <inheritdoc />
    public override TypeSymbol Type { get; } 
        = typeInit.Type is not ErrorTypeSymbol ? new RefTypeSymbol(typeInit.Type) : typeInit.Type;
}