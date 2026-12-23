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

    private Int32 _Object;

    /// <summary>
    /// The target as a number; 0 where it is a record and <see cref="ObjectRecord"/> holds one. Setting it clears that link.
    /// Set where the target is a record, as official has it for every type, it is written as that record's FormID, as this
    /// plugin's own master list numbers it (as a condition's parameter, see Condition)
    /// </summary>
    public Int32 Object
    {
        get => _ObjectRecord.IsNull || !IsRecord(ObjectType) ? _Object : 0;
        set
        {
            _Object = value;
            _ObjectRecord.Clear();
        }
    }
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
        // A number is there only when the link isn't used
        if (AIPackageTarget.IsRecord(item.ObjectType) && item.Object == 0) FormLinkBinaryTranslation.Instance.Write(writer, item.ObjectRecord);
        else writer.Write(item.Object);
    }
}

partial class AIPackageTargetBinaryOverlay
{
    private const int ObjectAt = 0x4;

    public Int32 Object =>
        AIPackageTarget.IsRecord(ObjectType) ? 0 : BinaryPrimitives.ReadInt32LittleEndian(_structData.Span.Slice(ObjectAt, 4));

    public IFormLinkGetter<IOblivionMajorRecordGetter> ObjectRecord => AIPackageTarget.IsRecord(ObjectType)
        ? FormLinkBinaryTranslation.Instance.OverlayFactory<IOblivionMajorRecordGetter>(_package, _structData.Span.Slice(ObjectAt, 4))
        : FormLinkGetter<IOblivionMajorRecordGetter>.Null;
}
