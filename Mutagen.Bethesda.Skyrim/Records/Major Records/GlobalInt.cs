using Loqui.Internal;
using Mutagen.Bethesda.Plugins.Binary.Headers;
using Mutagen.Bethesda.Plugins.Binary.Overlay;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Noggog;
using Mutagen.Bethesda.Skyrim.Internals;

namespace Mutagen.Bethesda.Skyrim;

public partial class GlobalInt
{
    public const char TRIGGER_CHAR = 'l';
    char IGlobalGetter.TypeChar => TRIGGER_CHAR;

    // The value as stored (FLTV is a float): a file can hold a fraction in a long global (Skyrim: Andrealphus Jobs
    // Overhaul - MASTER.esp and 8 more: 1.1, 1.25, 1.5). Data holds the whole part; the stored value is kept, given by
    // RawFloat and written, while Data still holds its whole part
    private float? _storedFloat;

    public override float? RawFloat
    {
        get => this.Data is { } data
            ? (_storedFloat is { } stored && (int)stored == data ? stored : data)
            : null;
        set
        {
            _storedFloat = value;
            if (value.HasValue)
            {
                this.Data = (int)value.Value;
            }
            else
            {
                this.Data = default;
            }
        }
    }
}

partial class GlobalIntSetterTranslationCommon
{
    partial void DeepCopyInCustom(
        IGlobalInt item,
        IGlobalIntGetter rhs,
        ErrorMaskBuilder? errorMask,
        TranslationCrystal? copyMask,
        bool deepCopy)
    {
        if ((copyMask?.GetShouldTranslate((int)GlobalInt_FieldIndex.Data) ?? true) && item is GlobalInt g && rhs.RawFloat is { } raw)
        {
            g.RawFloat = raw;
        }
    }
}

partial class GlobalIntBinaryCreateTranslation
{
    public static partial void FillBinaryDataCustom(MutagenFrame frame, IGlobalIntInternal item, PreviousParse lastParsed)
    {
    }
}

partial class GlobalIntBinaryWriteTranslation
{
    public static partial void WriteBinaryDataCustom(MutagenWriter writer, IGlobalIntGetter item)
    {
        if (item.Data is not {} data) return;
        using (HeaderExport.Subrecord(writer, RecordTypes.FLTV))
        {
            writer.Write(item.RawFloat ?? data);
        }
    }
}

partial class GlobalIntBinaryOverlay
{
    char IGlobalGetter.TypeChar => GlobalInt.TRIGGER_CHAR;
    public override float? RawFloat => _DataLocation.HasValue
        ? HeaderTranslation.ExtractSubrecordMemory(_recordData, _DataLocation.Value, _package.MetaData.Constants).Float()
        : null;

    private int? _DataLocation;
    public bool GetDataIsSetCustom() => _DataLocation.HasValue;
    public partial int? GetDataCustom()
    {
        if (!_DataLocation.HasValue) return default;
        return (int)HeaderTranslation.ExtractSubrecordMemory(_recordData, _DataLocation.Value, _package.MetaData.Constants).Float();
    }

    partial void DataCustomParse(OverlayStream stream, int finalPos, int offset)
    {
        _DataLocation = (ushort)(stream.Position - offset);
    }
}