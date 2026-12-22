using System.Collections.Concurrent;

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
        // The 24 bits of an object ID, split 8/8/8. A note is four times the moment, plus one of these
        private int[]?[]?[]? _notes;
        private const int Made = 1;
        private const int Given = 2;

        private int _moment = 1;
        private int _newestMod;

        public int NextMoment() => Interlocked.Increment(ref _moment);

        /// <summary>
        /// A mod object with this name was made
        /// </summary>
        /// <returns>The moment</returns>
        public int NoteMod()
        {
            var moment = NextMoment();
            Volatile.Write(ref _newestMod, moment);
            return moment;
        }

        /// <summary>
        /// A record is given the ID
        /// </summary>
        public void Note(uint id, bool made)
        {
            if (id > FormID.FullIdMask) return;
            ref var note = ref At(id);
            var before = Volatile.Read(ref note);
            // The record a new ID from a mod is for: that mod knows it, and others of the name needn't look for it
            if ((before & Given) != 0 && before >> 2 >= Volatile.Read(ref _newestMod) && Interlocked.CompareExchange(ref note, 0, before) == before) return;
            // One that is read with the ID doesn't hide one that was made with it
            made |= (before & Made) != 0;
            int moment;
            do
            {
                moment = Volatile.Read(ref _moment);
                Volatile.Write(ref note, moment << 2 | (made ? Made : 0));
                Interlocked.MemoryBarrier();
            }
            while (moment != Volatile.Read(ref _moment));
        }

        /// <summary>
        /// A mod object gives out the ID. The next record with it is the one it is for
        /// </summary>
        public void NoteGiven(uint id)
        {
            ref var note = ref At(id);
            var before = Volatile.Read(ref note);
            // A record that has it stays noted: another mod object of the name may hold it
            if (before != 0 && (before & Given) == 0 && before >> 2 >= Volatile.Read(ref _newestMod)) return;
            Interlocked.CompareExchange(ref note, Volatile.Read(ref _moment) << 2 | Given, before);
        }

        /// <summary>
        /// When a record was last given the ID; 0 if none was
        /// </summary>
        /// <param name="id">Object ID</param>
        /// <param name="made">Whether the record was made or copied with it, rather than read or renumbered</param>
        public int When(uint id, out bool made)
        {
            var note = Volatile.Read(ref _notes) is { } notes
                && Volatile.Read(ref notes[id >> 16]) is { } row
                && Volatile.Read(ref row[id >> 8 & 0xFF]) is { } block
                    ? Volatile.Read(ref block[id & 0xFF])
                    : 0;
            made = (note & Made) != 0;
            return (note & Given) != 0 ? 0 : note >> 2;
        }

        private ref int At(uint id)
        {
            var notes = _notes ?? Make(ref _notes);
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
    /// <param name="made">Whether the record is made or copied with it, rather than read or renumbered</param>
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
        atHand.Name?.Note(formKey.ID, made);
    }
}
