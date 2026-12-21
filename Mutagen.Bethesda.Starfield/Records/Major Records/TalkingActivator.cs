using System.Diagnostics;
using Mutagen.Bethesda.Plugins;
namespace Mutagen.Bethesda.Starfield;

public partial class TalkingActivator
{
    [DebuggerBrowsable(DebuggerBrowsableState.Never)]
    IFormLinkNullableGetter<IVoiceTypeGetter> IHasVoiceTypeGetter.Voice => Voice;
}
