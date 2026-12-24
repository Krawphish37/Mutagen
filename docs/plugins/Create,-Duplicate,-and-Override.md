---
order: 250
---
# Create, Duplicate, and Override
## Create New Records
New records can be constructed in a few ways.  Note that a record's FormKey is required during construction, and immutable.  If you want to change the FormKey of a record, a new one should be made.  Any desired fields can be brought over via [CopyIn](Copy-Functionality.md#deepcopyin) mechanics.
### By Constructor
Any standalone record can be made by using its constructor.
``` { .cs hl_lines="2" }
FormKey formKey = ...;
var potion = new Potion(formKey);
```
### From a Mod's Group
If you have an `IMod` object that you want the record to originate from, you can easily make one from the corresponding `Group`.
```cs
var potion = mod.Potions.AddNew();
```
!!! into "Claims Next Available FormKey"
    The new record will have the next available `FormKey` from that mod based on the metadata in its header, and automatically be added to the Group it originated from.  
    
### What a New Record Holds
A new object starts with 0, off or nothing in every field.  Where that would break the record, it starts with the game's own value instead: a Fallout 4 `Npc` has a height of 1, a Fallout 3 one a base health of 50 (0 is a corpse).  These are the exceptions, so set what matters to you.

### By Duplication
Duplicating a record creates a new record with a new FormKey while copying all the data from an existing source record. This differs from overriding, where the original FormKey is preserved. Duplication is useful when you want to create a new, distinct record based on an existing one.

#### Key Differences: Duplication vs Override
- **Duplication**: Assigns a new FormKey → Creates a new record
- **Override**: Preserves the original FormKey → Modifies an existing record

#### DuplicateInAsNewRecord
Use the `DuplicateInAsNewRecord` convenience method:

=== "Claim Next FormID"
    ``` { .cs hl_lines=4 }
    INpcGetter sourceNpc = ...;
    ISkyrimMod myMod = ...;

    var copy = myMod.Npcs.DuplicateInAsNewRecord(sourceNpc);
    ```
=== "Specific FormKey"
    ``` { .cs hl_lines=5 }
    INpcGetter sourceNpc = ...;
    ISkyrimMod myMod = ...;
    FormKey formKey = ...;

    var copy = myMod.Npcs.DuplicateInAsNewRecord(sourceNpc, formKey);
    ```
