using System.Collections.Immutable;
using AxlCompiler.Symbols;
using AxlCompiler.Syntax;

namespace AxlCompiler.Binding.BoundTree;

public sealed class BoundNewStructInit(
    TypeSymbol @struct,
    FunSymbol initFun,
    ImmutableArray<BoundArgument> arguments,
    SyntaxNode? syntax = null)
    : BoundValue(syntax)
{
    public TypeSymbol Struct { get; } = @struct;
    public FunSymbol InitFun { get; } = initFun;
    public ImmutableArray<BoundArgument> Arguments { get; } = arguments;

    /// <inheritdoc />
    public override TypeSymbol Type => Struct;
    public override IEnumerable<BoundStmt> GetChildren()
        => Arguments.Select(arg => arg.Value);
}