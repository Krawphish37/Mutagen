using Mutagen.Bethesda.Fallout3.Internals;
using Mutagen.Bethesda.Plugins.Binary.Overlay;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Mutagen.Bethesda.Plugins.Internals;
using Noggog;
using System.Buffers.Binary;
using System.Diagnostics;

namespace Mutagen.Bethesda.Fallout3;

public partial class Package
{
    public APackageFlags? Flags { get; set; }
    [DebuggerBrowsable(DebuggerBrowsableState.Never)]
    IAPackageFlagsGetter? IPackageGetter.Flags => Flags;
}

partial class PackageBinaryCreateTranslation
{
    public static partial void FillBinaryIsRepeatableCustom(MutagenFrame frame, IPackageInternal item, PreviousParse lastParsed)
    {
        // PKPT 'Patrol Flags': u8 bool + 1 unused byte (always zero), truncatable to just the
        // bool byte. Read whichever form is present.
        var content = frame.ReadSubrecord().Content;
        item.IsRepeatable = content[0] > 0;
        var at = ValuePositionRecorder.Here(frame);
        if (at >= 0) ValuePositionRecorder.At(nameof(item.IsRepeatable), at - content.Length, 1);
    }

    public static partial void FillBinaryFlagsCustom(MutagenFrame frame, IPackageInternal item, PreviousParse lastParsed)
    {
        var c = frame.ReadSubrecord().Content;
        var at = ValuePositionRecorder.Here(frame);
        if (at >= 0)
        {
            at -= c.Length;
            ValuePositionRecorder.At(nameof(item.GeneralFlags), at, 4);
            ValuePositionRecorder.At(nameof(item.Unused), at + 5, 1);
            ValuePositionRecorder.At(nameof(item.BehaviorFlags), at + 6, 2);
            if (c.Length >= 12) ValuePositionRecorder.At(nameof(item.Unused2), at + 10, 2);
        }
        item.GeneralFlags = (Package.Flag)BinaryPrimitives.ReadUInt32LittleEndian(c);
        item.Unused = c[5];
        item.BehaviorFlags = (Package.BehaviorFlag)BinaryPrimitives.ReadUInt16LittleEndian(c.Slice(6));
        item.Unused2 = c.Length >= 12 ? BinaryPrimitives.ReadUInt16LittleEndian(c.Slice(10)) : default(ushort?);
        item.Flags = APackageFlags.Create(c);
    }
}

partial class PackageBinaryWriteTranslation
{
    public static partial void WriteBinaryIsRepeatableCustom(MutagenWriter writer, IPackageGetter item)
    {
        // Always export the full 2-byte form; the passthrough processor pads truncated 1-byte
        // PKPTs in the reference to match.
        if (item.IsRepeatable is not { } isRepeatable) return;
        using (HeaderExport.Subrecord(writer, RecordTypes.PKPT))
        {
            writer.Write(isRepeatable, length: 2);
        }
    }

    public static partial void WriteBinaryFlagsCustom(MutagenWriter writer, IPackageGetter item)
    {
        var flags = item.Flags;
        if (flags == null)
        {
            // No PKDT without a type: a bare new package is saved without one, but what is set in it can't be left out unsaid
            if (item.GeneralFlags == default
                && item.BehaviorFlags == default
                && item.Unused == 0
                && (item.Unused2 ?? 0) == 0)
            {
                return;
            }
            throw new ArgumentException(
                $"A package's {nameof(IPackageGetter.GeneralFlags)}, {nameof(IPackageGetter.BehaviorFlags)}, "
                + $"{nameof(IPackageGetter.Unused)} and {nameof(IPackageGetter.Unused2)} are saved in the same subrecord as its type ({RecordTypes.PKDT}). "
                + $"Set {nameof(IPackageGetter.Flags)}, which gives the type (such as {nameof(PackageSandbox)}), or leave them at 0.");
        }
        var typeFlags = APackageFlags.GetFlags(flags);
        using (HeaderExport.Subrecord(writer, RecordTypes.PKDT))
        {
            writer.Write((uint)item.GeneralFlags);
            writer.Write((byte)APackageFlags.TypeOf(flags));
            writer.Write(item.Unused);
            writer.Write((ushort)item.BehaviorFlags);
            // The older form of 8 bytes ends here (003B65:Fallout3.esm): the game takes the rest as 0. A new package, or an
            // old one whose type flags were set, needs all 12
            if (item.Unused2 != null || typeFlags != 0)
            {
                writer.Write(typeFlags);
                writer.Write(item.Unused2 ?? 0);
            }
        }
    }
}

partial class PackageBinaryOverlay
{
    private int? _isRepeatableLocation;
    bool GetIsRepeatableIsSetCustom() => _isRepeatableLocation.HasValue;
    public partial Boolean? GetIsRepeatableCustom() => _isRepeatableLocation.HasValue
        ? HeaderTranslation.ExtractSubrecordMemory(_recordData, _isRepeatableLocation.Value, _package.MetaData.Constants)[0] > 0
        : default(bool?);
    partial void IsRepeatableCustomParse(OverlayStream stream, int finalPos, int offset)
    {
        _isRepeatableLocation = (ushort)(stream.Position - offset);
    }

    private ReadOnlyMemorySlice<byte>? _pkdtContent;
    private IAPackageFlagsGetter? _flags;

    public Package.Flag GeneralFlags => _pkdtContent is { } c ? (Package.Flag)BinaryPrimitives.ReadUInt32LittleEndian(c) : default;
    public Byte Unused => _pkdtContent is { } c ? c[5] : default;
    public Package.BehaviorFlag BehaviorFlags => _pkdtContent is { } c ? (Package.BehaviorFlag)BinaryPrimitives.ReadUInt16LittleEndian(c.Slice(6)) : default;
    public UInt16? Unused2 => _pkdtContent is { Length: >= 12 } c ? BinaryPrimitives.ReadUInt16LittleEndian(c.Slice(10)) : default(ushort?);
    public IAPackageFlagsGetter? Flags => _flags;

    partial void FlagsCustomParse(OverlayStream stream, int finalPos, int offset);
    partial void FlagsCustomParse(OverlayStream stream, int finalPos, int offset)
    {
        var content = stream.ReadSubrecord().Content;
        _pkdtContent = content;
        _flags = APackageFlags.Create(content);
    }
}
