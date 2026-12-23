using Mutagen.Bethesda.Fallout3.Internals;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Binary.Overlay;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Mutagen.Bethesda.Plugins.Internals;
using Mutagen.Bethesda.Translations.Binary;
using Noggog;

namespace Mutagen.Bethesda.Fallout3;

public partial class PackageIdles
{
    [Flags]
    public enum Flag : byte
    {
        RunInSequence = 0x01,
        DoOnce = 0x04,
    }
}

partial class PackageIdlesBinaryCreateTranslation
{
    public static partial void FillBinaryAnimationCountCustom(MutagenFrame frame, IPackageIdles item, PreviousParse lastParsed)
    {
        // Kept to be read; what is written comes from the list, see below
        if (ValuePositionRecorder.On) ValuePositionRecorder.Field(frame, "AnimationCount");
        var subHeader = frame.ReadSubrecordHeader(RecordTypes.IDLC);
        item.AnimationCount = ByteArrayBinaryTranslation<MutagenFrame, MutagenWriter>.Instance.Parse(
            reader: frame.SpawnWithLength(subHeader.ContentLength));
        if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
    }

    public static partial void FillBinaryAnimationsCustom(MutagenFrame frame, IPackageIdles item, PreviousParse lastParsed)
    {
        var subFrame = frame.ReadSubrecord();
        item.Animations.Clear();
        int pos = 0;
        while (pos < subFrame.Content.Length)
        {
            item.Animations.Add(
                FormLinkBinaryTranslation.Instance.Factory<IIdleAnimationGetter>(frame.MetaData, subFrame.Content.Slice(pos)));
            pos += 4;
        }
    }
}

partial class PackageIdlesBinaryWriteTranslation
{
    public static partial void WriteBinaryAnimationCountCustom(MutagenWriter writer, IPackageIdlesGetter item)
    {
        // The game reads the idles only when there are as many as this says, so it is the list's own count, also 0 for a
        // list that was emptied (003FCF:Fallout3.esm holds 8). Without idles it is written only where it was
        var count = item.Animations.Count;
        if (count == 0 && item.AnimationCount == null) return;
        if (count > byte.MaxValue)
        {
            throw new ArgumentException(
                $"A package has room for {byte.MaxValue} idle animations, and {nameof(IPackageIdlesGetter.Animations)} holds {count}.");
        }
        using (HeaderExport.Subrecord(writer, RecordTypes.IDLC))
        {
            writer.Write((byte)count);
            // As in an idle marker: 4 bytes on the 22 of Fallout 3 and 2 of New Vegas below form version 14, 1 on all others
            if (writer.MetaData.FormVersion < 14)
            {
                writer.WriteZeros(3);
            }
        }
    }

    public static partial void WriteBinaryAnimationsCustom(MutagenWriter writer, IPackageIdlesGetter item)
    {
        var anims = item.Animations;
        if (anims.Count == 0) return;
        using (HeaderExport.Subrecord(writer, RecordTypes.IDLA))
        {
            foreach (var anim in anims)
            {
                FormKeyBinaryTranslation.Instance.Write(writer, anim);
            }
        }
    }
}

partial class PackageIdlesBinaryOverlay
{
    public IReadOnlyList<IFormLinkGetter<IIdleAnimationGetter>> Animations { get; private set; } = [];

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
