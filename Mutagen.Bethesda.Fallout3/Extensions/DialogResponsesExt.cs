using Mutagen.Bethesda.Plugins.Utility;

namespace Mutagen.Bethesda.Fallout3;

public static class DialogResponsesExt
{
    /// <summary>
    /// Gives the overridden lines of dialogue that have no PreviousInfo the line they stand behind in the load order, or 0 for the
    /// first one of its quest in the topic. <br/>
    /// Without one, Fallout 3 and New Vegas put an overridden line behind all others of its quest in the topic, and as the first line
    /// that fits is spoken, another one may be heard. <br/>
    /// It is for lines that a program copied into a new mod, not for a mod read from a file, where the end can be the place meant for
    /// such a line. Where a new line without a PreviousInfo stands in front of one, the lines of that quest in the topic are left as they
    /// are: their order in the mod is then the one in the game (topic 0C6E68:Fallout3.esm in BrokenSteel.esm).
    /// </summary>
    /// <param name="mod">Mod whose overridden lines to look at. Lines that have a PreviousInfo keep it</param>
    /// <param name="loadOrder">Mods in the order they are loaded in (ListedOrder). Only those in front of the mod count</param>
    /// <returns>How many lines were given one</returns>
    public static int SetMissingPreviousInfos(this IFallout3Mod mod, IEnumerable<IFallout3ModGetter> loadOrder)
    {
        bool Misses(DialogResponses line) =>
            line.FormKey.ModKey != mod.ModKey
            && line.PreviousInfo.FormKeyNullable == null
            && !line.IsDeleted;

        var topics = mod.DialogTopics.Where(x => x.Responses.Any(Misses)).Select(x => x.FormKey).ToHashSet();
        if (topics.Count == 0) return 0;

        var order = new DialogLineOrder(topics);
        foreach (var before in loadOrder.TakeWhile(x => x.ModKey != mod.ModKey))
        {
            foreach (var topic in before.DialogTopics)
            {
                foreach (var line in topic.Responses)
                {
                    order.Load(topic.FormKey, line.Quest.FormKey, line.FormKey, line.PreviousInfo.FormKeyNullable, line.IsDeleted);
                }
            }
        }

        var count = 0;
        foreach (var topic in mod.DialogTopics)
        {
            var ownOrder = DialogLineOrder.QuestsWithOwnOrder(
                mod.ModKey,
                topic.Responses
                    .Where(x => x.PreviousInfo.FormKeyNullable == null && !x.IsDeleted)
                    .Select(x => (x.Quest.FormKey, x.FormKey)));
            foreach (var line in topic.Responses)
            {
                if (Misses(line) && !ownOrder.Contains(line.Quest.FormKey) && order.Previous(topic.FormKey, line.Quest.FormKey, line.FormKey) is { } previous)
                {
                    line.PreviousInfo.SetTo(previous);
                    count++;
                }
                order.Load(topic.FormKey, line.Quest.FormKey, line.FormKey, line.PreviousInfo.FormKeyNullable, line.IsDeleted);
            }
        }
        return count;
    }
}
