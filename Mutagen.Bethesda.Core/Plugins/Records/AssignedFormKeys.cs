using System.Collections.Concurrent;
using System.Runtime.CompilerServices;

namespace Mutagen.Bethesda.Plugins.Records;

/// <summary>
/// Remembers when a record was last given each object ID, for every plugin name that a living mutable mod has. All
/// records get their FormKey through MajorRecord.FormKey. A mod's allocator asks here whether some record was given the ID
/// it comes to, so it knows when the mod has to be asked (ModIds): nested lists can't tell when a record is added to them.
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
        // The moments, by the 24 bits of an object ID, split 8/8/8. Apart: when a record last got it in place of another one
        private int[]?[]?[]? _notes;
        private int[]?[]?[]? _renumbered;

        // The IDs records had before they were renumbered, noted the same way
        private int[]?[]?[]? _left;
        private int _moment = 1;

        public int NextMoment() => Interlocked.Increment(ref _moment);

        /// <summary>
        /// A record is given the ID
        /// </summary>
        public void Note(uint id, bool renumbered)
        {
            if (id > FormID.FullIdMask) return;
            if (renumbered) Note(ref At(ref _renumbered, id));
            Note(ref At(ref _notes, id));
        }

        /// <summary>
        /// A record that had the ID is renumbered. A top-level group it sits in goes on listing it under the ID
        /// </summary>
        public void NoteLeft(uint id)
        {
            if (id <= FormID.FullIdMask) Note(ref At(ref _left, id));
        }

        /// <summary>
        /// Whether a record that had the ID was renumbered
        /// </summary>
        public bool WasLeft(uint id) => Read(ref _left, id) != 0;

        private void Note(ref int note)
        {
            int moment;
            do
            {
                int before;
                do
                {
                    moment = Volatile.Read(ref _moment);
                    before = Volatile.Read(ref note);
                }
                while (moment != before && Interlocked.CompareExchange(ref note, moment, before) != before);
                Interlocked.MemoryBarrier();
            }
            // A mod that is gone through from a later moment on may have missed the record
            while (moment != Volatile.Read(ref _moment));
        }

        /// <summary>
        /// When a record was last given the ID; 0 if none was
        /// </summary>
        /// <param name="id">Object ID</param>
        /// <param name="renumbered">When one last got it in place of another one; 0 if none did</param>
        public int When(uint id, out int renumbered)
        {
            var when = Read(ref _notes, id);
            renumbered = Read(ref _renumbered, id);
            return when;
        }

        private static int Read(ref int[]?[]?[]? all, uint id)
        {
            return Volatile.Read(ref all) is { } notes
                && Volatile.Read(ref notes[id >> 16]) is { } row
                && Volatile.Read(ref row[id >> 8 & 0xFF]) is { } block
                    ? Volatile.Read(ref block[id & 0xFF])
                    : 0;
        }

        private static ref int At(ref int[]?[]?[]? all, uint id)
        {
            var notes = all ?? Make(ref all);
            var row = notes[id >> 16] ?? Make(ref notes[id >> 16]);
            var block = row[id >> 8 & 0xFF] ?? Make(ref row[id >> 8 & 0xFF]);
            return ref block[id & 0xFF];
        }

        private static T[] Make<T>(ref T[]? slot)
        {
            var made = new T[256];
            return Interlocked.CompareExchange(ref slot, made, null) ?? made;
        }
    }

    private static readonly ConcurrentDictionary<ModKey, WeakReference<Name>> _names = new();
    private static readonly object _lock = new();

    // Names whose mods are gone are taken out when the list has grown this far. Counted here: the dictionary takes all its
    // locks for its own count
    private static int _pruneAt = 256;
    private static int _count;

    // How many names were ever listed: what a thread has at hand is looked up again when one came in
    private static int _listed;

    // Records are made in long runs for one plugin: its notes are kept at hand, or that there are none
    private sealed class AtHand
    {
        public string? ModName;
        public ModType ModType;
        public int Listed;
        public Name? Name;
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
            if (_count >= _pruneAt)
            {
                foreach (var entry in _names)
                {
                    if (!entry.Value.TryGetTarget(out _)) _names.TryRemove(entry);
                }
                _count = _names.Count;
                _pruneAt = Math.Max(256, _count * 2);
            }
            // Looked up after the pruning, which takes out a name whose notes are gone
            if (_names.TryGetValue(modKey, out weak) && weak.TryGetTarget(out name)) return name;
            if (weak == null) _count++;
            name = new Name();
            _names[modKey] = new WeakReference<Name>(name);
            Interlocked.Increment(ref _listed);
            return name;
        }
    }

    // Records that were given FormKey.Null: they may be in a mod when they get another one. A record that is being read has
    // none yet, and isn't here. Rare
    private static readonly ConditionalWeakTable<object, object> _withoutOne = new();
    private static volatile bool _anyWithoutOne;

    /// <summary>
    /// A record's FormKey is set: it is made, read, copied or renumbered
    /// </summary>
    /// <returns>Whether the record is renumbered: Note is to be called once more when it has the new one</returns>
    public static bool NoteSet(object record, FormKey before, FormKey after)
    {
        // Looked up first: that takes no lock, and Remove does
        var renumbered = before.IsNull
            ? !after.IsNull && _anyWithoutOne && _withoutOne.TryGetValue(record, out _) && _withoutOne.Remove(record)
            : before != after;
        if (after.IsNull) NoteWithoutOne(record);
        if (!before.IsNull && before != after && _names.TryGetValue(before.ModKey, out var weak) && weak.TryGetTarget(out var name)) name.NoteLeft(before.ID);
        Note(after, renumbered);
        return renumbered;
    }

    private static void NoteWithoutOne(object record)
    {
        _withoutOne.AddOrUpdate(record, _lock);
        _anyWithoutOne = true;
    }

    /// <summary>
    /// A record has the FormKey
    /// </summary>
    public static void Note(FormKey formKey, bool renumbered)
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
        atHand.Name?.Note(formKey.ID, renumbered);
    }
}
