using AxlCompiler.Symbols;

namespace AxlCompiler.Binding.BoundTree;

/// <summary>
/// An expression that can be interpreted both as a value or as a type.
/// If not handled otherwise, it should be interpreted as the value
/// per default.
/// </summary>
/// <example>
/// <code>
/// struct A { Color: Color; }
/// </code>
/// Inside <c>A</c>, <c>Color.Black</c> might refer to
/// a static field on the type Color and <c>Color.GetHue()</c>
/// might refer to the field Color.
/// </example>
public sealed class BoundValueOrType : BoundValue
{
    public BoundValue AsValue { get; }
    
    public BoundType AsType { get; }

    /// <inheritdoc />
    public override TypeSymbol Type => AsType.Type;
    

    public BoundValueOrType(BoundValue asValue, BoundType asType)
        : base(asValue.Syntax)
    {
        Guard.MustBe(asValue.Syntax == asType.Syntax);
        Guard.MustBe(asValue.Type == asType.Type);
        
        AsValue = asValue;
        AsType = asType;
    }

    public override IEnumerable<BoundStmt> GetChildren()
        => [AsValue];
}