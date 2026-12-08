namespace Mutagen.Bethesda.Starfield;

partial class LocationReferenceType
{
    // Record header flags. Bit 31 is the LCRT window's "Unique" checkbox, "Must Be Unique" in the Creation Kit's
    // batch edit (getter CK +F78CE0): the editor refuses to place a second reference with a unique ref type
    // (CK +2601840) and warns at CK +2969F5F. No game reader was found; no LCRT in Data has it (roundtrip/overnight/uk-o).
    // uint because it names bit 31 (see NavigationMesh.MajorFlag).
    [Flags]
    public enum MajorFlag : uint
    {
        MustBeUnique = 0x8000_0000,
    }
}
