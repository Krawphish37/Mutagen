using Mutagen.Bethesda.Fallout4.Internals;
using Mutagen.Bethesda.Plugins.Binary.Overlay;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Mutagen.Bethesda.Plugins.Exceptions;
using Mutagen.Bethesda.Plugins.Internals;
using Loqui.Internal;
using Noggog;

namespace Mutagen.Bethesda.Fallout4;

partial class MaterialSwap
{
    [Flags]
    public enum MajorFlag
    {
        CustomSwap = 0x0001_0000,
    }
}

partial class MaterialSwapBinaryCreateTranslation
{
    public const int NewFormVersion = 112;

    public static bool SubstitutionFnamIsTreeFolder(ushort? formVersion) => formVersion < NewFormVersion;
    
    public static partial void FillBinaryFNAMParsingCustom(
        MutagenFrame frame,
        IMaterialSwapInternal item)
    {
        if (frame.MetaData.FormVersion >= NewFormVersion) return;
        var pos = frame.Position;
        // This runs before the record's own read inflates a compressed record: look into it inflated
        var scan = item.IsCompressed ? frame.Decompress() : frame;
        string? str = null;
        // Every FNAM to the record's end, whatever stands between them
        while (!scan.Complete)
        {
            var subrecord = scan.ReadSubrecord();
            if (subrecord.RecordType != RecordTypes.FNAM) continue;
            var fnamStr = subrecord.AsString(frame.MetaData.Encodings.NonTranslated);
            if (str != null && !str.Equals(fnamStr))
            {
                throw new MalformedDataException($"All FNAM strings should be the same");
            }
            
            str = fnamStr;
        }

        item.TreeFolder = str;
        frame.Position = pos;
    }

    public static partial void FillBinaryTreeFolderCustom(
        MutagenFrame frame,
        IMaterialSwapInternal item,
        PreviousParse lastParsed)
    {
        var header = frame.ReadSubrecordHeader();
        var at = ValuePositionRecorder.Here(frame);
        item.TreeFolder = StringBinaryTranslation.Instance.Parse(
            reader: frame.SpawnWithLength(header.ContentLength),
            parseWhole: true,
            stringBinaryType: StringBinaryType.NullTerminate);
        ValuePositionRecorder.Value(frame, nameof(item.TreeFolder), at);
    }

    public static partial void FillBinarySubstitutionsCustom(MutagenFrame frame, IMaterialSwapInternal item, PreviousParse lastParsed)
    {
        if (ValuePositionRecorder.On) ValuePositionRecorder.List(frame, nameof(item.Substitutions));
        item.Substitutions.SetTo(
            Mutagen.Bethesda.Plugins.Binary.Translations.ListBinaryTranslation<MaterialSubstitution>.Instance.Parse(
                reader: frame.SpawnAll(),
                triggeringRecord: MaterialSubstitution_Registration.TriggerSpecs,
                transl: MaterialSubstitution.TryCreateFromBinary));
        if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
        if (MaterialSwapBinaryCreateTranslation.SubstitutionFnamIsTreeFolder(frame.MetaData.FormVersion))
        {
            foreach (var sub in item.Substitutions) sub.HeldTreeFolder ??= false;
        }
    }
}

partial class MaterialSwapBinaryWriteTranslation
{
    public static partial void WriteBinaryFNAMParsingCustom(
        MutagenWriter writer,
        IMaterialSwapGetter item)
    {
    }

    public static partial void WriteBinaryTreeFolderCustom(
        MutagenWriter writer,
        IMaterialSwapGetter item)
    {
        if (writer.MetaData.FormVersion < MaterialSwapBinaryCreateTranslation.NewFormVersion)
        {
            return;
        }

        StringBinaryTranslation.Instance.WriteNullable(
            writer: writer,
            item: item.TreeFolder,
            header: RecordTypes.FNAM,
            binaryType: StringBinaryType.NullTerminate);
    }

    public static partial void WriteBinarySubstitutionsCustom(MutagenWriter writer, IMaterialSwapGetter item)
    {
        var treeFolder = item.TreeFolder;
        if (writer.MetaData.FormVersion >= MaterialSwapBinaryCreateTranslation.NewFormVersion || treeFolder == null)
        {
            Mutagen.Bethesda.Plugins.Binary.Translations.ListBinaryTranslation<IMaterialSubstitutionGetter>.Instance.Write(
                writer: writer,
                items: item.Substitutions,
                transl: (MutagenWriter subWriter, IMaterialSubstitutionGetter subItem, TypedWriteParams conv) =>
                {
                    var Item = subItem;
                    ((MaterialSubstitutionBinaryWriteTranslation)((IBinaryItem)Item).BinaryWriteTranslator).Write(
                        item: Item,
                        writer: subWriter,
                        translationParams: conv);
                });
        }
        else
        {
            // One set on a record read without any goes to every substitution
            var none = item.Substitutions.All(s => MaterialSubstitution.HeldTreeFolderOf(s) == false);
            Mutagen.Bethesda.Plugins.Binary.Translations.ListBinaryTranslation<IMaterialSubstitutionGetter>.Instance.Write(
                writer: writer,
                items: item.Substitutions,
                transl: (MutagenWriter subWriter, IMaterialSubstitutionGetter subItem, TypedWriteParams conv) =>
                {
                    var Item = subItem;
                    ((MaterialSubstitutionBinaryWriteTranslation)((IBinaryItem)Item).BinaryWriteTranslator).Write(
                        item: Item,
                        writer: subWriter,
                        translationParams: conv);
                    // One that was read without an FNAM gets none (aSWLOD - Master.esm: 67 records). A made one gets it. (M67)
                    if (none || MaterialSubstitution.HeldTreeFolderOf(subItem) != false)
                    {
                        StringBinaryTranslation.Instance.Write(writer, treeFolder, RecordTypes.FNAM, StringBinaryType.NullTerminate);
                    }
                });
        }
    }
}

