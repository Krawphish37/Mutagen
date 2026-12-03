using System.Buffers.Binary;
using Mutagen.Bethesda.Starfield.Internals;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Aspects;
using Mutagen.Bethesda.Plugins.Binary.Overlay;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Mutagen.Bethesda.Plugins.Masters;
using Mutagen.Bethesda.Translations.Binary;
using Noggog;

namespace Mutagen.Bethesda.Starfield;

partial class ObjectTemplateBinaryCreateTranslation<T>
    where T : struct, Enum
{
    public static partial ParseResult FillBinaryOBTSLogicCustom(MutagenFrame frame, IObjectTemplate<T> item,
        PreviousParse lastParsed)
    {
        frame.ReadSubrecordHeader(RecordTypes.OBTS);
        // The two counts come first; the lists they count are read last
        var countsAt = ValuePositionRecorder.Here(frame);
        var includeCount = frame.ReadUInt32();
        var propertyCount = frame.ReadUInt32();
        var at = ValuePositionRecorder.Here(frame);
        item.LevelMin = frame.ReadUInt16();
        ValuePositionRecorder.Value(frame, nameof(item.LevelMin), at);
        at = ValuePositionRecorder.Here(frame);
        item.LevelMax = frame.ReadUInt16();
        ValuePositionRecorder.Value(frame, nameof(item.LevelMax), at);
        at = ValuePositionRecorder.Here(frame);
        item.AddonIndex = frame.ReadInt16();
        ValuePositionRecorder.Value(frame, nameof(item.AddonIndex), at);
        at = ValuePositionRecorder.Here(frame);
        item.Default = BooleanBinaryTranslation<MutagenFrame>.Instance.Parse(frame, 1);
        ValuePositionRecorder.Value(frame, nameof(item.Default), at);
        if (ValuePositionRecorder.On) ValuePositionRecorder.List(frame, nameof(item.Keywords));
        at = ValuePositionRecorder.Here(frame);
        var keywordCount = frame.ReadUInt8();
        if (at >= 0) ValuePositionRecorder.Count(frame, at);
        item.Keywords.SetTo(
            Mutagen.Bethesda.Plugins.Binary.Translations.ListBinaryTranslation<IFormLinkGetter<IKeywordGetter>>
                .Instance.Parse(
                    amount: keywordCount,
                    reader: frame,
                    transl: FormLinkBinaryTranslation.Instance.Parse));
        if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
        at = ValuePositionRecorder.Here(frame);
        item.MinLevelForRanks = frame.ReadUInt8();
        ValuePositionRecorder.Value(frame, nameof(item.MinLevelForRanks), at);
        at = ValuePositionRecorder.Here(frame);
        item.AltLevelsPerTier = frame.ReadUInt8();
        ValuePositionRecorder.Value(frame, nameof(item.AltLevelsPerTier), at);
        if (ValuePositionRecorder.On) ValuePositionRecorder.List(frame, nameof(item.Includes));
        if (countsAt >= 0) ValuePositionRecorder.CountAt(countsAt, 4);
        item.Includes.SetTo(
            Mutagen.Bethesda.Plugins.Binary.Translations.ListBinaryTranslation<ObjectTemplateInclude>.Instance
                .Parse(
                    reader: frame,
                    amount: checked((int)includeCount),
                    transl: ObjectTemplateInclude.TryCreateFromBinary));
        if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
        if (ValuePositionRecorder.On) ValuePositionRecorder.List(frame, nameof(item.Properties));
        if (countsAt >= 0) ValuePositionRecorder.CountAt(countsAt + 4, 4);
        item.Properties.SetTo(ReadProperties(frame, checked((int)propertyCount)));
        if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
        return (int)ObjectTemplate_FieldIndex.Properties;
    }

    public static IEnumerable<AObjectModProperty<T>> ReadProperties(MutagenFrame stream, int count)
    {
        for (int i = 0; i < count; i++)
        {
            var at = ValuePositionRecorder.Here(stream);
            if (ValuePositionRecorder.On) ValuePositionRecorder.Item(stream, i);
            var property = ReadProperty(stream.MetaData, stream.ReadSpan(PropertyLength(stream.GetSpan(checked((int)Math.Min(stream.Remaining, 16))))));
            if (at >= 0) NoteProperty(at, property, checked((int)(ValuePositionRecorder.Here(stream) - at)));
            if (ValuePositionRecorder.On) ValuePositionRecorder.End(stream);
            yield return property;
        }
    }

    /// <summary>
    /// The byte length of the property that starts at <paramref name="data"/>: 24, except for a String property
    /// (value type 3), whose value is a UInt32 length followed by that many bytes
    /// </summary>
    public static int PropertyLength(ReadOnlySpan<byte> data)
    {
        if (data.Length < 16 || data[0] != (byte)ObjectModProperty.ValueType.String) return FixedPropertyLength;
        return checked(FixedPropertyLength - 4 + (int)BinaryPrimitives.ReadUInt32LittleEndian(data[12..]));
    }

    public const int FixedPropertyLength = 24;

    /// <summary>
    /// The properties of an overlay: a fixed-stride list unless one of them is a String property, which makes the
    /// items differ in length; then they are parsed up front
    /// </summary>
    public static IReadOnlyList<IAObjectModPropertyGetter<T>> OverlayProperties(
        ReadOnlyMemorySlice<byte> data,
        BinaryOverlayFactoryPackage package,
        int count)
    {
        var pos = 0;
        var anyString = false;
        for (int i = 0; i < count; i++)
        {
            var len = PropertyLength(data.Span.Slice(pos));
            if (len != FixedPropertyLength || data[pos] == (byte)ObjectModProperty.ValueType.String) anyString = true;
            pos += len;
        }
        if (!anyString)
        {
            return BinaryOverlayList.FactoryByCount<IAObjectModPropertyGetter<T>>(
                data.Slice(0, FixedPropertyLength * count),
                package,
                itemLength: FixedPropertyLength,
                count: checked((uint)count),
                getter: (s, p) => ReadProperty(p.MetaData, s));
        }
        var ret = new IAObjectModPropertyGetter<T>[count];
        pos = 0;
        for (int i = 0; i < count; i++)
        {
            var len = PropertyLength(data.Span.Slice(pos));
            ret[i] = ReadProperty(package.MetaData, data.Span.Slice(pos, len));
            pos += len;
        }
        return ret;
    }

    /// <summary>C60: where a property's values sit in its bytes (from <paramref name="at"/>)</summary>
    private static void NoteProperty(long at, AObjectModProperty<T> property, int length)
    {
        ValuePositionRecorder.At("FunctionType", at + 4, 1);
        ValuePositionRecorder.At(nameof(property.Property), at + 8, 4);
        switch (property)
        {
            case ObjectModBoolProperty<T> b:
                ValuePositionRecorder.At(nameof(b.Value), at + 12, 1);
                ValuePositionRecorder.At(nameof(b.Value2), at + 16, 1);
                break;
            case ObjectModStringProperty<T> s:
                ValuePositionRecorder.At(nameof(s.Value), at + 12, length - 16);
                break;
            case ObjectModEnumProperty<T> e:
                ValuePositionRecorder.At(nameof(e.EnumIntValue), at + 12, 4);
                ValuePositionRecorder.At(nameof(e.Unused), at + 16, 4);
                break;
            case ObjectModFormLinkIntProperty<T> fi:
                ValuePositionRecorder.At(nameof(fi.Record), at + 12, 4);
                ValuePositionRecorder.At(nameof(fi.Value), at + 16, 4);
                break;
            case ObjectModFormLinkFloatProperty<T> ff:
                ValuePositionRecorder.At(nameof(ff.Record), at + 12, 4);
                ValuePositionRecorder.At(nameof(ff.Value), at + 16, 4);
                break;
            default:
                // Int and Float
                ValuePositionRecorder.At("Value", at + 12, 4);
                ValuePositionRecorder.At("Value2", at + 16, 4);
                break;
        }
        ValuePositionRecorder.At(nameof(property.Step), at + length - 4, 4);
    }

    public static AObjectModProperty<T> ReadProperty(ParsingMeta meta, ReadOnlySpan<byte> data)
    {
        AObjectModProperty<T> ret;
        var type = (ObjectModProperty.ValueType)data[0];
        var enumVal = data[4];
        var Prop = Enums<T>.Convert(BinaryPrimitives.ReadUInt32LittleEndian(data[8..]));
        switch (type)
        {
            case ObjectModProperty.ValueType.Int:
                ret = new ObjectModIntProperty<T>()
                {
                    FunctionType = (ObjectModProperty.FloatFunctionType)enumVal,
                    Value = BinaryPrimitives.ReadUInt32LittleEndian(data[12..]),
                    Value2 = BinaryPrimitives.ReadUInt32LittleEndian(data[16..]),
                };
                break;
            case ObjectModProperty.ValueType.Float:
                ret = new ObjectModFloatProperty<T>()
                {
                    FunctionType = (ObjectModProperty.FloatFunctionType)enumVal,
                    Value = BinaryPrimitives.ReadSingleLittleEndian(data[12..]),
                    Value2 = BinaryPrimitives.ReadSingleLittleEndian(data[16..]),
                };
                break;
            case ObjectModProperty.ValueType.Bool:
                ret = new ObjectModBoolProperty<T>()
                {
                    FunctionType = (ObjectModProperty.BoolFunctionType)enumVal,
                    Value = data[12] > 0,
                    Value2 = data[16] > 0,
                };
                break;
            case ObjectModProperty.ValueType.String:
                // A UInt32 length, then that many bytes: the characters and their terminating zero
                ret = new ObjectModStringProperty<T>()
                {
                    FunctionType = (ObjectModProperty.FloatFunctionType)enumVal,
                    Value = BinaryStringUtility.ProcessWholeToZString(
                        data.Slice(16, checked((int)BinaryPrimitives.ReadUInt32LittleEndian(data[12..]))),
                        meta.Encodings.NonTranslated),
                };
                break;
            case ObjectModProperty.ValueType.FormIdInt:
            {
                var prop = new ObjectModFormLinkIntProperty<T>()
                {
                    FunctionType = (ObjectModProperty.FormLinkFunctionType)enumVal,
                };
                prop.Record.SetTo(FormKeyBinaryTranslation.Instance.Parse(data[12..], meta.MasterReferences));
                prop.Value = BinaryPrimitives.ReadUInt32LittleEndian(data[16..]);
                ret = prop;
                break;
            }
            case ObjectModProperty.ValueType.Enum:
                ret = new ObjectModEnumProperty<T>()
                {
                    FunctionType = (ObjectModProperty.EnumFunctionType)enumVal,
                    EnumIntValue = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(12, 4)),
                    Unused = BinaryPrimitives.ReadUInt32LittleEndian(data[16..]),
                };
                break;
            case ObjectModProperty.ValueType.FormIdFloat:
            {
                var prop = new ObjectModFormLinkFloatProperty<T>()
                {
                    FunctionType = (ObjectModProperty.FloatFunctionType)enumVal,
                };
                prop.Record.SetTo(FormKeyBinaryTranslation.Instance.Parse(data[12..], meta.MasterReferences));
                prop.Value = BinaryPrimitives.ReadSingleLittleEndian(data[16..]);
                ret = prop;
                break;
            }
            default:
                throw new NotImplementedException();
        }

        ret.Property = Prop;
        // data may run past this property (an overlay list hands over the rest of its bytes)
        ret.Step = BinaryPrimitives.ReadSingleLittleEndian(data[(PropertyLength(data) - 4)..]);
        return ret;
    }
}

