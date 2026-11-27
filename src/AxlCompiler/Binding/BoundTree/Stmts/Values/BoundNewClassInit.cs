using System.Collections.Immutable;
using AxlCompiler.Symbols;
using AxlCompiler.Syntax;

namespace AxlCompiler.Binding.BoundTree;

public sealed class BoundNewClassInit(
    TypeSymbol @class,
    FunSymbol initFun,
    ImmutableArray<BoundArgument> arguments,
    SyntaxNode? syntax = null)
    : BoundValue(syntax)
{
    public TypeSymbol Class { get; } = @class;
    public FunSymbol InitFun { get; } = initFun;
    public ImmutableArray<BoundArgument> Arguments { get; } = arguments;

    /// <inheritdoc />
    public override TypeSymbol Type => Class;
    public override IEnumerable<BoundStmt> GetChildren()
        => Arguments.Select(arg => arg.Value);
}