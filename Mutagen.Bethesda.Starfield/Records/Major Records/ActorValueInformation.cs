namespace Mutagen.Bethesda.Starfield;

partial class ActorValueInformation
{
    [Flags]
    public enum Flag : uint
    {
        Skill = 0x02,
        UsesEnum = 0x04,
        DoNotAllowScriptEdits = 0x8,
        IsFullAvCached = 0x10,
        IsPermanentAvCached = 0x020,
        DefaultToZero = 0x400,
        DefaultToOne = 0x800,
        DefaultToOneHundred = 0x1000,
        ContainsList = 0x8000,
        // On exactly the 48 records that hold NAM2 and NAM3, minimum and maximum (M101)
        HasMinAndMax = 0x8_0000,
        MinimumOne = 0x10_0000,
        MaximumTen = 0x20_0000,
        MaximumOneHundred = 0x40_0000,
        MultiplyByOneHundred = 0x80_0000,
        Percentage = 0x100_0000,
        DamageIsPositive = 0x400_0000,
        GodModeImmune = 0x800_0000,
        Hardcoded = 0x8000_0000,
    }

    public enum Types
    {
        DerivedAttribute,
        SpecialAttribute,
        Skill,
        AiAttribute,
        Resistance,
        Condition,
        Charge,
        IntValue,
        Variable,
        Resource,
        AnimGraphVariable,
    }
}

partial class ActorValueInformationBinaryWriteTranslation
{
    /// <summary>
    /// The bit that makes an actor's default the number in NAM0. It stands on all 116 installed values whose number is another than 0, 1
    /// or 100 and on no other
    /// </summary>
    private const ActorValueInformation.Flag DefaultIsDefaultValue = (ActorValueInformation.Flag)0x2000;

    private const ActorValueInformation.Flag OtherDefaults =
        ActorValueInformation.Flag.DefaultToZero | ActorValueInformation.Flag.DefaultToOne | ActorValueInformation.Flag.DefaultToOneHundred;

    /// <summary>
    /// Without one of its four default bits a value starts at 0, whatever NAM0 says. The three others come first in the game, and no
    /// installed value has two of the four: with one of them the flags stay as they are
    /// </summary>
    internal static ActorValueInformation.Flag? FlagsToWrite(IActorValueInformationGetter item)
    {
        return item.DefaultValue is null or 0 or 1 or 100 || ((item.Flags ?? 0) & OtherDefaults) != 0
            ? item.Flags
            : (item.Flags ?? 0) | DefaultIsDefaultValue;
    }
}
