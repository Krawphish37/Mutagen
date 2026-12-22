using Mutagen.Bethesda.Plugins;

namespace Mutagen.Bethesda.Skyrim.Internals;

// Every subrecord type a reader looks for has to be in this class, as a field or in ReadByHand: a type that isn't is taken
// for one the game's definitions don't know, and lifted out before a record is read (ForeignSubrecords)
public partial class RecordTypes
{
    public static readonly RecordType MPAV = new("MPAV");

    /// <summary>The types a hand-written reader works out instead of naming: the weather's cloud textures, 00TX on</summary>
    internal static IEnumerable<RecordType> ReadByHand =>
        Enumerable.Range(0, WeatherBinaryCreateTranslation.NumLayers).Select(i => new RecordType(WeatherBinaryCreateTranslation.TextureIntBase + i));
}
