namespace Mutagen.Bethesda.Starfield;

partial class PackageRoot
{
    [Flags]
    public enum Flag
    {
        RepeatWhenComplete = 0x01,
        // One bit with two labels in the Creation Kit's package window, by the kind of branch.
        // Simultaneous: the branch completes only when all its children have (+E0CF70), not when any one has
        // Sequence: a child that fails ends the sequence; the Creation Kit labels the bit "Fail If Any Child Fails" there.
        // One member, so that the value prints under one name
        RunUntilAllChildrenComplete = 0x02,
    }
}