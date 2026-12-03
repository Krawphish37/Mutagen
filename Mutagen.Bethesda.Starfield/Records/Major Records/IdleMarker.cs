using System.Buffers.Binary;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Binary.Overlay;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Mutagen.Bethesda.Starfield.Internals;
using Noggog;

namespace Mutagen.Bethesda.Starfield;

partial class IdleMarker
{
    [Flags]
    public enum MajorFlag
    {
        ChildCanUse = 0x2000_0000,
    }
    
    [Flags]
    public enum Flag
    {
        RunInSequence = 0x0001,
        DoOnce = 0x0004,
        // Likely: set by the Creation Kit on the idle list a package's "Use Specific Idles" turns on
        UseSpecificIdles = 0x0008,
        IgnoredBySandbox = 0x0010,
        IgnoreConditionsForSandbox = 0x0020,
    }
}

partial class IdleMarkerBinaryCreateTranslation
{
    public static partial ParseResult FillBinaryAnimationCountCustom(MutagenFrame frame, IIdleMarkerInternal item, PreviousParse lastParsed)
    {
        // Skip. Don't care
        frame.ReadSubrecord();
        return null;
    }

    public static ExtendedList<IFormLinkGetter<IIdleAnimationGetter>> ParseAnimations(IMutagenReadStream stream)
    {
        var at = ValuePositionRecorder.Here(stream);
        var subFrame = stream.ReadSubrecord();
        if (at >= 0) at += subFrame.HeaderLength;
        var ret = new ExtendedList<IFormLinkGetter<IIdleAnimationGetter>>();
        int pos = 0;
        while (pos < subFrame.Content.Length)
        {
            ret.Add(FormLinkBinaryTranslation.Instance.Factory<IIdleAnimationGetter>(stream.MetaData, subFrame.Content.Slice(pos)));
            // C60: the items of the list the caller began
            if (at >= 0) ValuePositionRecorder.ItemAt(ret.Count - 1, at + pos, 4);
            pos += 4;
        }
        return ret;
    }

    public static partial void FillBinaryAnimationsCustom(MutagenFrame frame, IIdleMarkerInternal item, PreviousParse lastParsed)
    {
        if (ValuePositionRecorder.On) ValuePositionRecorder.List(frame, nameof(item.Animations));
        item.Animations = ParseAnimations(frame);
        if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
    }
}

partial class IdleMarkerBinaryWriteTranslation
{
    public static partial void WriteBinaryAnimationCountCustom(MutagenWriter writer, IIdleMarkerGetter item)
    {
        if (item.Animations is not { } anims) return;
        using (HeaderExport.Subrecord(writer, RecordTypes.IDLC))
        {
            writer.Write(anims.Count);
        }
    }

    public static partial void WriteBinaryAnimationsCustom(MutagenWriter writer, IIdleMarkerGetter item)
    {
        if (item.Animations is not { } anims) return;
        using (HeaderExport.Subrecord(writer, RecordTypes.IDLA))
        {
            foreach (var anim in anims)
            {
                FormKeyBinaryTranslation.Instance.Write(writer, anim);
            }
        }
    }
}

partial class IdleMarkerBinaryOverlay
{
    public partial ParseResult AnimationCountCustomParse(OverlayStream stream, int offset, PreviousParse lastParsed)
    {
        // Skip. Don't care
        stream.ReadSubrecord();
        return null;
    }

    public IReadOnlyList<IFormLinkGetter<IIdleAnimationGetter>>? Animations { get; private set; }

    partial void AnimationsCustomParse(OverlayStream stream, int finalPos, int offset, RecordType type, PreviousParse lastParsed)
    {
        var subHeader = stream.ReadSubrecordHeader();
        Animations = BinaryOverlayList.FactoryByStartIndex<IFormLinkGetter<IIdleAnimationGetter>>(
            mem: stream.RemainingMemory.Slice(0, subHeader.ContentLength),
            package: _package,
            itemLength: 4,
            getter: (s, p) => FormLinkBinaryTranslation.Instance.OverlayFactory<IIdleAnimationGetter>(p, s));
    }
}