=== "Synced"
    ``` { .cs hl_lines=5 }
    INpcGetter sourceNpc = ...;
    ISkyrimMod myMod = ...;

    var copy = myMod.Npcs.DuplicateInAsNewRecord(sourceNpc, "SomeUniqueEditorID");
    ```

    !!! Bug "Extra Requirements"
        If the supplied EditorID is not unique, it will throw an exception.

        [:octicons-arrow-right-24: FormID Allocation](FormKey-Allocation-and-Persistence.md#keep-editorids-unique)

Records nested in the duplicated one (the responses of a dialog topic, the topics of a Fallout 4 quest, the cells of a worldspace) get new FormKeys, too, and the links among them and to the original go to the copies.  A worldspace can use up a lot of FormIDs that way.

#### Duplicate + Add Pattern
When you need more control, use the `Duplicate()` method followed by `Add()`.  It gives the new FormKey to the record alone: what is nested in it keeps the FormKeys it has.

```csharp
INpcGetter sourceNpc = ...;
ISkyrimMod myMod = ...;

// Create a duplicate with a new FormKey
var npcCopy = sourceNpc.Duplicate(myMod.GetNextFormKey());

// Optionally modify the duplicate
npcCopy.Name = "Variant Name";

// Add it to your mod
myMod.Npcs.Add(npcCopy);
```

This pattern is necessary for nested records like Placed Objects or Cells where `DuplicateInAsNewRecord` is not available.

#### Cells
A cell stands in a block and a sub-block of its mod's or its worldspace's groups, and the games look for it there: an interior cell by the last two decimal digits of its FormID, an exterior cell by its `Grid` (blocks of 32 cells each way, sub-blocks of 8). `DuplicateIntoAsNewRecord` on a cell's [context](../linkcache/ModContexts.md) and [compaction](Compaction.md) put a cell where it belongs. For a new interior cell use `AddInteriorCell`:

```cs
myMod.Cells.AddInteriorCell(cell);
```

It takes a cell with the flag `IsInteriorCell`. One that you put into a sub-block of `Cells` yourself is written with that flag, also when your cell object doesn't have it.

!!! warning "Exterior cells"
    There is one cell for each place of a worldspace. A duplicate of an exterior cell has the `Grid` of the cell it was made from: give it another, or the game throws it away and puts its objects into the cell that was there first.

    When you change a cell's `Grid`, move the cell to the block and sub-block that fit. Nothing does it for you: written in the wrong block, a cell of a master file isn't found, and its objects are missing.

In Fallout 4 a duplicated cell, and each cell of a duplicated worldspace, leaves behind what refers to its files of [combined meshes and visibility](Compaction.md#compacting), as they are named by FormID.

#### FormLink Behavior

!!! warning "FormLinks Are Not Automatically Updated"
    When you duplicate a record, any FormLinks within that record still point to their original targets. They are **not** automatically updated to point to the new duplicated record.

    You must manually update FormLinks if needed. See the [Remapping FormLinks](Remapping-FormLinks.md) page for details on how to update FormLinks to point to duplicated records.



## Overriding Records
It is very common to want to modify a record that is from another mod.  This just entails making a copy of the original record and adding it to your output mod.  The fact that the FormKey doesn't originate from your output mod implicitly means that it's an override.

### GetOrAddAsOverride
The quick any easy way to override a record is to utilize a Group.GetOrAddAsOverride call.  This will check if the record already exists as an override in your group, and return it if so.  Otherwise, it will copy the source record to a new object, and add it to your mod for you.
```csharp
INpcGetter sourceNpc = ...;
// Retrieve or copy-and-add the record to our mod
var overrideRecord = myMod.Npcs.GetOrAddAsOverride(sourceNpc);
// Modify the name to be different inside myMod
overrideRecord.Name = "My New Name";
```

!!! tip "Call After Filters to Avoid ITPOs"
    With this pattern, it is preferable to call `GetOrAddAsOverride` as late as possible, after all filtering has been done and you know you want to override and modify the record.  This avoids adding records to your mod that have no changes.

### Deep Copy Then Insert
This pattern is an alternative to `GetOrAddAsOverride`.  It is sometimes preferable if it's hard to delay the `GetOrAddAsOverride` call, and you want more control over when a record actually gets added to the outgoing mod.

```csharp
INpcGetter sourceNpc = ...;
// Make a new mutable object that is a copy of the record to override
var npcCopy = sourceNpc.DeepCopy();

// Modify the name
npcCopy.Name = "My New Name";

// Apply some late filter logic
if (!SomeFilter(npcCopy)) return;

// Add the record as an override after the filter
outputMod.Npcs.Add(npcCopy);
```

This strategy works well if you might change your mind and not add the copied record to the outgoing mod.  It lets you get a mutable version of the record without adding it to your outgoing mod until you are certain you want to include it.

### Taking a Value Away
A field set to null isn't written. For most records that takes the value away, as the game empties a record before it reads the next plugin's version. A few keep what an earlier plugin gave them: cells (`WaterHeight`, `Regions` and others; in Fallout 3 and New Vegas every field of a cell) and dialogue topics in Fallout 4 (`Branch`, `Keyword`). To take a link away there, set it to `FormKey.Null` instead of null: that is written, as 0, and replaces the earlier one.

```cs
topic.Branch.SetTo(FormKey.Null);
```

### Objects in Combined Meshes (Fallout 4)
A placed object can be part of its cell's combined meshes (`Cell.CombinedMeshReferences`). The game then compares two dates: that of the object's record (the low two bytes of `VersionControl`) and the cell's `PreCombinedFilesTimestamp`. An override keeps the date of the record it was copied from, so the combined mesh stays, and a moved or changed object is still seen in its old place. Set the date later than the cell's, or to 0, and the game drops the combined meshes of that cell and draws the single objects. That is right, but slower:

```cs
overrideRecord.VersionControl &= 0xFFFF0000;
```

### Nested Records
Some records like Placed Objects and Cells are often nested underneath other records.  This makes it harder to follow the above patterns.  For these you will want to make use of [ModContext](../linkcache/ModContexts.md) concepts.

[:octicons-arrow-right-24: Mod Contexts](../linkcache/ModContexts.md)

### Dialogue Lines of Fallout 3, New Vegas and Oblivion
In these games a line (`DialogResponses`; `DialogItem` in Oblivion) says its place in its topic itself, by a link to the line in front of it: `PreviousInfo`, in Oblivion `PreviousItem` (PNAM). When a plugin overrides a line, New Vegas and Fallout 3 first take it out of its topic, and put it in again by the override's PNAM:

| PNAM of the override | Place |
|---|---|
| A link | Right behind that line |
| A null link, held (`SetTo(FormKey.Null)`) | First |
| None (`SetToNull()`) | At the end of its quest's lines in the topic |

The first line whose conditions are true is spoken, so another place can change what is heard. Most lines of the games' own files have no PNAM, and a copy holds what the original holds. So an override that shall keep the line's place needs the link set: to the line in front of it, or to null for the first one. Fallout 4 keeps the place of an override without PNAM.
