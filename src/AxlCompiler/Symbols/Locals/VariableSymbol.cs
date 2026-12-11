using System.Collections.Immutable;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using AxlCompiler.Binding.BoundTree;
using AxlCompiler.Syntax;
using AxlCompiler.Syntax.Tree;
using AxlCompiler.Text;

namespace AxlCompiler.Symbols;

public enum VariableKind
{
    Let,
    Var,
}

public class VariableSymbol(string name, Symbol owner, VariableKind kind, VarDeclSyntax declarationSyntax)
    : LocalSymbol(name, owner)
{
    private TypeSymbol? _type = null;
    
    public VarDeclSyntax DeclarationSyntax { get; } = declarationSyntax;
    public VariableKind Kind { get; } = kind;

    /// <inheritdoc />
    public override PlaceKind PlaceKind => Kind switch
    {
        VariableKind.Let => PlaceKind.ReadOnlyPlace,
        VariableKind.Var => PlaceKind.MutPlace,
        _ => throw new UnreachableException($"Unknown {nameof(VariableKind)}.")
    };

    public override TypeSymbol Type => _type ?? throw new InvalidOperationException("This local is not yet finalized.");

    /// <inheritdoc />
    public override ImmutableArray<SyntaxNode> DeclaringSyntax => [DeclarationSyntax];

    /// <inheritdoc />
    public override ImmutableArray<Token> NameSyntax => [DeclarationSyntax.Name];
    
    /// <inheritdoc />
    public override Symbol Substitute(TypeMap map)
        => throw new InvalidOperationException("Substitution reached a variable, which doesn't make sense.");

    /// <inheritdoc />
    // The variable is visible after it's declaration is finished. It
    // is _not_ visible inside its own initializer.
    public override SourceLocation? VisibleFrom => SourceLocation.EmptyAfter(DeclarationSyntax.Location);

    /// <inheritdoc />
    internal override bool IsFinalized => _type is { };

    internal void Finalize(TypeSymbol type)
    {
        Guard.IsState(!IsFinalized);
        _type = type;
    }
}