using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Binary.Overlay;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Mutagen.Bethesda.Starfield.Internals;
using Noggog;

namespace Mutagen.Bethesda.Starfield;

partial class FootstepSetBinaryCreateTranslation
{
    public static partial ParseResult FillBinaryCountCustom(MutagenFrame frame, IFootstepSetInternal item, PreviousParse lastParsed)
    {
        var countsAt = ValuePositionRecorder.Here(frame);
        if (countsAt >= 0) countsAt += frame.MetaData.Constants.SubConstants.HeaderLength;
        var counts = GetListCounts(frame, frame.Length, out var dataEnd);

        IFormLinkGetter<IFootstepGetter>[] ReadIn(int count, string name, int countIndex)
        {
            // C60: each list with its count in XCNT (countIndex) and its items in DATA
            if (ValuePositionRecorder.On)
            {
                ValuePositionRecorder.List(frame, name);
                if (countsAt >= 0) ValuePositionRecorder.CountAt(countsAt + 4 * countIndex, 4);
            }
            // The list's last footstep comes first in the file (see below)
            var ret = new IFormLinkGetter<IFootstepGetter>[count];
            for (int i = count - 1; i >= 0; i--)
            {
                var at = ValuePositionRecorder.Here(frame);
                ret[i] = new FormLink<IFootstepGetter>(FormKeyBinaryTranslation.Instance.Parse(frame));
                ValuePositionRecorder.ItemValue(frame, i, at);
            }
            if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
            return ret;
        }

        // XCNT counts are Walking ... Swimming. DATA is the whole array of footsteps (Walking's, then Running's ...
        // Swimming's) stored backwards: the game's loader (+BD0370) fills its array from the end while it walks the
        // counts from Walking to Swimming. So the lists come the other way round, and each list's items too.
        item.SwimFootsteps.SetTo(ReadIn(counts[4], nameof(item.SwimFootsteps), 4));
        item.SneakFootsteps.SetTo(ReadIn(counts[3], nameof(item.SneakFootsteps), 3));
        item.SprintFootsteps.SetTo(ReadIn(counts[2], nameof(item.SprintFootsteps), 2));
        item.RunFootsteps.SetTo(ReadIn(counts[1], nameof(item.RunFootsteps), 1));
        item.WalkFootsteps.SetTo(ReadIn(counts[0], nameof(item.WalkFootsteps), 0));
        frame.Position = dataEnd;

        return null;
    }

    public static int[] GetListCounts(IMutagenReadStream frame)
    {
        return GetListCounts(frame, frame.Length, out _);
    }

    internal static int[] GetListCounts(IMutagenReadStream frame, long finalPos, out long dataEnd)
    {
        var subFrame = frame.ReadSubrecordHeader(RecordTypes.XCNT);
        if (subFrame.ContentLength != 20)
        {
            throw new ArgumentException($"XCNT record had unexpected length {subFrame.ContentLength} != 20");
        }

        int[] ret = new int[5];
        for (int i = 0; i < ret.Length; i++)
        {
            ret[i] = checked((int)frame.ReadUInt32());
        }

        var formIDCount = ret.Sum();

        var dataHeader = frame.ReadSubrecordHeader(RecordTypes.DATA);
        var expectedLen = formIDCount * 4;
        if (dataHeader.ContentLength < expectedLen)
        {
            throw new ArgumentException($"DATA record had unexpected length that did not match previous counts {dataHeader.ContentLength} != {expectedLen}");
        }
        dataEnd = frame.Position + dataHeader.ContentLength;
        if (dataEnd > finalPos)
        {
            throw new ArgumentException($"DATA record had unexpected length that ran past the end of its record {dataEnd} > {finalPos}");
        }
        return ret;
    }
}

