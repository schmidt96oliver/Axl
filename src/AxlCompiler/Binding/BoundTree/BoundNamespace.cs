using AxlCompiler.Symbols;
using AxlCompiler.Syntax;

namespace AxlCompiler.Binding.BoundTree;

public sealed class BoundNamespace(NamespaceSymbol @namespace, SyntaxNode syntax)
    : BoundNode(syntax), IBoundSymbol
{
    public NamespaceSymbol Namespace { get; } = @namespace;

    /// <inheritdoc />
    public Symbol Symbol => Namespace;
}