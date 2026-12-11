using System.Collections.Immutable;
using AxlCompiler.Binding.BoundTree;
using AxlCompiler.Syntax;
using AxlCompiler.Syntax.Tree;
using AxlCompiler.Text;

namespace AxlCompiler.Symbols;

public class PatternVariableSymbol(Symbol owner, LetPatternSyntax patternSyntax)
    : LocalSymbol(patternSyntax.Name.Text.ToString(), owner)
{
    private TypeSymbol? _type = null;
    
    public LetPatternSyntax PatternSyntax { get; } = patternSyntax;

    /// <inheritdoc />
    public override PlaceKind PlaceKind => PlaceKind.ReadOnlyPlace;

    public override TypeSymbol Type => _type ?? throw new InvalidOperationException("This local is not yet finalized.");

    /// <inheritdoc />
    public override ImmutableArray<SyntaxNode> DeclaringSyntax => [PatternSyntax];

    /// <inheritdoc />
    public override ImmutableArray<Token> NameSyntax => [PatternSyntax.Name];
    
    /// <inheritdoc />
    public override Symbol Substitute(TypeMap map)
        => throw new InvalidOperationException("Substitution reached a variable, which doesn't make sense.");

    /// <inheritdoc />
    // The pattern variable is visible after the let pattern.
    public override SourceLocation? VisibleFrom => SourceLocation.EmptyAfter(PatternSyntax.Location);

    /// <inheritdoc />
    internal override bool IsFinalized => _type is { };

    internal void Finalize(TypeSymbol type)
    {
        Guard.IsState(!IsFinalized);
        _type = type;
    }
}