using Loqui.Internal;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Binary.Headers;
using Mutagen.Bethesda.Plugins.Binary.Overlay;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Mutagen.Bethesda.Plugins.Records;
using Mutagen.Bethesda.Skyrim.Internals;
using Noggog;

namespace Mutagen.Bethesda.Skyrim;

public partial class SoundOutputModel
{
    [Flags]
    public enum Flag
    {
        AttenuatesWithDistance = 0x01,
        AllowsRumble = 0x02,
    }

    public enum TypeEnum
    {
        UsesHrtf,
        DefinedSpeakerOutput,
    }

    // Whether its file holds them: they are then written also where the older subrecord, put back beside them, says the same
    internal bool HasNam1;
    internal bool HasOnam;
}

/// <summary>
/// The older form of an output model's Data and OutputChannels, on 4 models of Skyrim.esm (0008F3E3, 0008F3E5, 0009173E,
/// 000B4247), all of form version 30; the 82 others of the installed plugins, form version 31 and later, hold NAM1.
///
/// FNAM (4 bytes) is the flags: 1 on all 4, and all 4 have an Attenuation, as every model whose NAM1 has that flag. SNAM
/// (16 bytes) is two rows of 8 speakers, the left and the right channel of a stereo sound: 100,0,0,0,100,0,100,0 and
/// 0,100,0,0,0,100,0,100, which are Channel1 and Channel2 of 33 of the 35 models with ONAM. The older form has no place
/// for Channel0 and for a share of reverb: both show 0.
///
/// A later model with FNAM or SNAM and none of today's isn't in any installed plugin. It has the same values in Data and OutputChannels, so
/// that a patch writes them, with NAM1 and ONAM. The older subrecords themselves stay unread ones besides: their own plugin gets them back,
/// and NAM1 or ONAM only when a program changed the values. Where a model holds both forms, today's counts, up to form version 30 the first.
/// </summary>
internal static class OlderSoundOutput
{
    internal const int FlagsLength = 4;
    internal const int ChannelsLength = 16;

    internal static bool IsOlder(ushort formVersion) => formVersion <= 30;

    /// <summary>Whether FNAM holds nothing but the flags' byte</summary>
    internal static bool ReadsFlags(ReadOnlySpan<byte> data) => data.Length == FlagsLength && !data.Slice(1).ContainsAnyExcept((byte)0);

    internal static bool ReadsChannels(ReadOnlySpan<byte> data) => data.Length == ChannelsLength;

    internal static bool HasNam1(ISoundOutputModelGetter item) => item switch
    {
        SoundOutputModel model => model.HasNam1,
        SoundOutputModelBinaryOverlay overlay => overlay.HasNam1,
        _ => false,
    };

    internal static bool HasOnam(ISoundOutputModelGetter item) => item switch
    {
        SoundOutputModel model => model.HasOnam,
        SoundOutputModelBinaryOverlay overlay => overlay.HasOnam,
        _ => false,
    };

    internal static SoundOutputData ReadFlags(ReadOnlySpan<byte> data) => new() { Flags = (SoundOutputModel.Flag)data[0] };

    internal static SoundOutputChannels ReadChannels(ReadOnlySpan<byte> data) => new()
    {
        Channel1 = ReadChannel(data),
        Channel2 = ReadChannel(data.Slice(8)),
    };

    private static SoundOutputChannel ReadChannel(ReadOnlySpan<byte> data) => new()
    {
        L = data[0],
        R = data[1],
        C = data[2],
        LFE = data[3],
        RL = data[4],
        RR = data[5],
        BL = data[6],
        BR = data[7],
    };

    /// <summary>For a recording of value positions: where the levels of a row's 8 speakers stand</summary>
    internal static void NotePositions(string channel, long at)
    {
        ReadOnlySpan<string> speakers =
        [
            nameof(SoundOutputChannel.L), nameof(SoundOutputChannel.R), nameof(SoundOutputChannel.C), nameof(SoundOutputChannel.LFE),
            nameof(SoundOutputChannel.RL), nameof(SoundOutputChannel.RR), nameof(SoundOutputChannel.BL), nameof(SoundOutputChannel.BR),
        ];
        for (int i = 0; i < speakers.Length; i++)
        {
            ValuePositionRecorder.At($"{channel}.{speakers[i]}", at + i, 1);
        }
    }

    internal static bool WritesFlags(ISoundOutputModelGetter item) => IsOlder(item.FormVersion) && !HasNam1(item)
        && item.Data is { Unknown: 0, ReverbSendPercent: 0 };

    internal static bool WritesChannels(ISoundOutputModelGetter item) => IsOlder(item.FormVersion) && !HasOnam(item)
        && item.OutputChannels is { Channel0: { L: 0, R: 0, C: 0, LFE: 0, RL: 0, RR: 0, BL: 0, BR: 0 } };

    /// <summary>Whether Data is what a later model's FNAM says, which goes back into its plugin as an unread subrecord</summary>
    internal static bool AreFlagsPutBack(MutagenWriter writer, ISoundOutputModelGetter item)
    {
        if (IsOlder(item.FormVersion) || HasNam1(item) || item.Data is not { } data) return false;
        foreach (var older in PutBack(writer, RecordTypes.FNAM))
        {
            if (ReadsFlags(older.Content)) return ReadFlags(older.Content).Equals(data);
        }
        return false;
    }

