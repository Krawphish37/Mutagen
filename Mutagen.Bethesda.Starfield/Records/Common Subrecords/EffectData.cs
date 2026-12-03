using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Noggog;

namespace Mutagen.Bethesda.Starfield;

public partial class EffectData
{
    /// <summary>The last form version at which the area is stored as a whole number; above it, as a float</summary>
    public const ushort LastWholeAreaVersion = 221;

    /// <summary>A record's form version; the current layout where none is known (an object read on its own)</summary>
    internal static int Version(ushort? formVersion) => formVersion ?? int.MaxValue;
}

partial class EffectDataBinaryCreateTranslation
{
    public static partial void FillBinaryAreaCustom(MutagenFrame frame, IEffectData item)
    {
        var whole = EffectData.Version(frame.MetaData.FormVersion) <= EffectData.LastWholeAreaVersion;
        var at = ValuePositionRecorder.Here(frame);
        item.Area = whole ? frame.ReadInt32() : frame.ReadFloat();
        ValuePositionRecorder.Value(frame, nameof(item.Area), at, converted: whole);
    }
}

partial class EffectDataBinaryWriteTranslation
{
    public static partial void WriteBinaryAreaCustom(MutagenWriter writer, IEffectDataGetter item)
    {
        if (EffectData.Version(writer.MetaData.FormVersion) <= EffectData.LastWholeAreaVersion)
        {
            writer.Write(checked((int)MathF.Round(item.Area)));
        }
        else
        {
            writer.Write(item.Area);
        }
    }
}

partial class EffectDataBinaryOverlay
{
    public partial float GetAreaCustom(int location)
    {
        if (_structData.Length < location + 4) return default;
        return EffectData.Version(_package.FormVersion?.FormVersion) <= EffectData.LastWholeAreaVersion
            ? System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(_structData.Span.Slice(location, 4))
            : _structData.Slice(location, 4).Float();
    }
}
