using System.Buffers;
using System.Collections;
using System.Collections.Concurrent;
using System.Linq.Expressions;
using System.Reflection;
using Mutagen.Bethesda.Plugins.Records;

namespace Mutagen.Bethesda.Plugins.Allocators;

/// <summary>
/// Answers whether any record in a mod, nested ones included, holds a FormKey. A group whose records hold no other
/// records is asked through its cache; the others (cells, worldspaces, topics, quests) are walked, going only where
/// records can sit. The same records as EnumerateMajorRecords visits, about five times faster.
/// Other threads may add records meanwhile: those are seen or not, as when they come a moment later. A top-level group
/// whose records change while it is asked for a FormKey is asked again. A list of records (List, as Mutagen's lists are)
/// that changes while it is gone through is gone through again, so a record that moved when another was taken out isn't
/// missed. A list that keeps changing gives "can't tell", and the ID is left out. Sort, Reverse and RemoveAll move
/// records before List counts the change, so a walk that ends while one of them runs on another thread can miss a record.
/// The allocators rely on this only for IDs going up, which an allocator that never looks would give out anyway; at the
/// end of the range they use no walk (FreeIdSearch).
/// </summary>
internal static class HeldFormKeyLookup
{
    // A property that holds records, or blocks of them: a list or a single one
    private sealed record Slot(Func<object, object?> Get, bool IsList, bool IsFlatGroup)
    {
        // The change count reader of the last list found here, as a property mostly holds lists of one type
        public ListAccess? LastList;
    }

    private sealed record ListAccess(Type Type, Func<object, int>? Changes);

    private static readonly ConcurrentDictionary<Type, Slot[]> _slots = new();

    // Reads a List's count of changes, by the list's type; null for a list that has none
    private static readonly ConcurrentDictionary<Type, Func<object, int>?> _listChanges = new();
    private static readonly MethodInfo _makeGetter = typeof(HeldFormKeyLookup).GetMethod(nameof(MakeGetter), BindingFlags.NonPublic | BindingFlags.Static)!;

    // How often a lookup is tried that another thread's change to the mod broke off
    private const int Tries = 10;

    // How often one list is gone through while other threads keep changing it
    private const int ListTries = 100;

    /// <summary>
    /// Looks for the record in the mod that holds a FormKey. The mod is only asked when some record was ever given it
    /// </summary>
    /// <param name="mod">Mod to look in</param>
    /// <param name="formKey">FormKey to look for</param>
    /// <param name="holder">The record, or null when none holds it</param>
    /// <returns>False if it can't be told, as other threads kept changing the mod</returns>
    public static bool TryFind(IMod mod, FormKey formKey, out IMajorRecordGetter? holder)
    {
        holder = null;
        if (!AssignedFormKeys.Contains(formKey)) return true;
        return Try(() => Find(mod, formKey, trustCaches: AssignedFormKeys.AreCachesRight(formKey)), out holder);
    }

    /// <summary>
    /// The object IDs of all the mod's own records, nested ones included. Null if it can't be told, as other threads kept
    /// changing the mod
    /// </summary>
    public static HashSet<uint>? OwnIds(IMod mod) => Own(mod, new OwnRecords(collectIds: true))?.Ids;

    /// <summary>
    /// The highest object ID of the mod's own records, nested ones included; -1 when it has none. Null if it can't be
    /// told, as other threads kept changing the mod
    /// </summary>
    public static long? OwnMax(IMod mod) => Own(mod, new OwnRecords(collectIds: false))?.Max;

    private static OwnRecords? Own(IMod mod, OwnRecords own)
    {
        return Try(() =>
        {
            own.Clear();
            foreach (var slot in GetSlots(mod.GetType()))
            {
                if (slot.Get(mod) is IGroupCommonGetter group) Walk(group.Records, new FormKey(mod.ModKey, 0), own);
            }
            return own;
        }, out var ret) ? ret : null;
    }

    // What a walk gathers of the mod's own records
    private sealed class OwnRecords
    {
        public readonly HashSet<uint>? Ids;
        public long Max = -1;

        public OwnRecords(bool collectIds) => Ids = collectIds ? new HashSet<uint>() : null;

        public void Add(uint id)
        {
            Ids?.Add(id);
            if (id > Max) Max = id;
        }

        public void Clear()
        {
            Ids?.Clear();
            Max = -1;
        }
    }

    // How often a group is asked for a FormKey while other threads keep changing it
    private const int GroupTries = 1000;

