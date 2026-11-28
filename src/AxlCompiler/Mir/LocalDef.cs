using AxlCompiler.Symbols;
using AxlCompiler.Syntax;

namespace AxlCompiler.Mir;

/// <summary>
/// The definition of a local.
/// </summary>
public readonly record struct LocalDef(LocalId Id, string? Name, LocalKind Kind, TypeSymbol Type, SyntaxElement? DeclarationSyntax = null)
{
    public static LocalDef From(LocalId id, LocalSymbol local) => local switch
    {
        IterationVariableSymbol iterationVariable
            => new LocalDef(id, iterationVariable.Name, LocalKind.Variable, iterationVariable.Type,
                iterationVariable.ForStmtSyntax.IterationVariableName),
        ParameterSymbol parameter
            => new LocalDef(id, parameter.Name, LocalKind.Parameter, parameter.IsMut ? new RefTypeSymbol(parameter.Type) : parameter.Type,
                parameter.DeclarationSyntax),
        VariableSymbol variable => new(id, variable.Name, LocalKind.Variable, variable.Type, variable.DeclarationSyntax),
    };
}