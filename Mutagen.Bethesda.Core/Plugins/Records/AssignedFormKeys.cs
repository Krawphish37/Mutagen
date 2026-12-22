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
        // The 24 bits of an object ID, split 8/8/8. Twice the moment, plus one if a record was renumbered to the ID
        private int[]?[]?[]? _notes;
        private int _moment = 1;

        public int NextMoment() => Interlocked.Increment(ref _moment);

        /// <summary>
        /// A record is given the ID
        /// </summary>
        public void Note(uint id, bool renumbered)
        {
            if (id > FormID.FullIdMask) return;
            ref var note = ref At(id);
            int moment;
            do
            {
                int before;
                int after;
                do
                {
                    moment = Volatile.Read(ref _moment);
                    before = Volatile.Read(ref note);
                    after = moment << 1 | before & 1 | (renumbered ? 1 : 0);
                }
                while (after != before && Interlocked.CompareExchange(ref note, after, before) != before);
                Interlocked.MemoryBarrier();
            }
            // A mod that is gone through from a later moment on may have missed the record
            while (moment != Volatile.Read(ref _moment));
        }

        /// <summary>
        /// When a record was last given the ID; 0 if none was
        /// </summary>
        /// <param name="id">Object ID</param>
        /// <param name="renumbered">Whether one ever got it in place of another one</param>
        public int When(uint id, out bool renumbered)
        {
            var note = Volatile.Read(ref _notes) is { } notes
                && Volatile.Read(ref notes[id >> 16]) is { } row
                && Volatile.Read(ref row[id >> 8 & 0xFF]) is { } block
                    ? Volatile.Read(ref block[id & 0xFF])
                    : 0;
            renumbered = (note & 1) != 0;
            return note >> 1;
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
    /// A record is made with a FormKey
    /// </summary>
    public static void NoteMade(object record, FormKey formKey)
    {
        if (formKey.IsNull) NoteWithoutOne(record);
        Note(formKey, renumbered: false);
    }

    /// <summary>
    /// The FormKey of a record that exists is set: it is read, copied or renumbered
    /// </summary>
    public static void NoteSet(object record, FormKey before, FormKey after)
    {
        var renumbered = before.IsNull ? !after.IsNull && _anyWithoutOne && _withoutOne.Remove(record) : before != after;
        if (after.IsNull) NoteWithoutOne(record);
        Note(after, renumbered);
    }

    private static void NoteWithoutOne(object record)
    {
        _withoutOne.AddOrUpdate(record, _lock);
        _anyWithoutOne = true;
    }

    private static void Note(FormKey formKey, bool renumbered)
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