partial class ObjectTemplateBinaryWriteTranslation
{
    public static partial void WriteBinaryOBTSLogicCustom<T>(
        MutagenWriter writer,
        IObjectTemplateGetter<T> item)
        where T : struct, Enum
    {
        using var header = HeaderExport.Subrecord(writer, RecordTypes.OBTS);
        writer.Write(item.Includes.Count);
        writer.Write(item.Properties.Count);
        writer.Write(item.LevelMin);
        writer.Write(item.LevelMax);
        writer.Write(item.AddonIndex);
        BooleanBinaryTranslation<MutagenFrame>.Instance.Write(writer, item.Default);
        Mutagen.Bethesda.Plugins.Binary.Translations.ListBinaryTranslation<IFormLinkGetter<IKeywordGetter>>.Instance.Write(
            writer: writer,
            items: item.Keywords,
            countLengthLength: 1,
            transl: (MutagenWriter subWriter, IFormLinkGetter<IKeywordGetter> subItem, TypedWriteParams conv) =>
            {
                FormLinkBinaryTranslation.Instance.Write(
                    writer: subWriter,
                    item: subItem);
            });
        writer.Write(item.MinLevelForRanks);
        writer.Write(item.AltLevelsPerTier);
        Mutagen.Bethesda.Plugins.Binary.Translations.ListBinaryTranslation<IObjectTemplateIncludeGetter>.Instance.Write(
            writer: writer,
            items: item.Includes,
            transl: (MutagenWriter subWriter, IObjectTemplateIncludeGetter subItem) =>
            {
                subItem.WriteToBinary(subWriter);
            });
        Mutagen.Bethesda.Plugins.Binary.Translations.ListBinaryTranslation<IAObjectModPropertyGetter<T>>.Instance.Write(
            writer: writer,
            items: item.Properties,
            transl: (MutagenWriter subWriter, IAObjectModPropertyGetter<T> subItem) =>
            {
                WriteProperty(subWriter, subItem);
            });
    }

