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

// The 9 oldest shaders of Skyrim.esm (form version 19 to 25, a DATA of 308 to 344 bytes) end before Flags. Their flags
// are DATA's first byte, the same bits as Flags' lowest: NoParticleShader is set in it on exactly the three that name no
// particle texture (0001C858, 0004C6CE, 0004D6B4). It is read into Flags and written back from there. A shader that
// holds Flags has other bits in that byte, which stay Unknown.
partial class EffectShaderBinaryCreateTranslation
{
    internal const int FlagsLocation = 0x180;

    public static partial void FillBinaryUnknownCustom(MutagenFrame frame, IEffectShaderInternal item)
    {
        if (frame.Complete) return;
        var endsBeforeFlags = frame.Remaining <= FlagsLocation;
        var value = frame.ReadUInt8();
        if (endsBeforeFlags)
        {
            item.Flags = (EffectShader.Flag)value;
        }
        else
        {
            item.Unknown = value;
        }
    }

    public static partial void FillBinaryFlagsCustom(MutagenFrame frame, IEffectShaderInternal item)
    {
        if (frame.Remaining < 4) return;
        item.Flags = (EffectShader.Flag)frame.ReadInt32();
    }
}

partial class EffectShaderBinaryWriteTranslation
{
    public static partial void WriteBinaryUnknownCustom(MutagenWriter writer, IEffectShaderGetter item)
    {
        // Setting Flags takes the break away, so DATA is then written with Flags in its own place
        writer.Write(item.DATADataTypeState.HasFlag(EffectShader.DATADataType.Break2) ? (byte)item.Flags : item.Unknown);
    }

    public static partial void WriteBinaryFlagsCustom(MutagenWriter writer, IEffectShaderGetter item)
    {
        writer.Write((int)item.Flags);
    }
}

partial class EffectShaderBinaryOverlay
{
    private bool EndsBeforeFlags => _DATALocation!.Value.Width <= EffectShaderBinaryCreateTranslation.FlagsLocation;

    public partial byte GetUnknownCustom()
    {
        return _DATALocation.HasValue && !EndsBeforeFlags ? _recordData.Span[_UnknownLocation] : default;
    }

    public partial EffectShader.Flag GetFlagsCustom()
    {
        if (!_DATALocation.HasValue || _DATALocation.Value.Width < 1) return default;
        if (EndsBeforeFlags) return (EffectShader.Flag)_recordData.Span[_UnknownLocation];
        return _DATALocation.Value.Width < EffectShaderBinaryCreateTranslation.FlagsLocation + 4
            ? default
            : (EffectShader.Flag)BinaryPrimitives.ReadInt32LittleEndian(_recordData.Slice(_FlagsLocation, 4));
    }
}