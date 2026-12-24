using Mutagen.Bethesda.Oblivion.Internals;
using Mutagen.Bethesda.Plugins.Binary.Headers;
using Mutagen.Bethesda.Plugins.Binary.Overlay;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;

namespace Mutagen.Bethesda.Oblivion;

public partial class IdleAnimation
{
    public enum AnimationGroupSectionEnum
    {
        LowerBody = 0,
        LeftArm = 1,
        LeftHand = 2,
        RightArm = 3,
        SpecialIdle = 4,
        WholeBody = 5,
        UpperBody = 6,
    }
}

partial class IdleAnimationBinaryCreateTranslation
{
    private const byte SectionMask = 0x7F;
    private const byte NoFileRequiredFlag = 0x80;

    public static IdleAnimation.AnimationGroupSectionEnum Section(byte b) => (IdleAnimation.AnimationGroupSectionEnum)(b & SectionMask);

    public static bool NoFileRequired(byte b) => (b & NoFileRequiredFlag) != 0;

    public static byte Get(IdleAnimation.AnimationGroupSectionEnum section, bool noFileRequired) =>
        (byte)((byte)section | (noFileRequired ? NoFileRequiredFlag : 0));

    public static partial void FillBinaryAnimationGroupSectionCustom(MutagenFrame frame, IIdleAnimationInternal item, PreviousParse lastParsed)
    {
        frame.ReadSubrecordHeader(RecordTypes.ANAM);
        var at = ValuePositionRecorder.Here(frame);
        var b = frame.ReadUInt8();
        if (at >= 0)
        {
            ValuePositionRecorder.At("AnimationGroupSection", at, 1, SectionMask);
            ValuePositionRecorder.At("NoFileRequired", at, 1, NoFileRequiredFlag);
        }
        item.AnimationGroupSection = Section(b);
        item.NoFileRequired = NoFileRequired(b);
    }
}

partial class IdleAnimationBinaryWriteTranslation
{
    public static partial void WriteBinaryAnimationGroupSectionCustom(MutagenWriter writer, IIdleAnimationGetter item)
    {
        // The bit alone is written with section 0
        if (item.AnimationGroupSection == null && !item.NoFileRequired) return;
        using (HeaderExport.Subrecord(writer, RecordTypes.ANAM))
        {
            writer.Write(IdleAnimationBinaryCreateTranslation.Get(item.AnimationGroupSection ?? default, item.NoFileRequired));
        }
    }
}

partial class IdleAnimationBinaryOverlay
{
    private int? _animationGroupSectionLocation;

    partial void AnimationGroupSectionCustomParse(OverlayStream stream, int finalPos, int offset)
    {
        _animationGroupSectionLocation = stream.Position - offset;
    }

    private byte? Anam => _animationGroupSectionLocation is { } loc
        ? _package.MetaData.Constants.Subrecord(_recordData.Slice(loc)).Content[0]
        : null;

    public partial IdleAnimation.AnimationGroupSectionEnum? GetAnimationGroupSectionCustom() => Anam is { } b ? IdleAnimationBinaryCreateTranslation.Section(b) : null;

    public bool NoFileRequired => Anam is { } b && IdleAnimationBinaryCreateTranslation.NoFileRequired(b);
}
