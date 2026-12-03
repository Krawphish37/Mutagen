using Mutagen.Bethesda.Plugins;

namespace Mutagen.Bethesda.Starfield;

public partial class MusicTrack
{
    public enum TypeEnum : uint
    {
        Palette = 0x23F678C3,
        SingleTrack = 0x6ED7E048,
        SilentTrack = 0xA1A9C4D5,
    }

    /// <summary>
    /// The game keeps five track groups and its loader (+BD9780) moves to the next at each null entry of SNAM without
    /// checking for the last, so Tracks must not hold more than four nulls
    /// </summary>
    public const int MaxTrackGroups = 5;

    /// <summary>Tracks split at its null entries: the game's track groups (one when Tracks has no null)</summary>
    public IReadOnlyList<IReadOnlyList<IFormLinkGetter<IMusicTrackGetter>>> TrackGroups => SplitGroups(Tracks);

    internal static IReadOnlyList<IReadOnlyList<IFormLinkGetter<IMusicTrackGetter>>> SplitGroups(IReadOnlyList<IFormLinkGetter<IMusicTrackGetter>>? tracks)
    {
        var ret = new List<IReadOnlyList<IFormLinkGetter<IMusicTrackGetter>>>();
        if (tracks == null) return ret;
        var cur = new List<IFormLinkGetter<IMusicTrackGetter>>();
        foreach (var track in tracks)
        {
            if (track.IsNull)
            {
                ret.Add(cur);
                cur = new List<IFormLinkGetter<IMusicTrackGetter>>();
            }
            else
            {
                cur.Add(track);
            }
        }
        ret.Add(cur);
        return ret;
    }
}

partial interface IMusicTrackGetter
{
    /// <summary>Tracks split at its null entries: the game's track groups (one when Tracks has no null)</summary>
    IReadOnlyList<IReadOnlyList<IFormLinkGetter<IMusicTrackGetter>>> TrackGroups { get; }
}

partial class MusicTrackBinaryOverlay
{
    public IReadOnlyList<IReadOnlyList<IFormLinkGetter<IMusicTrackGetter>>> TrackGroups => MusicTrack.SplitGroups(Tracks);
}
