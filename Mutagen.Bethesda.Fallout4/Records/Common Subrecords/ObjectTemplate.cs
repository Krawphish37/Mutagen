using System.Buffers.Binary;
using Mutagen.Bethesda.Fallout4.Internals;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Aspects;
using Mutagen.Bethesda.Plugins.Binary.Overlay;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Mutagen.Bethesda.Plugins.Masters;
using Mutagen.Bethesda.Translations.Binary;
using Noggog;

namespace Mutagen.Bethesda.Fallout4;

partial class ObjectTemplateBinaryCreateTranslation<T>
    where T : struct, Enum
{
    public static partial ParseResult FillBinaryOBTSLogicCustom(MutagenFrame frame, IObjectTemplate<T> item,
        PreviousParse lastParsed)
    {
        // The counts are held to what the subrecord holds: Toxic Raider Armour.esp ARMO 000806 says 3 includes in an
        // OBTS that holds 1, and reading 3 ran into the subrecords after it (M19)
        var end = frame.Position + frame.MetaData.Constants.SubConstants.HeaderLength + frame.ReadSubrecordHeader(RecordTypes.OBTS).ContentLength;
        var countsAt = ValuePositionRecorder.Here(frame);
        var includeCount = frame.ReadUInt32();
        var propertyCount = frame.ReadUInt32();
        item.LevelMin = frame.ReadUInt8();
        frame.Position += 1;
        item.LevelMax = frame.ReadUInt8();
        frame.Position += 1;
        item.ParentTemplateIndex = frame.ReadInt16();
        item.Default = BooleanBinaryTranslation<MutagenFrame>.Instance.Parse(frame, 1);
        var keywordCount = frame.ReadUInt8();
        if (countsAt >= 0)
        {
            ValuePositionRecorder.At(nameof(item.LevelMin), countsAt + 8, 1);
            ValuePositionRecorder.At(nameof(item.LevelMax), countsAt + 10, 1);
            ValuePositionRecorder.At(nameof(item.ParentTemplateIndex), countsAt + 12, 2);
            ValuePositionRecorder.At(nameof(item.Default), countsAt + 14, 1);
            ValuePositionRecorder.List(frame, nameof(item.Keywords));
            ValuePositionRecorder.CountAt(countsAt + 15, 1);
        }
        item.Keywords.SetTo(
            Mutagen.Bethesda.Plugins.Binary.Translations.ListBinaryTranslation<IFormLinkGetter<IKeywordGetter>>
                .Instance.Parse(
                    amount: Math.Min(keywordCount, (int)Math.Max(0, end - frame.Position) / 4),
                    reader: frame,
                    transl: FormLinkBinaryTranslation.Instance.Parse));
        if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
        if (end - frame.Position >= 2)
        {
            var at = ValuePositionRecorder.Here(frame);
            item.MinLevelForRanks = frame.ReadUInt8();
            ValuePositionRecorder.Value(frame, nameof(item.MinLevelForRanks), at);
            at = ValuePositionRecorder.Here(frame);
            item.AltLevelsPerTier = frame.ReadUInt8();
            ValuePositionRecorder.Value(frame, nameof(item.AltLevelsPerTier), at);
        }
        if (ValuePositionRecorder.On) ValuePositionRecorder.List(frame, nameof(item.Includes));
        if (countsAt >= 0) ValuePositionRecorder.CountAt(countsAt, 4);
        item.Includes.SetTo(
            Mutagen.Bethesda.Plugins.Binary.Translations.ListBinaryTranslation<ObjectTemplateInclude>.Instance
                .Parse(
                    reader: frame,
                    amount: (int)Math.Min(includeCount, Math.Max(0, end - frame.Position) / 7),
                    transl: ObjectTemplateInclude.TryCreateFromBinary));
        if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
        if (ValuePositionRecorder.On) ValuePositionRecorder.List(frame, nameof(item.Properties));
        if (countsAt >= 0) ValuePositionRecorder.CountAt(countsAt + 4, 4);
        item.Properties.SetTo(ReadProperties(frame, (int)Math.Min(propertyCount, Math.Max(0, end - frame.Position) / 24)).ToArray());
        if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
        if (frame.Position < end) frame.Position = end;
        return (int)ObjectTemplate_FieldIndex.Properties;
    }

    public static IEnumerable<AObjectModProperty<T>> ReadProperties(MutagenFrame stream, int count)
    {
        for (int i = 0; i < count; i++)
        {
            var at = ValuePositionRecorder.Here(stream);
            if (ValuePositionRecorder.On) ValuePositionRecorder.Item(stream, i);
            var property = ReadProperty(stream.MetaData, stream.ReadSpan(24));
            if (at >= 0) NoteProperty(at, property);
            if (ValuePositionRecorder.On) ValuePositionRecorder.End(stream);
            yield return property;
        }
    }

    private static void NoteProperty(long at, AObjectModProperty<T> property)
    {
        ValuePositionRecorder.At("FunctionType", at + 4, 1);
        ValuePositionRecorder.At(nameof(property.Property), at + 8, 2);
        switch (property)
        {
            case ObjectModBoolProperty<T> b:
                ValuePositionRecorder.At(nameof(b.Value), at + 12, 1);
                ValuePositionRecorder.At(nameof(b.Value2), at + 16, 1);
                break;
            case ObjectModStringProperty<T> s:
                ValuePositionRecorder.At(nameof(s.Value), at + 12, 4, converted: true);
                ValuePositionRecorder.At(nameof(s.Unused), at + 16, 4);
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
                ValuePositionRecorder.At("Value", at + 12, 4);
                ValuePositionRecorder.At("Value2", at + 16, 4);
                break;
        }
        ValuePositionRecorder.At(nameof(property.Step), at + 20, 4);
    }

    public static AObjectModProperty<T> ReadProperty(ParsingMeta meta, ReadOnlySpan<byte> data)
    {
        AObjectModProperty<T> ret;
        var type = (ObjectModProperty.ValueType)data[0];
        var enumVal = data[4];
        var Prop = Enums<T>.Convert(BinaryPrimitives.ReadUInt16LittleEndian(data[8..]));
        switch (type)
        {
            case ObjectModProperty.ValueType.Int:
                ret = new ObjectModIntProperty<T>()
                {
                    FunctionType = (ObjectModProperty.FloatFunctionType)enumVal,
                    Value = BinaryPrimitives.ReadInt32LittleEndian(data[12..]),
                    Value2 = BinaryPrimitives.ReadInt32LittleEndian(data[16..]),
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
                ret = new ObjectModStringProperty<T>()
                {
                    FunctionType = (ObjectModProperty.FloatFunctionType)enumVal,
                    Value = BinaryStringUtility.ProcessWholeToZString(data.Slice(12, 4), meta.Encodings.NonTranslated),
                    Unused = BinaryPrimitives.ReadUInt32LittleEndian(data[16..]),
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
        ret.Step = BinaryPrimitives.ReadSingleLittleEndian(data[20..]);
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
        writer.Write((byte)0);
        writer.Write(item.LevelMax);
        writer.Write((byte)0);
        writer.Write(item.ParentTemplateIndex);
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
                StringBinaryTranslation.Instance.WriteNullPaddedFixedLength(writer, stringProp.Value, 4);
                writer.Write(stringProp.Unused);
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
        writer.Write(checked((ushort)Enums<TPropertyEnum>.ConvertFrom(prop.Property)));
        writer.WriteZeros(2);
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
        var obtsEnd = _obtsLoc.Value + stream.ReadSubrecord(RecordTypes.OBTS).ContentLength;
        _keywordCount = (byte)Math.Min(_recordData[_obtsLoc.Value + 15], Math.Max(0, obtsEnd - _obtsLoc.Value - 16) / 4);
        Keywords = BinaryOverlayList.FactoryByStartIndex(
            _recordData.Slice(_obtsLoc.Value + 16, _keywordCount!.Value * 4),
            _package,
            itemLength: 4,
            getter: (s, p) => FormLinkBinaryTranslation.Instance.OverlayFactory<IKeywordGetter>(p, s));
        _postKeywordLoc = _obtsLoc!.Value + 16 + (4 * _keywordCount!.Value);
        // An OBTS that ends at its keywords holds neither the two bytes after them nor any list
        if (obtsEnd - _postKeywordLoc.Value < 2)
        {
            _postKeywordLoc = null;
            return (int)ObjectTemplate_FieldIndex.Properties;
        }
        // The counts are held to what the subrecord holds, as the full read does (M19)
        var includeLen = 7 * (int)Math.Min(_includeCount, Math.Max(0, obtsEnd - IncludeLoc) / 7);
        Includes = BinaryOverlayList.FactoryByStartIndex(
            _recordData.Slice(IncludeLoc, includeLen),
            _package,
            itemLength: 7,
            getter: (s, p) => ObjectTemplateIncludeBinaryOverlay.ObjectTemplateIncludeFactory(s, p));
        var propLen = 24 * (int)Math.Min(_propertyCount, Math.Max(0, obtsEnd - IncludeLoc - includeLen) / 24);
        Properties = BinaryOverlayList.FactoryByStartIndex(
            _recordData.Slice(IncludeLoc + includeLen, propLen),
            _package,
            itemLength: 24,
            getter: (s, p) => ObjectTemplateBinaryCreateTranslation<T>.ReadProperty(stream.MetaData, s));
        return (int)ObjectTemplate_FieldIndex.Properties;
    }

    public byte LevelMin => _obtsLoc.HasValue ? _recordData[_obtsLoc.Value + 8] : default;
    public byte LevelMax => _obtsLoc.HasValue ? _recordData[_obtsLoc.Value + 10] : default;
    public short ParentTemplateIndex => _obtsLoc.HasValue ? BinaryPrimitives.ReadInt16LittleEndian(_recordData.Slice(_obtsLoc.Value + 12)) : default;
    public bool Default => _obtsLoc.HasValue ? (_recordData[_obtsLoc.Value + 14] > 0) : default;
    public IReadOnlyList<IFormLinkGetter<IKeywordGetter>> Keywords { get; private set; } = [];
    IReadOnlyList<IFormLinkGetter<IKeywordCommonGetter>>? IKeywordedGetter.Keywords => Keywords;
    public byte MinLevelForRanks => _postKeywordLoc.HasValue ? _recordData[_postKeywordLoc.Value] : default;
    public byte AltLevelsPerTier => _postKeywordLoc.HasValue ? _recordData[_postKeywordLoc.Value + 1] : default;
    public IReadOnlyList<IObjectTemplateIncludeGetter> Includes { get; private set; } = [];
    public IReadOnlyList<IAObjectModPropertyGetter<T>> Properties { get; private set; } = [];
}