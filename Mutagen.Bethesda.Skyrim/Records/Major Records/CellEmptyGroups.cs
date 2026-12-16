using System.Runtime.CompilerServices;

namespace Mutagen.Bethesda.Skyrim;

/// <summary>
/// Keeps which of a cell's groups were read with nothing in them: the children group itself, the persistent
/// children group, the temporary children group. Mutagen writes a group only when it holds a record, so such a
/// group, with its timestamp and the number at bytes 20-23 of its header, would be left out when the cell is
/// written (Skyrim.esm: 17 cells; Dawnguard.esm: 6; HearthFires.esm: 2, for example WhiterunBanneredMare's empty
/// temporary group). A group noted here is written again, empty, while it still holds nothing.<br/>
/// It doesn't take part in Equals, and a copy of the cell (DeepCopy) doesn't take it over.
/// </summary>
internal static class CellEmptyGroups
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

    internal static void Remember(object cell, Kind kinds)
    {
        if (kinds == Kind.None)
        {
            Noted.Remove(cell);
        }
        else
        {
            Noted.AddOrUpdate(cell, kinds);
        }
    }

    internal static Kind Get(object cell) => Noted.TryGetValue(cell, out var kinds) ? (Kind)kinds : Kind.None;
}
