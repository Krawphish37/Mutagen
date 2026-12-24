using System.Buffers.Binary;
using Mutagen.Bethesda.Oblivion.Internals;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Binary.Overlay;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Noggog;

namespace Mutagen.Bethesda.Oblivion;

partial class RegionBinaryCreateTranslation
{
    public static partial void FillBinaryIconCustom(MutagenFrame frame, IRegionInternal item, PreviousParse lastParsed)
    {
        var icon = frame.ReadSubrecord(RecordTypes.ICON);
        var at = ValuePositionRecorder.Here(frame);
        if (at >= 0) ValuePositionRecorder.At(nameof(item.Icon), at - icon.ContentLength, icon.ContentLength);
        item.Icon = BinaryStringUtility.ProcessWholeToZString(icon.Content, frame.MetaData.Encodings.NonLocalized);
    }

    public static partial ParseResult FillBinaryRegionAreaLogicCustom(MutagenFrame frame, IRegionInternal item, PreviousParse lastParsed)
    {
        var rdat = HeaderTranslation.GetNextSubrecordType(frame.Reader, out var rdatType);
        while (rdat.Equals(RecordTypes.RDAT))
        {
            ParseRegionData(frame, item);
            if (frame.Complete) break;
            rdat = HeaderTranslation.GetNextSubrecordType(frame.Reader, out rdatType);
        }

        return null;
    }

    public static bool IsExpected(RegionData.RegionDataType dataType, RecordType recordType)
    {
        switch (dataType)
        {
            case RegionData.RegionDataType.Object:
                if (!recordType.Equals(RecordTypes.RDOT)) return false;
                break;
            case RegionData.RegionDataType.Weather:
                if (!recordType.Equals(RecordTypes.RDWT)) return false;
                break;
            case RegionData.RegionDataType.Map:
                if (!recordType.Equals(RecordTypes.RDMP)) return false;
                break;
            case RegionData.RegionDataType.Icon:
                if (!recordType.Equals(RecordTypes.ICON)) return false;
                break;
            case RegionData.RegionDataType.Grass:
                if (!recordType.Equals(RecordTypes.RDGS)) return false;
                break;
            case RegionData.RegionDataType.Sound:
                if (!recordType.Equals(RecordTypes.RDSD) && !recordType.Equals(RecordTypes.RDMD)) return false;
                break;
            default:
                return false;
        }
        return true;
    }

    static void ParseRegionData(MutagenFrame frame, IRegionInternal item)
    {
        var rdatFrame = frame.GetSubrecord();
        RegionData.RegionDataType dataType = (RegionData.RegionDataType)BinaryPrimitives.ReadUInt32LittleEndian(rdatFrame.Content);
        int len = rdatFrame.TotalLength;
        var spawn = frame.SpawnAll();
        if (spawn.Remaining > rdatFrame.TotalLength)
        {
            var subMeta = frame.GetSubrecordHeader(offset: rdatFrame.TotalLength);
            if (IsExpected(dataType, subMeta.RecordType))
            {
                len += subMeta.TotalLength;
            }
        }
        switch (dataType)
        {
            case RegionData.RegionDataType.Object:
                if (ValuePositionRecorder.On) ValuePositionRecorder.Field(frame, nameof(item.Objects));
                item.Objects = RegionObjects.CreateFromBinary(frame.SpawnWithLength(len, checkFraming: false));
                if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
                break;
            case RegionData.RegionDataType.Map:
                if (ValuePositionRecorder.On) ValuePositionRecorder.Field(frame, nameof(item.MapName));
                item.MapName = RegionMap.CreateFromBinary(frame.SpawnWithLength(len, checkFraming: false));
                if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
                break;
            case RegionData.RegionDataType.Grass:
                if (ValuePositionRecorder.On) ValuePositionRecorder.Field(frame, nameof(item.Grasses));
                item.Grasses = RegionGrasses.CreateFromBinary(frame.SpawnWithLength(len, checkFraming: false));
                if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
                break;
            case RegionData.RegionDataType.Sound:
                if (frame.Reader.TryGetSubrecordHeader(out var nextRec, offset: len)
                    && (nextRec.RecordType.Equals(RecordTypes.RDSD) || nextRec.RecordType.Equals(RecordTypes.RDMD)))
                {
                    len += nextRec.TotalLength;
                }
                if (ValuePositionRecorder.On) ValuePositionRecorder.Field(frame, nameof(item.Sounds));
                item.Sounds = RegionSounds.CreateFromBinary(frame.SpawnWithLength(len, checkFraming: false));
                if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
                break;
            case RegionData.RegionDataType.Weather:
                if (ValuePositionRecorder.On) ValuePositionRecorder.Field(frame, nameof(item.Weather));
                item.Weather = RegionWeather.CreateFromBinary(frame.SpawnWithLength(len, checkFraming: false));
                if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
                break;
            case RegionData.RegionDataType.Icon:
                // The data header (override, priority) is kept, so the icon is written back as a data entry
                // (Oblivion.esm 03EAD0, the one region of the game that has an icon)
                if (ValuePositionRecorder.On) ValuePositionRecorder.Field(frame, nameof(item.IconData));
                item.IconData = RegionIcon.CreateFromBinary(frame.SpawnWithLength(rdatFrame.TotalLength, checkFraming: false));
                if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
                if (len > rdatFrame.TotalLength)
                {
                    var icon = frame.ReadSubrecord(RecordTypes.ICON);
                    var at = ValuePositionRecorder.Here(frame);
                    if (at >= 0) ValuePositionRecorder.At(item.Icon == null ? nameof(item.Icon) : "IconData.Icon", at - icon.ContentLength, icon.ContentLength);
                    var path = BinaryStringUtility.ProcessWholeToZString(icon.Content, frame.MetaData.Encodings.NonLocalized);
                    if (item.Icon == null) item.Icon = path;
                    else item.IconData.Icon = path;
                }
                break;
            default:
                throw new NotImplementedException();
        }
    }
}

