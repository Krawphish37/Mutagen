using System.Data;
using Mutagen.Bethesda.Plugins.Records;

namespace Mutagen.Bethesda.Plugins.Allocators;

/// <summary>
/// What one mod object knows of its own object IDs, shared by all allocators set on it. IDs are given out from the mod's
/// stored next ID on, as in official Mutagen, except that one is left out when
/// - it was given out before for this mod object, or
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

    // All IDs given out, those given for no EditorID, and saved ones given out again for theirs
    private IdSet? _given;
    private IdSet? _givenBlind;
    private IdSet? _givenSaved;
    private long _highestGiven = -1;

    public ModIds(IMod mod, ModKey modKey)
    {
        _mod = mod;
        _modKey = modKey;
        _name = AssignedFormKeys.For(modKey);
        _made = _name.NoteMod();
        AssignedFormKeys.NoteGiven(null);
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
    /// <param name="isSaved">Whether an ID is reserved outside of the mod</param>
    /// <exception cref="OverflowException">All 0xFFFFFF object IDs are used up</exception>
    public FormKey Next(bool blind, Func<uint, bool>? isSaved = null)
    {
        if (!_looked)
        {
            // If other threads keep adding records: each ID given to one since the mod object was made is looked for again
            if (!Look()) _lookedAt = _made;
            _looked = true;
        }
        var next = _mod.NextFormID;
        long id = next & FormID.FullIdMask;
        var limit = _mod.GetMasterStyle() switch
        {
            MasterStyle.Small => FormID.SmallIdMask,
            MasterStyle.Medium => FormID.MediumIdMask,
            _ => FormID.FullIdMask,
        };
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
        while (id <= FormID.FullIdMask && (IsTaken((uint)id) || (isSaved != null && isSaved((uint)id)))) id++;
        if (id > FormID.FullIdMask)
        {
            throw new OverflowException($"{_modKey} has no free object ID left: they are used up to 0x{FormID.FullIdMask:X}.");
        }
        // The Creation Kit stores the load-order byte with the next ID (03000800): it is kept
        _mod.NextFormID = unchecked(((next & ~FormID.FullIdMask) | (uint)id) + 1);
        _highestGiven = Math.Max(_highestGiven, id);
        IdSet.Add(ref _given, (uint)id);
        if (blind) IdSet.Add(ref _givenBlind, (uint)id);
        AssignedFormKeys.NoteGiven(_name, (uint)id);
        return new FormKey(_modKey, (uint)id);
    }

    /// <summary>
    /// A saved ID is given out again for its EditorID. A record of the mod may have it: it is the one of an earlier run,
    /// whatever its EditorID is now. Needs no lock
    /// </summary>
    /// <exception cref="ConstraintException">The same ID was already given out for something else</exception>
    public void GiveSaved(string editorID, FormKey saved, string saveLocation)
    {
        if (saved.ModKey != _modKey) return;
        if (Volatile.Read(ref _givenBlind)?.Contains(saved.ID) == true)
        {
            throw new ConstraintException(
                $"{saved} is saved for {editorID} in {saveLocation}, but it was already given out without an EditorID for {_modKey}. " +
                "Set the allocator on the mod before the first FormKey is asked for.");
        }
        IdSet.Add(ref _givenSaved, saved.ID);
    }

    /// <summary>
    /// An own record was added to a top-level group: the mod needn't be asked for its ID. Needs no lock
    /// </summary>
    public void NoteOwn(uint id)
    {
        if (id <= FormID.FullIdMask) Volatile.Read(ref _held)?.Add(id);
    }

    /// <summary>
    /// The mod's records were renumbered, or the last saved state is back: only what the mod holds then is taken, and the
    /// IDs given out before may come again. Called with the mod locked
    /// </summary>
    public void Reset()
    {
        _looked = false;
        _held = _given = _givenBlind = _givenSaved = null;
        _highestGiven = -1;
    }

    private bool IsTaken(uint id)
    {
        if (_held?.Contains(id) == true || _given?.Contains(id) == true || _givenSaved?.Contains(id) == true) return true;
        var when = _name.When(id, out var made);
        // A record that was made or copied with the ID may have been loose at the last look and put in since. One that was
        // read before it isn't looked for again: a plugin read beside this one would cost a look for each of its IDs
        if (when < _made || (when < _lookedAt && !made)) return false;
        // If other threads keep changing the mod, it can't be told: leaving an ID out does no harm
        return !Look() || _held!.Contains(id);
    }

    // Goes through the mod for its own IDs. False if other threads kept changing it
    private bool Look()
    {
        var moment = _name.NextMoment();
        for (var i = 0; i < Tries; i++)
        {
            try
            {
                var held = new IdSet();
                uint highest = 0;
                foreach (var rec in _mod.EnumerateMajorRecords())
                {
                    if (rec.FormKey.ModKey != _modKey) continue;
                    held.Add(rec.FormKey.ID);
                    highest = Math.Max(highest, rec.FormKey.ID);
                }
                Volatile.Write(ref _held, held);
                _highestHeld = highest;
                _lookedAt = moment;
                return true;
            }
            catch (Exception)
            {
                // A list changed under the loop
            }
        }
        return false;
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
