namespace AxlCompiler.Symbols;

public union BodyOwner(FunSymbol, ConstSymbol) : IEquatable<BodyOwner>
{
    public Compilation Compilation => Symbol.Compilation;
    
    public Symbol Symbol => (Symbol)Value;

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