partial class RegionBinaryWriteTranslation
{
    /// <summary>
    /// The icon stands at the top of the record unless the record has an icon data entry, which then holds it. An entry
    /// with an icon of its own leaves the region's at the top.
    /// </summary>
    public static partial void WriteBinaryIconCustom(MutagenWriter writer, IRegionGetter item)
    {
        if (item.IconData is { Icon: null }) return;
        WriteIcon(writer, item.Icon);
    }

    static void WriteIcon(MutagenWriter writer, string? icon)
    {
        StringBinaryTranslation.Instance.WriteNullable(
            writer: writer,
            item: icon,
            header: RecordTypes.ICON,
            binaryType: StringBinaryType.NullTerminate);
    }

    public static partial void WriteBinaryRegionAreaLogicCustom(MutagenWriter writer, IRegionGetter item)
    {
        item.Objects?.WriteToBinary(writer);
        item.Weather?.WriteToBinary(writer);
        item.MapName?.WriteToBinary(writer);
        if (item.IconData != null)
        {
            item.IconData.WriteToBinary(writer);
            WriteIcon(writer, item.IconData.Icon ?? item.Icon);
        }
        item.Grasses?.WriteToBinary(writer);
        item.Sounds?.WriteToBinary(writer);
    }
}

partial class RegionBinaryOverlay : IRegionGetter
{
    #region Icon
    private int? _iconLocation;
    private int? _secondaryIconLocation;
    public partial string? GetIconCustom()
    {
        if (_iconLocation.HasValue)
        {
            return BinaryStringUtility.ProcessWholeToZString(HeaderTranslation.ExtractSubrecordMemory(_recordData, _iconLocation.Value, _package.MetaData.Constants), _package.MetaData.Encodings.NonLocalized);
        }
        if (_secondaryIconLocation.HasValue)
        {
            return BinaryStringUtility.ProcessWholeToZString(HeaderTranslation.ExtractSubrecordMemory(_recordData, _secondaryIconLocation.Value, _package.MetaData.Constants), _package.MetaData.Encodings.NonLocalized);
        }
        return default;
    }
    #endregion

    private ReadOnlyMemorySlice<byte>? _objectsSpan;
    public IRegionObjectsGetter? Objects => _objectsSpan.HasValue ? RegionObjectsBinaryOverlay.RegionObjectsFactory(new OverlayStream(_objectsSpan.Value, _package), _package) : default;

    private ReadOnlyMemorySlice<byte>? _weatherSpan;
    public IRegionWeatherGetter? Weather => _weatherSpan.HasValue ? RegionWeatherBinaryOverlay.RegionWeatherFactory(new OverlayStream(_weatherSpan.Value, _package), _package) : default;
        