    /// <summary>The same for OutputChannels and SNAM</summary>
    internal static bool AreChannelsPutBack(MutagenWriter writer, ISoundOutputModelGetter item)
    {
        if (IsOlder(item.FormVersion) || HasOnam(item) || item.OutputChannels is not { } channels) return false;
        foreach (var older in PutBack(writer, RecordTypes.SNAM))
        {
            if (ReadsChannels(older.Content)) return ReadChannels(older.Content).Equals(channels);
        }
        return false;
    }

    private static IReadOnlyList<SubrecordPinFrame> PutBack(MutagenWriter writer, RecordType type) => writer.MetaData.UnknownSubrecordsPutBack is { } putBack
        ? RecordSpanExtensions.FindAllOfSubrecord(putBack, writer.MetaData.Constants, type)
        : [];
}

partial class SoundOutputModelSetterTranslationCommon
{
    partial void DeepCopyInCustom(
        ISoundOutputModel item,
        ISoundOutputModelGetter rhs,
        ErrorMaskBuilder? errorMask,
        TranslationCrystal? copyMask,
        bool deepCopy)
    {
        if (item is not SoundOutputModel model || copyMask?.GetShouldTranslate((int)SoundOutputModel_FieldIndex.UnknownSubrecords) == false) return;
        model.HasNam1 = OlderSoundOutput.HasNam1(rhs);
        model.HasOnam = OlderSoundOutput.HasOnam(rhs);
    }
}

partial class SoundOutputModelBinaryCreateTranslation
{
    // No installed model holds both forms, or the older one in a later form version: what isn't read is kept as it is, and in a later form
    // version what is read, too
    public static partial ParseResult FillBinaryOlderDataCustom(MutagenFrame frame, ISoundOutputModelInternal item, PreviousParse lastParsed)
    {
        if ((item.Data != null || !OlderSoundOutput.ReadsFlags(frame.GetSubrecord().Content))
            && MajorRecordUnknownSubrecords.KeepRepeat(item, frame))
        {
            return null;
        }
        if (ValuePositionRecorder.On) ValuePositionRecorder.Field(frame, nameof(item.Data));
        var at = ValuePositionRecorder.Here(frame);
        var data = frame.GetSubrecord();
        item.Data = OlderSoundOutput.ReadFlags(data.Content);
        if (OlderSoundOutput.IsOlder(item.FormVersion) || !MajorRecordUnknownSubrecords.KeepRepeat(item, frame))
        {
            frame.Position += data.TotalLength;
        }
        if (at >= 0)
        {
            ValuePositionRecorder.At(nameof(SoundOutputData.Flags), at + data.HeaderLength, OlderSoundOutput.FlagsLength);
            ValuePositionRecorder.End(frame);
        }
        return (int)SoundOutputModel_FieldIndex.Data;
    }

    public static partial void FillBinaryDataCustom(MutagenFrame frame, ISoundOutputModelInternal item, PreviousParse lastParsed)
    {
        if (item.Data != null && !OlderSoundOutput.HasNam1(item) && OlderSoundOutput.IsOlder(item.FormVersion)
            && MajorRecordUnknownSubrecords.KeepRepeat(item, frame))
        {
            return;
        }
        if (item is SoundOutputModel model) model.HasNam1 = true;
        if (ValuePositionRecorder.On) ValuePositionRecorder.Field(frame, nameof(item.Data));
        item.Data = SoundOutputData.CreateFromBinary(frame);
        if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
    }

    public static partial ParseResult FillBinaryOlderOutputChannelsCustom(MutagenFrame frame, ISoundOutputModelInternal item, PreviousParse lastParsed)
    {
        if ((item.OutputChannels != null || !OlderSoundOutput.ReadsChannels(frame.GetSubrecord().Content))
            && MajorRecordUnknownSubrecords.KeepRepeat(item, frame))
        {
            return null;
        }
        if (ValuePositionRecorder.On) ValuePositionRecorder.Field(frame, nameof(item.OutputChannels));
        var at = ValuePositionRecorder.Here(frame);
        var data = frame.GetSubrecord();
        item.OutputChannels = OlderSoundOutput.ReadChannels(data.Content);
        if (OlderSoundOutput.IsOlder(item.FormVersion) || !MajorRecordUnknownSubrecords.KeepRepeat(item, frame))
        {
            frame.Position += data.TotalLength;
        }
        if (at >= 0)
        {
            at += data.HeaderLength;
            OlderSoundOutput.NotePositions(nameof(SoundOutputChannels.Channel1), at);
            OlderSoundOutput.NotePositions(nameof(SoundOutputChannels.Channel2), at + 8);
            ValuePositionRecorder.End(frame);
        }
        return (int)SoundOutputModel_FieldIndex.OutputChannels;
    }