    public static void WriteProperty<T>(MutagenWriter writer, IAObjectModPropertyGetter<T> property)
        where T : struct, Enum
    {
        switch (property)
        {
            case IObjectModIntPropertyGetter<T> intProp:
                WritePropertyFields(writer, property, ObjectModProperty.ValueType.Int, intProp.FunctionType);
                writer.Write(intProp.Value);
                writer.Write(intProp.Value2);
                break;
            case IObjectModFloatPropertyGetter<T> floatProp:
                WritePropertyFields(writer, property, ObjectModProperty.ValueType.Float, floatProp.FunctionType);
                writer.Write(floatProp.Value);
                writer.Write(floatProp.Value2);
                break;
            case IObjectModBoolPropertyGetter<T> boolProp:
                WritePropertyFields(writer, property, ObjectModProperty.ValueType.Bool, boolProp.FunctionType);
                BooleanBinaryTranslation<MutagenFrame>.Instance.Write(writer, boolProp.Value, 4);
                BooleanBinaryTranslation<MutagenFrame>.Instance.Write(writer, boolProp.Value2, 4);
                break;
            case IObjectModStringPropertyGetter<T> stringProp:
                WritePropertyFields(writer, property, ObjectModProperty.ValueType.String, stringProp.FunctionType);
                StringBinaryTranslation.Instance.Write(writer, stringProp.Value, StringBinaryType.PrependLengthWithNullIfContent);
                break;
            case IObjectModFormLinkIntPropertyGetter<T> linkIntProp:
                WritePropertyFields(writer, property, ObjectModProperty.ValueType.FormIdInt, linkIntProp.FunctionType);
                FormLinkBinaryTranslation.Instance.Write(writer, linkIntProp.Record);
                writer.Write(linkIntProp.Value);
                break;
            case IObjectModEnumPropertyGetter<T> enumProp:
                WritePropertyFields(writer, property, ObjectModProperty.ValueType.Enum, enumProp.FunctionType);
                writer.Write(enumProp.EnumIntValue);
                writer.Write(enumProp.Unused);
                break;
            case IObjectModFormLinkFloatPropertyGetter<T> linkFloatProp:
                WritePropertyFields(writer, property, ObjectModProperty.ValueType.FormIdFloat, linkFloatProp.FunctionType);
                FormLinkBinaryTranslation.Instance.Write(writer, linkFloatProp.Record);
                writer.Write(linkFloatProp.Value);
                break;
            default:
                break;
        }
        writer.Write(property.Step);
    }

