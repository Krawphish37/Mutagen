using Loqui;
using Noggog;
using static Loqui.EqualsMaskHelper;

namespace Mutagen.Bethesda.Plugins.Records;

/// <summary>
/// Used by the generated GetEqualsMask functions, in place of Loqui's EqualsMaskHelper:
/// - for objects held as a base class or an interface: two of different classes are never equal, also where the masks
///   of both have no field that differs (two of Starfield's terminal menu item targets without fields)
/// - for two dimensional arrays: with OnlyFailures, Loqui calls two equal ones different
/// </summary>
public static class MutagenEqualsMaskHelper
{
    private static bool IsSameClass(object? lhs, object? rhs)
    {
        if (lhs is ILoquiObject l && rhs is ILoquiObject r)
        {
            // An object and its overlay have the same one
            return l.Registration.ClassType == r.Registration.ClassType;
        }
        return true;
    }

    private static (bool Equal, M? Mask) Compare<T, M>(T lhs, T rhs, Func<T, T, M> maskGetter)
        where M : class, IMask<bool>
    {
        if (lhs == null || rhs == null) return (lhs == null && rhs == null, null);
        var mask = maskGetter(lhs, rhs);
        return (IsSameClass(lhs, rhs) && mask.All(b => b), mask);
    }

    public static MaskItem<bool, M?>? EqualsHelper<T, M>(
        T? lhs,
        T? rhs,
        Func<T, T, Include, M> maskGetter,
        Include include)
        where T : class
        where M : class, IMask<bool>
    {
        var (equal, mask) = Compare<T?, M>(lhs, rhs, (l, r) => maskGetter(l!, r!, include));
        return !equal || include == Include.All ? new MaskItem<bool, M?>(equal, mask) : null;
    }

    public static MaskItem<bool, IEnumerable<MaskItemIndexed<bool, M?>>?>? CollectionEqualsHelper<T, M>(
        this IEnumerable<T>? lhs,
        IEnumerable<T>? rhs,
        Func<T, T, M> maskGetter,
        Include include)
        where M : class, IMask<bool>
    {
        if (lhs == null || rhs == null)
        {
            var bothNull = lhs == null && rhs == null;
            return !bothNull || include == Include.All
                ? new MaskItem<bool, IEnumerable<MaskItemIndexed<bool, M?>>?>(bothNull, null)
                : null;
        }

        var equal = true;
        var index = 0;
        var entries = new List<MaskItemIndexed<bool, M?>>();
        using var l = lhs.GetEnumerator();
        using var r = rhs.GetEnumerator();
        while (true)
        {
            var hasLhs = l.MoveNext();
            var hasRhs = r.MoveNext();
            if (hasLhs != hasRhs) equal = false;
            if (!hasLhs || !hasRhs) break;
            var (entryEqual, mask) = Compare(l.Current, r.Current, maskGetter);
            equal &= entryEqual;
            if (!entryEqual || include == Include.All)
            {
                entries.Add(new MaskItemIndexed<bool, M?>(index, entryEqual, mask));
            }
            index++;
        }

        return !equal || include == Include.All
            ? new MaskItem<bool, IEnumerable<MaskItemIndexed<bool, M?>>?>(equal, entries)
            : null;
    }

    public static MaskItem<bool, IEnumerable<MaskItemIndexed<K, bool, M?>>?>? DictEqualsHelper<K, T, M>(
        IReadOnlyDictionary<K, T> lhs,
        IReadOnlyDictionary<K, T> rhs,
        Func<K, T, T, M> maskGetter,
        Include include)
        where M : class, IMask<bool>
    {
        return KeyedEqualsHelper(lhs, rhs.Count, k => rhs.TryGetValue(k, out var item) ? (true, item) : default, maskGetter, include);
    }

    public static MaskItem<bool, IEnumerable<MaskItemIndexed<K, bool, M?>>?>? CacheEqualsHelper<K, T, M>(
        IReadOnlyCache<T, K> lhs,
        IReadOnlyCache<T, K> rhs,
        Func<K, T, T, M> maskGetter,
        Include include)
        where M : class, IMask<bool>
    {
        return KeyedEqualsHelper(
            lhs.Select(kv => new KeyValuePair<K, T>(kv.Key, kv.Value)),
            rhs.Count,
            k => rhs.ContainsKey(k) ? (true, rhs[k]) : default,
            maskGetter,
            include);
    }

    private static MaskItem<bool, IEnumerable<MaskItemIndexed<K, bool, M?>>?>? KeyedEqualsHelper<K, T, M>(
        IEnumerable<KeyValuePair<K, T>> lhs,
        int rhsCount,
        Func<K, (bool Has, T Item)> rhs,
        Func<K, T, T, M> maskGetter,
        Include include)
        where M : class, IMask<bool>
    {
        var lhsCount = 0;
        var equal = true;
        var entries = new List<MaskItemIndexed<K, bool, M?>>();
        foreach (var (key, item) in lhs)
        {
            lhsCount++;
            var (has, rhsItem) = rhs(key);
            if (!has)
            {
                equal = false;
                continue;
            }
            var (entryEqual, mask) = Compare(item, rhsItem, (l, r) => maskGetter(key, l, r));
            equal &= entryEqual;
            if (!entryEqual || include == Include.All)
            {
                entries.Add(new MaskItemIndexed<K, bool, M?>(key, entryEqual, mask));
            }
        }
        equal &= lhsCount == rhsCount;

        return !equal || include == Include.All
            ? new MaskItem<bool, IEnumerable<MaskItemIndexed<K, bool, M?>>?>(equal, entries)
            : null;
    }

    public static MaskItem<bool, IEnumerable<MaskItemIndexed<P2Int, bool, M?>>?>? Array2dEqualsHelper<T, M>(
        IReadOnlyArray2d<T>? lhs,
        IReadOnlyArray2d<T>? rhs,
        Func<T, T, M> maskGetter,
        Include include)
        where M : class, IMask<bool>
    {
        var ret = EqualsMaskHelper.Array2dEqualsHelper(lhs, rhs, maskGetter, include);
        return IsFalseFailure(ret?.Overall, ret?.Specific, include) ? null : ret;
    }

    public static MaskItem<bool, IEnumerable<(P2Int Index, bool EqualValues)>?>? Array2dEqualsHelper<T>(
        IReadOnlyArray2d<T>? lhs,
        IReadOnlyArray2d<T>? rhs,
        Func<T, T, bool> maskGetter,
        Include include)
    {
        var ret = EqualsMaskHelper.Array2dEqualsHelper(lhs, rhs, maskGetter, include);
        return IsFalseFailure(ret?.Overall, ret?.Specific, include) ? null : ret;
    }

    // With OnlyFailures, Loqui's answer is "different" as soon as one pair is equal. It lists the pairs that differ,
    // so without any the arrays are equal. (Arrays of different sizes have no list.)
    private static bool IsFalseFailure<TPair>(bool? overall, IEnumerable<TPair>? pairs, Include include)
    {
        return include == Include.OnlyFailures && overall == false && pairs != null && !pairs.Any();
    }
}
