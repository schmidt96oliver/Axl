using System.Collections.Immutable;
using AxlCompiler.Symbols;
using AxlCompiler.Syntax;

namespace AxlCompiler.Binding.BoundTree;

public sealed class BoundSwitch(BoundValue subject, ImmutableArray<BoundSwitchArm> arms, TypeSymbol type, SyntaxNode? syntax = null)
    : BoundValue(syntax)
{
    public BoundValue Subject { get; } = subject;
    public ImmutableArray<BoundSwitchArm> Arms { get; } = arms;

    /// <inheritdoc /> 
    public override TypeSymbol Type { get; } = type;

    public override IEnumerable<BoundStmt> GetChildren()
        => [Subject, .. Arms.Select(arm => arm.Value)];
}

public sealed class BoundSwitchArmLabel(BoundPattern? pattern, SyntaxNode? syntax = null)
{
    /// <summary>
    /// <c>null</c> for the `else` label.
    /// </summary>
    public BoundPattern? Pattern { get; } = pattern;
    
    public SyntaxNode? Syntax { get; } = syntax;
}

public sealed class BoundSwitchArm(BoundSwitchArmLabel label, BoundValue value, SyntaxNode? syntax = null)
{
    public BoundSwitchArmLabel Label { get; } = label;
    public BoundValue Value { get; } = value;
    public SyntaxNode? Syntax { get; } = syntax;
}