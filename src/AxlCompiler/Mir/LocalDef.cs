using AxlCompiler.Symbols;
using AxlCompiler.Syntax;

namespace AxlCompiler.Mir;

//! A class to allow mapping by reference
/// <summary>
/// The definition of a local.
/// </summary>
public sealed class LocalDef(string? name, LocalKind kind, TypeSymbol type, SyntaxElement? declarationSyntax = null)
{
    public string? Name { get; } = name;
    public LocalKind Kind { get; } = kind;
    public TypeSymbol Type { get; } = type;
    public SyntaxElement? DeclarationSyntax { get; } = declarationSyntax;

    public static LocalDef From(LocalSymbol local) => local switch
    {
        IterationVariableSymbol iterationVariable
            => new LocalDef(iterationVariable.Name, LocalKind.Variable, iterationVariable.Type,
                iterationVariable.ForStmtSyntax.IterationVariableName),
        ParameterSymbol parameter
            => new LocalDef(parameter.Name, LocalKind.Parameter, parameter.IsMut ? new RefTypeSymbol(parameter.Type) : parameter.Type,
                parameter.DeclarationSyntax),
        VariableSymbol variable => new(variable.Name, LocalKind.Variable, variable.Type, variable.DeclarationSyntax),
        PatternVariableSymbol patternVar => new(patternVar.Name, LocalKind.Variable, patternVar.Type, patternVar.PatternSyntax),
    };
    
    public LocalDef WithType(TypeSymbol type)
        => new(Name, Kind, type, DeclarationSyntax);
}