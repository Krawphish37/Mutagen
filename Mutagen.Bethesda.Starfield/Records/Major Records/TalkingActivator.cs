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

    /// <summary>
    /// FNAM, a 16-bit set of flags: xEdit's Starfield definitions name bits 2, 3 and 4 (wbFlagsList([2, 'Is Water',
    /// 3, 'Non-Planar', 4, 'Is a Radio'])). No TACT of a 418-plugin Data folder sets any.
    /// </summary>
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
