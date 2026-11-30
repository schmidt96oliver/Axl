using AxlCompiler.Symbols;
using AxlCompiler.Syntax.Tree;

namespace AxlCompiler.Binding.BoundTree;

public sealed class BoundArgument(NameRefSyntax? nameSyntax, BoundValue value, ParameterSymbol? parameter, bool isMut, ArgSyntax? syntax)
{
    public NameRefSyntax? NameSyntax => nameSyntax;
    public BoundValue Value { get; } = value;
    public bool IsMut { get; } = isMut;
    
    /// <summary>
    /// The parameter this argument is bound to. <c>null</c> if this argument was bound
    /// without a parameter. That only happens when there is an error.
    /// </summary>
    public ParameterSymbol? Parameter { get; } = parameter; 

    public TypeSymbol Type => Value.Type;
    public ArgSyntax? Syntax { get; } = syntax;

    public BoundArgument Substitute(TypeMap map) 
        => new(NameSyntax, Value, Parameter?.Substitute(map), IsMut, Syntax);
}