    // The record a top-level group lists under a FormKey. A dictionary being grown can answer "not there" without an
    // error, so the group is asked again until it held still while asked
    private static IMajorRecordGetter? Listed(IGroupGetter group, FormKey formKey)
    {
        if (group.RecordCache is not IChangeCounted counted)
        {
            return group.ContainsKey(formKey) ? group[formKey] : null;
        }
        var wait = new SpinWait();
        for (var i = 0; i < GroupTries; i++)
        {
            var changes = counted.Changes;
            if ((changes & 1) == 0)
            {
                try
                {
                    var listed = group.ContainsKey(formKey) ? group[formKey] : null;
                    // The count is read again only after everything the lookup read
                    Volatile.ReadBarrier();
                    if (counted.Changes == changes) return listed;
                }
                catch (Exception) when (counted.Changes != changes)
                {
                }
            }
            wait.SpinOnce(sleep1Threshold: -1);
        }
        throw new InvalidOperationException("The group kept changing during the lookup");
    }

    // A walk only reads properties and lists: it fails when another thread changes one of them meanwhile
    private static bool Try<T>(Func<T> walk, out T? result)
    {
        var wait = new SpinWait();
        for (var i = 0; i < Tries; i++)
        {
            try
            {
                result = walk();
                return true;
            }
            catch (Exception)
            {
                wait.SpinOnce();
            }
        }
        result = default;
        return false;
    }

    private static IMajorRecordGetter? Find(IMod mod, FormKey formKey, bool trustCaches)
    {
        foreach (var slot in GetSlots(mod.GetType()))
        {
            switch (slot.Get(mod))
            {
                case IGroupGetter group:
                    if (group.Count == 0) continue;
                    if (Listed(group, formKey) is { } listed) return listed;
                    if (slot.IsFlatGroup && trustCaches) continue;
                    // The copy of its records that the walk takes isn't disturbed by records being added
                    if (Walk(group.Records, formKey) is { } inGroup) return inGroup;
                    break;
                case IGroupCommonGetter list:
                    if (Walk(list.Records, formKey) is { } inList) return inList;
                    break;
            }
        }
        return null;
    }

    // The record with the FormKey; or null, with all records of its ModKey put into own when that is given
    private static IMajorRecordGetter? Walk(IEnumerable<object> items, FormKey formKey, OwnRecords? own = null, Slot? from = null)
    {
        Type? type = null;
        Slot[] slots = [];
        switch (items)
        {
            case IReadOnlyList<object> list:
                // A record that was there all along isn't in a list that is empty now
                if (list.Count == 0) return null;
                if (ListChanges(list.GetType(), from) is { } changesOf && list is ICollection whole)
                {
                    // Gone through directly; when it changed meanwhile, copied while it holds still and the copy gone
                    // through. List lowers its count before it moves records down, and counts the change after.
                    // What was gathered of own records before stays true
                    var wait = new SpinWait();
                    for (var tries = 0; tries < ListTries; tries++)
                    {
                        var changes = changesOf(list);
                        var size = list.Count;
                        Volatile.ReadBarrier();
                        if (tries == 0)
                        {
                            for (var i = 0; i < list.Count; i++)
                            {
                                if (Look(list[i], formKey, own, ref type, ref slots) is { } found) return found;
                            }
                            Volatile.ReadBarrier();
                            if (list.Count >= size && changesOf(list) == changes) return null;
                        }
                        else if (Copied(whole, size, changes, changesOf) is { } held)
                        {
                            try
                            {
                                for (var i = 0; i < size; i++)
                                {
                                    if (Look(held[i], formKey, own, ref type, ref slots) is { } found) return found;
                                }
                                return null;
                            }
                            finally
                            {
                                ArrayPool<object?>.Shared.Return(held, clearArray: true);
                            }
                        }
                        wait.SpinOnce(sleep1Threshold: -1);
                    }
                    throw new InvalidOperationException("The list kept changing during the lookup");
                }
                var count = list.Count;
                for (var i = 0; i < list.Count; i++)
                {
                    if (Look(list[i], formKey, own, ref type, ref slots) is { } found) return found;
                }
                // With one taken out, another may have moved past the loop
                if (list.Count < count) throw new InvalidOperationException("The list was changed during the lookup");
                return null;
            case ICollection collection:
                // A group's records: going through them directly would throw as soon as another thread adds one
                var copy = ArrayPool<object?>.Shared.Rent(collection.Count + 256);
                try
                {
                    Array.Clear(copy);
                    collection.CopyTo(copy, 0);
                    foreach (var item in copy)
                    {
                        if (Look(item, formKey, own, ref type, ref slots) is { } found) return found;
                    }
                    return null;
                }
                finally
                {
                    ArrayPool<object?>.Shared.Return(copy, clearArray: true);
                }
            default:
                foreach (var item in items)
                {
                    if (Look(item, formKey, own, ref type, ref slots) is { } found) return found;
                }
                return null;
        }
    }

