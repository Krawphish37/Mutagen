using Mutagen.Bethesda.Plugins.Utility;

namespace Mutagen.Bethesda.Oblivion;

public static class DialogItemExt
{
    /// <summary>
    /// Gives the overridden lines of dialogue that have no PreviousItem the line they stand behind in the load order, or 0 for the
    /// first one of its quest in the topic. <br/>
    /// Fallout 3 and New Vegas put an overridden line without one behind all others of its quest in the topic. What Oblivion does isn't
    /// known, but each line of its official add-ons has one. <br/>
    /// It is for lines that a program copied into a new mod, not for a mod read from a file, where the end can be the place meant for
    /// such a line. Where a new line without a PreviousItem stands in front of one, the lines of that quest in the topic are left as they
    /// are: their order in the mod is then taken as meant, as it is in Fallout 3 (topic 0C6E68:Fallout3.esm in BrokenSteel.esm).
    /// </summary>
    /// <param name="mod">Mod whose overridden lines to look at. Lines that have a PreviousItem keep it</param>
    /// <param name="loadOrder">Mods in the order they are loaded in (ListedOrder). Only those in front of the mod count</param>
    /// <returns>How many lines were given one</returns>
    public static int SetMissingPreviousItems(this IOblivionMod mod, IEnumerable<IOblivionModGetter> loadOrder)
    {
        bool Misses(DialogItem line) =>
            line.FormKey.ModKey != mod.ModKey
            && line.PreviousItem.FormKeyNullable == null
            && !line.IsDeleted;

        var topics = mod.DialogTopics.Where(x => x.Items.Any(Misses)).Select(x => x.FormKey).ToHashSet();
        if (topics.Count == 0) return 0;

        var order = new DialogLineOrder(topics);
        foreach (var before in loadOrder.TakeWhile(x => x.ModKey != mod.ModKey))
        {
            foreach (var topic in before.DialogTopics)
            {
                foreach (var line in topic.Items)
                {
                    order.Load(topic.FormKey, line.Quest.FormKey, line.FormKey, line.PreviousItem.FormKeyNullable, line.IsDeleted);
                }
            }
        }

        var count = 0;
        foreach (var topic in mod.DialogTopics)
        {
            var ownOrder = DialogLineOrder.QuestsWithOwnOrder(
                mod.ModKey,
                topic.Items
                    .Where(x => x.PreviousItem.FormKeyNullable == null && !x.IsDeleted)
                    .Select(x => (x.Quest.FormKey, x.FormKey)));
            foreach (var line in topic.Items)
            {
                if (Misses(line) && !ownOrder.Contains(line.Quest.FormKey) && order.Previous(topic.FormKey, line.Quest.FormKey, line.FormKey) is { } previous)
                {
                    line.PreviousItem.SetTo(previous);
                    count++;
                }
                order.Load(topic.FormKey, line.Quest.FormKey, line.FormKey, line.PreviousItem.FormKeyNullable, line.IsDeleted);
            }
        }
        return count;
    }
}
