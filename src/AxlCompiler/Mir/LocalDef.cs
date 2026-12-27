using System.Diagnostics;
using AxlCompiler.Symbols;
using AxlCompiler.Syntax;

namespace AxlCompiler.Mir;

//! A class to allow mapping by reference
/// <summary>
/// The definition of a local.
/// </summary>
public sealed class LocalDef
{
    /// <summary>
    /// The definition of a local.
    /// </summary>
    public LocalDef(string? name, LocalKind kind, TypeSymbol type, SyntaxElement? declarationSyntax = null)
        : this(name, kind, null, type, declarationSyntax)
    {
        
    }
    /// <summary>
    /// The definition of a local.
    /// </summary>
    public LocalDef(string? name, LocalKind kind, ParameterMode? parameterMode, TypeSymbol type, SyntaxElement? declarationSyntax = null)
    {
        Guard.MustBe(kind is not LocalKind.Parameter || parameterMode is { });
        Name = name;
        Kind = kind;
        ParameterMode = parameterMode;
        Type = type;
        DeclarationSyntax = declarationSyntax;
    }

    public string? Name { get; }
    public LocalKind Kind { get; }

    public ParameterMode? ParameterMode
    {
        get => Kind is LocalKind.Parameter
            ? field ?? throw new UnreachableException()
            : field;
        private set;
    }

    /// <summary>
    /// If the enclosing function has ownership of this local. <c>false</c>, if it
    /// is borrowed from the outside. Intuitively, parameters can either be borrowed
    /// or owned. Variables and temps are local to this function, so they are owned.
    /// The return place is always owned by the caller.
    /// </summary>
    public bool IsOwned => Kind is LocalKind.Variable or LocalKind.Temp || ParameterMode is Symbols.ParameterMode.Owned;
    
    public TypeSymbol Type { get; }
    public SyntaxElement? DeclarationSyntax { get; }

    public static LocalDef From(LocalSymbol local) => local switch
    {
        IterationVariableSymbol iterationVariable
            => new LocalDef(iterationVariable.Name, LocalKind.Variable, iterationVariable.Type,
                iterationVariable.ForStmtSyntax.IterationVariableName),
        ParameterSymbol parameter
            => new LocalDef(parameter.Name, LocalKind.Parameter,
                parameterMode: parameter.Mode,
                type: parameter.IsMut ? new RefTypeSymbol(parameter.Type) : parameter.Type,
                parameter.DeclarationSyntax),
        VariableSymbol variable => new(variable.Name, LocalKind.Variable, variable.Type, variable.DeclarationSyntax),
        PatternVariableSymbol patternVar => new(patternVar.Name, LocalKind.Variable, patternVar.Type, patternVar.PatternSyntax),
    };

    /// <summary>
    /// Turns this parameter into an owned parameter. Throws <see cref="InvalidOperationException"/>,
    /// if this local is not a parameter.
    /// </summary>
    public void MakeOwned()
    {
        Guard.IsState(Kind is LocalKind.Parameter);
        ParameterMode = Symbols.ParameterMode.Owned;
    }
    
    public LocalDef WithType(TypeSymbol type)
        => new(Name, Kind, ParameterMode, type, DeclarationSyntax);
}