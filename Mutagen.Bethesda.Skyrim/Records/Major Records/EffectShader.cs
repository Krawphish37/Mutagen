using System.Buffers.Binary;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;

namespace Mutagen.Bethesda.Skyrim;

public partial class EffectShader
{
    public enum BlendMode
    {
        Zero = 1,
        One = 2,
        SourceColor = 3,
        SourceInverseColor = 4,
        SourceAlpha = 5,
        SourceInvertedAlpha = 6,
        DestAlpha = 7,
        DestInvertedAlpha = 8,
        DestColor = 9,
        DestInverseColor = 10,
        SourceAlphaSat = 11,
    }
        
    public enum BlendOperation
    {
        Add = 1,
        Subtract = 2,
        ReverseSubtract = 3,
        Minimum = 4,
        Maximum = 5,
    }

    public enum ZTest
    {
        EqualTo = 3,
        Normal = 4,
        GreaterThan = 5,
        GreaterThanOrEqualTo = 7,
        AlwaysShow = 8,
    }

    [Flags]
    public enum Flag
    {
        NoMembraneShader = 0x0000_0001,
        MembraneGrayscaleColor = 0x0000_0002,
        MembraneGrayscaleAlpha = 0x0000_0004,
        NoParticleShader = 0x0000_0008,
        EdgeEffectInverse = 0x0000_0010,
        AffectSkinOnly = 0x0000_0020,
        TextureEffectIgnoreAlpha = 0x0000_0040,
        TextureEffectProjectUVs = 0x0000_0080,
        IgnoreBaseGeometryAlpha = 0x0000_0100,
        TextureEffectLighting = 0x0000_0200,
        TextureEffectNoWeapons = 0x0000_0400,
        ParticleAnimated = 0x0000_8000,
        ParticleGrayscaleColor = 0x0001_0000,
        ParticleGrayscaleAlpha = 0x0002_0000,
        UseBloodGeometry = 0x0100_0000
    }
}

// The 12 oldest shaders of Skyrim.esm (form version 19 to 25) hold their flags in DATA's first byte, the same bits as Flags'
// lowest. 9 of them end before Flags' place (308 to 344 bytes), the other 3 have 396 bytes and 0 there, although 0002E1CD
// has 0C and 0004D6B5 has 01 in the byte. NoParticleShader is set in it on exactly the 4 that name no particle texture
// (0001C858, 0002E1CD, 0004C6CE, 0004D6B4). From form version 26 on Flags' place is in use (0005B367 holds 1 there and 0 in
// the byte), and the byte only keeps what stood there before.
//
// On a shader up to form version 25 Flags is filled from the byte, unless something stands in its own place. The byte itself
// is Unknown, as on every shader, and is written from there; Flags' place is written as 0 while it says the same as the byte.
partial class EffectShaderBinaryCreateTranslation
{
    internal const int FlagsLocation = 0x180;

    /// <summary>Whether the flags are DATA's first byte: this goes by the form version and what stands in Flags' place, if anything</summary>
    internal static bool FlagsInFirstByte(ushort formVersion, int inFlagsPlace) => formVersion <= 25 && inFlagsPlace == 0;

    public static partial void FillBinaryUnknownCustom(MutagenFrame frame, IEffectShaderInternal item)
    {
        if (frame.Complete) return;
        var at = ValuePositionRecorder.Here(frame);
        var inFlagsPlace = frame.Remaining >= FlagsLocation + 4 ? frame.GetInt32(FlagsLocation) : 0;
        var value = frame.ReadUInt8();
        item.Unknown = value;
        if (at >= 0) ValuePositionRecorder.At(nameof(item.Unknown), at, 1);
        if (!FlagsInFirstByte(item.FormVersion, inFlagsPlace)) return;
        item.Flags = (EffectShader.Flag)value;
        if (at >= 0) ValuePositionRecorder.At(nameof(item.Flags), at, 1);
    }

    public static partial void FillBinaryFlagsCustom(MutagenFrame frame, IEffectShaderInternal item)
    {
        if (frame.Remaining < 4) return;
        var at = ValuePositionRecorder.Here(frame);
        var value = frame.ReadInt32();
        if (FlagsInFirstByte(item.FormVersion, value)) return;
        item.Flags = (EffectShader.Flag)value;
        if (at >= 0) ValuePositionRecorder.At(nameof(item.Flags), at, 4);
    }
}

partial class EffectShaderBinaryWriteTranslation
{
    public static partial void WriteBinaryUnknownCustom(MutagenWriter writer, IEffectShaderGetter item)
    {
        // Without this a program's cleared flags would be read from the byte again: with nothing in Flags' place it counts
        const EffectShader.DATADataType endsBeforeFlags = EffectShader.DATADataType.Break0 | EffectShader.DATADataType.Break1 | EffectShader.DATADataType.Break2;
        var cleared = item.Flags == 0
            && (item.DATADataTypeState & endsBeforeFlags) == 0
            && EffectShaderBinaryCreateTranslation.FlagsInFirstByte(item.FormVersion, 0);
        writer.Write(cleared ? (byte)0 : item.Unknown);
    }

    public static partial void WriteBinaryFlagsCustom(MutagenWriter writer, IEffectShaderGetter item)
    {
        var flags = (int)item.Flags;
        writer.Write(flags == item.Unknown && EffectShaderBinaryCreateTranslation.FlagsInFirstByte(item.FormVersion, 0) ? 0 : flags);
    }
}

partial class EffectShaderBinaryOverlay
{
    public partial byte GetUnknownCustom()
    {
        return _DATALocation is { Width: > 0 } ? _recordData.Span[_UnknownLocation] : default;
    }

    public partial EffectShader.Flag GetFlagsCustom()
    {
        if (!_DATALocation.HasValue) return default;
        var flags = _DATALocation.Value.Width < EffectShaderBinaryCreateTranslation.FlagsLocation + 4
            ? 0
            : BinaryPrimitives.ReadInt32LittleEndian(_recordData.Slice(_FlagsLocation, 4));
        return (EffectShader.Flag)(EffectShaderBinaryCreateTranslation.FlagsInFirstByte(FormVersion, flags) ? GetUnknownCustom() : flags);
    }
}