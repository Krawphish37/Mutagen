# Winning Override Iteration
It is very common task to retrieve the "winning override" version of each record on a Load Order.  Winning Overrides are the versions of each record as they exist in the mod with the highest priority, and will thus be what's used by the game when running.

There are extension methods to streamline these operations.

!!! info "How To Override a Record"
    This page outlines how to see the winning overrides in an existing load order.  If you then want to modify them further with your own override, this topic is covered more in depth [here](../plugins/Create,-Duplicate,-and-Override.md#getoraddasoverride).

    [:octicons-arrow-right-24: Overriding Records](../plugins/Create,-Duplicate,-and-Override.md#getoraddasoverride)


## Winning Overrides
=== "By Load Order"
    ``` { .cs hl_lines=3 }
    LoadOrder<ModListing<ISkyrimModGetter>> loadOrder = ...;

    foreach (var npc in loadOrder.PriorityOrder.Npc().WinningOverrides())
    {
       Console.WriteLine($"Processed {npc.EditorID}");
    }
    ```

=== "Arbitrary Mods"
    ``` { .cs hl_lines=3 }
    IEnumerable<IModGetter> mods = ...;

    foreach (var npc in mods.WinningOverrides<INpcGetter>())
    {
       Console.WriteLine($"Processed {npc.EditorID}");
    }
    ```


## Winning Context Overrides
You can also iterate over Mod Context objects, which give more information and have more features that just looping the raw records.

[:octicons-arrow-right-24: Mod Contexts](../linkcache/ModContexts.md)

[:octicons-arrow-right-24: Link Caches](../linkcache/index.md)

=== "By Load Order"
    ``` { .cs hl_lines=4 }
    LoadOrder<ModListing<ISkyrimModGetter>> loadOrder = ...;
    ILinkCache linkCache = ...;

    foreach (var context in loadOrder.PriorityOrder.PlacedObjects().WinningContextOverrides(linkCache))
    {
       Console.WriteLine($"Processed {context.Record.EditorID}");
    }
    ```

=== "Arbitrary Mods"
    ``` { .cs hl_lines=4 }
    IEnumerable<ISkyrimModGetter> mods = ...;
    ILinkCache linkCache = ...;

    foreach (var context in mods.WinningOverrideContexts<ISkyrimMod, ISkyrimModGetter, IPlacedObject, IPlacedObjectGetter>(linkCache))
    {
       Console.WriteLine($"Processed {context.Record.EditorID}");
    }
    ```

## Partial Forms
A record can carry the Partial Form flag (`0x4000` in its header; `IsPartialForm()` tells). It holds only some of its fields, and stands for a record of an earlier plugin, so that placed objects or dialogue lines can sit below it. In Fallout 4 and Starfield cells, dialog topics, quests, worldspaces and locations can be partial forms, in Skyrim cells.

When such a record is the winning override, it is **not** what the game uses. By the code of Fallout 4 and Starfield:

| Record | What the game takes from a partial form |
|---|---|
| Cell, DialogTopic, Quest | Nothing. The version before it stays as it is. But an outdoor cell in a master file must keep its `Grid` (XCLC): Fallout 4 finds the cell by it, and without it the objects below are never loaded |
| Worldspace | `ObjectBoundsMin` and `ObjectBoundsMax`, and only where they make the area larger |
| Location | Every field it holds. The entries of its lists of special references and unique NPCs are added to those the game has already |

So to see or change such a cell, topic, quest or worldspace, take the last version of it that isn't a partial form:

``` cs
var cell = cellLink.ResolveAll(linkCache)
    .First(c => !c.IsPartialForm());
```

`MergeOnto` lays the fields that a partial form holds over an earlier version. What it gives shows what the files say. It isn't the record the game has, and **shouldn't be written to a plugin**: the Creation Kit writes zeros into partial cells, so an interior cell merged this way stops being one.
