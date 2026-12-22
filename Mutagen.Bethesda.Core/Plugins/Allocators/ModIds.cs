using System.Data;
using Mutagen.Bethesda.Plugins.Records;

namespace Mutagen.Bethesda.Plugins.Allocators;

/// <summary>
/// What one mod object knows of its own object IDs, shared by all allocators set on it. IDs are given out from the mod's
/// stored next ID on, as in official Mutagen, except that one is left out when
/// - it was given out before for this mod object (unless the program sets the next ID back itself), or
/// - a record in the mod holds it, wherever it is nested.
/// The mod is gone through once, at the first allocation. After that it is gone through again only when an allocation comes
/// to an ID that a record was given since (AssignedFormKeys), and for all such IDs at once. Records made with a new ID from
/// the mod never cause that. Other threads may change the mod meanwhile.
/// A record that isn't in the mod doesn't count, so a copy or a template that is thrown away changes no ID. If one is put in
/// after its ID was given out, two records have the same FormKey, as in official Mutagen: Set replaces the first one in a
/// top-level group, and writing the mod refuses the duplicate otherwise. The same goes for a record that got its ID before
/// the mod object was made, or was read from a file before the mod was last gone through, and is put in after that, unless
/// it was itself added to a top-level group.
/// </summary>
internal sealed class ModIds
{
    // How often the mod is gone through while other threads keep changing it
    private const int Tries = 5;

    private readonly IMod _mod;
    private readonly ModKey _modKey;
    private readonly AssignedFormKeys.Name _name;

    // The moment the mod object was made, and the one it was last gone through at
    private readonly int _made;
    private int _lookedAt;

    // The IDs of the mod's own records then, and of those added to a top-level group since. Null before
    private IdSet? _held;
    private uint _highestHeld;
    private bool _looked;

    // While other threads kept the first look from ending: how many allocations until it is tried again, and the last wait
    private int _lookAgainIn;
    private int _waited;

    // Whether the mod is being gone through
    private volatile bool _looking;

    // All IDs given out, and those given for no EditorID
    private IdSet? _given;
    private IdSet? _givenBlind;
    private long _highestGiven = -1;

    // IDs that are saved outside of the mod for an EditorID and were given out for it. They stay with it
    private IdSet? _givenSaved;

    // The next ID the mod should store, and whether the program has set it back since: it starts over then, as in official
    // Mutagen, and IDs that no record in the mod holds any more are free again
    private uint _next;
    private bool _setBack;

    public ModIds(IMod mod, ModKey modKey)
    {
        _mod = mod;
        _modKey = modKey;
        _name = AssignedFormKeys.For(modKey);
        _made = _name.NoteMod();
    }

    /// <summary>
    /// The notes of a mod: its own ones, or for a class of another kind those the allocator keeps
    /// </summary>
    public static ModIds Of(IMod mod, ref ModIds? kept)
    {
        return mod is AMod aMod ? aMod.Ids : kept ??= new ModIds(mod, mod.ModKey);
    }

    /// <summary>
    /// Gives out the next free ID from the mod's header on, and moves the header past it. Called with the mod locked
    /// </summary>
    /// <param name="blind">Whether it is given for no EditorID</param>
    /// <param name="saves">Whether it will be saved for an EditorID</param>
    /// <param name="isSaved">Whether an ID is reserved outside of the mod</param>
    /// <exception cref="OverflowException">All 0xFFFFFF object IDs are used up</exception>
    public FormKey Next(bool blind, bool saves = false, Func<uint, bool>? isSaved = null)
    {
        if (!_looked && --_lookAgainIn < 0)
        {
            // Each ID that was given to a record since the mod object was made is looked for all the same
            if (!Look()) _lookAgainIn = _waited = Math.Max(1, _waited * 2);
        }
        var next = _mod.NextFormID;
        long id = next & FormID.FullIdMask;
        if (IsSetBack(next)) _setBack = true;
        var limit = _mod.IsSmallMaster ? FormID.SmallIdMask : _mod.IsMediumMaster ? FormID.MediumIdMask : FormID.FullIdMask;
        if (id > limit || (id == 0 && next != 0))
        {
            // Past the size's range: a Small plugin storing the Creation Kit's FF001000, or one that outgrew its size. Or
            // 0xFFFFFF was given out, which leaves 0 under the next load-order byte. It goes on after the last ID given
            // out; before the first it starts after the mod's highest one, or at 0x800 if that doesn't fit. IDs past the
            // range are refused by the write, if the mod still has that size then
            id = _highestGiven >= 0 ? _highestGiven + 1
                : _highestHeld >= 0x800 && _highestHeld < limit ? _highestHeld + 1
                : 0x800;
        }
        while (id <= FormID.FullIdMask && (IsTaken((uint)id) || (isSaved != null && isSaved((uint)id)) || !Give((uint)id, blind))) id++;
        if (id > FormID.FullIdMask)
        {
            throw new OverflowException($"{_modKey} has no free object ID left: they are used up to 0x{FormID.FullIdMask:X}.");
        }
        // The Creation Kit stores the load-order byte with the next ID (03000800): it is kept
        _next = unchecked(((next & ~FormID.FullIdMask) | (uint)id) + 1);
        _mod.NextFormID = _next;
        _highestGiven = Math.Max(_highestGiven, id);
        if (saves) IdSet.Add(ref _givenSaved, (uint)id);
        return new FormKey(_modKey, (uint)id);
    }

    private bool IsSetBack(uint next) => (next & FormID.FullIdMask) < (_next & FormID.FullIdMask);

