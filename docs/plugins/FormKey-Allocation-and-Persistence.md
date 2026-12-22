!!! danger "Experimental"
    This feature has had some work put into it, but is still an experimental proof of concept

It is common that tooling that is generating new records when creating plugins wants to keep their FormKeys consistent across several runs.  The same records should get the same FormKeys.

There are some challenges with fulfilling this:

- How is a record detected to be the "same" as one from a previous run?
- Where/How do you persist the mapping information between runs?

## Mapping Records Via EditorID
One of the challenges is finding a way to map records from a previous run with records from the current run, so that their FormKeys can be synced.  Mutagen does this by requiring the developer provide a unique EditorID when they want syncing to occur.

Mutagen offers a few ways to hook into its allocation API.
```cs
// No EditorID is provided at time of creation, so no syncing features invoked
var unsyncedNpc = mod.Npcs.AddNew();

// EditorID is provided, so FormKey syncing features are active for this record
var syncedNpc = mod.Npcs.AddNew("SomeUniqueEdid");

// Some more routes
var syncedNpc2 = new Npc(mod, "SomeThirdEdid");
var syncedNpc3 = new Npc(mod.GetNextFormKey("SomeOtherEdid"));
```

For the records where the EditorID was provided at the time of creation, syncing functionality will be applied if enabled (more on this later).

## Keep EditorIDs Unique
With this pattern, the burden is on the developer to ensure that all records created in this fashion are supplied unique EditorIDs.  If new record is made with an EditorID that has already been used in the current "run", then an exception will be thrown.

It is recommended to name the EditorIDs off the aspects that drove the record to be made in the first place:

`MyMod_GlassArmorNoviceShockEnchantment`

`MyMod_GlassArmorMasterShockEnchantment`

Since each is named with a specific "goal" in mind, it will be less likely to collide.

## Mixing EditorID and Blind Allocations
A common question is what happens when some records are created with EditorIDs (for synchronization) while others are created without (blind allocation). Will there be collisions?

### How Collision Avoidance Works
Persistent allocators (`TextFileFormKeyAllocator`, `TextFileSharedFormKeyAllocator`, `SQLiteFormKeyAllocator`) track **all** allocated FormIDs internally, regardless of whether they were allocated with an EditorID or not. When a blind allocation is requested, the allocator:

1. Starts with the mod's `NextFormID` as a candidate
2. Checks if that FormID is already in use (from the persistence file or previous allocations, or by a record in the mod, wherever it is nested)
3. If in use, increments and checks again until finding an unused FormID
4. Returns the unused FormID

A load-order byte in the stored `NextFormID`, as the Creation Kit writes it (`03000800`), is left out of the count. If the stored value is past the mod's size (the Creation Kit stores `FF001000` in Small masters), or `0` under a load-order byte, counting starts after the mod's highest FormID, or at `0x800`. FormIDs go on past the end of a Small or Medium master's range: writing the mod refuses them, unless it is made a larger master first.

Setting `NextFormID` lower than it is starts the count over: FormIDs that were given out before come again, except those a record in the mod holds at that moment. `NextFormID` is part of the mod's header, so copying a header does the same:
```cs
var npc = new Npc(mod);                      // Gets 0x800, and isn't in the mod yet
mod.ModHeader.DeepCopyIn(otherMod.ModHeader); // Sets NextFormID back to the other mod's
var other = mod.Npcs.AddNew();               // Gets 0x800 too
mod.Npcs.Set(npc);                           // Replaces it, without an error
```
Copy the header before you make the first record, or keep the value and set it again:
```cs
var next = mod.ModHeader.Stats.NextFormID;
mod.ModHeader.DeepCopyIn(otherMod.ModHeader);
mod.ModHeader.Stats.NextFormID = next;
```

This means blind allocations will automatically skip over any FormIDs that were previously assigned to EditorID-based records. There is no risk of a blind allocation "stealing" a FormKey that the allocator had reserved for a specific EditorID.

A FormID that a record in the mod holds is skipped, also if you chose it yourself and wherever the record is nested. A record that isn't in the mod doesn't count: put a record with a FormID of your own in as soon as it is made. If its FormID was given out before that, two records have the same FormKey: `Set` then replaces the first one in a top-level group (`Add` throws instead), and writing the mod refuses the duplicate if one of them is nested in another record. To avoid that, take the FormKey from the mod (`GetNextFormKey`). The same goes for a nested record, such as a placed object, that was made or read before the mod object was made and is put in after the mod's first new FormKey: writing the mod refuses the duplicate. Put such records in before the first new FormKey. Records of a top-level group are always seen.

The write is what catches these duplicates. If you turn its uniqueness check off (`NoFormIDUniquenessCheck()`, or `FormIDUniqueness = FormIDUniquenessOption.NoCheck`), you give that up: both records are written under one FormKey, without an error. Until the write, both answer to the same FormKey: `mod.Remove(formKey)` takes out both, and `GetOrAddAsOverride` copies only one of them into another mod.

