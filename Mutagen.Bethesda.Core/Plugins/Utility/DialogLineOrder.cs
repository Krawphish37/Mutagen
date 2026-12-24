using Noggog;

namespace Mutagen.Bethesda.Plugins.Utility;

/// <summary>
/// The order of a topic's lines of dialogue, as Fallout 3 and New Vegas put it together while they load the plugins. Each quest has a
/// list of its own in the topic. A line goes behind the one its PNAM names, to the front when that is 0 or not in the list, and to the
/// end without a PNAM. An overridden line is taken out first.
/// </summary>
internal sealed class DialogLineOrder
{
    private readonly record struct Place(FormKey Topic, FormKey Quest);

    private readonly IReadOnlySet<FormKey> _topics;
    private readonly Dictionary<Place, List<FormKey>> _lists = new();
    private readonly Dictionary<FormKey, Place> _places = new();

    /// <param name="topics">The topics of interest. A line that a later plugin holds in another topic leaves them</param>
    public DialogLineOrder(IReadOnlySet<FormKey> topics)
    {
        _topics = topics;
    }

    /// <summary>The next line, in the order the plugins hold them</summary>
    /// <param name="previous">Its PNAM: null when it has none</param>
    public void Load(FormKey topic, FormKey quest, FormKey line, FormKey? previous, bool isDeleted)
    {
        if (_places.Remove(line, out var old)) _lists[old].Remove(line);
        if (isDeleted || !_topics.Contains(topic)) return;
        var place = new Place(topic, quest);
        var list = _lists.GetOrAdd(place);
        list.Insert(previous is { } p ? list.IndexOf(p) + 1 : list.Count, line);
        _places[line] = place;
    }

    /// <summary>
    /// The quests whose lines a plugin holds in an order of its own within a topic: a new line without a PNAM stands in front of an
    /// overridden one without a PNAM. Each of them goes to the end in turn, so the order in the file is the one in the game, and a PNAM by
    /// the master's order would turn it round: BrokenSteel.esm has two new lines in front of 0C6E72, 0C6E73 and 0C6E71:Fallout3.esm
    /// </summary>
    /// <param name="linesWithoutPrevious">The plugin's lines in the topic that have no PNAM, in the order it holds them</param>
    public static IReadOnlySet<FormKey> QuestsWithOwnOrder(ModKey plugin, IEnumerable<(FormKey Quest, FormKey Line)> linesWithoutPrevious)
    {
        var withNewLines = new HashSet<FormKey>();
        var ret = new HashSet<FormKey>();
        foreach (var (quest, line) in linesWithoutPrevious)
        {
            if (line.ModKey == plugin) withNewLines.Add(quest);
            else if (withNewLines.Contains(quest)) ret.Add(quest);
        }
        return ret;
    }

    /// <summary>
    /// The line in front of one that is loaded already: <see cref="FormKey.Null"/> for the first of its quest.
    /// Null when it has no place in that quest's list of that topic
    /// </summary>
    public FormKey? Previous(FormKey topic, FormKey quest, FormKey line)
    {
        if (!_places.TryGetValue(line, out var place) || place != new Place(topic, quest)) return null;
        var list = _lists[place];
        var index = list.IndexOf(line);
        return index == 0 ? FormKey.Null : list[index - 1];
    }
}
