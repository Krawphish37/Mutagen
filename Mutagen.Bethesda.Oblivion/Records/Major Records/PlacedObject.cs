using Mutagen.Bethesda.Plugins.Meta;
using Mutagen.Bethesda.Plugins.Binary.Headers;
using Noggog;
using Mutagen.Bethesda.Oblivion.Internals;
using Mutagen.Bethesda.Plugins.Binary.Overlay;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;

namespace Mutagen.Bethesda.Oblivion;

public partial class PlacedObject
{
    [Flags]
    public enum ActionFlag
    {
        UseDefault = 0x001,
        Activate = 0x002,
        Open = 0x004,
        OpenByDefault = 0x008
    }
}

partial class PlacedObjectBinaryCreateTranslation
{
    public static partial void FillBinaryOpenByDefaultCustom(MutagenFrame frame, IPlacedObjectInternal item, PreviousParse lastParsed)
    {
        item.OpenByDefault = true;
        frame.Position += frame.MetaData.Constants.SubConstants.HeaderLength;
    }

    public static partial void FillBinarySpeedTreeSeedCustom(MutagenFrame frame, IPlacedObjectInternal item, PreviousParse lastParsed)
    {
        var sub = frame.ReadSubrecord();
        var content = sub.Content;
        item.SpeedTreeSeed = content[0];
        // 573 of 129,302 XSED in Oblivion.esm are 4 bytes; the three after the seed are kept.
        item.Unknown = content.Length > 1 ? content.Slice(1).ToArray() : null;
    }
}

partial class PlacedObjectBinaryWriteTranslation
{
    public static partial void WriteBinarySpeedTreeSeedCustom(MutagenWriter writer, IPlacedObjectGetter item)
    {
        if (item.SpeedTreeSeed is not { } seed) return;
        using (HeaderExport.Subrecord(writer, RecordTypes.XSED))
        {
            writer.Write(seed);
            if (item.Unknown is { } unknown)
            {
                writer.Write(unknown);
            }
        }
    }

    public static partial void WriteBinaryOpenByDefaultCustom(MutagenWriter writer, IPlacedObjectGetter item)
    {
        if (item.OpenByDefault)
        {
            using (HeaderExport.Subrecord(writer, RecordTypes.ONAM))
            {
            }
        }
    }
}

partial class PlacedObjectBinaryOverlay
{
    private int? _SpeedTreeSeedLocation;
    partial void SpeedTreeSeedCustomParse(OverlayStream stream, int finalPos, int offset)
    {
        _SpeedTreeSeedLocation = stream.Position - offset;
    }
    public partial byte? GetSpeedTreeSeedCustom() => _SpeedTreeSeedLocation is { } loc
        ? _package.MetaData.Constants.Subrecord(_recordData.Slice(loc)).Content[0]
        : null;
    public ReadOnlyMemorySlice<byte>? Unknown
    {
        get
        {
            if (_SpeedTreeSeedLocation is not { } loc) return null;
            var content = _package.MetaData.Constants.Subrecord(_recordData.Slice(loc)).Content;
            if (content.Length <= 1) return null;
            return content.Slice(1);
        }
    }

    private int? _OpenByDefaultLocation;
    public partial bool GetOpenByDefaultCustom() => _OpenByDefaultLocation.HasValue;
    partial void OpenByDefaultCustomParse(OverlayStream stream, int finalPos, int offset)
    {
        _OpenByDefaultLocation = (ushort)(stream.Position - offset);
    }
}