    private ReadOnlyMemorySlice<byte>? _mapSpan;
    public IRegionMapGetter? MapName => _mapSpan.HasValue ? RegionMapBinaryOverlay.RegionMapFactory(new OverlayStream(_mapSpan.Value, _package), _package) : default;
        
    private ReadOnlyMemorySlice<byte>? _grassesSpan;
    public IRegionGrassesGetter? Grasses => _grassesSpan.HasValue ? RegionGrassesBinaryOverlay.RegionGrassesFactory(new OverlayStream(_grassesSpan.Value, _package), _package) : default;

    private ReadOnlyMemorySlice<byte>? _iconDataSpan;
    public IRegionIconGetter? IconData
    {
        get
        {
            if (_iconDataSpan is not { } span) return null;
            var ret = (RegionIconBinaryOverlay)RegionIconBinaryOverlay.RegionIconFactory(new OverlayStream(span, _package), _package);
            if (_iconLocation.HasValue && _secondaryIconLocation is { } own)
            {
                ret.Icon = BinaryStringUtility.ProcessWholeToZString(HeaderTranslation.ExtractSubrecordMemory(_recordData, own, _package.MetaData.Constants), _package.MetaData.Encodings.NonLocalized);
            }
            return ret;
        }
    }

    private ReadOnlyMemorySlice<byte>? _soundsSpan;
    public IRegionSoundsGetter? Sounds => _soundsSpan.HasValue ? RegionSoundsBinaryOverlay.RegionSoundsFactory(new OverlayStream(_soundsSpan.Value, _package), _package) : default;

    public partial ParseResult RegionAreaLogicCustomParse(
        OverlayStream stream,
        int offset, 
        PreviousParse lastParsed)
    {
        var rdat = stream.GetSubrecordHeader();
        while (rdat.RecordType.Equals(RecordTypes.RDAT))
        {
            ParseRegionData(stream, offset);
            if (stream.Complete) break;
            rdat = stream.GetSubrecordHeader();
        }

        return null;
    }

    partial void IconCustomParse(OverlayStream stream, int finalPos, int offset)
    {
        _iconLocation = (ushort)(stream.Position - offset);
        stream.ReadSubrecord();
    }

    private void ParseRegionData(OverlayStream stream, int offset)
    {
        int loc = stream.Position - offset;
        var rdatFrame = stream.ReadSubrecord();
        RegionData.RegionDataType dataType = (RegionData.RegionDataType)BinaryPrimitives.ReadUInt32LittleEndian(rdatFrame.Content);
        var len = rdatFrame.TotalLength;
        if (!stream.Complete)
        {
            var contentMeta = stream.GetSubrecordHeader();
            if (RegionBinaryCreateTranslation.IsExpected(dataType, contentMeta.RecordType))
            {
                len += contentMeta.TotalLength;
                stream.Position += contentMeta.TotalLength;
            }
        }
        switch (dataType)
        {
            case RegionData.RegionDataType.Object:
                _objectsSpan = _recordData.Slice(loc, len);
                break;
            case RegionData.RegionDataType.Map:
                _mapSpan = _recordData.Slice(loc, len);
                break;
            case RegionData.RegionDataType.Grass:
                _grassesSpan = _recordData.Slice(loc, len);
                break;
            case RegionData.RegionDataType.Sound:
                // Music or sounds alone can be the last there is
                if (!stream.Complete)
                {
                    var nextRec = stream.GetSubrecordHeader();
                    if (nextRec.RecordType.Equals(RecordTypes.RDSD) || nextRec.RecordType.Equals(RecordTypes.RDMD))
                    {
                        len += nextRec.TotalLength;
                        stream.Position += nextRec.TotalLength;
                    }
                }

                _soundsSpan = _recordData.Slice(loc, len);
                break;
            case RegionData.RegionDataType.Weather:
                _weatherSpan = _recordData.Slice(loc, len);
                break;
            case RegionData.RegionDataType.Icon:
                _iconDataSpan = _recordData.Slice(loc, rdatFrame.TotalLength);
                if (len > rdatFrame.TotalLength) _secondaryIconLocation = loc + rdatFrame.TotalLength;
                break;
            default:
                throw new NotImplementedException();
        }
    }
}

partial class RegionIconBinaryOverlay
{
    // Set by the region (above), which alone can tell whose icon it is
    public string? Icon { get; internal set; }
}
