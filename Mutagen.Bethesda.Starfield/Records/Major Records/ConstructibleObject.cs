namespace Mutagen.Bethesda.Starfield;

public partial class ConstructibleObject
{
    [Flags]
    public enum MajorFlag
    {
        // On 1,284 recipes, 1,258 of which create a FormList; no record holds official's 0x0008_0000 (M101)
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
        // On 103 of the 3,617 official recipes, e.g. co_Outpost_Structure_Watchtower01 (0DAE42:Starfield.esm)
        Unknown1 = 0x00000002,
        ExcludeFromWorkshopLod = 0x00000004,
    }
}