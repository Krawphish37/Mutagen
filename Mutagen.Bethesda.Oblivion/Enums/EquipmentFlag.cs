namespace Mutagen.Bethesda.Oblivion;

[Flags]
public enum EquipmentFlag
{
    HideRings = 0x01,
    HideAmulets = 0x02,
    NonPlayable = 0x40,
    HeavyArmor = 0x80
}