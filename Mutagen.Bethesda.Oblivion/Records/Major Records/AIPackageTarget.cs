using System.Buffers.Binary;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;

namespace Mutagen.Bethesda.Oblivion;

public partial class AIPackageTarget
{
    public enum ObjectTypes
    {
        SpecificReference = 0,
        ObjectID = 1,
        ObjectType = 2,
    }

    /// <summary>The target is a record (ObjectRecord) unless the type says it is a kind of object (Object, a number).</summary>
    internal static bool IsRecord(ObjectTypes type) => type is ObjectTypes.SpecificReference or ObjectTypes.ObjectID;
}

partial class AIPackageTargetBinaryCreateTranslation
{
    public static partial void FillBinaryObjectCustom(MutagenFrame frame, IAIPackageTarget item)
    {
        if (AIPackageTarget.IsRecord(item.ObjectType)) item.ObjectRecord.FormKey = FormKey.Factory(frame.MetaData.MasterReferences, new FormID(frame.ReadUInt32()), reference: true);
        else item.Object = frame.ReadInt32();
    }
}

partial class AIPackageTargetBinaryWriteTranslation
{
    public static partial void WriteBinaryObjectCustom(MutagenWriter writer, IAIPackageTargetGetter item)
    {
        if (AIPackageTarget.IsRecord(item.ObjectType)) FormLinkBinaryTranslation.Instance.Write(writer, item.ObjectRecord);
        else writer.Write(item.Object);
    }
}

partial class AIPackageTargetBinaryOverlay
{
    private const int ObjectAt = 0x4;

    public partial Int32 GetObjectCustom(int location) =>
        AIPackageTarget.IsRecord(ObjectType) ? 0 : BinaryPrimitives.ReadInt32LittleEndian(_structData.Span.Slice(location, 4));

    public IFormLinkGetter<IOblivionMajorRecordGetter> ObjectRecord => AIPackageTarget.IsRecord(ObjectType)
        ? FormLinkBinaryTranslation.Instance.OverlayFactory<IOblivionMajorRecordGetter>(_package, _structData.Span.Slice(ObjectAt, 4))
        : FormLinkGetter<IOblivionMajorRecordGetter>.Null;
}
