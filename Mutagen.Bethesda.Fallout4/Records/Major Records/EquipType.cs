using Mutagen.Bethesda.Fallout4.Internals;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Binary.Headers;
using Mutagen.Bethesda.Plugins.Binary.Overlay;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Noggog;
using System.Buffers.Binary;

namespace Mutagen.Bethesda.Fallout4;

partial class EquipType
{
    [Flags]
    public enum Flags
    {
        UseAllParents = 0x01,
        ParentsOptional = 0x02,
        ItemSlot = 0x04,
    }
}

partial class EquipTypeBinaryCreateTranslation
{
    public static partial void FillBinaryConditionActorValueCustom(MutagenFrame frame, IEquipTypeInternal item, PreviousParse lastParsed)
    {
        var at = ValuePositionRecorder.Here(frame);
        var anam = frame.ReadSubrecord();
        if (at >= 0) ValuePositionRecorder.At(nameof(item.ConditionActorValue), at + anam.HeaderLength, anam.ContentLength, converted: true);
        item.ConditionActorValue.SetTo(ReadConditionActorValue(anam.Content, item.FormVersion, frame.MetaData));
    }

    internal static FormKey ReadConditionActorValue(ReadOnlyMemorySlice<byte> content, ushort formVersion, ParsingMeta meta)
    {
        if (ActorValueNumbers.HeldBy(formVersion)
            && ActorValueNumbers.TryGetLink(BinaryPrimitives.ReadUInt32LittleEndian(content), out var actorValue))
        {
            return actorValue;
        }
        return FormKeyBinaryTranslation.Instance.Parse(content, meta.MasterReferences, maxIsNone: true);
    }
}

partial class EquipTypeBinaryWriteTranslation
{
    public static partial void WriteBinaryConditionActorValueCustom(MutagenWriter writer, IEquipTypeGetter item)
    {
        if (ActorValueNumbers.HeldBy(item.FormVersion)
            && item.ConditionActorValue.FormKeyNullable is { } actorValue
            && ActorValueNumbers.TryGetNumber(actorValue, out var number))
        {
            using (HeaderExport.Subrecord(writer, RecordTypes.ANAM))
            {
                writer.Write(number);
            }
            return;
        }
        FormLinkBinaryTranslation.Instance.WriteNullable(
            writer: writer,
            item: item.ConditionActorValue,
            header: RecordTypes.ANAM);
    }
}

partial class EquipTypeBinaryOverlay
{
    private int? _conditionActorValueLocation;

    bool GetConditionActorValueIsSetCustom() => _conditionActorValueLocation.HasValue;

    public partial IFormLinkNullableGetter<IActorValueInformationGetter> GetConditionActorValueCustom()
    {
        if (_conditionActorValueLocation is not { } location) return FormLinkNullable<IActorValueInformationGetter>.Null;
        return new FormLinkNullable<IActorValueInformationGetter>(
            EquipTypeBinaryCreateTranslation.ReadConditionActorValue(
                HeaderTranslation.ExtractSubrecordMemory(_recordData, location, _package.MetaData.Constants),
                FormVersion,
                _package.MetaData));
    }

    partial void ConditionActorValueCustomParse(OverlayStream stream, int finalPos, int offset)
    {
        _conditionActorValueLocation = stream.Position - offset;
    }
}
