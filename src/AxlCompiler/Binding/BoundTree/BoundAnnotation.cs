using AxlCompiler.Symbols;
using AxlCompiler.Syntax;

namespace AxlCompiler.Binding.BoundTree;

public sealed class BoundAnnotation(AnnotationSymbol annotation, SyntaxNode? syntax) 
    : BoundNode(syntax), IBoundSymbolRef
{
    public AnnotationSymbol Annotation { get; } = annotation;

    /// <inheritdoc />
    public Symbol Symbol => Annotation;
}