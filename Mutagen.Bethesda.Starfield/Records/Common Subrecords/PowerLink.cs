namespace Mutagen.Bethesda.Starfield;

partial class PowerLink
{
    // The Creation Kit's own words, from the Link Type column of its power grid summary (CK +1A847F0).
    // In the game a wire item makes Wired, a pack-in item Direct and a power-link item User.
    public enum LinkTypeOption
    {
        Wired = 0,
        // A link the programs make by themselves, with no wire: an object and the power volume it stands in, a
        // workshop and its items. A wired, direct or user link between the same two objects replaces it (+66BFC0)
        Wireless = 1,
        // The only type in the plugins (999 of 999)
        Direct = 2,
        User = 3,
    }
}
