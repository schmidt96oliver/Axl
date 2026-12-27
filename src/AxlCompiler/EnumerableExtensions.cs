using System.Collections.Immutable;

namespace AxlCompiler;

public static class EnumerableExtensions
{
    extension<T>(ImmutableArray<T> array)
    {
        public int FindFirstIndex(Func<T, bool> predicate)
        {
            for (var i = 0; i < array.Length; i++)
            {
                if (predicate(array[i]))
                    return i;
            }

            return -1;
        }
    }

    extension<T>(IEnumerable<T> enumerable)
    {
        public int FindFirstIndex(Func<T, bool> predicate)
        {
            var i = 0;
            foreach (var item in enumerable)
            {
                if (predicate(item))
                    return i;
                i++;
            }

            return -1;
        }
        
        public int FindLastIndex(Func<T, bool> predicate)
        {
            var array = enumerable.ToArray();
            for (var i = array.Length - 1; i >= 0; i--)
            {
                if (predicate(array[i]))
                    return i;
            }

            return -1;
        }
        
        public int FindFirstIndex(T item)
        {
            var i = 0;
            foreach (var search in enumerable)
            {
                if (Equals(search, item))
                    return i;
                i++;
            }

            return -1;
        }
    }
}