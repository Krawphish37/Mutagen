using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;

namespace Mutagen.Bethesda.Skyrim;

partial class DialogResponsesAdapterBinaryCreateTranslation
{
    public static partial void FillBinaryScriptFragmentsCustom(MutagenFrame frame, IDialogResponsesAdapter item)
    {
        if (ValuePositionRecorder.On) ValuePositionRecorder.Field(frame, nameof(item.ScriptFragments));
        item.ScriptFragments = Mutagen.Bethesda.Skyrim.ScriptFragments.CreateFromBinary(frame: frame);
        if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
    }
}

partial class DialogResponsesAdapterBinaryWriteTranslation
{
    public static partial void WriteBinaryScriptFragmentsCustom(MutagenWriter writer, IDialogResponsesAdapterGetter item)
    {
        if (item.ScriptFragments is not { } frags) return;
        frags.WriteToBinary(writer);
    }
}

partial class DialogResponsesAdapterBinaryOverlay
{
    public partial IScriptFragmentsGetter? GetScriptFragmentsCustom(int location)
    {
        if (ScriptsEndingPos == _structData.Length) return null;
        return ScriptFragmentsBinaryOverlay.ScriptFragmentsFactory(
            _structData.Slice(ScriptsEndingPos),
            _package);
    }
}