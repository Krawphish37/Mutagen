using Mutagen.Bethesda.Plugins.Records;

namespace Mutagen.Bethesda.Plugins.Allocators;

/// <summary> 
/// A simple FormKey allocator that simply leverages a Mod's NextObjectID tracker to allocate. 
/// 
/// This class is thread safe. 
/// </summary> 
/// <remarks>
/// The IDs are official Mutagen's, except where official would repeat one: from the mod's stored next ID on, without those a
/// record in the mod holds, nested ones included, however it came in (ModIds). If the stored one is past the range of a Small
/// or Medium master, or 0 under a load-order byte, they start after the mod's highest ID, or at 0x800. Other threads may change the mod meanwhile.
/// A record that isn't in the mod doesn't count. What can still meet, as in official Mutagen:
/// - A record of your own FormKey that is put in after its ID was given out. In a top-level group, Set then replaces the
///   first record without a word: that is what Set is for, and nothing on the record tells a mistake from an edited copy.
///   Use Add where a replacement would be a mistake: it throws if the FormKey is taken.
/// - A record that got its ID before the mod object was made and is put into a list of nested records (a cell's, a topic's),
///   by itself or in a record that holds it, after the first allocation. Put in before that, or into a top-level group, it is
///   seen.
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
    public FormKey GetNextFormKey()
    {
        lock (Mod)
        {
            return ModIds.Of(Mod, ref _ids).Next();
        }
    }

    public FormKey GetNextFormKey(string? editorID) => GetNextFormKey();
}