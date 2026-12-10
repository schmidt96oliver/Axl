using System.Collections.Immutable;
using AxlCompiler.Binding.BoundTree;
using AxlCompiler.Syntax;
using AxlCompiler.Syntax.Tree;

namespace AxlCompiler.Symbols;

public class PatternVariableSymbol(Symbol owner, TypeSymbol type, LetPatternSyntax patternSyntax)
    : LocalSymbol(patternSyntax.Name.Text.ToString(), owner)
{
    public LetPatternSyntax PatternSyntax { get; } = patternSyntax;

    /// <inheritdoc />
    public override PlaceKind PlaceKind => PlaceKind.ReadOnlyPlace;
    
    public override TypeSymbol Type { get; } = type;

    /// <inheritdoc />
    public override ImmutableArray<SyntaxNode> DeclaringSyntax => [PatternSyntax];

    /// <inheritdoc />
    public override ImmutableArray<Token> NameSyntax => [PatternSyntax.Name];
    
    /// <inheritdoc />
    public override Symbol Substitute(TypeMap map)
        => throw new InvalidOperationException("Substitution reached a variable, which doesn't make sense.");
}