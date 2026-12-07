namespace Mutagen.Bethesda.Starfield;

partial class Planet
{
    public enum BodyTypeEnum
    {
        Undefined = 0,
        Star = 1,
        Planet = 2,
        Moon = 3,
        Orbital = 4,
        AsteroidBelt = 5,
        Station = 6,
    }

    [Flags]
    public enum PlayerKnowledgeFlag : uint
    {
        InitialScan = 0x0000_0001,
        Visited = 0x0000_0002,
        EnteredSystem = 0x0000_0004,
        // xEdit: "Unknown 31". Set on 414 of the 932 planets with NNAM in Starfield.esm, on no planet added after it.
        // Both programs pass it through (the game ORs NNAM into the player-knowledge component, whose users take bits
        // 1, 2, 4, 5 and 6; the Creation Kit writes the word back unchanged); neither sets or tests it. A leftover of
        // whatever made the original galaxy records (roundtrip/overnight/uk-g, uk-l)
        Unknown31 = 0x8000_0000,
    }
}

partial class AddedWorldspace
{
    // xEdit (PNDT EOVR 'Edited Worldspaces'): 'Type' 0 = Removed, 1 = Added. All 8 entries in the official plugins are 1.
    public enum ChangeType : byte
    {
        Removed = 0,
        Added = 1,
    }
}