    public static partial void FillBinaryOutputChannelsCustom(MutagenFrame frame, ISoundOutputModelInternal item, PreviousParse lastParsed)
    {
        if (item.OutputChannels != null && !OlderSoundOutput.HasOnam(item) && OlderSoundOutput.IsOlder(item.FormVersion)
            && MajorRecordUnknownSubrecords.KeepRepeat(item, frame))
        {
            return;
        }
        if (item is SoundOutputModel model) model.HasOnam = true;
        if (ValuePositionRecorder.On) ValuePositionRecorder.Field(frame, nameof(item.OutputChannels));
        item.OutputChannels = SoundOutputChannels.CreateFromBinary(frame);
        if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
    }
}

partial class SoundOutputModelBinaryWriteTranslation
{
    public static partial void WriteBinaryDataCustom(MutagenWriter writer, ISoundOutputModelGetter item)
    {
        if (!OlderSoundOutput.WritesFlags(item) && !OlderSoundOutput.AreFlagsPutBack(writer, item)) item.Data?.WriteToBinary(writer);
    }

    public static partial void WriteBinaryOlderDataCustom(MutagenWriter writer, ISoundOutputModelGetter item)
    {
        if (!OlderSoundOutput.WritesFlags(item)) return;
        using (HeaderExport.Subrecord(writer, RecordTypes.FNAM))
        {
            writer.Write((uint)item.Data!.Flags);
        }
    }

    public static partial void WriteBinaryOlderOutputChannelsCustom(MutagenWriter writer, ISoundOutputModelGetter item)
    {
        if (!OlderSoundOutput.WritesChannels(item)) return;
        using (HeaderExport.Subrecord(writer, RecordTypes.SNAM))
        {
            item.OutputChannels!.Channel1.WriteToBinary(writer);
            item.OutputChannels.Channel2.WriteToBinary(writer);
        }
    }

    public static partial void WriteBinaryOutputChannelsCustom(MutagenWriter writer, ISoundOutputModelGetter item)
    {
        if (!OlderSoundOutput.WritesChannels(item) && !OlderSoundOutput.AreChannelsPutBack(writer, item)) item.OutputChannels?.WriteToBinary(writer);
    }
}

partial class SoundOutputModelBinaryOverlay
{
    private int? _dataLocation;
    private int? _olderDataLocation;
    private int? _outputChannelsLocation;
    private int? _olderOutputChannelsLocation;

    internal bool HasNam1 => _dataLocation != null;
    internal bool HasOnam => _outputChannelsLocation != null;

    private ReadOnlyMemorySlice<byte> Content(int location) => HeaderTranslation.ExtractSubrecordMemory(_recordData, location, _package.MetaData.Constants);

    public partial ParseResult OlderDataCustomParse(OverlayStream stream, int offset, PreviousParse lastParsed)
    {
        var location = stream.Position - offset;
        var isRead = _dataLocation == null && _olderDataLocation == null && OlderSoundOutput.ReadsFlags(Content(location));
        if (isRead) _olderDataLocation = location;
        if (!isRead || !OlderSoundOutput.IsOlder(FormVersion)) KeepUnknownSubrecord(stream, offset);
        return isRead ? (int)SoundOutputModel_FieldIndex.Data : null;
    }

    partial void DataCustomParse(OverlayStream stream, int finalPos, int offset)
    {
        if (_olderDataLocation != null && OlderSoundOutput.IsOlder(FormVersion)) KeepUnknownSubrecord(stream, offset);
        else _dataLocation = stream.Position - offset;
    }

    public partial ParseResult OlderOutputChannelsCustomParse(OverlayStream stream, int offset, PreviousParse lastParsed)
    {
        var location = stream.Position - offset;
        var isRead = _outputChannelsLocation == null && _olderOutputChannelsLocation == null && OlderSoundOutput.ReadsChannels(Content(location));
        if (isRead) _olderOutputChannelsLocation = location;
        if (!isRead || !OlderSoundOutput.IsOlder(FormVersion)) KeepUnknownSubrecord(stream, offset);
        return isRead ? (int)SoundOutputModel_FieldIndex.OutputChannels : null;
    }

    partial void OutputChannelsCustomParse(OverlayStream stream, int finalPos, int offset)
    {
        if (_olderOutputChannelsLocation != null && OlderSoundOutput.IsOlder(FormVersion)) KeepUnknownSubrecord(stream, offset);
        else _outputChannelsLocation = stream.Position - offset;
    }

    public partial ISoundOutputDataGetter? GetDataCustom()
    {
        if (_dataLocation is { } location) return SoundOutputDataBinaryOverlay.SoundOutputDataFactory(_recordData.Slice(location), _package);
        return _olderDataLocation is { } older ? OlderSoundOutput.ReadFlags(Content(older)) : null;
    }

    public partial ISoundOutputChannelsGetter? GetOutputChannelsCustom()
    {
        if (_outputChannelsLocation is { } location) return SoundOutputChannelsBinaryOverlay.SoundOutputChannelsFactory(_recordData.Slice(location), _package);
        return _olderOutputChannelsLocation is { } older ? OlderSoundOutput.ReadChannels(Content(older)) : null;
    }
}
