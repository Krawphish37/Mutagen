using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Mutagen.Bethesda.Plugins.Cache;
using Mutagen.Bethesda.Plugins.Internals;
using Mutagen.Bethesda.Plugins.Records;

namespace Mutagen.Bethesda;

public static class DuplicateFromMixIn
{
    /// <summary>
    /// Duplicates records into a given mod 'modToDuplicateInto', which originated from target ModKey 'modKeyToDuplicateFrom'.<br />
    /// Only considers records that are currently within the target modToDuplicateInto, which are then duplicated. <br/>
    /// Records from the modKeyToDuplicateFrom that are not within or referenced by records in the target mod are skipped.<br />
    /// <br />
    /// End result will be that all records that the given modToDuplicateInto contains or references that originate from the target modKeyToDuplicateFrom will be duplicated in
    /// and replace the records they duplicated.  No references to the modKeyToDuplicateFrom will remain, but for links to records that it doesn't hold: those stay as they are. <br />
    /// <br />
    /// A record within the target mod is duplicated as the target mod has it, together with the records of the target mod that are nested in it (a cell's placed objects, a topic's responses).
    /// A record that is only referenced brings along the records it is nested in, but not the ones that are nested in it.
    /// </summary>
    /// <typeparam name="TMod"></typeparam>
    /// <typeparam name="TModGetter"></typeparam>
    /// <param name="modToDuplicateInto">Mod to duplicate into and originate new records from</param>
    /// <param name="linkCache">LinkCache for lookup</param>
    /// <param name="modKeyToDuplicateFrom">ModKey to search modToDuplicateInto for, and duplicate records that originate from modKeyToDuplicateFrom</param>
    /// <param name="typesToInspect">
    /// Types to iterate and look at within modToDuplicateInto for references to modKeyToDuplicateFrom<br />
    /// Only use if you know specifically the types that can reference modKeyToDuplicateFrom, and want a little bit of speed
    /// by not checking uninteresting records.
    /// </param>
    public static void DuplicateFromOnlyReferenced<TMod, TModGetter>(
        this TMod modToDuplicateInto,
        ILinkCache<TMod, TModGetter> linkCache,
        ModKey modKeyToDuplicateFrom,
        params Type[] typesToInspect)
        where TModGetter : class, IModGetter
        where TMod : class, TModGetter, IMod
    {
        DuplicateFromOnlyReferenced(
            modToDuplicateInto,
            linkCache,
            modKeyToDuplicateFrom,
            out _,
            typesToInspect);
    }

