using System.Buffers.Binary;
using Mutagen.Bethesda.Plugins.Binary.Headers;
using Mutagen.Bethesda.Plugins.Binary.Overlay;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Mutagen.Bethesda.Plugins.Records;
using Mutagen.Bethesda.Skyrim.Internals;
using Noggog;

namespace Mutagen.Bethesda.Skyrim;

public partial class SoundDescriptor
{
    public enum DescriptorType : uint
    {
        Standard = 0x1EEF540A
    }

    public enum LoopType
    {
        None = 0,
        Loop = 0x08,
        EnvelopeFast = 0x10,
        EnvelopeSlow = 0x20,
    }
}

/// <summary>
/// The older form of LoopAndRumble: FNAM, 4 bytes of switches, on 63 sounds of Skyrim.esm (form version 30, 31 and 34),
/// which hold no LNAM; the 3,344 others of the installed plugins hold LNAM and no FNAM. The lowest 3 bits are the number
/// in LNAM's first byte (1, 2 or 4), 0x10 is the loop: it stands on 6 sounds, all 6 loops by name and file (0004D2A4
/// NPCCowBreatheLPSD, NPC_Cow_Breathe_LP.wav), and none of the other 57 has LP in its name.
///
/// Both readers give these bits as LoopAndRumble. Form version 34 has sounds of both forms (30 and 13), so up to there
/// the version can't say which one a sound is written in: FNAM's other bits do, SoundDescriptor.Unknown, which only the
/// older form has (0 on all 63). All later sounds hold LNAM and are written with it.
/// </summary>
internal static class OlderSoundLoop
{
    internal const int Length = 4;
    internal const uint Kind = 0x07;
    internal const uint Loops = 0x10;

    /// <summary>The last form version whose sounds hold FNAM</summary>
    internal static bool IsOlder(ushort formVersion) => formVersion <= 34;

    internal static SoundLoopAndRumble Read(uint switches) => new()
    {
        Unknown = (byte)(switches & Kind),
        Loop = (switches & Loops) != 0 ? SoundDescriptor.LoopType.Loop : SoundDescriptor.LoopType.None,
    };

    internal static uint OtherBits(uint switches) => switches & ~(Kind | Loops);

    /// <summary>
    /// What FNAM is written with, or null when the sound isn't in the older form, or holds something that has no place
    /// in it (a rumble, another kind of loop): it is then written with LNAM
    /// </summary>
    internal static uint? ToWrite(ISoundDescriptorGetter item)
    {
        if (item.Unknown is not { } unknown || !IsOlder(item.FormVersion)) return null;
        if (item.LoopAndRumble is not { } loop) return unknown;
        if (loop.Unknown > Kind || loop.Unknown2 != 0 || loop.RumbleValues != 0) return null;
        return loop.Loop switch
        {
            SoundDescriptor.LoopType.None => unknown | loop.Unknown,
            SoundDescriptor.LoopType.Loop => unknown | loop.Unknown | Loops,
            _ => null,
        };
    }
}

partial class SoundDescriptorBinaryCreateTranslation
{
    // No installed sound holds an FNAM of another length or in a later form version, or FNAM and LNAM together: what isn't
    // read is kept as it is
    public static partial void FillBinaryUnknownCustom(MutagenFrame frame, ISoundDescriptorInternal item, PreviousParse lastParsed)
    {
        if ((item.LoopAndRumble != null || !OlderSoundLoop.IsOlder(item.FormVersion)
                || frame.GetSubrecordHeader().ContentLength != OlderSoundLoop.Length)
            && MajorRecordUnknownSubrecords.KeepRepeat(item, frame))
        {
            return;
        }
        if (ValuePositionRecorder.On) ValuePositionRecorder.Field(frame, nameof(item.LoopAndRumble));
        var at = ValuePositionRecorder.Here(frame);
        var data = frame.ReadSubrecord();
        var switches = data.AsUInt32();
        item.LoopAndRumble = OlderSoundLoop.Read(switches);
        item.Unknown = OlderSoundLoop.OtherBits(switches);
        if (at >= 0)
        {
            at += data.HeaderLength;
            ValuePositionRecorder.At(nameof(SoundLoopAndRumble.Unknown), at, 4, OlderSoundLoop.Kind);
            ValuePositionRecorder.At(nameof(SoundLoopAndRumble.Loop), at, 4, OlderSoundLoop.Loops, converted: true);
            ValuePositionRecorder.End(frame);
            // Its bits keep their places in the number, so it isn't what the bits alone read as
            ValuePositionRecorder.At(nameof(item.Unknown), at, 4, OlderSoundLoop.OtherBits(uint.MaxValue), converted: true);
        }
    }

    public static partial void FillBinaryLoopAndRumbleCustom(MutagenFrame frame, ISoundDescriptorInternal item, PreviousParse lastParsed)
    {
        if (item.Unknown != null && MajorRecordUnknownSubrecords.KeepRepeat(item, frame)) return;
        if (ValuePositionRecorder.On) ValuePositionRecorder.Field(frame, nameof(item.LoopAndRumble));
        item.LoopAndRumble = SoundLoopAndRumble.CreateFromBinary(frame);
        if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
    }
}

partial class SoundDescriptorBinaryWriteTranslation
{
    public static partial void WriteBinaryUnknownCustom(MutagenWriter writer, ISoundDescriptorGetter item)
    {
        if (OlderSoundLoop.ToWrite(item) is not { } switches) return;
        using (HeaderExport.Subrecord(writer, RecordTypes.FNAM))
        {
            writer.Write(switches);
        }
    }

    public static partial void WriteBinaryLoopAndRumbleCustom(MutagenWriter writer, ISoundDescriptorGetter item)
    {
        if (OlderSoundLoop.ToWrite(item) == null) item.LoopAndRumble?.WriteToBinary(writer);
    }
}

partial class SoundDescriptorBinaryOverlay
{
    private int? _olderLoopLocation;
    private int? _loopLocation;

    partial void UnknownCustomParse(OverlayStream stream, int finalPos, int offset)
    {
        if (_loopLocation != null || _olderLoopLocation != null || !OlderSoundLoop.IsOlder(FormVersion)
            || stream.GetSubrecordHeader().ContentLength != OlderSoundLoop.Length)
        {
            KeepUnknownSubrecord(stream, offset);
            return;
        }
        _olderLoopLocation = stream.Position - offset;
    }

    partial void LoopAndRumbleCustomParse(OverlayStream stream, int finalPos, int offset)
    {
        if (_olderLoopLocation != null)
        {
            KeepUnknownSubrecord(stream, offset);
            return;
        }
        _loopLocation = stream.Position - offset;
    }

    private uint? OlderSwitches => _olderLoopLocation is { } location
        ? BinaryPrimitives.ReadUInt32LittleEndian(HeaderTranslation.ExtractSubrecordMemory(_recordData, location, _package.MetaData.Constants))
        : null;

    public partial uint? GetUnknownCustom() => OlderSwitches is { } switches ? OlderSoundLoop.OtherBits(switches) : null;

    public partial ISoundLoopAndRumbleGetter? GetLoopAndRumbleCustom()
    {
        if (OlderSwitches is { } switches) return OlderSoundLoop.Read(switches);
        return _loopLocation is { } location
            ? SoundLoopAndRumbleBinaryOverlay.SoundLoopAndRumbleFactory(_recordData.Slice(location), _package)
            : null;
    }
}
