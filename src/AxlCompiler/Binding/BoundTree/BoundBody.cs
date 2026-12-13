using AxlCompiler.Syntax;

namespace AxlCompiler.Binding.BoundTree;

/// <summary>
/// The bound value of a body together with the bound node of every syntax node
/// that was bound for it.
/// </summary>
public sealed class BoundBody(BoundValue value, IReadOnlyDictionary<SyntaxNode, BoundNode> boundNodes)
{
    public BoundValue Value { get; } = value;

    /// <summary>
    /// Maps each syntax node to the node it finally bound to.
    /// </summary>
    public IReadOnlyDictionary<SyntaxNode, BoundNode> BoundNodes { get; } = boundNodes;

    /// <summary>
    /// A body without syntax, e.g. of synthesized funs.
    /// </summary>
    public static BoundBody Synthesized(BoundValue value) => new(value, new Dictionary<SyntaxNode, BoundNode>());
}