    /// <summary>
    /// Duplicates records into a given mod 'modToDuplicateInto', which originated from target ModKey 'modKeyToDuplicateFrom'.<br />
    /// Only considers records that are currently within the target modToDuplicateInto, which are then duplicated. <br/>
    /// Records from the modKeyToDuplicateFrom that are not within or referenced by records in the target mod are skipped.<br />
    /// <br />
    /// End result will be that all records that the given modToDuplicateInto contains or references that originate from the target modKeyToDuplicateFrom will be duplicated in
    /// and replace the records they duplicated.  No references to the modKeyToDuplicateFrom will remain, but for links to records that it doesn't hold: those stay as they are. <br />
    /// <br />
    /// A record within the target mod is duplicated as the target mod has it, together with the records of the target mod that are nested in it (a cell's placed objects, a topic's responses).
    /// A record that is only referenced brings along the records it is nested in, but not the ones that are nested in it.
    /// </summary>
    /// <typeparam name="TMod"></typeparam>
    /// <typeparam name="TModGetter"></typeparam>
    /// <param name="modToDuplicateInto">Mod to duplicate into and originate new records from</param>
    /// <param name="linkCache">LinkCache for lookup</param>
    /// <param name="modKeyToDuplicateFrom">ModKey to search modToDuplicateInto for, and duplicate records that originate from modKeyToDuplicateFrom</param>
    /// <param name="mapping">Out parameter to store the resulting duplication mappings that were made</param>
    /// <param name="typesToInspect">
    /// Types to iterate and look at within modToDuplicateInto for references to modKeyToDuplicateFrom<br />
    /// Only use if you know specifically the types that can reference modKeyToDuplicateFrom, and want a little bit of speed
    /// by not checking uninteresting records.
    /// </param>
    public static void DuplicateFromOnlyReferenced<TMod, TModGetter>(
        this TMod modToDuplicateInto,
        ILinkCache<TMod, TModGetter> linkCache, 
        ModKey modKeyToDuplicateFrom,
        out Dictionary<FormKey, FormKey> mapping,
        params Type[] typesToInspect)
        where TModGetter : class, IModGetter
        where TMod : class, TModGetter, IMod
    {
        if (modKeyToDuplicateFrom == modToDuplicateInto.ModKey)
        {
            throw new ArgumentException("Cannot pass the target mod's Key as the one to extract and self contain");
        }

        var implicits = Implicits.Get(modToDuplicateInto.GameRelease);

        // The records the mod holds, by their FormKeys as they are now.  What only stands in for a quest that the mod
        // hasn't, to carry its topics, isn't one of them: the quest is looked up like any other that is referenced
        var contained = new Dictionary<FormKey, IMajorRecord>();
        foreach (var rec in modToDuplicateInto.EnumerateMajorRecords())
        {
            if (OrphanedSubgroupStandIns.IsStandIn(rec)) continue;
            contained.TryAdd(rec.FormKey, rec);
        }

        // Compile list of things to duplicate
        List<FormKey> identified = new();
        HashSet<FormKey> passed = new();

        // The records of the mod to duplicate from, with their types.  Only made for a link that isn't found by its own type
        Dictionary<FormKey, Type>? held = null;

        Dictionary<FormKey, Type> GetHeld(IFormLinkGetter link)
        {
            var source = linkCache.ListedOrder.FirstOrDefault(mod => mod.ModKey == modKeyToDuplicateFrom)
                ?? throw new KeyNotFoundException($"Could not locate record to make self contained: {link}");
            var ret = new Dictionary<FormKey, Type>();
            foreach (var rec in source.EnumerateMajorRecords())
            {
                ret.TryAdd(rec.FormKey, rec.Registration.GetterType);
            }
            return ret;
        }

        // Null for a link to a record that its own mod doesn't hold (009A4E:DLCRobot.esm, from 00E017:Fallout4.esm in it): it
        // stays as it is, as a copy and the compaction of a mod leave it
        IMajorRecord? GetOrAdd(IFormLinkGetter link)
        {
            if (contained.TryGetValue(link.FormKey, out var rec)) return rec;
            if (!linkCache.TryResolveContext(link.FormKey, link.Type, out var context))
            {
                held ??= GetHeld(link);
                if (!held.TryGetValue(link.FormKey, out var type)
                    || !linkCache.TryResolveContext(link.FormKey, type, out context))
                {
                    return null;
                }
            }

            // As an override for now, so that a nested record finds the ones it is in, or adds them, by their FormKeys in the link cache
            rec = context.GetOrAddAsOverride(modToDuplicateInto);
            contained.TryAdd(rec.FormKey, rec);
            return rec;
        }

        void Inspect(IMajorRecord rec)
        {
            if (!passed.Add(rec.FormKey)) return;
            var isIdentified = rec.FormKey.ModKey == modKeyToDuplicateFrom
                && !implicits.RecordFormKeys.Contains(rec.FormKey);
            if (isIdentified)
            {
                identified.Add(rec.FormKey);
            }

            // Listed first, as what they lead to can be added within this very record
            foreach (var link in rec.EnumerateFormLinks().ToArray())
            {
                if (link.FormKey.ModKey != modKeyToDuplicateFrom) continue;
                if (passed.Contains(link.FormKey)) continue;
                if (implicits.RecordFormKeys.Contains(link.FormKey)) continue;
                if (GetOrAdd(link) is { } linked) Inspect(linked);
            }

            // What is nested in it goes with it, whatever types were asked for
            if (!isIdentified) return;
            foreach (var nested in rec.EnumerateMajorRecords().ToArray())
            {
                Inspect(nested);
            }
        }

        var toInspect = typesToInspect == null || typesToInspect.Length == 0
            ? contained.Values.ToArray()
            : typesToInspect.SelectMany(x => modToDuplicateInto.EnumerateMajorRecords(x)).ToArray();
        while (toInspect.Length > 0)
        {
            foreach (var rec in toInspect)
            {
                Inspect(rec);
            }

            // The records that added ones are nested in came along: they are the mod's now, too
            toInspect = modToDuplicateInto.EnumerateMajorRecords()
                .Where(rec => contained.TryAdd(rec.FormKey, rec))
                .ToArray();
        }

        // Duplicate in the records
        mapping = new();
        foreach (var formKey in identified)
        {
            mapping[formKey] = modToDuplicateInto.GetNextFormKey(contained[formKey].EditorID);
        }

        foreach (var (formKey, newFormKey) in mapping)
        {
            var rec = contained[formKey];
            var group = modToDuplicateInto.TryGetTopLevelGroup(rec.GetType());
            if (group == null || !group.RecordCache.ContainsKey(formKey)) continue;
            // By the group's own record type, which the record's class can derive from
            modToDuplicateInto.Remove(formKey, group.ContainedRecordType);
            // What is nested in it follows below, by the same mapping
            group.AddUntyped(rec.Duplicate(newFormKey));
        }

        // Nested records get their new FormKey where they are, as in ModCompactor: so they stay in their parent, and keep what is nested in them
        foreach (var rec in modToDuplicateInto.EnumerateMajorRecords().ToArray())
        {
            if (mapping.TryGetValue(rec.FormKey, out var newFormKey))
            {
                ((IMajorRecordInternal)rec).FormKey = newFormKey;
            }
        }

        // Remap links
        modToDuplicateInto.RemapLinks(mapping);
        (modToDuplicateInto as AMod)?.FollowNewFormKeys(mapping.Values.ToHashSet());
    }
}