using Mutagen.Bethesda.Plugins.Utility;

namespace Mutagen.Bethesda.Fallout3;

public static class DialogResponsesExt
{
    /// <summary>
    /// Gives the overridden lines of dialogue that have no PreviousInfo the line they stand behind in the load order, or 0 for the
    /// first one of its quest in the topic, as the GECK does. <br/>
    /// Without one, Fallout 3 and New Vegas put an overridden line behind all others of its quest in the topic, and as the first line
    /// that fits is spoken, another one may be heard.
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
            foreach (var line in topic.Responses)
            {
                if (Misses(line) && order.Previous(topic.FormKey, line.Quest.FormKey, line.FormKey) is { } previous)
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
