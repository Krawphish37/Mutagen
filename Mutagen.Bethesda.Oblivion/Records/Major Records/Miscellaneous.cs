using System.Buffers.Binary;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Binary.Overlay;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Mutagen.Bethesda.Plugins.Masters;
using Mutagen.Bethesda.Plugins.Records;

namespace Mutagen.Bethesda.Oblivion;

public partial class Miscellaneous
{
    private const int ActorValueFlags = (int)(OblivionMajorRecordFlag.BorderRegion_ActorValue | OblivionMajorRecordFlag.TurnOffFire_ActorValue);

    /// <summary>
    /// Whether an item stands for a mod's own actor value: it has both header flags, which no item of the game has, and its value is its own FormID
    /// </summary>
    internal static bool IsActorValue(int flags, FormKey item, int value, IReadOnlySeparatedMasterPackage masters) =>
        HasActorValueFlags(flags)
        && IsItem(item, value, masters);

    internal static bool IsItem(FormKey item, int value, IReadOnlySeparatedMasterPackage masters) =>
        SkillRecord.HoldsItem((uint)value)
        && SkillRecord.Item((uint)value, masters) == item;

    internal static bool HasActorValueFlags(int flags) => (flags & ActorValueFlags) == ActorValueFlags;
}

partial class MiscellaneousBinaryCreateTranslation
{
    public static partial void FillBinaryDataCustom(MutagenFrame frame, IMiscellaneousInternal item, PreviousParse lastParsed)
    {
        if (ValuePositionRecorder.On) ValuePositionRecorder.Field(frame, "Data");
        var data = new MiscellaneousData();
        // Only here are the flags and the item's own FormID known. The value's reader (below) keeps the link if the number is that FormID
        if (Miscellaneous.HasActorValueFlags(item.MajorRecordFlagsRaw)) data.ActorValueItem.FormKey = item.FormKey;
        data.CopyInFromBinary(frame);
        if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
        item.Data = data;
    }
}

partial class MiscellaneousBinaryWriteTranslation
{
    public static partial void WriteBinaryDataCustom(MutagenWriter writer, IMiscellaneousGetter item)
    {
        item.Data?.WriteToBinary(writer);
    }
}

partial class MiscellaneousBinaryOverlay
{
    private int? _dataLocation;

    partial void DataCustomParse(OverlayStream stream, int finalPos, int offset)
    {
        _dataLocation = stream.Position - offset;
    }

    public partial IMiscellaneousDataGetter? GetDataCustom()
    {
        if (_dataLocation is not { } loc) return null;
        var data = (MiscellaneousDataBinaryOverlay)MiscellaneousDataBinaryOverlay.MiscellaneousDataFactory(_recordData.Slice(loc), _package);
        data.IsActorValue = Miscellaneous.IsActorValue(MajorRecordFlagsRaw, FormKey, data.Value, _package.MetaData.MasterReferences);
        return data;
    }
}

public partial class MiscellaneousData
{
    private int _Value;

    /// <summary>
    /// 0 where the item stands for a mod's own actor value: <see cref="ActorValueItem"/> then holds the item itself, whose FormID stands in the
    /// place of the value. Setting it clears that link
    /// </summary>
    public int Value
    {
        get => _ActorValueItem.IsNull ? _Value : 0;
        set
        {
            _Value = value;
            _ActorValueItem.Clear();
        }
    }
}

partial class MiscellaneousDataBinaryCreateTranslation
{
    public static partial void FillBinaryValueCustom(MutagenFrame frame, IMiscellaneousData item)
    {
        var isItem = !item.ActorValueItem.IsNull
            && Miscellaneous.IsItem(item.ActorValueItem.FormKey, frame.GetInt32(), frame.MetaData.MasterReferences);
        if (ValuePositionRecorder.On) ValuePositionRecorder.Field(frame, isItem ? "ActorValueItem" : "Value");
        var number = frame.ReadInt32();
        if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
        if (!isItem) item.Value = number;
    }
}

partial class MiscellaneousDataBinaryWriteTranslation
{
    public static partial void WriteBinaryValueCustom(MutagenWriter writer, IMiscellaneousDataGetter item)
    {
        if (item.ActorValueItem.IsNull) writer.Write(item.Value);
        else FormLinkBinaryTranslation.Instance.Write(writer, item.ActorValueItem);
    }
}

partial class MiscellaneousDataBinaryOverlay
{
    // Set by the item (above), which alone can tell
    internal bool IsActorValue;

    private int Number => BinaryPrimitives.ReadInt32LittleEndian(_structData.Span);

    public int Value => IsActorValue ? 0 : Number;

    public IFormLinkGetter<IMiscellaneousGetter> ActorValueItem => IsActorValue
        ? SkillRecord.ItemLink((uint)Number, _package)
        : FormLinkGetter<IMiscellaneousGetter>.Null;
}
