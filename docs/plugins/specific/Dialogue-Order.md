# Order of Dialogue Lines

Fallout 3 and New Vegas try the lines of a topic in order, and the first one whose conditions fit is spoken.  So the place of a line matters.

A line (`DialogResponses`) says where it belongs with a link to the line in front of it: `PreviousInfo` (`PNAM`).  Oblivion's lines (`DialogItem`) have the same link, `PreviousItem`.  Each quest has a list of its own within a topic.

| The link | Place of the line when the game loads it |
| --- | --- |
| names a line | right behind that line |
| is set, but null (`FormKey.Null`) | first |
| isn't there (`FormKeyNullable` is `null`) | last |

This goes for overrides as well.  The game takes the line out of its topic, and puts it back by the link that the override has.  None of the lines in `Fallout3.esm`, `FalloutNV.esm` and `Oblivion.esm` has a link: their order in the file is the order in the game.  An override is a plain copy, so it has none either, and the overridden line goes to the end of its quest's lines.

## Keeping the Place of Overridden Lines

Nearly all overridden lines in the games' official add-ons have the link, and most of them name the line that stood in front.  `SetMissingPreviousInfos` gives it to the lines that your program copied into a mod:

=== "Fallout 3 and New Vegas"
    ```cs
    ILoadOrder<IModListing<IFallout3ModGetter>> loadOrder = ...;
    IFallout3Mod outgoingMod = ...;

    // After all overrides have been made, and before the mod is written
    outgoingMod.SetMissingPreviousInfos(loadOrder.ListedOrder.Resolve());
    ```
=== "Oblivion"
    ```cs
    ILoadOrder<IModListing<IOblivionModGetter>> loadOrder = ...;
    IOblivionMod outgoingMod = ...;

    // After all overrides have been made, and before the mod is written
    outgoingMod.SetMissingPreviousItems(loadOrder.ListedOrder.Resolve());
    ```

It puts together the order that the mods in front of the outgoing one give the lines, so it needs them in `ListedOrder`, not in `PriorityOrder`.  Lines that have a link keep it.  New lines of the mod are left alone: one without a link goes to the end, as the game has it.

If a new line without a link stands in front of an overridden one without a link, the helper leaves that quest's lines in the topic as they are.  Each of them goes to the end in turn, so the game has them in the order of your mod: the new line comes first, and links would put it last.  Put new lines behind the overridden ones, or give them a link, if the overridden lines are to keep their place.

!!! warning "Not for a mod read from a file"
    In a mod that was made in the editor, the end can be the place that is meant for a line without a link.  Five of the 91 lines that `BrokenSteel.esm` overrides have none, in two topics (`0000C8` and `0C6E68` of `Fallout3.esm`) where new lines stand among them or in front of them.  The helper leaves these two topics alone, but it can't tell for a line that has no new one in front of it.

How Oblivion places an overridden line without a link isn't known, but each line of its official add-ons has one.

Fallout 4 doesn't need this.  An overridden line without a link keeps its place there.
