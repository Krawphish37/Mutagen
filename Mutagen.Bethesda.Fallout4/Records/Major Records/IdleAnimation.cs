namespace Mutagen.Bethesda.Fallout4;

public partial class IdleAnimation
{
    [Flags]
    public enum Flag
    {
        /// <summary>
        /// Hangs under no parent: every idle with this bit has both links of its RelatedIdles empty
        /// </summary>
        Loose = 0x01,
        Sequence = 0x02,
        NoAttacking = 0x04,
        Blocking = 0x08,
    }
}