If an earlier version of the same plugin is open too as a mutable mod, read it before you make the new mod object. (Opened read-only it makes no difference.) The records that are read after it make the allocator check their FormIDs in the new mod one by one. What a check costs depends on how many cells, dialog topics and quests the new mod has, as those hold other records: about a quarter of a millisecond for each new FormKey with 5,000 cells, so seconds for a large patch. A mod with only top-level records, such as items, NPCs and keywords, isn't slowed down noticeably. Two mod objects of the same name that are filled at the same time cost the same, and so does one that is emptied and filled again after `NextFormID` was set back. There a mod with only top-level records pays about 15 microseconds for each new FormKey.

### Example Scenario
Consider this workflow:
```cs
// Run 1: Create records with EditorIDs
var npc1 = mod.Npcs.AddNew("MyMod_ImportantNpc");  // Gets FormID 0x800
var npc2 = mod.Npcs.AddNew("MyMod_AnotherNpc");    // Gets FormID 0x801
// Allocator persists: "MyMod_ImportantNpc" -> 0x800, "MyMod_AnotherNpc" -> 0x801

// Run 2: Mix of EditorID and blind allocations
var npc1 = mod.Npcs.AddNew("MyMod_ImportantNpc");  // Returns 0x800 (from persistence)
var tempNpc = mod.Npcs.AddNew();                    // Gets 0x802 (skips 0x800, 0x801)
var npc2 = mod.Npcs.AddNew("MyMod_AnotherNpc");    // Returns 0x801 (from persistence)
var anotherTemp = mod.Npcs.AddNew();                // Gets 0x803
```

The blind allocations never interfere with the EditorID-mapped FormKeys, even if they're requested in a different order than the original run.

### When a Saved FormID Is Already Taken
An EditorID always gets its saved FormID back. A record in the mod that has it is taken to be the one from an earlier run, whatever its EditorID is now: you can rename it, or leave the EditorID out, and run again over your own output. If it is really another record, `AddNew` and `Set` replace it in a top-level group, `DuplicateInAsNewRecord` throws, and writing the mod refuses the duplicate otherwise. That can happen when a persistent allocator is set on a mod that already got records from another one: set the allocator first.

### SimpleFormKeyAllocator Caveat
Note that `SimpleFormKeyAllocator` (the default non-persistent allocator) saves nothing between runs. It hands out no FormID that a record in the mod holds, with the exception above, but it knows nothing of FormIDs that were saved for an EditorID in an earlier run. If you need to mix EditorID and blind allocations safely across runs, use one of the persistent allocators.

## Persistence and Allocation
The other half that needs to be considered is where the mapping information is stored, and how that data gets imported/used to fulfill the allocation requests described above.

### Setting a Mod's Allocator
Every mod can have its FormKey allocator set, which is the logic that hands out new FormKeys to records.  This where a FormKey syncing allocator can be injected with whatever behavior we wish.

```cs
var mod = new SkyrimMod(...);
var allocator = new TextFileFormKeyAllocator(mod, pathToFile);
mod.SetAllocator(allocator);
```
This would set the mod to sync its FormKeys to a text file at the given path.

### Text File Allocators
These alloctors save their data into a text file with the following format:
```
TheEditorIdToSyncAgainst
123456
[...Repeat...]
```

One thing of note is that it saves just the FormID, without the mod indices.  The ModKey to be associated with is not persisted in the file itself.

#### TextFileFormKeyAllocator
This a simplistic 1:1 allocator from a single mod to a single file.  As such, the ModKey of the mod is combined with the FormID retrieved from the file to get the actual FormKey for use.

```cs
var mod = new SkyrimMod(...);
var allocator = new TextFileFormKeyAllocator(mod, pathToFile);
mod.SetAllocator(allocator);
```

#### TextFileSharedFormKeyAllocator
This is a more advanced allocator for when several separate sources need to coordinate together to avoid FormKey collisions.  A prime example is a Synthesis patcher run, where several separate programs will run, and all need to avoid allocating FormKeys that another has used.

```cs
var mod = new SkyrimMod(...);
var allocator = new TextFileSharedFormKeyAllocator(mod, pathToFolder, "MyProgramName");
mod.SetAllocator(allocator);
```

This will save to a folder, instead, with a file within under "MyProgramName" that has this specific programs sync information.  However, the system will examine other files within that folder so that those FormKeys can be avoided when allocating fresh new FormKeys.

#### Sqlite
There is also the beginnings of a Sqlite backed persistence system within `Mutagen.Bethesda.Sqlite`.  It needs to be optimized before it will be a viable choice.

### Saving Allocation State
Allocators are created separately from a mod, even if they are assigned to a mod and tightly associated with it.  As such, allocators are themselves in charge of persisting their state once allocations have been made.  Typically this is done via disposal mechanics:

```cs
var mod = new SkyrimMod(...);
// This API pattern will dispose the allocator when its variable goes out of scope
using var allocator = new TextFileFormKeyAllocator(mod, pathToFile);
mod.SetAllocator(allocator);

// Or
var mod2 = new SkyrimMod(...);
using (var allocator2 = new TextFileFormKeyAllocator(mod, pathToFile))
{
    mod2.SetAllocator(allocator2);
    // Do work on mod
} // Allocator exports results to disk here

// Or
var mod3 = new SkyrimMod(...);
var allocator3 = new TextFileFormKeyAllocator(mod, pathToFile)
mod3.SetAllocator(allocator3);

// Do work on mod
// Manually dispose or persist allocator when done
allocator3.Commit(); // Or Dispose
```