    // type and slots: the last item's, as neighbours are mostly of one type
    private static IMajorRecordGetter? Look(object? item, FormKey formKey, OwnRecords? own, ref Type? type, ref Slot[] slots)
    {
        if (item == null) return null;
        if (item is MajorRecord record)
        {
            if (own == null)
            {
                if (record.FormKey.ID == formKey.ID && record.FormKey == formKey) return record;
            }
            else if (record.FormKey.ModKey == formKey.ModKey)
            {
                own.Add(record.FormKey.ID);
            }
        }
        if (item.GetType() != type)
        {
            type = item.GetType();
            slots = GetSlots(type);
        }
        foreach (var slot in slots)
        {
            switch (slot.Get(item))
            {
                case null:
                    break;
                case IEnumerable<object> nested when slot.IsList:
                    if (Walk(nested, formKey, own, slot) is { } inNested) return inNested;
                    break;
                case { } single:
                    Type? singleType = null;
                    Slot[] singleSlots = [];
                    if (Look(single, formKey, own, ref singleType, ref singleSlots) is { } inSingle) return inSingle;
                    break;
            }
        }
        return null;
    }

    // The list's records, copied while it didn't change; null if it did
    private static object?[]? Copied(ICollection list, int size, int changes, Func<object, int> changesOf)
    {
        var copy = ArrayPool<object?>.Shared.Rent(size + 256);
        try
        {
            list.CopyTo(copy, 0);
            Volatile.ReadBarrier();
            if (list.Count == size && changesOf(list) == changes) return copy;
        }
        catch (ArgumentException)
        {
            // It grew past the copy
        }
        ArrayPool<object?>.Shared.Return(copy, clearArray: true);
        return null;
    }

    // List counts every change it makes in _version
    private static Func<object, int>? ListChanges(Type type, Slot? from)
    {
        if (from?.LastList is { } last && last.Type == type) return last.Changes;
        var changes = ListChanges(type);
        if (from != null) from.LastList = new ListAccess(type, changes);
        return changes;
    }

    private static Func<object, int>? ListChanges(Type type) => _listChanges.GetOrAdd(type, static t =>
    {
        var list = t;
        while (list != null && !(list.IsGenericType && list.GetGenericTypeDefinition() == typeof(List<>))) list = list.BaseType;
        if (list?.GetField("_version", BindingFlags.NonPublic | BindingFlags.Instance) is not { FieldType: var fieldType } field
            || fieldType != typeof(int))
        {
            return null;
        }
        var owner = Expression.Parameter(typeof(object));
        return Expression.Lambda<Func<object, int>>(Expression.Field(Expression.Convert(owner, list), field), owner).Compile();
    });

    private static Slot[] GetSlots(Type type) => _slots.GetOrAdd(type, static t => t
        .GetProperties(BindingFlags.Public | BindingFlags.Instance)
        .Where(p => p.GetMethod is { IsPublic: true } && p.GetIndexParameters().Length == 0)
        .Select(p => (Property: p, Item: ListItem(p.PropertyType), IsGroup: typeof(IGroupCommonGetter).IsAssignableFrom(p.PropertyType)))
        .Where(x => x.IsGroup || HoldsRecords(x.Item ?? x.Property.PropertyType))
        .Select(x => new Slot(
            (Func<object, object?>)_makeGetter.MakeGenericMethod(x.Property.DeclaringType!, x.Property.PropertyType).Invoke(null, [x.Property.GetMethod])!,
            IsList: x.Item != null,
            IsFlatGroup: x.IsGroup && IsFlat(x.Property.PropertyType)))
        .ToArray());

    private static bool HoldsRecords(Type type) => type.IsClass || type.IsInterface
        ? typeof(IMajorRecordGetterEnumerable).IsAssignableFrom(type)
        : false;

    private static Type? ListItem(Type type) => type.GetInterfaces()
        .FirstOrDefault(x => x.IsGenericType && x.GetGenericTypeDefinition() == typeof(IReadOnlyList<>))?
        .GetGenericArguments()[0];

    // Whether no record class that fits the group has a place for other records
    private static bool IsFlat(Type groupType)
    {
        var recordType = groupType.GetInterfaces()
            .First(x => x.IsGenericType && x.GetGenericTypeDefinition() == typeof(IGroupCommonGetter<>))
            .GetGenericArguments()[0];
        if (!recordType.IsAbstract) return recordType.IsSubclassOf(typeof(MajorRecord)) && GetSlots(recordType).Length == 0;
        return recordType.Assembly.GetTypes()
            .Where(x => !x.IsAbstract && recordType.IsAssignableFrom(x))
            .All(x => GetSlots(x).Length == 0);
    }

    private static Func<object, object?> MakeGetter<TOwner, TValue>(MethodInfo getter)
        where TOwner : class
    {
        var typed = getter.CreateDelegate<Func<TOwner, TValue>>();
        return owner => typed((TOwner)owner);
    }
}
