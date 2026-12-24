namespace Mutagen.Bethesda.Skyrim;

public enum FurnitureEntryType
{
    // As the conditions store them, 16 bits up from where official had them (EnterChairCHILDFront, 03B071:Skyrim.esm, holds
    // 0x1_0000; M99). No condition holds Up; the furniture has it as the fifth bit of the same number (FNPR of 0F5100:Skyrim.esm)
    Front = 0x01_0000,
    Behind = 0x02_0000,
    Right = 0x04_0000,
    Left = 0x08_0000,
    Up = 0x10_0000
}
