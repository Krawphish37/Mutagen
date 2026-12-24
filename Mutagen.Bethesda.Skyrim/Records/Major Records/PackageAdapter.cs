using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;

namespace Mutagen.Bethesda.Skyrim;

partial class PackageAdapterBinaryCreateTranslation
{
    public static partial void FillBinaryScriptFragmentsCustom(MutagenFrame frame, IPackageAdapter item)
    {
        if (ValuePositionRecorder.On) ValuePositionRecorder.Field(frame, nameof(item.ScriptFragments));
        item.ScriptFragments = Mutagen.Bethesda.Skyrim.PackageScriptFragments.CreateFromBinary(frame: frame);
        if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
    }
}

partial class PackageAdapterBinaryWriteTranslation
{
    public static partial void WriteBinaryScriptFragmentsCustom(MutagenWriter writer, IPackageAdapterGetter item)
    {
        if (item.ScriptFragments is not {} frags) return;
        frags.WriteToBinary(writer);
    }
}

partial class PackageAdapterBinaryOverlay
{
    public partial IPackageScriptFragmentsGetter? GetScriptFragmentsCustom(int location)
    {
        if (ScriptsEndingPos == _structData.Length) return null;
        return PackageScriptFragmentsBinaryOverlay.PackageScriptFragmentsFactory(
            _structData.Slice(ScriptsEndingPos),
            _package);
    }
}
