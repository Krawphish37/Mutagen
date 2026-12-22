using Mutagen.Bethesda.Plugins.Records;

namespace Mutagen.Bethesda.Plugins.Allocators;

/// <summary>
/// Finds the next object ID that no record in a mod holds, nested ones included. Used by the allocators, with the mod
/// locked. IDs go up; when the size's range ends, the ones below that no record of the plugin ever had are used.
/// </summary>
internal sealed class FreeIdSearch
{
    private readonly IMod _mod;

    // The IDs the mod's own records held when one was last found in the way, so a run of them costs one walk
    private HashSet<uint>? _held;

    // The range whose end was reached: IDs are then taken from the lowest up again, past every one already given out
    private uint? _startedOverIn;

    // Where the IDs begin: at 0x800, or lower when the mod's stored next ID was lower at the first allocation
    private uint? _lowest;

    public FreeIdSearch(IMod mod)
    {
        _mod = mod;
    }

    /// <summary>
    /// Whether the end of this range was reached before, so IDs below the highest one are being given out
    /// </summary>
    public bool StartedOver(uint limit) => _startedOverIn == limit;

    /// <summary>
    /// The first free ID from here on, or else from the lowest one on; above the limit when there is none
    /// </summary>
    /// <param name="from">ID to start at</param>
    /// <param name="limit">Last ID of the mod's size</param>
    /// <param name="stored">Object ID in the mod's header</param>
    /// <param name="isSaved">Whether an ID is reserved outside of the mod</param>
    public long Next(long from, uint limit, uint stored, Func<uint, bool>? isSaved = null)
    {
        _lowest ??= stored is > 0 and < 0x800 ? stored : 0x800;
        var id = Search(StartedOver(limit) ? Math.Max(from, _lowest.Value) : from, limit, isSaved);
        // Only an AMod knows what was given out for it
        if (id <= limit || _mod is not AMod) return id;
        _startedOverIn = limit;
        // Records may have been removed since
        _held = null;
        return Search(_lowest.Value, limit, isSaved);
    }

    private long Search(long id, uint limit, Func<uint, bool>? isSaved)
    {
        while (id <= limit && IsTaken((uint)id, limit, isSaved)) id++;
        return id;
    }

    private bool IsTaken(uint id, uint limit, Func<uint, bool>? isSaved)
    {
        if (StartedOver(limit))
        {
            // Below the highest one, only an ID that no record of the plugin ever had: a record that holds one can't
            // be missed when another thread sorts a list of the mod while it is looked for
            var formKey = new FormKey(_mod.ModKey, id);
            if (AssignedFormKeys.Contains(formKey) || (_mod is AMod mod && mod.WasAllocated(formKey))) return true;
            return isSaved != null && isSaved(id);
        }
        // Going up from the highest one, an ID that is in the way is looked for
        return IsHeld(id) || (isSaved != null && isSaved(id));
    }

    private bool IsHeld(uint id)
    {
        if (_held != null && _held.Contains(id)) return true;
        if (HeldFormKeyLookup.TryFind(_mod, new FormKey(_mod.ModKey, id), out var holder))
        {
            if (holder == null) return false;
            _held = HeldFormKeyLookup.OwnIds(_mod);
        }
        // Other threads keep changing the mod, so it can't be told: leaving an ID out does no harm
        return true;
    }

    /// <summary>
    /// The records were renumbered, or the last saved state is back: what is known no longer holds
    /// </summary>
    public void Reset()
    {
        _held = null;
        _startedOverIn = null;
        _lowest = null;
    }
}
