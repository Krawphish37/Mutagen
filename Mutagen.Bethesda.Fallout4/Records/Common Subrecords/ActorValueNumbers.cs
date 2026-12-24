using Mutagen.Bethesda.Plugins;

namespace Mutagen.Bethesda.Fallout4;

/// <summary>
/// Records of a form version below 78 hold the number an actor value had in the older games where newer ones hold its FormID.
/// Its record in Fallout4.esm is that number + 0x2BC: RightHand, LeftHand, RightLeg and LeftLeg (013F42, 013F43, 049BE1 and
/// 049BE2:Fallout4.esm) hold B3, B2, B5 and B4, which are RightAttackCondition, LeftAttackCondition, RightMobilityCondition and
/// LeftMobilityCondition (00036F, 00036E, 000371 and 000370). We give the link, and write the number again
/// </summary>
internal static class ActorValueNumbers
{
    public const ushort LinkFormVersion = 78;
    private const uint FirstId = 0x2BC;
    private const uint Count = 206;
    private static readonly ModKey Fallout4Esm = ModKey.FromNameAndExtension("Fallout4.esm");

    public static bool HeldBy(ushort? formVersion) => formVersion < LinkFormVersion;

    /// <summary>The actor value of an old number; false for one that no actor value had (FFFFFFFF: none)</summary>
    public static bool TryGetLink(uint number, out FormKey actorValue)
    {
        actorValue = number < Count ? new FormKey(Fallout4Esm, FirstId + number) : FormKey.Null;
        return number < Count;
    }

    /// <summary>The old number of an actor value; false for one that came with the links, as those of other plugins did</summary>
    public static bool TryGetNumber(FormKey actorValue, out uint number)
    {
        number = actorValue.ID - FirstId;
        return actorValue.ID >= FirstId && number < Count && actorValue.ModKey == Fallout4Esm;
    }
}
