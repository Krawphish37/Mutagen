using System.Collections.Concurrent;
using System.Linq.Expressions;
using System.Reflection;
using Mutagen.Bethesda.Plugins.Records;

namespace Mutagen.Bethesda.Plugins.Allocators;

/// <summary>
/// Finds out whether a record that was put into a mod lately has a FormKey, without going through all its records: the
/// top-level groups are asked directly, and of the lists of nested records only those are gone through that changed since
/// they were last seen here. List counts its changes. A record that is renumbered where it is changes no list: for that the
/// whole mod has to be gone through (ModIds). Not seen: a record written into a list through CollectionsMarshal.AsSpan, which
/// List doesn't count. Used with the mod locked
/// </summary>
internal sealed class NestedRecords
{
    // A property of a mod or a record that can hold records. IsFlat: a group whose records can't hold others
    private sealed record Place(Func<object, object?> Get, bool IsList, bool IsFlat);

    private static readonly ConcurrentDictionary<Type, Place[]> _places = new();

    // Reads a List's count of changes, by the type of the list; null for a type that has none
    private static readonly ConcurrentDictionary<Type, Func<object, int>?> _changes = new();

    private static readonly MethodInfo _makeGetter = typeof(NestedRecords).GetMethod(nameof(MakeGetter), BindingFlags.NonPublic | BindingFlags.Static)!;

    // What was seen of a record that can hold others, or of a list: what it holds sits in the same order below it. Each part
    // is only good for the object it was made for
    private sealed class Seen
    {
        public object? Of;
        public Place[] Places = [];
        public Seen?[] Below = [];
        public int Changes;
        public int Count;
        public Func<object, int>? ChangesOf;
    }

    private readonly IMod _mod;
    private readonly ModKey _modKey;
    private readonly Seen _seen = new();
    private readonly Action<uint> _nested;

    // Whether another thread changed a list or a group while it was gone through
    private bool _missed;

    /// <param name="mod">The mod</param>
    /// <param name="modKey">Its ModKey</param>
    /// <param name="nested">Gets the IDs of own nested records that came in</param>
    public NestedRecords(IMod mod, ModKey modKey, Action<uint> nested)
    {
        _mod = mod;
        _modKey = modKey;
        _nested = nested;
    }

    /// <summary>
    /// Whether a record in a top-level group has the FormKey. If not, the IDs of all own nested records that came in are handed
    /// over. Null if another thread changed a list or a group meanwhile: those of all others are handed over then
    /// </summary>
    public bool? Find(FormKey formKey)
    {
        _missed = false;
        var places = PlacesOf(_mod.GetType());
        foreach (var place in places)
        {
            // A record that was renumbered in its group is still listed under its old FormKey
            if (place.Get(_mod) is IGroupGetter group && group.ContainsKey(formKey) && group[formKey].FormKey == formKey) return true;
        }
        if (_seen.Below.Length != places.Length) _seen.Below = new Seen?[places.Length];
        for (var i = 0; i < places.Length; i++)
        {
            if (places[i].IsFlat || places[i].Get(_mod) is not IGroupCommonGetter group) continue;
            var below = SeenOf(group, ref _seen.Below[i]);
            var at = 0;
            try
            {
                foreach (var record in group.Records)
                {
                    if (at == below.Below.Length) Array.Resize(ref below.Below, Math.Max(4, at * 2));
                    EnterRecord(record, ref below.Below[at++]);
                }
            }
            catch (Exception)
            {
                _missed = true;
            }
        }
        return _missed ? null : false;
    }

    /// <summary>
    /// Whether a top-level group lists a record under the FormKey, whatever FormKey the record has by now. Not if it lists it
    /// under its new one too: then nothing is lost with this place
    /// </summary>
    public static bool IsKey(IMod mod, FormKey formKey)
    {
        foreach (var place in PlacesOf(mod.GetType()))
        {
            if (place.Get(mod) is not IGroupGetter group || !group.ContainsKey(formKey)) continue;
            var record = group[formKey];
            if (record.FormKey == formKey || !group.ContainsKey(record.FormKey) || !ReferenceEquals(group[record.FormKey], record)) return true;
        }
        return false;
    }

    private static Seen SeenOf(object of, ref Seen? seen)
    {
        if (seen != null && ReferenceEquals(seen.Of, of)) return seen;
        return seen = new Seen { Of = of, Changes = -1 };
    }

    private void EnterRecord(object record, ref Seen? at)
    {
        var seen = SeenOf(record, ref at);
        if (seen.Changes < 0)
        {
            seen.Places = PlacesOf(record.GetType());
            seen.Below = new Seen?[seen.Places.Length];
            seen.Changes = 0;
        }
        for (var i = 0; i < seen.Places.Length; i++)
        {
            switch (seen.Places[i].Get(record))
            {
                case null:
                    break;
                case IReadOnlyList<object> list when seen.Places[i].IsList:
                    EnterList(list, ref seen.Below[i]);
                    break;
                case { } single:
                    Note(single);
                    EnterRecord(single, ref seen.Below[i]);
                    break;
            }
        }
    }

