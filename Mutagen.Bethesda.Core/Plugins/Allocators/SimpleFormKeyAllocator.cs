using Mutagen.Bethesda.Plugins.Records;

namespace Mutagen.Bethesda.Plugins.Allocators;

/// <summary> 
/// A simple FormKey allocator that simply leverages a Mod's NextObjectID tracker to allocate. 
/// 
/// This class is thread safe. 
/// </summary> 
/// <remarks>
/// It leaves out every object ID that a record in the mod has at the first allocation, nested ones included: the mod is gone
/// through once, then. After that it leaves out every ID a record is given in another way (made with an ID of its own, read,
/// copied or renumbered), also when the record is put into another record's list, and every own record's ID that is added to
/// a top-level group (ModIds). Other threads may change the mod meanwhile.
/// What it does not see, as official Mutagen doesn't:
/// - A record that got its ID before the mod object was made (or was read or copied before the first allocation) and is put
///   into another record after the first allocation.
/// - A record made with an ID after that ID was given out. In a top-level group, Set then replaces the first record.
/// Writing the mod refuses two records with one FormKey, naming both, as long as the write's uniqueness check is on, which
/// is the default. With it turned off (NoFormIDUniquenessCheck, or FormIDUniqueness = NoCheck), both are written under one
/// FormKey, without a word.
/// To avoid it, take the ID from the mod (GetNextFormKey), or put a record with an ID of your own in as soon as it is made.
/// IDs go on past the end of a Small or Medium master's range: the write refuses them, or the mod is written as a larger one.
/// </remarks>
public sealed class SimpleFormKeyAllocator : IFormKeyAllocator
{
    /// <summary> 
    /// Attached Mod that will be used as reference when allocating new keys 
    /// </summary> 
    public IMod Mod { get; }

    /// <summary> 
    /// Constructs a new SimpleNextIDAllocator that looks to a given Mod for the next key 
    /// </summary> 
    public SimpleFormKeyAllocator(IMod mod)
    {
        Mod = mod;
    }

    private ModIds? _ids;

    /// <summary> 
    /// Returns a FormKey with the next listed ID in the Mod's header, moved up past any ID the mod's own records already use. 
    /// 
    /// The Mod's header will be incremented to mark the allocated key as "used". 
    /// </summary> 
    /// <returns>The next FormKey from the Mod</returns> 
    /// <exception cref="OverflowException">All 0xFFFFFF object IDs are used up</exception>
    public FormKey GetNextFormKey() => Next(blind: true);

    public FormKey GetNextFormKey(string? editorID) => Next(blind: editorID == null);

    private FormKey Next(bool blind)
    {
        lock (Mod)
        {
            return ModIds.Of(Mod, ref _ids).Next(blind);
        }
    }
}