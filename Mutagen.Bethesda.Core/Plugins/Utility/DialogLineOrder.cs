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
