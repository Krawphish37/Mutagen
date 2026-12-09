using System.Diagnostics;
using Mutagen.Bethesda.Plugins;
namespace Mutagen.Bethesda.Starfield;

public partial class TalkingActivator
{
    [Flags]
    public enum MajorFlag
    {
        HiddenFromLocalMap = 0x0000_0200,
        RandomAnimStart = 0x0001_0000,
        RadioStation = 0x0002_0000,
    }

    // FNAM (xEdit); the same bits as Activator.Flag
    [Flags]
    public enum Flag
    {
        // FNAM of ACTI, TACT, FLOR, FURN and TERM is one flag word of the activator (all five loaders send it to
        // +A735A0). Bit 0 is the Creation Kit's "Non-Planar" water checkbox (its batch-edit property "Non Planar
        // Water" reads bit 0, CK 2782530); bits 0, 5 and 6 are enabled only with Is Water. Bit 3 is set only on the
        // editor's own run-time LOD water activator (CK 295747B) and is in no record (roundtrip/overnight/uk-i)
        NonPlanar = 0x01,
        IgnoredBySandbox = 0x02,
        IsWater = 0x04,
        IsARadio = 0x10,
        AllowDisplacements = 0x20,
        UseGlobalProbe = 0x40,
    }

    [DebuggerBrowsable(DebuggerBrowsableState.Never)]
    IFormLinkNullableGetter<IVoiceTypeGetter> IHasVoiceTypeGetter.Voice => Voice;
}
