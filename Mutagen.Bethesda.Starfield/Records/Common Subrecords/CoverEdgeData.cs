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
    /// <summary>First word, bits 17 to 20: the sideways offset of the cover edge from the navmesh edge at the left end,
    /// in steps of 0.1 (measured by the Creation Kit's cover generator; no label of its own)</summary>
    public float EdgeOffsetLeft => ((First >> 17) & 0xF) * 0.1f;
    /// <summary>First word, bits 21 to 24: the same at the right end</summary>
    public float EdgeOffsetRight => ((First >> 21) & 0xF) * 0.1f;
    public bool FirstInGroup => (First & 0x8000_0000) != 0;
    /// <summary>Second word, bits 0 to 3: how far the cover reaches past its left end, in steps of 0.25 (drawn by the
    /// Creation Kit's "Show Edge Extents"; the game uses the smaller of each side's edge and navmesh extent)</summary>
    public float EdgeExtentLeft => (Second & 0xF) * 0.25f;
    /// <summary>Second word, bits 4 to 7: the same past the right end</summary>
    public float EdgeExtentRight => ((Second >> 4) & 0xF) * 0.25f;
    /// <summary>Second word, bit 8: the left end may be extended by the game setting fCombatCoverExtendEdgeDistance.
    /// The Creation Kit sets it only on narrow cover (width 1.0 or less), at an end that is not continuous, when the
    /// other end has a line-of-sight distance and its ray tests past the end hit (CK +12F2970); the game widens the
    /// cover's span by the setting (+1B876B0) (roundtrip/overnight/uk-n)</summary>
    public bool ExtendEdgeLeft => (Second & 0x100) != 0;
    /// <summary>Second word, bit 9: the same at the right end</summary>
    public bool ExtendEdgeRight => (Second & 0x200) != 0;
    /// <summary>Second word, bits 10 to 12: the navmesh's reach past the left end, in steps of 0.25 (drawn by the
    /// Creation Kit's "Show NavMesh Extents")</summary>
    public float NavMeshExtentLeft => ((Second >> 10) & 0x7) * 0.25f;
    /// <summary>Second word, bits 13 to 15: the same past the right end</summary>
    public float NavMeshExtentRight => ((Second >> 13) & 0x7) * 0.25f;
}

public static class CoverEdgeDataMixIn
{
    public static CoverEdgeData GetEdgeData(this INavmeshCoverGetter cover) => new(cover.Data);

    public static CoverEdgeData GetEdgeData(this INavigationMeshObstacleCoverSegmentGetter segment) => new(segment.Data);
}
