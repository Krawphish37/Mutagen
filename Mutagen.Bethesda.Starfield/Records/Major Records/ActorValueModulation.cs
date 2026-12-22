namespace Mutagen.Bethesda.Starfield;

public partial class ActorValueModulation
{
    public enum GroupType
    {
        None,
        Simple,
        Complex,
        Modulation
    }

    [Flags]
    public enum TextureTypeEnum
    {
        // One bit higher than official had them (M101): 467 of 469 records' EditorIDs end in the name of their bit (_rough, _ao, ...)
        Rough = 0x0002,
        Opacity = 0x0004,
        Normal = 0x0008,
        AO = 0x0010,
        Metal = 0x0020,
        Conditions = 0x0040,
        Emissive = 0x0080,
    }
}