partial class MaterialSwapBinaryOverlay
{
    private int? _fnamLoc;
    private int _offset;
    
    public partial String? GetTreeFolderCustom()
    {
        if (this.FormVersion >= MaterialSwapBinaryCreateTranslation.NewFormVersion)
        {
            return _fnamLoc.HasValue ? BinaryStringUtility.ProcessWholeToZString(HeaderTranslation.ExtractSubrecordMemory(_recordData, _fnamLoc.Value, _package.MetaData.Constants), encoding: _package.MetaData.Encodings.NonTranslated) : null;
        }
        else
        {
            string? str = null;
            foreach (var fnam in RecordSpanExtensions.FindAllOfSubrecord(
                         _recordData.Slice(_package.MetaData.Constants.MajorConstants.HeaderLength - _offset),
                         _package.MetaData.Constants, 
                         RecordTypes.FNAM))
            {
                
                var fnamStr = fnam.AsString(_package.MetaData.Encodings.NonTranslated);
                if (str != null && !str.Equals(fnamStr))
                {
                    throw new MalformedDataException($"All FNAM strings should be the same");
                }

                str = fnamStr;
            }

            return str;
        }
    }

    partial void TreeFolderCustomParse(
        OverlayStream stream,
        int finalPos,
        int offset)
    {
        _fnamLoc = (stream.Position - offset);
    }

    partial void CustomFactoryEnd(
        OverlayStream stream,
        int finalPos,
        int offset)
    {
        _offset = offset;
    }
}

partial class MaterialSubstitution
{
    // Below form version 112 each substitution's FNAM is the record's TreeFolder, and not every substitution has one:
    // whether this one was read with it. Null: made in code, or read from a newer record.
    internal bool? HeldTreeFolder;

    internal static bool? HeldTreeFolderOf(IMaterialSubstitutionGetter item) => item switch
    {
        MaterialSubstitution sub => sub.HeldTreeFolder,
        MaterialSubstitutionBinaryOverlay overlay => overlay.HeldTreeFolder,
        _ => null,
    };
}

partial class MaterialSubstitutionSetterTranslationCommon
{
    partial void DeepCopyInCustom(
        IMaterialSubstitution item,
        IMaterialSubstitutionGetter rhs,
        ErrorMaskBuilder? errorMask,
        TranslationCrystal? copyMask,
        bool deepCopy)
    {
        // Whether it had an FNAM goes with the FNAM: a copy of other fields leaves it
        if ((copyMask?.GetShouldTranslate((int)MaterialSubstitution_FieldIndex.ObsoleteTreeFolder) ?? true) && item is MaterialSubstitution sub)
        {
            sub.HeldTreeFolder = MaterialSubstitution.HeldTreeFolderOf(rhs);
        }
    }
}

partial class MaterialSubstitutionBinaryCreateTranslation
{
    public static partial void FillBinaryObsoleteTreeFolderCustom(
        MutagenFrame frame,
        IMaterialSubstitution item,
        PreviousParse lastParsed)
    {
        if (MaterialSwapBinaryCreateTranslation.SubstitutionFnamIsTreeFolder(frame.MetaData.FormVersion))
        {
            if (item is MaterialSubstitution sub) sub.HeldTreeFolder = true;
            return;
        }
        var header = frame.ReadSubrecordHeader();
        item.ObsoleteTreeFolder = StringBinaryTranslation.Instance.Parse(
            reader: frame.SpawnWithLength(header.ContentLength),
            parseWhole: true,
            stringBinaryType: StringBinaryType.NullTerminate);
    }
}

partial class MaterialSubstitutionBinaryWriteTranslation
{
    public static partial void WriteBinaryObsoleteTreeFolderCustom(
        MutagenWriter writer,
        IMaterialSubstitutionGetter item)
    {
        if (MaterialSwapBinaryCreateTranslation.SubstitutionFnamIsTreeFolder(writer.MetaData.FormVersion)) return;
        StringBinaryTranslation.Instance.WriteNullable(
            writer: writer,
            item: item.ObsoleteTreeFolder,
            header: RecordTypes.FNAM,
            binaryType: StringBinaryType.NullTerminate);
    }
}

partial class MaterialSubstitutionBinaryOverlay
{
    private int? _obsoleteTreeFolderLocation;
    private bool _holdsTreeFolder;

    internal bool? HeldTreeFolder =>
        MaterialSwapBinaryCreateTranslation.SubstitutionFnamIsTreeFolder(_package.FormVersion?.FormVersion) ? _holdsTreeFolder : null;

    partial void ObsoleteTreeFolderCustomParse(
        OverlayStream stream,
        int finalPos,
        int offset)
    {
        if (MaterialSwapBinaryCreateTranslation.SubstitutionFnamIsTreeFolder(_package.FormVersion?.FormVersion))
        {
            _holdsTreeFolder = true;
            return;
        }
        _obsoleteTreeFolderLocation = stream.Position - offset;
    }

    public partial String? GetObsoleteTreeFolderCustom()
    {
        return _obsoleteTreeFolderLocation.HasValue
            ? BinaryStringUtility.ProcessWholeToZString(HeaderTranslation.ExtractSubrecordMemory(_recordData, _obsoleteTreeFolderLocation.Value, _package.MetaData.Constants), encoding: _package.MetaData.Encodings.NonTranslated)
            : null;
    }
}
