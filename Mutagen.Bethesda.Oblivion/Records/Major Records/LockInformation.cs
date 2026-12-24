using Mutagen.Bethesda.Plugins.Binary.Overlay;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Noggog;

namespace Mutagen.Bethesda.Oblivion;

public partial class LockInformation
{
    [Flags]
    public enum Flag
    {
        LeveledLock = 0x004
    }
}

// XLOC has 12 bytes: level, 3 bytes, key, flags, 3 bytes. 25 older ones of Oblivion.esm have 16, with a number of 4 bytes behind the key: it is 0 on
// all of them, and what is left over from the editor's memory in the last 3 bytes of the short form stands at 13 to 15 there (0477D7:Oblivion.esm)
partial class LockInformationBinaryCreateTranslation
{
    private const int LongRest = 8;

    private static void ReadFlags(MutagenFrame frame, ILockInformation item)
    {
        if (ValuePositionRecorder.On) ValuePositionRecorder.Field(frame, "Flags");
        item.Flags = (LockInformation.Flag)frame.ReadUInt8();
        if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
        if (ValuePositionRecorder.On) ValuePositionRecorder.Field(frame, "Unknown");
        item.Unknown = frame.ReadBytes(3);
        if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
    }

    public static partial void FillBinaryFlagsCustom(MutagenFrame frame, ILockInformation item)
    {
        if (frame.Remaining == LongRest)
        {
            if (ValuePositionRecorder.On) ValuePositionRecorder.Field(frame, "Unknown2");
            item.Unknown2 = frame.ReadBytes(4);
            if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
        }
        else
        {
            ReadFlags(frame, item);
        }
    }

    public static partial void FillBinaryUnknownCustom(MutagenFrame frame, ILockInformation item)
    {
        // With the flags (above)
    }

    // Behind the break. In the long form the flags; in one of another length, which no installed lock has, whatever is left
    public static partial void FillBinaryUnknown2Custom(MutagenFrame frame, ILockInformation item)
    {
        if (item.Unknown2.Length > 0)
        {
            ReadFlags(frame, item);
            return;
        }
        if (ValuePositionRecorder.On) ValuePositionRecorder.Field(frame, "Unknown2");
        item.Unknown2 = frame.ReadBytes(checked((int)frame.Remaining));
        if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
    }
}

partial class LockInformationBinaryWriteTranslation
{
    private static bool IsLong(ILockInformationGetter item) => item.Unknown2.Length == 4;

    private static void WriteFlags(MutagenWriter writer, ILockInformationGetter item)
    {
        writer.Write(checked((byte)item.Flags));
        writer.Write(item.Unknown);
    }

    public static partial void WriteBinaryFlagsCustom(MutagenWriter writer, ILockInformationGetter item)
    {
        if (IsLong(item)) writer.Write(item.Unknown2);
        else WriteFlags(writer, item);
    }

    public static partial void WriteBinaryUnknownCustom(MutagenWriter writer, ILockInformationGetter item)
    {
        // Behind the flags (above)
    }

    public static partial void WriteBinaryUnknown2Custom(MutagenWriter writer, ILockInformationGetter item)
    {
        if (IsLong(item)) WriteFlags(writer, item);
        else writer.Write(item.Unknown2);
    }
}

partial class LockInformationBinaryOverlay
{
    private bool IsLong => _structData.Length == 16;

    private int FlagsAt => IsLong ? 12 : 8;

    public partial LockInformation.Flag GetFlagsCustom(int location) => (LockInformation.Flag)_structData.Span[FlagsAt];

    public partial ReadOnlyMemorySlice<byte> GetUnknownCustom(int location) => _structData.Slice(FlagsAt + 1, 3);

    public partial ReadOnlyMemorySlice<byte> GetUnknown2Custom(int location) => IsLong ? _structData.Slice(8, 4)
        : _structData.Length > 12 ? _structData.Slice(12)
        : ReadOnlyMemorySlice<byte>.Empty;
}
