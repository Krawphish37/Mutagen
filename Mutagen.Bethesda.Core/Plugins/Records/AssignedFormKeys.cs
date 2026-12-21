using System.Collections.Concurrent;

namespace Mutagen.Bethesda.Plugins.Records;

/// <summary>
/// Remembers every FormKey a mutable record was ever given in this process. All records get theirs through
/// MajorRecord.FormKey, so an ID that isn't here can't be held by any record, however and wherever it was put in a mod.
/// An ID that is here may be: only the mod can tell.
/// Thread safe, and without locks once a plugin's set exists. A plugin's set costs 1.6 KB plus 0.5 KB for each 4,096 IDs
/// it uses, 2.1 MB at most.
/// A plugin's set lives as long as a record with one of its FormKeys or a mod of its name does: each holds it. Here it is
/// only weakly held, so a long-running program that makes and drops mods doesn't keep their sets. Each thread keeps the
/// last set it used at hand.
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

    /// <summary>
    /// What is known of one plugin name's IDs
    /// </summary>
    internal sealed class Plugin
    {
        public readonly IdSet Given = new();

        // The IDs records were given in place of another FormKey: a group's cache may list such a record under its old one
        private IdSet? _changed;

        public IdSet? Changed => Volatile.Read(ref _changed);

        public void NoteChanged(uint id)
        {
            (_changed ?? Interlocked.CompareExchange(ref _changed, new IdSet(), null) ?? _changed)!.Add(id);
        }
    }

    private static readonly ConcurrentDictionary<ModKey, WeakReference<Plugin>> _plugins = new();
    private static readonly object _lock = new();

    // Names whose sets are gone are taken out when the list has grown this far
    private static int _pruneAt = 256;

    // Records are made in long runs for one plugin: its set is kept at hand. ModKey names are interned
    [ThreadStatic] private static string? _lastName;
    [ThreadStatic] private static ModType _lastType;
    [ThreadStatic] private static Plugin? _lastPlugin;

    private static volatile bool _anyListedAsNull;

    /// <summary>
    /// The set of a plugin name, made if there is none. Whoever needs it to last holds it
    /// </summary>
    public static Plugin For(ModKey modKey)
    {
        if (_plugins.TryGetValue(modKey, out var weak) && weak.TryGetTarget(out var plugin)) return plugin;
        lock (_lock)
        {
            if (_plugins.TryGetValue(modKey, out weak) && weak.TryGetTarget(out plugin)) return plugin;
            if (_plugins.Count >= _pruneAt)
            {
                foreach (var entry in _plugins)
                {
                    if (!entry.Value.TryGetTarget(out _)) _plugins.TryRemove(entry);
                }
                _pruneAt = Math.Max(256, _plugins.Count * 2);
            }
            plugin = new Plugin();
            if (weak != null) weak.SetTarget(plugin);
            else _plugins[modKey] = new WeakReference<Plugin>(plugin);
            return plugin;
        }
    }

    private static Plugin? Find(ModKey modKey)
    {
        return _plugins.TryGetValue(modKey, out var weak) && weak.TryGetTarget(out var plugin) ? plugin : null;
    }

    public static bool AreCachesRight(FormKey formKey) => !_anyListedAsNull && Find(formKey.ModKey)?.Changed?.Contains(formKey.ID) != true;

    /// <summary>
    /// A record was put in a group without a FormKey, or its FormKey was taken away. The next one it gets looks like its
    /// first, so no group's cache is relied on from here on
    /// </summary>
    public static void NoteListedAsNull() => _anyListedAsNull = true;

    /// <summary>
    /// A record is given a FormKey
    /// </summary>
    /// <returns>The set of its plugin name, for the record to hold</returns>
    public static Plugin? Note(FormKey old, FormKey assigned)
    {
        var name = assigned.ModKey.Name;
        if (name.Length == 0)
        {
            if (old.ModKey.Name.Length != 0) NoteListedAsNull();
            return null;
        }
        if (!ReferenceEquals(name, _lastName) || assigned.ModKey.Type != _lastType || _lastPlugin is not { } plugin)
        {
            plugin = For(assigned.ModKey);
            _lastName = name;
            _lastType = assigned.ModKey.Type;
            _lastPlugin = plugin;
        }
        plugin.Given.Add(assigned.ID);
        if (old.ModKey.Name.Length != 0 && old != assigned) plugin.NoteChanged(assigned.ID);
        return plugin;
    }

    /// <summary>
    /// Whether some record was given this FormKey, in any mod object or in none
    /// </summary>
    public static bool Contains(FormKey formKey) => Find(formKey.ModKey)?.Given.Contains(formKey.ID) == true;
}
