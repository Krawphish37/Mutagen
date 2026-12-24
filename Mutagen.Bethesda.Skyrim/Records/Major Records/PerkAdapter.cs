using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;

namespace Mutagen.Bethesda.Skyrim;

partial class PerkAdapterBinaryCreateTranslation
{
    public static partial void FillBinaryScriptFragmentsCustom(MutagenFrame frame, IPerkAdapter item)
    {
        if (ValuePositionRecorder.On) ValuePositionRecorder.Field(frame, nameof(item.ScriptFragments));
        item.ScriptFragments = Mutagen.Bethesda.Skyrim.PerkScriptFragments.CreateFromBinary(frame: frame);
        if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
    }
}

partial class PerkAdapterBinaryWriteTranslation
{
    public static partial void WriteBinaryScriptFragmentsCustom(MutagenWriter writer, IPerkAdapterGetter item)
    {
        if (item.ScriptFragments is not {} frags) return;
        frags.WriteToBinary(writer);
    }
}

partial class PerkAdapterBinaryOverlay
{
    public partial IPerkScriptFragmentsGetter? GetScriptFragmentsCustom(int location)
    {
        if (ScriptsEndingPos == _structData.Length) return null;
        return PerkScriptFragmentsBinaryOverlay.PerkScriptFragmentsFactory(
            _structData.Slice(this.ScriptsEndingPos),
            _package);
    }
}