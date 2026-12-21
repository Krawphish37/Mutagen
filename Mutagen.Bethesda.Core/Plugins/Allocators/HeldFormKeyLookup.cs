using System.Collections.Concurrent;
using System.Reflection;
using Mutagen.Bethesda.Plugins.Records;

namespace Mutagen.Bethesda.Plugins.Allocators;

/// <summary>
/// Answers whether any record in a mod, nested ones included, holds a FormKey. A group whose records hold no other
/// records is asked through its cache; the others (cells, worldspaces, topics, quests) are walked, going only where
/// records can sit. The same records as EnumerateMajorRecords visits, about five times faster.
/// </summary>
internal static class HeldFormKeyLookup
{
    // A property that holds records, or blocks of them: a list or a single one
    private sealed record Slot(Func<object, object?> Get, bool IsList, bool IsFlatGroup);

    private static readonly ConcurrentDictionary<Type, Slot[]> _slots = new();
    private static readonly MethodInfo _makeGetter = typeof(HeldFormKeyLookup).GetMethod(nameof(MakeGetter), BindingFlags.NonPublic | BindingFlags.Static)!;

    /// <param name="mod">Mod to look in</param>
    /// <param name="formKey">FormKey to look for</param>
    /// <param name="trustCaches">False when a record may sit in a group's cache under a FormKey it no longer has</param>
    public static bool IsHeld(IMod mod, FormKey formKey, bool trustCaches) => Find(mod, formKey, trustCaches) != null;

    /// <summary>
    /// The record in the mod that holds a FormKey, or null. The mod is only asked when some record was ever given it
    /// </summary>
    public static IMajorRecordGetter? Holder(IMod mod, FormKey formKey) => AssignedFormKeys.Contains(formKey)
        ? Find(mod, formKey, trustCaches: !AssignedFormKeys.AnyChanged)
        : null;

    private static IMajorRecordGetter? Find(IMod mod, FormKey formKey, bool trustCaches)
    {
        foreach (var slot in GetSlots(mod.GetType()))
        {
            switch (slot.Get(mod))
            {
                case IGroupGetter group:
                    if (group.Count == 0) continue;
                    if (group.ContainsKey(formKey)) return group[formKey];
                    if (slot.IsFlatGroup && trustCaches) continue;
                    if (Walk(group.Records, formKey) is { } inGroup) return inGroup;
                    break;
                case IGroupCommonGetter list:
                    if (Walk(list.Records, formKey) is { } inList) return inList;
                    break;
            }
        }
        return null;
    }

    private static IMajorRecordGetter? Walk(IEnumerable<object> items, FormKey formKey)
    {
        Type? type = null;
        Slot[] slots = [];
        if (items is IReadOnlyList<object> list)
        {
            for (var i = 0; i < list.Count; i++)
            {
                if (Look(list[i], formKey, ref type, ref slots) is { } found) return found;
            }
            return null;
        }
        foreach (var item in items)
        {
            if (Look(item, formKey, ref type, ref slots) is { } found) return found;
        }
        return null;
    }

    // type and slots: the last item's, as neighbours are mostly of one type
    private static IMajorRecordGetter? Look(object item, FormKey formKey, ref Type? type, ref Slot[] slots)
    {
        if (item is MajorRecord record && record.FormKey.ID == formKey.ID && record.FormKey == formKey) return record;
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
                    if (Walk(nested, formKey) is { } inNested) return inNested;
                    break;
                case { } single:
                    Type? singleType = null;
                    Slot[] singleSlots = [];
                    if (Look(single, formKey, ref singleType, ref singleSlots) is { } inSingle) return inSingle;
                    break;
            }
        }
        return null;
    }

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
