using System.Collections.Immutable;
using AxlCompiler.Symbols;
using AxlCompiler.Syntax;

namespace AxlCompiler.Binding.BoundTree;

public sealed class BoundCall(
    FunSymbol fun,
    BoundArgument? receiver,
    ImmutableArray<BoundArgument> arguments,
    SyntaxNode? syntax = null)
    : BoundValue(syntax)
{
    public FunSymbol Fun { get; } = fun;
    public BoundArgument? Receiver { get; } = receiver;
    public ImmutableArray<BoundArgument> Arguments { get; } = arguments;

    /// <inheritdoc />
    public override TypeSymbol Type => Fun.ReturnType;

    public bool IsMutReturn => Fun.IsReturnMut;

    public ImmutableArray<BoundArgument> ReceiverAndArguments => Receiver is not null
        ? [Receiver, .. Arguments]
        : Arguments;

    /// <inheritdoc />
    public override PlaceKind PlaceKind => IsMutReturn ? PlaceKind.MutPlace : PlaceKind.Value;

    /// <inheritdoc />
    public override ImmutableArray<BoundValue> PlacePath => IsMutReturn ? [this] : [];

    public override IEnumerable<BoundStmt> GetChildren()
        => ReceiverAndArguments.Select(arg => arg.Value);
}