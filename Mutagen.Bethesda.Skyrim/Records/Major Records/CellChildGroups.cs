using System.Runtime.CompilerServices;

namespace Mutagen.Bethesda.Skyrim;

/// <summary>
/// Keeps which of a record's child groups were read with nothing in them: a cell's children group, its persistent
/// children group, its temporary children group; a dialog topic's children group (Kind.Children). Mutagen writes a
/// group only when it holds a record, so such a group, with its timestamp and the number at bytes 20-23 of its
/// header, would be left out when the record is written (Skyrim.esm: 17 cells and 93 topics; Dawnguard.esm: 6 and
/// 87; HearthFires.esm: 2 and 8). A group noted here is written again, empty, while it still holds nothing.<br/>
/// It doesn't take part in Equals, and a copy of the record (DeepCopy) doesn't take it over.
/// </summary>
internal static class EmptyChildGroups
{
    [Flags]
    internal enum Kind
    {
        None = 0,
        Children = 1,
        Persistent = 2,
        Temporary = 4,
    }

    private static readonly ConditionalWeakTable<object, object> Noted = new();

    internal static void Remember(object record, Kind kinds)
    {
        if (kinds == Kind.None)
        {
            Noted.Remove(record);
        }
        else
        {
            Noted.AddOrUpdate(record, kinds);
        }
    }

    internal static Kind Get(object record) => Noted.TryGetValue(record, out var kinds) ? (Kind)kinds : Kind.None;
}

/// <summary>
/// Keeps the order a cell's temporary children group was read in, when it isn't the one Mutagen writes (the
/// landscape, then the navmeshes, then the placed records): ccBGSSSE001-Fish.esm, ccBGSSSE025-AdvDSGS.esm and
/// ccQDRSSE001-SurvivalMode.esl hold cells with a navmesh after placed records.<br/>
/// The order is kept as runs: (what, how many), what being 0 the landscape, 1 navmeshes, 2 placed records. It is used
/// on write while the cell still holds as many of each; otherwise Mutagen's order is written. A copy of the cell
/// doesn't take it over.
/// </summary>
internal static class CellTemporaryOrder
{
    internal const byte Landscape = 0, Navmesh = 1, Placed = 2;

    private static readonly ConditionalWeakTable<object, (byte What, int Count)[]> Orders = new();

    /// <param name="kinds">What each record of the temporary group was, in read order</param>
    internal static void Remember(object cell, List<byte> kinds)
    {
        var runs = new List<(byte What, int Count)>();
        foreach (var kind in kinds)
        {
            if (runs.Count > 0 && runs[^1].What == kind) runs[^1] = (kind, runs[^1].Count + 1);
            else runs.Add((kind, 1));
        }
        // Mutagen's own order: each kind at most once, and rising
        var own = true;
        for (int i = 1; i < runs.Count; i++)
        {
            if (runs[i].What <= runs[i - 1].What) own = false;
        }
        if (own) Orders.Remove(cell);
        else Orders.AddOrUpdate(cell, runs.ToArray());
    }

    /// <summary>The runs to write in, if the cell still holds as many of each as it was read with</summary>
    internal static (byte What, int Count)[]? Get(object cell, bool hasLandscape, int navmeshes, int placed)
    {
        if (!Orders.TryGetValue(cell, out var runs)) return null;
        int l = 0, n = 0, p = 0;
        foreach (var run in runs)
        {
            if (run.What == Landscape) l += run.Count;
            else if (run.What == Navmesh) n += run.Count;
            else p += run.Count;
        }
        return l == (hasLandscape ? 1 : 0) && n == navmeshes && p == placed ? runs : null;
    }
}
