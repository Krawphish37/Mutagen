namespace Mutagen.Bethesda.Starfield;

partial class LockData
{
    [Flags]
    public enum Flag
    {
        /// <summary>
        /// The lock is closed. Every placed lock that has a level has it (3,197 of 3,851), and it is written for one; 636 without a
        /// level don't. No lock of a terminal menu has it
        /// </summary>
        Locked = 0x1,

        /// <summary>The level grows with the level of the place (02C868:Starfield.esm)</summary>
        LeveledLock = 0x4
    }
}