partial class FootstepSetBinaryWriteTranslation
{
    public static partial void WriteBinaryCountCustom(MutagenWriter writer, IFootstepSetGetter item)
    {
        var walkFootsteps = item.WalkFootsteps;
        var runFootsteps = item.RunFootsteps;
        var sprint = item.SprintFootsteps;
        var sneak = item.SneakFootsteps;
        var swim = item.SwimFootsteps;

        using (HeaderExport.Subrecord(writer, RecordTypes.XCNT))
        {
            writer.Write(walkFootsteps.Count);
            writer.Write(runFootsteps.Count);
            writer.Write(sprint.Count);
            writer.Write(sneak.Count);
            writer.Write(swim.Count);
        }

        void WriteListOfFormKeys(IReadOnlyList<IFormLinkGetter<IFootstepGetter>> formKeys)
        {
            for (int i = formKeys.Count - 1; i >= 0; i--)
            {
                FormLinkBinaryTranslation.Instance.Write(writer, formKeys[i]);
            }
        }

        using (HeaderExport.Subrecord(writer, RecordTypes.DATA))
        {
            // DATA order: Swimming, Sneaking, Sprinting, Running, Walking (the reverse of XCNT), each list's last
            // footstep first: the whole array backwards
            WriteListOfFormKeys(swim);
            WriteListOfFormKeys(sneak);
            WriteListOfFormKeys(sprint);
            WriteListOfFormKeys(runFootsteps);
            WriteListOfFormKeys(walkFootsteps);
        }
    }
}

partial class FootstepSetBinaryOverlay
{
    public IReadOnlyList<IFormLinkGetter<IFootstepGetter>> WalkFootsteps { get; private set; } = Array.Empty<IFormLinkGetter<IFootstepGetter>>();

    public IReadOnlyList<IFormLinkGetter<IFootstepGetter>> RunFootsteps { get; private set; } = Array.Empty<IFormLinkGetter<IFootstepGetter>>();

    public IReadOnlyList<IFormLinkGetter<IFootstepGetter>> SprintFootsteps { get; private set; } = Array.Empty<IFormLinkGetter<IFootstepGetter>>();

    public IReadOnlyList<IFormLinkGetter<IFootstepGetter>> SneakFootsteps { get; private set; } = Array.Empty<IFormLinkGetter<IFootstepGetter>>();

    public IReadOnlyList<IFormLinkGetter<IFootstepGetter>> SwimFootsteps { get; private set; } = Array.Empty<IFormLinkGetter<IFootstepGetter>>();

    public partial ParseResult CountCustomParse(OverlayStream stream, int offset, PreviousParse lastParsed)
    {
        int[] counts = FootstepSetBinaryCreateTranslation.GetListCounts(stream, offset + _recordData.Length, out var dataEnd);

        IReadOnlyList<IFormLinkGetter<IFootstepGetter>> Get(int index)
        {
            var ret = BinaryOverlayList.FactoryByCount<IFormLinkGetter<IFootstepGetter>>(
                _recordData.Slice(stream.Position - offset, 4 * counts[index]),
                _package,
                itemLength: 4,
                count: checked((uint)counts[index]),
                getter: (s, p) => FormLinkBinaryTranslation.Instance.OverlayFactory<IFootstepGetter>(p, s));
            stream.Position += 4 * counts[index];
            // Each list's last footstep comes first in the file
            return new ReversedList<IFormLinkGetter<IFootstepGetter>>(ret);
        }

        SwimFootsteps = Get(4);
        SneakFootsteps = Get(3);
        SprintFootsteps = Get(2);
        RunFootsteps = Get(1);
        WalkFootsteps = Get(0);
        stream.Position = checked((int)dataEnd);

        return null;
    }
}
/// <summary>A list read from its end: the footstep lists are stored backwards</summary>
internal sealed class ReversedList<T> : IReadOnlyList<T>
{
    private readonly IReadOnlyList<T> _inner;

    public ReversedList(IReadOnlyList<T> inner)
    {
        _inner = inner;
    }

    public int Count => _inner.Count;

    public T this[int index] => _inner[_inner.Count - 1 - index];

    public IEnumerator<T> GetEnumerator()
    {
        for (int i = _inner.Count - 1; i >= 0; i--)
        {
            yield return _inner[i];
        }
    }

    System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
}
