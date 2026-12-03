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
        IsWater = 0x04,
        NonPlanar = 0x08,
        IsARadio = 0x10,
    }

    [DebuggerBrowsable(DebuggerBrowsableState.Never)]
    IFormLinkNullableGetter<IVoiceTypeGetter> IHasVoiceTypeGetter.Voice => Voice;
}
