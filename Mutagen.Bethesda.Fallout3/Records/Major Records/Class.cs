namespace Mutagen.Bethesda.Fallout3;

public partial class Class
{
    partial void CustomCtor()
    {
        // No skill, as the game starts one and as 173 of the 624 places on the installed classes have it. 0 is Aggression, which none has
        ClearTagSkills(TagSkills);
    }

    internal static void ClearTagSkills(ActorValue[] tagSkills) => tagSkills.AsSpan().Fill(ActorValue.None);

    internal static ActorValue[] StartTagSkills()
    {
        var ret = new ActorValue[4];
        ClearTagSkills(ret);
        return ret;
    }

    [Flags]
    public enum Flag
    {
        Playable = 0x01,
        Guard = 0x02,
    }

    /// <summary>
    /// An enum for the NPC stats in Fallout3
    /// </summary>
    public enum Attribute
    {
        Strength = 0,
        Perception = 1,
        Endurance = 2,
        Charisma = 3,
        Intelligence = 4,
        Agility = 5,
        Luck = 6,
    }

    [Flags]
    public enum ClassService
    {
        Weapons = 0x0000_0001,
        Armor = 0x0000_0002,
        Alcohol = 0x0000_0004,
        Books = 0x0000_0008,
        Food = 0x0000_0010,
        Chems = 0x0000_0020,
        Stimpaks = 0x0000_0040,
        Miscellaneous = 0x0000_0400,
        Training = 0x0000_4000,
        Recharge = 0x0001_0000,
        Repair = 0x0002_0000,
    }
}

partial class ClassSetterCommon
{
    private static void TagSkillsCustomClear(IClass item) => Class.ClearTagSkills(item.TagSkills);
}