    private static void WritePropertyFields<TPropertyEnum, TValueEnum, TFunctionEnum>(MutagenWriter writer, IAObjectModPropertyGetter<TPropertyEnum> prop, TValueEnum type, TFunctionEnum func)
        where TPropertyEnum : struct, Enum
        where TValueEnum : struct, Enum
        where TFunctionEnum : struct, Enum
    {
        writer.Write(checked((byte)Enums<TValueEnum>.ConvertFrom(type)));
        writer.WriteZeros(3);
        writer.Write(checked((byte)Enums<TFunctionEnum>.ConvertFrom(func)));
        writer.WriteZeros(3);
        writer.Write(checked((uint)Enums<TPropertyEnum>.ConvertFrom(prop.Property)));
    }
}

partial class ObjectTemplateBinaryOverlay<T>
{
    private int? _obtsLoc;
    private uint _includeCount => BinaryPrimitives.ReadUInt32LittleEndian(_recordData.Slice(_obtsLoc!.Value));
    private uint _propertyCount => BinaryPrimitives.ReadUInt32LittleEndian(_recordData.Slice(_obtsLoc!.Value + 4));
    private byte? _keywordCount;
    private int? _postKeywordLoc;
    private int IncludeLoc => _postKeywordLoc!.Value + 2;

