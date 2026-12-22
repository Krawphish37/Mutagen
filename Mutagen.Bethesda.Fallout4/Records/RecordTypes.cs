using Mutagen.Bethesda.Plugins;

namespace Mutagen.Bethesda.Fallout4.Internals;

// Every subrecord type a reader looks for has to be in this class, as a field or in ReadByHand: a type that isn't is taken
// for one the game's definitions don't know, and lifted out before a record is read (ForeignSubrecords)
public partial class RecordTypes
{
    public static readonly RecordType RBPC = new("RBPC");

    /// <summary>The types a hand-written reader works out instead of naming: the weather's 29 cloud textures, 00TX to L0TX</summary>
    // A field, not a property: a program published trimmed keeps the fields, and only reflection asks for this
    internal static readonly RecordType[] ReadByHand =
        Enumerable.Range(0, 29).Select(i => new RecordType(WeatherBinaryCreateTranslation.TextureIntBase + i)).ToArray();
}
