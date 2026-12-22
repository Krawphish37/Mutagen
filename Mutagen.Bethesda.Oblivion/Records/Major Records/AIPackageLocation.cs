using System.Buffers.Binary;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;

namespace Mutagen.Bethesda.Oblivion;

public partial class AIPackageLocation
{
    public enum LocationType
    {
        NearReference = 0,
        InCell = 1,
        NearCurrentLocation = 2,
        NearEditorLocation = 3,
        ObjectID = 4,
        ObjectType = 5
    }

    /// <summary>
    /// The 4 bytes after the type are a record (LocationReference) unless the type is ObjectType, where they are a kind
    /// of object, a number (Object), as in PTDT: Oblivion.esm 04F784 and 097CC8 hold 0x0F and 0x0C there (M15)
    /// </summary>
    internal static bool IsNumber(LocationType type) => type == LocationType.ObjectType;
}

partial class AIPackageLocationBinaryCreateTranslation
{
    public static partial void FillBinaryLocationReferenceCustom(MutagenFrame frame, IAIPackageLocation item)
    {
        if (AIPackageLocation.IsNumber(item.Type)) item.Object = frame.ReadInt32();
        else item.LocationReference.FormKey = FormKey.Factory(frame.MetaData.MasterReferences, new FormID(frame.ReadUInt32()), reference: true);
    }
}

partial class AIPackageLocationBinaryWriteTranslation
{
    public static partial void WriteBinaryLocationReferenceCustom(MutagenWriter writer, IAIPackageLocationGetter item)
    {
        if (AIPackageLocation.IsNumber(item.Type)) writer.Write(item.Object);
        else FormLinkBinaryTranslation.Instance.Write(writer, item.LocationReference);
    }
}

partial class AIPackageLocationBinaryOverlay
{
    private const int ReferenceAt = 0x4;

    public partial IFormLinkGetter<IOblivionMajorRecordGetter> GetLocationReferenceCustom(int location) =>
        AIPackageLocation.IsNumber(Type)
            ? FormLinkGetter<IOblivionMajorRecordGetter>.Null
            : FormLinkBinaryTranslation.Instance.OverlayFactory<IOblivionMajorRecordGetter>(_package, _structData.Span.Slice(location, 4));

    public Int32 Object => AIPackageLocation.IsNumber(Type) ? BinaryPrimitives.ReadInt32LittleEndian(_structData.Span.Slice(ReferenceAt, 4)) : 0;
}
