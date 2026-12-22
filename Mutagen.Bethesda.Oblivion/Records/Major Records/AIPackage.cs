using System.Buffers.Binary;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Mutagen.Bethesda.Translations.Binary;
using Noggog;

namespace Mutagen.Bethesda.Oblivion;

public partial class AIPackage
{
    [Flags]
    public enum Flag
    {
        OffersServices = 0x0000001,
        MustReachLocation = 0x0000002,
        MustComplete = 0x0000004,
        LockDoorsAtPackageStart = 0x0000008,
        LockDoorsAtPackageEnd = 0x0000010,
        LockDoorsAtLocation = 0x0000020,
        UnlockDoorsAtPackageStart = 0x0000040,
        UnlockDoorsAtPackageEnd = 0x0000080,
        UnlockDoorsAtLocation = 0x0000100,
        ContinueIfPCNear = 0x0000200,
        OncePerDay = 0x0000400,
        Unused = 0x0000800,
        SkipFalloutBehavior = 0x0001000,
        AlwaysRun = 0x0002000,
        AlwaysSneak = 0x0020000,
        AllowSwimming = 0x0040000,
        AllowFalls = 0x0080000,
        ArmorUnequpped = 0x0100000,
        WeaponsUnequipped = 0x0200000,
        DefensiveCombat = 0x0400000,
        UseHorse = 0x0800000,
        NoIdleAnims = 0x1000000
    }

    public enum Types
    {
        Find = 0,
        Follow = 1,
        Escort = 2,
        Eat = 3,
        Sleep = 4,
        Wander = 5,
        Travel = 6,
        Accompany = 7,
        UseItemAt = 8,
        Ambush = 9,
        FleeNotCombat = 10,
        CastMagic = 11,
    }
}

partial class AIPackageDataBinaryCreateTranslation
{
    public static partial void FillBinaryFlagsCustom(MutagenFrame frame, IAIPackageData item)
    {
        if (frame.Remaining == 8)
        {
            var span = frame.Reader.ReadSpan(8);
            item.Flags = Enums<AIPackage.Flag>.Convert(BinaryPrimitives.ReadUInt32LittleEndian(span));
            item.Type = Enums<AIPackage.Types>.Convert(span[4]);
            // The three bytes after the type hold values in the official files (05 CD CD CD in 139 packages)
            item.Unknown = span.Slice(5, 3).ToArray();
        }
        else if (frame.Remaining == 4)
        {
            var span = frame.Reader.ReadSpan(4);
            item.Flags = Enums<AIPackage.Flag>.Convert(BinaryPrimitives.ReadUInt16LittleEndian(span));
            item.Type = Enums<AIPackage.Types>.Convert(span[2]);
            // The byte after the type, as in the longer form: not 0 in 222 of the 561 packages of this form (01571C:Oblivion.esm has 05)
            item.Unknown = new byte[] { span[3], 0, 0 };
        }
        else
        {
            throw new ArgumentException($"Odd length for general AI field: {frame.Remaining}");
        }
    }

    public static partial void FillBinaryTypeCustom(MutagenFrame frame, IAIPackageData item)
    {
    }

    public static partial void FillBinaryUnknownCustom(MutagenFrame frame, IAIPackageData item)
    {
    }
}

partial class AIPackageDataBinaryWriteTranslation
{
    public static partial void WriteBinaryFlagsCustom(MutagenWriter writer, IAIPackageDataGetter item)
    {
        EnumBinaryTranslation<AIPackage.Flag, MutagenFrame, MutagenWriter>.Instance.Write(
            writer,
            item.Flags,
            length: 4);
        EnumBinaryTranslation<AIPackage.Types, MutagenFrame, MutagenWriter>.Instance.Write(
            writer,
            item.Type,
            length: 1);
        writer.Write(item.Unknown.Span);
    }

    public static partial void WriteBinaryTypeCustom(MutagenWriter writer, IAIPackageDataGetter item)
    {
    }

    public static partial void WriteBinaryUnknownCustom(MutagenWriter writer, IAIPackageDataGetter item)
    {
    }
}

partial class AIPackageDataBinaryOverlay
{
    public partial AIPackage.Flag GetFlagsCustom(int location)
    {
        if (_structData.Length > 4)
        {
            return Enums<AIPackage.Flag>.Convert(BinaryPrimitives.ReadUInt32LittleEndian(_structData));
        }
        else
        {
            return Enums<AIPackage.Flag>.Convert(BinaryPrimitives.ReadUInt16LittleEndian(_structData));
        }
    }

    public partial AIPackage.Types GetTypeCustom(int location)
    {
        if (_structData.Length > 4)
        {
            return Enums<AIPackage.Types>.Convert(_structData[4]);
        }
        else
        {
            return Enums<AIPackage.Types>.Convert(_structData[2]);
        }
    }

    public partial ReadOnlyMemorySlice<byte> GetUnknownCustom(int location)
    {
        return _structData.Length > 4 ? _structData.Slice(5, 3) : new byte[] { _structData[3], 0, 0 };
    }
}