    public partial ParseResult OBTSLogicCustomParse(OverlayStream stream, int offset, PreviousParse lastParsed)
    {
        _obtsLoc = (stream.Position - offset) + stream.MetaData.Constants.SubConstants.HeaderLength;
        _keywordCount = _recordData[_obtsLoc.Value + 15];
        stream.ReadSubrecord(RecordTypes.OBTS);
        Keywords = BinaryOverlayList.FactoryByStartIndex(
            _recordData.Slice(_obtsLoc.Value + 16, _keywordCount!.Value * 4),
            _package,
            itemLength: 4,
            getter: (s, p) => FormLinkBinaryTranslation.Instance.OverlayFactory<IKeywordGetter>(p, s));
        _postKeywordLoc = _obtsLoc!.Value + 16 + (4 * _keywordCount!.Value);
        var includeLen = checked((int)(7 * _includeCount));
        Includes = BinaryOverlayList.FactoryByStartIndex(
            _recordData.Slice(IncludeLoc, includeLen),
            _package,
            itemLength: 7,
            getter: (s, p) => ObjectTemplateIncludeBinaryOverlay.ObjectTemplateIncludeFactory(s, p));
        Properties = ObjectTemplateBinaryCreateTranslation<T>.OverlayProperties(
            _recordData.Slice(IncludeLoc + includeLen),
            _package,
            checked((int)_propertyCount));
        return (int)ObjectTemplate_FieldIndex.Properties;
    }

    public ushort LevelMin => BinaryPrimitives.ReadUInt16LittleEndian(_recordData.Slice(_obtsLoc!.Value + 8));
    public ushort LevelMax => BinaryPrimitives.ReadUInt16LittleEndian(_recordData.Slice(_obtsLoc!.Value + 10));
    public short AddonIndex => BinaryPrimitives.ReadInt16LittleEndian(_recordData.Slice(_obtsLoc!.Value + 12));
    public bool Default => _recordData[_obtsLoc!.Value + 14] > 0;
    public IReadOnlyList<IFormLinkGetter<IKeywordGetter>> Keywords { get; private set; } = null!;
    IReadOnlyList<IFormLinkGetter<IKeywordCommonGetter>>? IKeywordedGetter.Keywords => Keywords;
    public byte MinLevelForRanks => _recordData[_postKeywordLoc!.Value];
    public byte AltLevelsPerTier => _recordData[_postKeywordLoc!.Value + 1];
    public IReadOnlyList<IObjectTemplateIncludeGetter> Includes { get; private set; } = null!;
    public IReadOnlyList<IAObjectModPropertyGetter<T>> Properties { get; private set; } = null!;
}