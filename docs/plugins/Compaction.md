# Compaction
Bethesda mod files come in a few compaction styles:

- `Full`  This is the normal mod, allowing for IDs in the range of 0xFFFFFF
- `Medium`  This is a mod that can only have IDs in the range 0xFFFF.
- `Small`  (Sometimes called Light).  Can only have IDs in the range 0xFFF

Compacting mods intelligently allows the game to load more mods overall.  These docs will not go into the gritty specifics of that.

## Setting Small Master Flag

To create a small/light master, set the header flag on your mod:

```cs
var mod = new SkyrimMod(ModKey.FromFileName("MyMod.esp"), SkyrimRelease.SkyrimSE);
mod.ModHeader.Flags |= SkyrimModHeader.HeaderFlag.Small;
```

This creates a "flagged ESP", an `.esp` file with the small master flag set in its header. The game will treat it as a light master.

!!! note "ModType vs HeaderFlag"
    `ModType.Light` (used in ModKey) affects the file extension (`.esl`), while `HeaderFlag.Small` sets the internal header flag. Modern practice typically uses flagged ESPs (`.esp` files with the small master flag set).

## Compacting

`ModCompaction` is a static class that offers the ability to compact a mod to the given acceptable range for Small/Medium/Full masters.

This will reassign records out of range and give them new FormIDs.  Links to them within the mod follow.

```cs
IMod mod = ...;

ModCompaction.CompactToSmallMaster(mod);
```

This will throw if it is unable to compact for any reason.

```cs
IMod mod = ...;

ModCompaction.CompactToWithFallback(mod, MasterStyle.Small);
```

This alternative will try to compact to `Small`, but will fall back to `Medium` and then `Full` if it is unable to do so.

!!! warning "What does not follow"
    Links from other mods to the records that got new FormIDs, and files that are named by FormID (voice files, face geometry), are not changed. The same goes for the save games of players who have used the mod. Only compact a mod that is new, or that nothing else depends on yet.

An interior cell moves to the block and sub-block that its new FormID asks for.

!!! note "Fallout 4: combined meshes and visibility"
    The files of a cell's combined meshes and of its visibility carry the cell's FormID in their names (`Meshes\PreCombined\MyMod.esm\00000BF4_01B8656E_OC.NIF`, `Vis\MyMod.esm\00000BF4.uvd`). A cell that gets a new FormID loses what refers to them (`CombinedMeshes`, `CombinedMeshReferences`, `PreCombinedFilesTimestamp`, `PreVisFilesTimestamp`, `InPreVisFileOf`, `PreVisReferences`), and the game draws its objects one by one. A visibility file also names objects by their FormIDs: an object that gets a new one is taken off the list of its cell (`PreVisReferences`) and is drawn by itself, while the file goes on for the others. Make the files anew in the Creation Kit after compacting.

To learn which FormIDs changed, use `ModCompactor`, which has the same calls:

```cs
var compactor = new ModCompactor(new RecordCompactionCompatibilityDetector());

ModCompactionResults results = compactor.CompactToWithFallback(mod, MasterStyle.Small);
foreach (var (oldFormKey, newFormKey) in results.RemappedFormKeys)
{
    ...
}
```

## Compatibility Detection

`RecordCompactionCompatibilityDetection` provides functionality to test a mod to see if it could be compacted.

Some examples:
- `IsSmallMasterCompatible`
- `CouldBeSmallMasterCompatible`
- `GetSmallMasterRange`
- `IterateAndThrowIfIncompatible` 

Some of these calls have `bool potential` parameters. 

This corresponds to `Full` styles, where [Lower Range FormIDs](Exporting.md/#lower-range-formids) are only viable if there is a master present.  By marking `potential` as true, the functions will test viability assuming that there will be masters present.