    // False if the ID was given as a saved one at this moment. GiveSaved notes it first and looks here then: one of both sees
    // the other
    private bool Give(uint id, bool blind)
    {
        IdSet.Add(ref _given, id);
        if (blind) IdSet.Add(ref _givenBlind, id);
        Interlocked.MemoryBarrier();
        if (Volatile.Read(ref _givenSaved)?.Contains(id) == true) return false;
        _name.NoteGiven(id);
        return true;
    }

    /// <summary>
    /// A saved ID is given out again for its EditorID. A record of the mod may have it: it is the one of an earlier run,
    /// whatever its EditorID is now
    /// </summary>
    /// <exception cref="ConstraintException">The same ID was given out for something else, and a record in the mod has it</exception>
    public void GiveSaved(string editorID, FormKey saved, string saveLocation)
    {
        if (saved.ModKey != _modKey || saved.ID > FormID.FullIdMask) return;
        IdSet.Add(ref _givenSaved, saved.ID);
        Interlocked.MemoryBarrier();
        if (Volatile.Read(ref _givenBlind)?.Contains(saved.ID) != true) return;
        // The mod is only locked and gone through in this rare case
        lock (_mod)
        {
            if (!Look() || !_held!.Contains(saved.ID)) return;
        }
        throw new ConstraintException(
            $"{saved} is saved for {editorID} in {saveLocation}, but it was already given out without an EditorID, and a record in {_modKey} has it. " +
            "Set the allocator on the mod before the first record is added.");
    }

    /// <summary>
    /// An own record was added to a top-level group: the mod needn't be gone through for its ID. Needs no lock
    /// </summary>
    public void NoteOwn(uint id)
    {
        if (id > FormID.FullIdMask) return;
        Volatile.Read(ref _held)?.Add(id);
        // The mod may be gone through at this moment, past this group: it is looked for then
        if (_looking) _name.Note(id, made: true);
    }

    /// <summary>
    /// The mod's records were renumbered, or the last saved state is back: only what the mod holds then is taken, and the
    /// IDs given out before may come again. Called with the mod locked
    /// </summary>
    /// <param name="keepSaved">Whether IDs that were given out for an EditorID they are saved for stay with it</param>
    public void Reset(bool keepSaved)
    {
        // Records are made anew from here on, also with IDs that were given out and not used
        _name.NoteMod();
        _looked = false;
        _lookAgainIn = _waited = 0;
        _held = _given = _givenBlind = null;
        if (!keepSaved) _givenSaved = null;
        _highestGiven = -1;
        _next = 0;
        _setBack = false;
    }

    private bool IsTaken(uint id)
    {
        if (_givenSaved?.Contains(id) == true) return true;
        if (_held?.Contains(id) == true || _given?.Contains(id) == true)
        {
            if (!_setBack || !Look()) return true;
            // The program started over: from here on only what the mod holds is taken
            _setBack = false;
            _given = _givenBlind = null;
            return _held!.Contains(id);
        }
        var when = _name.When(id, out var made);
        // A record that was made or copied with the ID may have been loose at the last look and put in since. One that was
        // read before it isn't looked for again: a plugin read beside this one would cost a look for each of its IDs
        if (when < _made || (when < _lookedAt && !made)) return false;
        // If other threads keep changing the mod, it can't be told: leaving an ID out does no harm
        return !Look() || _held!.Contains(id);
    }

    // Goes through the mod for its own IDs. False if other threads kept changing it: what was seen is kept then too
    private bool Look()
    {
        var held = new IdSet();
        _looking = true;
        try
        {
            var moment = _name.NextMoment();
            for (var i = 0; i < Tries; i++)
            {
                try
                {
                    // One set for all tries: a record that was in the mod just now does no harm in it
                    foreach (var rec in _mod.EnumerateMajorRecords())
                    {
                        if (rec.FormKey.ModKey != _modKey) continue;
                        held.Add(rec.FormKey.ID);
                        _highestHeld = Math.Max(_highestHeld, rec.FormKey.ID);
                    }
                    Volatile.Write(ref _held, held);
                    _lookedAt = moment;
                    _looked = true;
                    return true;
                }
                catch (Exception)
                {
                    // A list changed under the loop
                }
            }
            if (_held == null) Volatile.Write(ref _held, held);
            return false;
        }
        finally
        {
            _looking = false;
        }
    }

    // The 24 bits of an object ID, split 6/6/12: 64 x 64 pages of 4,096 bits
    private sealed class IdSet
    {
        private readonly ulong[]?[]?[] _pages = new ulong[]?[]?[64];

        public static void Add(ref IdSet? set, uint id)
        {
            if (Volatile.Read(ref set) == null) Interlocked.CompareExchange(ref set, new IdSet(), null);
            Volatile.Read(ref set)?.Add(id);
        }

        public void Add(uint id)
        {
            var row = _pages[id >> 18 & 63] ?? Make(ref _pages[id >> 18 & 63]);
            var page = row[id >> 12 & 63] ?? Make(ref row[id >> 12 & 63]);
            ref var word = ref page[id >> 6 & 63];
            var bit = 1UL << (int)(id & 63);
            if ((Volatile.Read(ref word) & bit) == 0) Interlocked.Or(ref word, bit);
        }

        public bool Contains(uint id)
        {
            var page = Volatile.Read(ref _pages[id >> 18 & 63]) is { } row ? Volatile.Read(ref row[id >> 12 & 63]) : null;
            return page != null && (Volatile.Read(ref page[id >> 6 & 63]) & 1UL << (int)(id & 63)) != 0;
        }

        private static T[] Make<T>(ref T[]? slot)
        {
            var made = new T[64];
            return Interlocked.CompareExchange(ref slot, made, null) ?? made;
        }
    }
}
