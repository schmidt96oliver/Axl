using AxlCompiler.Binding.BoundTree;
using AxlCompiler.Text;

namespace AxlCompiler.Symbols;

public closed class LocalSymbol(string name, Symbol owner)
    : Symbol(owner.Compilation, name, owner)
{
    public abstract PlaceKind PlaceKind { get; }
    
    public abstract TypeSymbol Type { get; }

    /// <summary>
    /// The location after which this local is visible and usable. Only
    /// the <see cref="SourceLocation.Start"/> property is used. The range
    /// is ignored. <c>null</c> means, that the local is visible, where it
    /// was declared.
    /// <para>
    /// Note: Locals are created before they are usable to enable bindings
    /// inside blocks and expressions (via pattern bindings). On syntax positions
    /// before <see cref="VisibleFrom"/>, <see cref="IsFinalized"/> is expected
    /// to be <c>false</c> and thus this local should not be used. Lookup uses
    /// this property to filter by position.
    /// </para>
    /// </summary>
    public abstract SourceLocation? VisibleFrom { get; }

    /// <summary>
    /// <c>true</c>, if <see cref="Type"/> is available. <c>false</c>, otherwise.
    /// <para>
    /// Note: Locals are forward declared inside their block and only binding
    /// the declaring syntax determines their type. This property is always <c>true</c>
    /// after binding is complete and thus only used during block binding.
    /// </para>
    /// </summary>
    internal abstract bool IsFinalized { get; }

    /// <inheritdoc />
    public override bool IsConcrete => Type.IsConcrete;

    /// <summary>
    /// Locals can always be written in source code.
    /// </summary>
    public override bool CanBeReferencedByName => true;
}