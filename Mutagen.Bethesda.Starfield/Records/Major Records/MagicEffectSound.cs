using Mutagen.Bethesda.Plugins.Analysis;
using Mutagen.Bethesda.Plugins.Binary.Overlay;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;

namespace Mutagen.Bethesda.Starfield;

public partial class MagicEffectSound
{
    public enum SoundType
    {
        DrawSheathe = 0x00,
        Charge = 0x01,
        Ready = 0x02,
        Release = 0x03,
        CastLoop = 0x04,
        OnHit = 0x05,
    }

    /// <summary>The size of ESSH every plugin has, and the one written: a one-byte type and the sound</summary>
    public const int Length = 41;

    /// <summary>
    /// Where the sound starts in an ESSH of a size, as the game decides it (+4F7050): at 41 bytes the type is one byte
    /// and the sound follows it; at any other size the type is the low byte of four
    /// </summary>
    public static int SoundOffset(int length) => length == Length ? 1 : 4;
}

partial class MagicEffectSoundBinaryCreateTranslation
{
    public static partial void FillBinaryTypeParseCustom(MutagenFrame frame, IMagicEffectSound item)
    {
        var soundAt = frame.Position + MagicEffectSound.SoundOffset(checked((int)frame.Remaining));
        if (frame.Remaining < 1) return;
        if (ValuePositionRecorder.On) ValuePositionRecorder.Field(frame, nameof(item.Type));
        item.Type = (MagicEffectSound.SoundType)frame.ReadUInt8();
        if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
        frame.Position = Math.Min(soundAt, frame.FinalLocation);
    }
}

partial class MagicEffectSoundBinaryWriteTranslation
{
    public static partial void WriteBinaryTypeParseCustom(MutagenWriter writer, IMagicEffectSoundGetter item)
    {
        // Always the 41-byte form: one byte
        writer.Write((byte)item.Type);
    }
}

partial class MagicEffectSoundBinaryOverlay
{
    partial void CustomFactoryEnd(OverlayStream stream, int finalPos, int offset)
    {
        TypeParseEndingPos = Math.Min(MagicEffectSound.SoundOffset(_structData.Length), _structData.Length);
    }

    public MagicEffectSound.SoundType Type => _structData.Length >= 1 ? (MagicEffectSound.SoundType)_structData.Span[0] : default;
}
