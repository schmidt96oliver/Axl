using System.Diagnostics;
using System.Numerics;

namespace AxlCompiler.Mir;

/// <summary>
/// An immutable set of non-negative indices. Knows nothing about what
/// the indices mean; use <see cref="BitSetMap{T}"/> to talk about items.
/// <c>default(BitSet)</c> is <see cref="Empty"/>.
/// </summary>
public readonly struct BitSet : IEquatable<BitSet>
{
    public static readonly BitSet Empty = new(BigInteger.Zero);

    // Invariant: never negative. A negative BigInteger has infinitely
    // many set bits, which would make Indices() loop forever.
    private readonly BigInteger _bits;

    private BitSet(BigInteger bits)
    {
        Debug.Assert(bits.Sign >= 0);
        _bits = bits;
    }

    public static BitSet Of(params IEnumerable<int> indices)
    {
        var bits = BigInteger.Zero;
        foreach (var index in indices)
            bits |= Bit(index);
        return new BitSet(bits);
    }
    
    /// <summary>The set { 0, 1, ..., count - 1 }.</summary>
    public static BitSet AllBelow(int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        return new BitSet((BigInteger.One << count) - 1);
    }

    public bool IsEmpty => _bits.IsZero;

    public bool Contains(int index)
        => !(_bits & Bit(index)).IsZero;

    public BitSet With(int index)
        => new(_bits | Bit(index));
    
    public BitSet Without(int index)
        => new(_bits & ~Bit(index));

    public bool IsSupersetOf(BitSet other)
        => (_bits & other._bits) == other._bits;

    public IEnumerable<int> Indices()
    {
        var bits = _bits;
        while (!bits.IsZero)
        {
            yield return (int)BigInteger.TrailingZeroCount(bits);
            bits &= bits - 1; // Clears the lowest set bit.
        }
    }

    public static BitSet operator &(BitSet left, BitSet right) => new(left._bits & right._bits);
    public static BitSet operator |(BitSet left, BitSet right) => new(left._bits | right._bits);

    public static bool operator ==(BitSet left, BitSet right) => left.Equals(right);
    public static bool operator !=(BitSet left, BitSet right) => !left.Equals(right);

    public bool Equals(BitSet other) => _bits.Equals(other._bits);
    public override bool Equals(object? obj) => obj is BitSet other && Equals(other);
    public override int GetHashCode() => _bits.GetHashCode();

    private static BigInteger Bit(int index)
    {
        // A negative shift on BigInteger silently shifts right, so guard it.
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        return BigInteger.One << index;
    }
}