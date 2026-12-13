using System.Diagnostics;
using AxlCompiler.Binding.BoundTree;

namespace AxlCompiler.Symbols;

public union BodyOwner(FunSymbol, ConstSymbol) : IEquatable<BodyOwner>
{
    public Compilation Compilation => Symbol.Compilation;
    
    public Symbol Symbol => (Symbol)Value;

    public BoundBody Body => this switch
    {
        FunSymbol fun => fun.Definition.Body
                         ?? throw new InvalidOperationException($"'{fun.Name}' has no body to own."),
        ConstSymbol @const => @const.Definition.Body,
        null => throw new UnreachableException(),
    };

    /// <inheritdoc />
    public bool Equals(BodyOwner other)
    {
        return Equals(Value, other.Value);
    }

    /// <inheritdoc />
    public override bool Equals(object? obj)
    {
        return obj is BodyOwner other && Equals(other);
    }

    /// <inheritdoc />
    public override int GetHashCode()
    {
        return (Value != null ? Value.GetHashCode() : 0);
    }
}