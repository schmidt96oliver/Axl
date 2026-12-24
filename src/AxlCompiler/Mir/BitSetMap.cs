using System.Collections.Frozen;
using System.Collections.Immutable;

namespace AxlCompiler.Mir;

/// <summary>
/// Gives each item a fixed index, so <see cref="BitSet"/>s can be used
/// as sets of items. All item-level questions go through here.
/// </summary>
public sealed class BitSetMap<T> where T : notnull
{
    private readonly ImmutableArray<T> _items;
    private readonly FrozenDictionary<T, int> _indexByItem;
    private readonly BitSet _complete;

    public BitSetMap(params ImmutableArray<T> items)
    {
        _items = items;
        _indexByItem = items.Index().ToFrozenDictionary(pair => pair.Item, pair => pair.Index);
        _complete = BitSet.AllBelow(items.Length);
    }

    public bool Contains(BitSet set, T item)
        => set.Contains(_indexByItem[item]);

    public BitSet With(BitSet set, T item)
        => set.With(_indexByItem[item]);
    
    public BitSet Without(BitSet set, T item)
        => set.Without(_indexByItem[item]);

    /// <summary>Whether every item of this map is in <paramref name="set"/>.</summary>
    public bool IsComplete(BitSet set)
        => set.IsSupersetOf(_complete);

    /// <summary>The items in <paramref name="set"/>, in declaration order.</summary>
    public IEnumerable<T> Items(BitSet set)
        => set.Indices().Select(index => _items[index]);

    /// <summary>The items not in <paramref name="set"/>, in declaration order.</summary>
    public IEnumerable<T> MissingItems(BitSet set)
        => _items.Where((_, index) => !set.Contains(index));

    public BitSet SetOf(params IEnumerable<T> items) 
        => BitSet.Of(items.Select(item => _indexByItem[item]));
}