    private void EnterList(IReadOnlyList<object> list, ref Seen? at)
    {
        var count = list.Count;
        if (count == 0) return;
        var seen = SeenOf(list, ref at);
        var changesOf = seen.Changes < 0 ? ChangesOf(list.GetType()) : seen.ChangesOf;
        // Read before the records: a change meanwhile makes the list a changed one next time
        var changes = changesOf?.Invoke(list) ?? -1;
        if (changes < 0 || changes != seen.Changes || count != seen.Count)
        {
            var holders = false;
            var whole = true;
            Type? type = null;
            try
            {
                for (var i = 0; i < count; i++)
                {
                    object? item = list[i];
                    if (item == null)
                    {
                        // List counts an added record before it stores it: it may be on its way in
                        whole = false;
                        continue;
                    }
                    Note(item);
                    if (item.GetType() != type)
                    {
                        type = item.GetType();
                        holders |= PlacesOf(type).Length != 0;
                    }
                }
                // Another thread changed it meanwhile: a record may have moved past the loop
                if (changesOf != null && changesOf(list) != changes)
                {
                    whole = false;
                    _missed = true;
                }
            }
            catch (ArgumentOutOfRangeException)
            {
                whole = false;
                _missed = true;
            }
            if (!holders) seen.Below = [];
            else if (seen.Below.Length < count) Array.Resize(ref seen.Below, Math.Max(count, seen.Below.Length * 2));
            seen.ChangesOf = changesOf;
            seen.Count = count;
            // Otherwise it is gone through again next time
            seen.Changes = whole ? changes : -1;
        }
        if (seen.Below.Length == 0) return;
        try
        {
            for (var i = 0; i < count; i++)
            {
                if (list[i] is { } item) EnterRecord(item, ref seen.Below[i]);
            }
        }
        catch (ArgumentOutOfRangeException)
        {
            _missed = true;
        }
    }

    private void Note(object? item)
    {
        if (item is IMajorRecordGetter record && record.FormKey.ModKey == _modKey) _nested(record.FormKey.ID);
    }

    // List counts every change it makes in _version
    private static Func<object, int>? ChangesOf(Type type) => _changes.GetOrAdd(type, static t =>
    {
        var list = t;
        while (list != null && !(list.IsGenericType && list.GetGenericTypeDefinition() == typeof(List<>))) list = list.BaseType;
        if (list?.GetField("_version", BindingFlags.NonPublic | BindingFlags.Instance) is not { } field || field.FieldType != typeof(int)) return null;
        var owner = Expression.Parameter(typeof(object));
        return Expression.Lambda<Func<object, int>>(Expression.Field(Expression.Convert(owner, list), field), owner).Compile();
    });

    private static Place[] PlacesOf(Type type) => _places.GetOrAdd(type, static t => t
        .GetProperties(BindingFlags.Public | BindingFlags.Instance)
        .Where(p => p.GetMethod is { IsPublic: true } && p.GetIndexParameters().Length == 0 && IsOwn(p.GetMethod))
        .Select(p => (Property: p, Item: ListItem(p.PropertyType), IsGroup: typeof(IGroupCommonGetter).IsAssignableFrom(p.PropertyType)))
        .Where(x => x.IsGroup || HoldsRecords(x.Item ?? x.Property.PropertyType))
        .Select(x => new Place(
            (Func<object, object?>)_makeGetter.MakeGenericMethod(x.Property.DeclaringType!, x.Property.PropertyType).Invoke(null, [x.Property.GetMethod])!,
            IsList: x.Item != null,
            IsFlat: x.IsGroup && IsFlat(x.Property.PropertyType)))
        .ToArray());

    // A program's own subclass can have properties that lead to other records. They hold none, for EnumerateMajorRecords
    // neither
    private static bool IsOwn(MethodInfo getter) =>
        getter.GetBaseDefinition().DeclaringType?.Assembly is { } assembly
        // The same assembly: Mutagen's libraries merged into a program's own
        && (assembly == typeof(NestedRecords).Assembly || assembly.GetName().Name?.StartsWith("Mutagen.Bethesda.", StringComparison.Ordinal) == true);

    private static bool HoldsRecords(Type type) =>
        (type.IsClass || type.IsInterface) && typeof(IMajorRecordGetterEnumerable).IsAssignableFrom(type);

    private static Type? ListItem(Type type) => type.GetInterfaces()
        .FirstOrDefault(x => x.IsGenericType && x.GetGenericTypeDefinition() == typeof(IReadOnlyList<>))?
        .GetGenericArguments()[0];

    // Whether no record class that fits the group has a place for other records
    private static bool IsFlat(Type groupType)
    {
        var recordType = groupType.GetInterfaces()
            .First(x => x.IsGenericType && x.GetGenericTypeDefinition() == typeof(IGroupCommonGetter<>))
            .GetGenericArguments()[0];
        if (!recordType.IsAbstract) return recordType.IsSubclassOf(typeof(MajorRecord)) && PlacesOf(recordType).Length == 0;
        return recordType.Assembly.GetTypes()
            .Where(x => !x.IsAbstract && recordType.IsAssignableFrom(x))
            .All(x => PlacesOf(x).Length == 0);
    }

    private static Func<object, object?> MakeGetter<TOwner, TValue>(MethodInfo getter)
        where TOwner : class
    {
        var typed = getter.CreateDelegate<Func<TOwner, TValue>>();
        return owner => typed((TOwner)owner);
    }
}
