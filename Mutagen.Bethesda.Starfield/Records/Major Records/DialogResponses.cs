using Mutagen.Bethesda.Plugins.Binary.Overlay;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Masters;
using Mutagen.Bethesda.Plugins.Records;
using Mutagen.Bethesda.Translations.Binary;
using Mutagen.Bethesda.Starfield.Internals;
using Noggog;
using Loqui.Internal;

namespace Mutagen.Bethesda.Starfield;

partial class DialogResponses
{
    [Flags]
    public enum MajorFlag
    {
        InfoGroup = 0x0000_0040,
        ExcludeFromExport = 0x0000_0080,
        ActorChanged = 0x0000_2000
    }

    [Flags]
    public enum Flag
    {
        StartSceneOnEnd = 0x1,
        Random = 0x2,
        SayOnce = 0x4,
        RequiresPlayerActivation = 0x8,
        RandomEnd = 0x20,
        EndRunningScene = 0x40,
        NeedsReview = 0x80,
        PlayerAddress = 0x100,
        CanMoveWhileGreeting = 0x400,
        NoLipFile = 0x800,
        DoNotGrayOut = 0x1000,
        AudioOutputOverride = 0x2000,
        HasCapture = 0x4000,
    }
    
    [Flags]
    public enum InfoFlag
    {
        Random = 0x2,
        ForceAllChildrenPlayerActivateOnly = 0x8,
        RandomEnd = 0x20,
        ChildInfosDontInheritResetData = 0x100,
        ForceAllChildrenRandom = 0x200,
        DoNotDoAllBeforeRepeating = 0x800,
    }
    
    /// <summary>
    /// Counted from 0: the installed lines hold 1 on 169,734, 0 on 13,528, 2 on 103 and 3 on 69 (0011BB:Starfield.esm), never 4
    /// </summary>
    public enum SubtitlePriorityLevel
    {
        Low = 0,
        Normal = 1,
        High = 2,
        Force = 3,
    }
}

partial class DialogResponsesBinaryCreateTranslation
{
    public static partial void FillBinaryFlagsCustom(MutagenFrame frame, IDialogResponsesInternal item, PreviousParse lastParsed)
    {
        if (ValuePositionRecorder.On) ValuePositionRecorder.Field(frame, nameof(item.Flags));
        item.Flags = DialogResponseFlags.CreateFromBinary(frame: frame);
        if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
    }
}

partial class DialogResponsesBinaryWriteTranslation
{
    /// <summary>
    /// The flag 0x2000 says that a line has an output of its own (WED0). The two stand together on all 2,348 installed lines with
    /// either, and by Fallout 4's code the output counts only with the flag. So the flag is written with one that a program set; it
    /// is never taken off
    /// </summary>
    public static partial void WriteBinaryFlagsCustom(MutagenWriter writer, IDialogResponsesGetter item)
    {
        const short hasOutput = (short)DialogResponses.Flag.AudioOutputOverride;
        var flags = item.Flags;
        if (item.WED0 != null && ((flags?.Flags ?? 0) & hasOutput) == 0)
        {
            // On a copy, so that the property keeps what was read or set
            var written = flags?.DeepCopy() ?? new DialogResponseFlags();
            written.Flags |= hasOutput;
            flags = written;
        }
        flags?.WriteToBinary(writer);
    }
}

/// <summary>
/// A response's WEMFile (TRDA bytes 4-7) is a number whose top byte, in most responses, is the place of a master in the
/// plugin's master list, as in a FormID: a write renumbers that byte when the master list changes (M42). A value whose
/// byte names no master, or is FD or FE (Medium and Small plugins hold them), is written as stored, and so is one set by
/// hand.
/// </summary>
partial class DialogResponse
{
    /// <summary>The value read and the master list it was read under; null for a made response</summary>
    internal (uint Raw, IReadOnlySeparatedMasterPackage Masters)? WEMFileReadUnder { get; set; }

