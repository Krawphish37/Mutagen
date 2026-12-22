using System.Collections.Concurrent;

namespace Mutagen.Bethesda.Plugins.Records;

/// <summary>
/// Remembers when a record was last given each object ID, for every plugin name that a living mutable mod has. All
/// records get their FormKey through MajorRecord.FormKey. A mod's allocator asks here whether an ID it comes to was given
/// to a record since the mod object was made (ModIds): nested lists can't tell when one is added to them.
/// Thread safe, and without locks once a name is known. A name's notes cost 4 bytes for each ID, in blocks of 256.
/// They live as long as a mod of that name does. Here they are only weakly held, so a long-running program that makes
/// and drops mods doesn't keep them. Each thread keeps the last ones it used at hand.
/// </summary>
internal static class AssignedFormKeys
{
    /// <summary>
    /// What is known of one plugin name's IDs. Moments count up when a mod object is made or looked through
    /// </summary>
    internal sealed class Name
    {
        // The 24 bits of an object ID, split 8/8/8. Twice the moment, plus one for a record that was made with the ID
        private int[]?[]?[]? _notes;
        private int _moment = 1;
        private int _newestMod;
        private int _olderModAllocated;

        public int NextMoment() => Interlocked.Increment(ref _moment);

        /// <summary>
        /// A mod object with this name was made
        /// </summary>
        /// <returns>The moment</returns>
        public int NoteMod()
        {
            var moment = NextMoment();
            int newest;
            while ((newest = Volatile.Read(ref _newestMod)) < moment
                   && Interlocked.CompareExchange(ref _newestMod, moment, newest) != newest)
            {
            }
            return moment;
        }

        /// <summary>
        /// A mod object gives out an ID
        /// </summary>
        /// <param name="made">The moment the mod object was made</param>
        /// <returns>Whether it is the only one of its name in use: no other was made since, nor gave out an ID</returns>
        public bool NoteAllocating(int made)
        {
            if (Volatile.Read(ref _newestMod) == made) return Volatile.Read(ref _olderModAllocated) < made;
            Volatile.Write(ref _olderModAllocated, Volatile.Read(ref _moment));
            return false;
        }

        public void Note(uint id, bool made)
        {
            if (id > FormID.FullIdMask) return;
            var notes = _notes ?? Make(ref _notes);
            var row = notes[id >> 16] ?? Make(ref notes[id >> 16]);
            var block = row[id >> 8 & 0xFF] ?? Make(ref row[id >> 8 & 0xFF]);
            Volatile.Write(ref block[id & 0xFF], Volatile.Read(ref _moment) << 1 | (made ? 1 : 0));
        }

        /// <summary>
        /// When a record was last given the ID; 0 if none was
        /// </summary>
        /// <param name="id">Object ID</param>
        /// <param name="made">Whether the record was made with it, rather than read, copied or renumbered</param>
        public int When(uint id, out bool made)
        {
            var note = Volatile.Read(ref _notes) is { } notes
                && Volatile.Read(ref notes[id >> 16]) is { } row
                && Volatile.Read(ref row[id >> 8 & 0xFF]) is { } block
                    ? Volatile.Read(ref block[id & 0xFF])
                    : 0;
            made = (note & 1) != 0;
            return note >> 1;
        }

        private static T[] Make<T>(ref T[]? slot)
        {
            var made = new T[256];
            return Interlocked.CompareExchange(ref slot, made, null) ?? made;
        }
    }

    private static readonly ConcurrentDictionary<ModKey, WeakReference<Name>> _names = new();
    private static readonly object _lock = new();

    // Names whose mods are gone are taken out when the list has grown this far
    private static int _pruneAt = 256;

    // How many names were ever listed: what a thread has at hand is looked up again when one came in
    private static int _listed;

    // Records are made in long runs for one plugin: its notes are kept at hand, or that there are none
    private sealed class AtHand
    {
        public string? ModName;
        public ModType ModType;
        public int Listed;
        public Name? Name;

        // The last ID an allocator gave out on this thread: the record made with it isn't one with an ID of its own
        public Name? GivenFor;
        public uint GivenId;
    }

    [ThreadStatic] private static AtHand? _atHand;

    /// <summary>
    /// The notes of a plugin name, made if there are none. Whoever needs them to last holds them
    /// </summary>
    public static Name For(ModKey modKey)
    {
        if (_names.TryGetValue(modKey, out var weak) && weak.TryGetTarget(out var name)) return name;
        lock (_lock)
        {
            if (_names.Count >= _pruneAt)
            {
                foreach (var entry in _names)
                {
                    if (!entry.Value.TryGetTarget(out _)) _names.TryRemove(entry);
                }
                _pruneAt = Math.Max(256, _names.Count * 2);
            }
            // Looked up after the pruning, which takes out a name whose notes are gone
            if (_names.TryGetValue(modKey, out weak) && weak.TryGetTarget(out name)) return name;
            name = new Name();
            _names[modKey] = new WeakReference<Name>(name);
            Interlocked.Increment(ref _listed);
            return name;
        }
    }

    /// <summary>
    /// A record is given a FormKey
    /// </summary>
    /// <param name="formKey">The FormKey</param>
    /// <param name="made">Whether the record is made with it, rather than read, copied or renumbered</param>
    public static void Note(FormKey formKey, bool made)
    {
        var atHand = _atHand ??= new AtHand();
        var modKey = formKey.ModKey;
        var listed = Volatile.Read(ref _listed);
        if (!ReferenceEquals(modKey.Name, atHand.ModName) || modKey.Type != atHand.ModType || listed != atHand.Listed)
        {
            atHand.Name = _names.TryGetValue(modKey, out var weak) && weak.TryGetTarget(out var name) ? name : null;
            atHand.ModName = modKey.Name;
            atHand.ModType = modKey.Type;
            atHand.Listed = listed;
        }
        if (atHand.Name is not { } ids) return;
        if (atHand.GivenId == formKey.ID && ReferenceEquals(atHand.GivenFor, ids)) return;
        ids.Note(formKey.ID, made);
    }

    /// <summary>
    /// An allocator gives out an ID on this thread
    /// </summary>
    public static void NoteGiven(Name name, uint id)
    {
        var atHand = _atHand ??= new AtHand();
        atHand.GivenFor = name;
        atHand.GivenId = id;
    }
}
