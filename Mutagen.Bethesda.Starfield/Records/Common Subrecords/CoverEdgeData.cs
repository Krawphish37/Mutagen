namespace Mutagen.Bethesda.Starfield;

/// <summary>
/// A read-only view of the engine's packed cover edge data: the UInt64 kept as
/// <see cref="INavmeshCoverGetter.Data"/> and <see cref="INavigationMeshObstacleCoverSegmentGetter.Data"/>.
/// The stored value is not changed; bits without a known name are only reachable through <see cref="Raw"/>.
/// </summary>
public readonly struct CoverEdgeData
{
    public ulong Raw { get; }

    public CoverEdgeData(ulong raw)
    {
        Raw = raw;
    }

    private uint First => (uint)Raw;
    private uint Second => (uint)(Raw >> 32);

    /// <summary>First word, bits 0 to 6, in steps of 0.05</summary>
    public float Height => (First & 0x7F) * 0.05f;
    public bool ContinuousLeft => (First & 0x80) != 0;
    public bool ContinuousRight => (First & 0x100) != 0;
    public bool ConnectedLeft => (First & 0x200) != 0;
    public bool ConnectedRight => (First & 0x400) != 0;
    /// <summary>First word, bits 11 to 13, in steps of 0.1</summary>
    public float LineOfSightDistanceLeft => ((First >> 11) & 0x7) * 0.1f;
    /// <summary>First word, bits 14 to 16, in steps of 0.1</summary>
    public float LineOfSightDistanceRight => ((First >> 14) & 0x7) * 0.1f;
    // First word, bits 17 to 20 and 21 to 24: a sideways shift of the left and of the right end (steps of 0.1), not named
    public bool FirstInGroup => (First & 0x8000_0000) != 0;
    // Second word, bits 0 to 3 and 4 to 7: how far the cover reaches past the left and the right end (steps of 0.25),
    // not named; bits 10 to 12 and 13 to 15: a second pair of the same (the game uses the smaller of each side's two)
    /// <summary>Second word, bit 8: the cover may reach past its left end (name proposed, from the game's cover code)</summary>
    public bool CanExtendLeft => (Second & 0x100) != 0;
    /// <summary>Second word, bit 9: the cover may reach past its right end (name proposed, from the game's cover code)</summary>
    public bool CanExtendRight => (Second & 0x200) != 0;
}

public static class CoverEdgeDataMixIn
{
    public static CoverEdgeData GetEdgeData(this INavmeshCoverGetter cover) => new(cover.Data);

    public static CoverEdgeData GetEdgeData(this INavigationMeshObstacleCoverSegmentGetter segment) => new(segment.Data);
}
