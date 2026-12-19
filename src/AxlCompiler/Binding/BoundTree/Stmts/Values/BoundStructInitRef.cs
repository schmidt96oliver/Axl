using AxlCompiler.Symbols;
using AxlCompiler.Syntax;

namespace AxlCompiler.Binding.BoundTree;

public sealed class BoundStructInitRef(BoundStructInit structInit, SyntaxNode? syntax = null) 
    : BoundValue(syntax)
{
    public BoundStructInit StructInit { get; } = structInit;

    /// <inheritdoc />
    public override IEnumerable<BoundStmt> GetChildren()
        => [StructInit];

    /// <inheritdoc />
    public override TypeSymbol Type { get; } 
        = structInit.Type is not ErrorTypeSymbol ? new RefTypeSymbol(structInit.Type) : structInit.Type;
}