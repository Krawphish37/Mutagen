# Placed Objects

Cells contain "placed" records like objects, NPCs, traps, and other things that exist at a specific position in the game world. These records live inside a Cell's `Persistent` or `Temporary` lists and are one of the most commonly interacted with record types when writing patchers.

## The IPlaced Umbrella Interface

`IPlaced` is an **umbrella interface** that covers all the different types of things that can be placed inside a cell. A single cell can contain a mix of placed NPCs, placed objects, placed traps, and more all stored together in the same list typed as `IPlaced`.

The reason `IPlaced` is an interface rather than a base class is because the concrete types have very different record structures and inheritance hierarchies. A `PlacedNpc` and a `PlacedArrow` share some common placement data (position, enable parent, scripts, etc.), but are otherwise very different records. The interface unifies them under one type so cells can store them in a single collection.

### Concrete Types

The concrete types that implement `IPlaced` vary slightly by game, but in Skyrim for example:

| Type | Record Type | Description |
| --- | --- | --- |
| `PlacedObject` | REFR | A placed static, container, door, activator, etc. |
| `PlacedNpc` | ACHR | A placed NPC |
| `PlacedArrow` | PARW | A placed arrow projectile |
| `PlacedBarrier` | PBAR | A placed barrier |
| `PlacedBeam` | PBEA | A placed beam |
| `PlacedCone` | PCON | A placed cone projectile |
| `PlacedFlame` | PFLA | A placed flame projectile |
| `PlacedHazard` | PHZD | A placed hazard |
| `PlacedMissile` | PMIS | A placed missile |
| `PlacedTrap` | PGRE | A placed trap |

The trap-related types (`PlacedArrow`, `PlacedBarrier`, `PlacedBeam`, etc.) all inherit from a shared abstract class `APlacedTrap`.

### Sub-Interfaces

`IPlaced` also breaks down into two sub-interfaces that group the types differently:

- **`IPlacedSimple`** - `PlacedNpc`, `PlacedObject`
- **`IPlacedThing`** - `PlacedObject`, `APlacedTrap` (and its subclasses)

These can be useful if you only care about a subset of placed types.

## Switch Statements

Similar to [Abstract Subclassing](../Abstract-Subclassing.md), a cell's placed records are stored as the umbrella `IPlaced` type, so you'll use switch statements to handle specific kinds:

```cs
ICellGetter cell = ...;

foreach (IPlacedGetter placed in cell.Temporary)
{
    switch (placed)
    {
        case IPlacedObjectGetter placedObj:
            Console.WriteLine($"Object: {placedObj.FormKey} -> {placedObj.Base}");
            break;
        case IPlacedNpcGetter placedNpc:
            Console.WriteLine($"NPC: {placedNpc.FormKey} -> {placedNpc.Base}");
            break;
        case IAPlacedTrapGetter placedTrap:
            Console.WriteLine($"Trap: {placedTrap.FormKey}");
            break;
    }
}
```

## Filtering With LINQ

Since `Persistent` and `Temporary` are typed as `IReadOnlyList<IPlacedGetter>`, you can use LINQ's `.OfType<T>()` to iterate only a specific kind of placed record:

=== "Placed Objects Only"
    ```cs
    ICellGetter cell = ...;

    foreach (var placedObj in cell.Temporary
        .OfType<IPlacedObjectGetter>())
    {
        Console.WriteLine($"Object: {placedObj.Base}");
    }
    ```
=== "Placed NPCs Only"
    ```cs
    ICellGetter cell = ...;

    foreach (var placedNpc in cell.Persistent
        .OfType<IPlacedNpcGetter>())
    {
        Console.WriteLine($"NPC: {placedNpc.Base}");
    }
    ```
=== "All Traps"
    ```cs
    ICellGetter cell = ...;

    foreach (var trap in cell.Temporary
        .OfType<IAPlacedTrapGetter>())
    {
        Console.WriteLine($"Trap: {trap.FormKey}");
    }
    ```

## Winning Overrides

You can iterate winning placed records across an entire load order using the typed accessors:

```cs
ILoadOrder<ISkyrimMod, ISkyrimModGetter> loadOrder = ...;
ILinkCache linkCache = ...;

foreach (var placedContext in loadOrder.PriorityOrder.PlacedObject().WinningContextOverrides(linkCache))
{
    Console.WriteLine($"Placed Object: {placedContext.Record.FormKey}");
}
```

This works for `PlacedObject()`, `PlacedNpc()`, and all other placed types individually.

## Nesting and Mod Contexts

Placed records are **deeply nested** inside cells, which makes them prime candidates for [Mod Contexts](../../linkcache/ModContexts.md).

The full nesting hierarchy looks like:

```
Mod
└── Cells / Worldspaces
    └── Block
        └── SubBlock
            └── Cell
                ├── Persistent  (list of IPlaced)
                └── Temporary   (list of IPlaced)
```

Manually creating an override for a placed record would require you to recreate this entire hierarchy in your output mod. Mod Contexts handle all of this automatically with a single call:

=== "Override a Specific Placed Object"
    ```cs
    ILinkCache linkCache = ...;
    ISkyrimMod outgoingMod = ...;
    FormKey targetPlacedObject = ...;

    var context = linkCache.ResolveContext<IPlacedObject, IPlacedObjectGetter>(targetPlacedObject);
    var overridePlaced = context.GetOrAddAsOverride(outgoingMod);
    // The entire Cell -> SubBlock -> Block hierarchy is created for you
    ```
=== "Override All Placed NPCs"
    ```cs
    ILoadOrder<ISkyrimMod, ISkyrimModGetter> loadOrder = ...;
    ILinkCache linkCache = ...;
    ISkyrimMod outgoingMod = ...;

    foreach (var context in loadOrder.PriorityOrder.PlacedNpc().WinningContextOverrides(linkCache))
    {
        if (context.Record.Race.FormKey == someRaceFormKey)
        {
            var overrideNpc = context.GetOrAddAsOverride(outgoingMod);
            // Modify overrideNpc...
        }
    }
    ```

### Parent Detection

Mod Contexts also let you inspect a placed record's parent hierarchy, which is useful for determining whether something is in a worldspace or interior cell:

```cs
foreach (var placedContext in loadOrder.PriorityOrder.PlacedObject().WinningContextOverrides(linkCache))
{
    if (placedContext.TryGetParent<IWorldspaceGetter>(out var worldspace))
    {
        Console.WriteLine($"{placedContext.Record.FormKey} is in worldspace: {worldspace}");
    }
    else
    {
        Console.WriteLine($"{placedContext.Record.FormKey} is in an interior cell");
    }
}
```

## Disabling Placed Records

An object with an `EnableParent` takes that parent's state, or the opposite of it, once the game has loaded it. Its own `InitiallyDisabled` flag counts for nothing then. So disabling such an object also takes another enable parent: the player, with "opposite of the parent" set, is always on and keeps the object off.

=== "Skyrim"
    ```cs
    IPlaced placed = ...;

    // The standard "undelete and disable" procedure: the flag, the enable parent, and a Z position of -30000
    placed.Disable(IPlaced.DisableType.SafeDisable);

    // The same without the Z position
    placed.Disable(IPlaced.DisableType.DisableWithoutZOffset);

    // Only the flag. An object with an enable parent still follows that parent
    placed.Disable();
    ```
=== "Fallout 4, Fallout 3 and New Vegas"
    ```cs
    IPlaced placed = ...;

    // The flag, and the enable parent where the object has one. The position stays as it is
    placed.Disable();
    ```
=== "Starfield and Oblivion"
    ```cs
    IPlaced placed = ...;

    // Only the flag. Change the enable parent of an object that has one yourself
    placed.Disable();
    ```

`Disable` answers `false`, and changes nothing, for a deleted record. In Fallout 3 and New Vegas it also does so for an object with an enable parent when neither the object's `FormKey` nor any of its links names a plugin of one of the two games: they share their classes, and the player's `FormKey` differs.

!!! warning "Taking the Deleted Flag Off"
    A deleted record often holds no position. When you set `IsDeleted` to `false` on one, give it the position and rotation of the version it overrides, too. Fallout 4 doesn't fall back on them by itself: the object would stand at 0, 0, 0 of its cell.

## Linked References

An entry of `LinkedReferences` is a keyword and the object it links to: the keyword goes into `KeywordOrReference`, the object into `Reference`. For a link without a keyword leave `KeywordOrReference` null and set `Reference` alone. `KeywordOrReference` holds the object itself only in the oldest records of Skyrim, whose entries have no second link.

```cs
placedObject.LinkedReferences.Add(new LinkedReferences
{
    Reference = target.ToLink<IPlacedGetter>()
});
```

## Linked Rooms

`LinkedRooms` on a room marker (Skyrim, Fallout 4, Fallout 3 and New Vegas) joins several markers into one set. One room of each set is its master, and the others join that one. The mark for it is the value 1 in `Unknown`: in Fallout3.esm each of the 105 sets has exactly one such room, in Fallout4.esm 321 of 323, in Skyrim.esm 633 of 643. Set it on one room of every set you make, since nothing else says which one it is.

## Fallout 4: Objects in Combined Meshes

Many cells of Fallout 4 have combined meshes ("precombines"): the shapes of many objects are baked into one mesh, and the game shows that mesh in their place.  A cell lists these objects in `CombinedMeshReferences`.  If you move such an object, or give it another base, nothing changes to the eye, because its old place and shape are in the mesh.

The game goes by dates.  When a plugin holds such an object with a later date than the cell's `PreCombinedFilesTimestamp`, or without one, the combined meshes of the cell are dropped and the objects are shown.  The date is in the low two bytes of the record's `VersionControl`, and an override has the one of the record it was copied from.

`InvalidateCombinedMeshes` takes the date off:

```cs
if (cell.CombinedMeshReferences?.Any(x => x.Reference.FormKey == placed.FormKey) ?? false)
{
    placed.InvalidateCombinedMeshes();
}
```

The price: the game draws all objects of that cell one by one from then on, which is slower.  So only call it for a change that has to be seen.  It has no effect on an object that isn't part of a combined mesh, nor on one that another plugin added to the cell.

There is one for `ILandscape`, too.  For the land no list is asked: a changed landscape without a date drops the combined meshes of its cell.
