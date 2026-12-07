using Noggog;

namespace Mutagen.Bethesda.Starfield;

public partial class ConstructibleObject
{
    [Flags]
    public enum MajorFlag
    {
        // C55: was 0x0008_0000, set on no COBJ. xEdit bit 26; 401 COBJ in Starfield.esm set it, 376 of them create a FLST
        ListContainsVariants = 0x0400_0000
    }
    
    public enum LearnMethodEnum
    {
        PickupOrScript,
        Scrapping,
        Ingesting,
        DefaultOrConditions,
        Plan,
    }

    [Flags]
    public enum Flag
    {
        FilterNotRequiredToLearn = 0x00000001,
        // Kept by the game's loader (& 7) and by the Creation Kit; neither sets or tests it, and the editor has no
        // control or property for it. On 324 recipes: every spacesuit and helmet "SlotNN" armor-mod recipe, every
        // _AVM_ skin recipe, some quest clothing and companion gift recipes. Purpose not determined
        // (roundtrip/overnight/uk-g, uk-k)
        Unknown1 = 0x0000_0002,
        ExcludeFromWorkshopLod = 0x00000004,
    }
}