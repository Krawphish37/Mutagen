using System.Collections.Concurrent;

namespace Mutagen.Bethesda.Plugins.Records;

/// <summary>
/// Remembers every FormKey a mutable record was ever given in this process. All records get theirs through
/// MajorRecord.FormKey, so an ID that isn't here can't be held by any record, however and wherever it was put in a mod.
/// An ID that is here may be: only the mod can tell.
/// Thread safe, and without locks once a plugin's set exists. A plugin's set costs 1.6 KB plus 0.5 KB for each 4,096 IDs
/// it uses, 2.1 MB at most.
/// </summary>
internal static class AssignedFormKeys
{
    // The 24 bits of an object ID, split 6/6/12: 64 x 64 pages of 4,096 bits
    internal sealed class IdSet
    {
        private readonly ulong[]?[]?[] _pages = new ulong[]?[]?[64];

        public void Add(uint id)
        {
            var row = _pages[id >> 18 & 63] ?? Make(ref _pages[id >> 18 & 63], 64);
            var page = row[id >> 12 & 63] ?? Make(ref row[id >> 12 & 63], 64);
            ref var word = ref page[id >> 6 & 63];
            var bit = 1UL << (int)(id & 63);
            if ((Volatile.Read(ref word) & bit) == 0) Interlocked.Or(ref word, bit);
        }

        public bool Contains(uint id)
        {
            var page = Volatile.Read(ref _pages[id >> 18 & 63]) is { } row ? Volatile.Read(ref row[id >> 12 & 63]) : null;
            return page != null && (Volatile.Read(ref page[id >> 6 & 63]) & 1UL << (int)(id & 63)) != 0;
        }

        private static T[] Make<T>(ref T[]? slot, int size)
        {
            var made = new T[size];
            return Interlocked.CompareExchange(ref slot, made, null) ?? made;
        }
    }

    private static readonly ConcurrentDictionary<ModKey, IdSet> _sets = new();

    // Records are made in long runs for one plugin: its set is kept at hand. ModKey names are interned
    [ThreadStatic] private static string? _lastName;
    [ThreadStatic] private static ModType _lastType;
    [ThreadStatic] private static IdSet? _lastSet;

    // The FormKeys records were given in place of another one: a group's cache may list such a record under its old one
    private static readonly ConcurrentDictionary<ModKey, IdSet> _changed = new();
    private static volatile bool _anyListedAsNull;

    /// <summary>
    /// Whether every record with this FormKey is listed under it in the cache of the group it is in
    /// </summary>
    public static bool AreCachesRight(FormKey formKey) => !_anyListedAsNull && !Has(_changed, formKey);

    /// <summary>
    /// A record was put in a group without a FormKey, or its FormKey was taken away. The next one it gets looks like its
    /// first, so no group's cache is relied on from here on
    /// </summary>
    public static void NoteListedAsNull() => _anyListedAsNull = true;

    public static void Note(FormKey old, FormKey assigned)
    {
        var name = assigned.ModKey.Name;
        if (old.ModKey.Name.Length != 0 && old != assigned)
        {
            if (name.Length == 0) NoteListedAsNull();
            else _changed.GetOrAdd(assigned.ModKey, static _ => new IdSet()).Add(assigned.ID);
        }
        if (name.Length == 0) return;
        if (!ReferenceEquals(name, _lastName) || assigned.ModKey.Type != _lastType || _lastSet is not { } set)
        {
            set = _sets.GetOrAdd(assigned.ModKey, static _ => new IdSet());
            _lastName = name;
            _lastType = assigned.ModKey.Type;
            _lastSet = set;
        }
        set.Add(assigned.ID);
    }

    /// <summary>
    /// Whether some record was given this FormKey, in any mod object or in none
    /// </summary>
    public static bool Contains(FormKey formKey) => Has(_sets, formKey);

    private static bool Has(ConcurrentDictionary<ModKey, IdSet> sets, FormKey formKey)
    {
        return sets.TryGetValue(formKey.ModKey, out var set) && set.Contains(formKey.ID);
    }
}