    internal static (uint Raw, IReadOnlySeparatedMasterPackage Masters)? ReadUnder(IDialogResponseGetter item) => item switch
    {
        DialogResponse response => response.WEMFileReadUnder,
        DialogResponseBinaryOverlay overlay => (overlay.WEMFile, overlay.MastersReadUnder),
        _ => null,
    };

    internal static uint WEMFileToWrite(IDialogResponseGetter item, IReadOnlySeparatedMasterPackage? target)
    {
        var raw = item.WEMFile;
        if (raw == 0 || target == null || ReadUnder(item) is not { } read || read.Raw != raw) return raw;
        // FD and FE start no FormID here: the byte after them runs evenly over 00-FF in SFBGS003.esm's 1,725 values, where a
        // Medium or Small master's place would be one of a few. It is part of the voice file's number
        if (raw >> 24 >= FormID.MediumMasterMarker) return raw;
        var source = read.Masters;
        if (ReferenceEquals(source, target)
            || UnknownSubrecordsWriting.SourceKey(source) == UnknownSubrecordsWriting.SourceKey(target)
            || source is not SeparatedMasterPackage separated
            || separated.Classify(raw, out _) == StoredFormIdForm.PastTheList)
        {
            return raw;
        }
        var formKey = separated.GetFormKey(new FormID(raw), reference: true);
        // A master the written plugin doesn't list: left as stored
        if (formKey.ModKey != target.CurrentMod && !target.TryLookupModKey(formKey.ModKey, reference: true, out _, out _))
        {
            return raw;
        }
        // Only the master's place is renumbered; the rest of the number is the voice file's. A Small or Medium plugin holds
        // its own lines under a full place (Useful Brigs.esm: 02E68081); where another plugin has it as a master it has no
        // full place, and its FormID form would cut the number: left as stored
        var full = target is not SeparatedMasterPackage t ? target.GetFormID(formKey).Raw >> 24
            : formKey.ModKey == t.CurrentMod ? t.OwnIndex(MasterStyle.Full)
            : t.Full.IndexOf(formKey.ModKey) is var at and >= 0 ? (uint)at
            : (uint?)null;
        return full is { } place && place < FormID.MediumMasterMarker ? (place << 24) | (raw & 0x00FF_FFFF) : raw;
    }
}

partial class DialogResponseSetterTranslationCommon
{
    partial void DeepCopyInCustom(
        IDialogResponse item,
        IDialogResponseGetter rhs,
        ErrorMaskBuilder? errorMask,
        TranslationCrystal? copyMask,
        bool deepCopy)
    {
        // It says how the number was stored, so it goes with the number: a copy of other fields leaves both
        if ((copyMask?.GetShouldTranslate((int)DialogResponse_FieldIndex.WEMFile) ?? true) && item is DialogResponse response)
        {
            response.WEMFileReadUnder = DialogResponse.ReadUnder(rhs);
        }
    }
}

partial class DialogResponseBinaryCreateTranslation
{
    public static partial void FillBinaryWEMFileCustom(MutagenFrame frame, IDialogResponse item)
    {
        // TRDA can end before it, in older shapes: the bytes after it are the next subrecord's
        if (frame.Remaining < 4) return;
        item.WEMFile = frame.ReadUInt32();
        if (item is DialogResponse response) response.WEMFileReadUnder = (item.WEMFile, frame.MetaData.MasterReferences);
    }
}

partial class DialogResponseBinaryWriteTranslation
{
    public static partial void WriteBinaryWEMFileCustom(MutagenWriter writer, IDialogResponseGetter item)
    {
        writer.Write(DialogResponse.WEMFileToWrite(item, writer.MetaData.SeparatedMasterPackage));
    }
}

partial class DialogResponseBinaryOverlay
{
    internal IReadOnlySeparatedMasterPackage MastersReadUnder => _package.MetaData.MasterReferences;

    public partial uint GetWEMFileCustom() =>
        _TRDALocation.HasValue && _TRDALocation.Value.Max - _WEMFileLocation + 1 >= 4
            ? System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(_recordData.Span.Slice(_WEMFileLocation, 4))
            : 0;
}
