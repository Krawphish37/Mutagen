using System.Buffers.Binary;
using Mutagen.Bethesda.Oblivion.Internals;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Binary.Headers;
using Mutagen.Bethesda.Plugins.Binary.Overlay;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Mutagen.Bethesda.Plugins.Masters;
using Mutagen.Bethesda.Plugins.Records;
using Mutagen.Bethesda.Translations.Binary;

namespace Mutagen.Bethesda.Oblivion;

public partial class SkillRecord
{
    private ActorValue? _Skill;

    /// <summary>
    /// None where the skill is a mod's own: <see cref="ActorValueItem"/> then holds the item that stands for it. Setting it clears that link
    /// </summary>
    public ActorValue? Skill
    {
        get => _ActorValueItem.IsNull ? _Skill : ActorValue.None;
        set
        {
            _Skill = value;
            _ActorValueItem.Clear();
        }
    }

    // The game's own actor values end at 71, and None is 255 or -1. A FormID is above them (000800 is the first the Construction Set gives out)
    internal static bool HoldsItem(uint number) => number > (uint)ActorValue.None && number != uint.MaxValue;

    internal static FormKey Item(uint number, IReadOnlySeparatedMasterPackage masters) => FormKey.Factory(masters, new FormID(number), reference: true);

    internal static IFormLinkGetter<IMiscellaneousGetter> ItemLink(uint number, BinaryOverlayFactoryPackage package) => HoldsItem(number)
        ? new FormLink<IMiscellaneousGetter>(Item(number, package.MetaData.MasterReferences))
        : FormLinkGetter<IMiscellaneousGetter>.Null;
}

partial class SkillRecordBinaryCreateTranslation
{
    public static partial void FillBinarySkillCustom(MutagenFrame frame, ISkillRecordInternal item, PreviousParse lastParsed)
    {
        var header = frame.ReadSubrecordHeader(RecordTypes.INDX);
        if (header.ContentLength < 4)
        {
            // Made: a number of 1 or 2 bytes, which official reads
            item.Skill = EnumBinaryTranslation<ActorValue, MutagenFrame, MutagenWriter>.Instance.Parse(frame, header.ContentLength);
            return;
        }
        if (ValuePositionRecorder.On) ValuePositionRecorder.Field(frame, SkillRecord.HoldsItem(frame.GetUInt32()) ? "ActorValueItem" : "Skill");
        var number = frame.ReadUInt32();
        if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
        if (SkillRecord.HoldsItem(number)) item.ActorValueItem.FormKey = SkillRecord.Item(number, frame.MetaData.MasterReferences);
        else item.Skill = (ActorValue)number;
    }
}

partial class SkillRecordBinaryWriteTranslation
{
    public static partial void WriteBinarySkillCustom(MutagenWriter writer, ISkillRecordGetter item)
    {
        if (item.Skill is not { } skill) return;
        using (HeaderExport.Subrecord(writer, RecordTypes.INDX))
        {
            if (item.ActorValueItem.IsNull) writer.Write((int)skill);
            else FormLinkBinaryTranslation.Instance.Write(writer, item.ActorValueItem);
        }
    }
}

partial class SkillRecordBinaryOverlay
{
    private int? _skillLocation;

    private void SkillCustomParse(OverlayStream stream, int finalPos, int offset)
    {
        _skillLocation = stream.Position - offset;
    }

    private uint? Number
    {
        get
        {
            if (_skillLocation is not { } loc) return null;
            var content = _package.MetaData.Constants.Subrecord(_recordData.Slice(loc)).Content;
            return content.Length < 4
                ? (uint?)EnumBinaryTranslation<ActorValue, MutagenFrame, MutagenWriter>.Instance.ParseRecordNullable(loc, _recordData, _package, 4)
                : BinaryPrimitives.ReadUInt32LittleEndian(content);
        }
    }

    public ActorValue? Skill => Number is { } n ? SkillRecord.HoldsItem(n) ? ActorValue.None : (ActorValue)n : null;

    public IFormLinkGetter<IMiscellaneousGetter> ActorValueItem => SkillRecord.ItemLink(Number ?? 0, _package);
}

public partial class SkillData
{
    private ActorValue _Action;

    /// <summary>
    /// The skill's own actor value again. None where it is a mod's: <see cref="ActorValueItem"/> then holds the item that stands for it.
    /// Setting it clears that link
    /// </summary>
    public ActorValue Action
    {
        get => _ActorValueItem.IsNull ? _Action : ActorValue.None;
        set
        {
            _Action = value;
            _ActorValueItem.Clear();
        }
    }
}

partial class SkillDataBinaryCreateTranslation
{
    public static partial void FillBinaryActionCustom(MutagenFrame frame, ISkillData item)
    {
        if (ValuePositionRecorder.On) ValuePositionRecorder.Field(frame, SkillRecord.HoldsItem(frame.GetUInt32()) ? "ActorValueItem" : "Action");
        var number = frame.ReadUInt32();
        if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
        if (SkillRecord.HoldsItem(number)) item.ActorValueItem.FormKey = SkillRecord.Item(number, frame.MetaData.MasterReferences);
        else item.Action = (ActorValue)number;
    }
}

partial class SkillDataBinaryWriteTranslation
{
    public static partial void WriteBinaryActionCustom(MutagenWriter writer, ISkillDataGetter item)
    {
        if (item.ActorValueItem.IsNull) writer.Write((int)item.Action);
        else FormLinkBinaryTranslation.Instance.Write(writer, item.ActorValueItem);
    }
}

partial class SkillDataBinaryOverlay
{
    private uint Number => BinaryPrimitives.ReadUInt32LittleEndian(_structData.Span);

    public ActorValue Action => SkillRecord.HoldsItem(Number) ? ActorValue.None : (ActorValue)Number;

    public IFormLinkGetter<IMiscellaneousGetter> ActorValueItem => SkillRecord.ItemLink(Number, _package);
}
