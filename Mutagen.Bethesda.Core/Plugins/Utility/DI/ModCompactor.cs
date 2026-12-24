using System.Reflection;
using Mutagen.Bethesda.Plugins.Analysis.DI;
using Mutagen.Bethesda.Plugins.Cache;
using Mutagen.Bethesda.Plugins.Exceptions;
using Mutagen.Bethesda.Plugins.Records;
using Noggog;

namespace Mutagen.Bethesda.Plugins.Utility.DI;

public class ModCompactionResults
{
    public MasterStyle ResultingStyle { get; init; }
    public required IReadOnlyDictionary<FormKey, FormKey> RemappedFormKeys { get; init; }
}

public interface IModCompactor
{
    ModCompactionResults CompactToSmallMaster(IMod mod);
    ModCompactionResults CompactToMediumMaster(IMod mod);
    ModCompactionResults CompactToFullMaster(IMod mod);
    ModCompactionResults CompactTo(IMod mod, MasterStyle style);
    ModCompactionResults CompactToWithFallback(IMod mod, MasterStyle style);
}

public class ModCompactor : IModCompactor
{
    private readonly IRecordCompactionCompatibilityDetector _compactionCompatibilityDetector;
    private readonly MethodInfo _methodInfo;
    
    public ModCompactor(IRecordCompactionCompatibilityDetector compactionCompatibilityDetector)
    {
        _compactionCompatibilityDetector = compactionCompatibilityDetector;
        _methodInfo = typeof(ModCompactor).GetMethod(nameof(DoCompactingGeneric), BindingFlags.NonPublic | BindingFlags.Instance)!;
    }
    
    public ModCompactionResults CompactToSmallMaster(IMod mod)
    {
        var range = _compactionCompatibilityDetector.GetSmallMasterRange(mod);
        if (!mod.CanBeSmallMaster || !range.HasValue) throw new ArgumentException("Cannot be small master");
        mod.IsSmallMaster = true;
        if (mod.CanBeMediumMaster)
        {
            mod.IsMediumMaster = false;
        }

        return new ModCompactionResults()
        {
            RemappedFormKeys = DoCompacting(mod, range.Value),
            ResultingStyle = MasterStyle.Small
        };
    }
    
    public ModCompactionResults CompactToMediumMaster(IMod mod)
    {
        var range = _compactionCompatibilityDetector.GetMediumMasterRange(mod);
        if (!mod.CanBeMediumMaster || !range.HasValue) throw new ArgumentException("Cannot be medium master");
        if (mod.CanBeSmallMaster)
        {
            mod.IsSmallMaster = false;
        }
        mod.IsMediumMaster = true;

        return new ModCompactionResults()
        {
            RemappedFormKeys = DoCompacting(mod, range.Value),
            ResultingStyle = MasterStyle.Medium
        };
    }
    
    public ModCompactionResults CompactToFullMaster(IMod mod)
    {
        var range = _compactionCompatibilityDetector.GetFullMasterRange(mod, potential: false);
        if (mod.CanBeSmallMaster)
        {
            mod.IsSmallMaster = false;
        }

        if (mod.CanBeMediumMaster)
        {
            mod.IsMediumMaster = false;
        }

        return new ModCompactionResults()
        {
            RemappedFormKeys = DoCompacting(mod, range),
            ResultingStyle = MasterStyle.Full
        };
    }

    public ModCompactionResults CompactTo(IMod mod, MasterStyle style)
    {
        switch (style)
        {
            case MasterStyle.Full:
                return CompactToFullMaster(mod);
            case MasterStyle.Small:
                return CompactToSmallMaster(mod);
            case MasterStyle.Medium:
                return CompactToMediumMaster(mod);
            default:
                throw new ArgumentOutOfRangeException(nameof(style), style, null);
        }
    }

    public ModCompactionResults CompactToWithFallback(IMod mod, MasterStyle style)
    {
        var targetStyle = style;
        if (style == MasterStyle.Small)
        {
            if (!mod.CanBeSmallMaster) throw new ArgumentException("Cannot be small master");

            try
            {
                return CompactToSmallMaster(mod);
            }
            catch (TargetInvocationException e)
            {
                if (e.InnerException is not FormIDCompactionOutOfBoundsException)
                {
                    throw;
                }
            }
            catch (FormIDCompactionOutOfBoundsException)
            {
            }
            targetStyle = MasterStyle.Medium;
        }
        if (style == MasterStyle.Medium || (targetStyle == MasterStyle.Medium && mod.CanBeMediumMaster))
        {
            try
            {
                return CompactToMediumMaster(mod);
            }
            catch (TargetInvocationException e)
            {
                if (e.InnerException is not FormIDCompactionOutOfBoundsException)
                {
                    throw;
                }
            }
            catch (FormIDCompactionOutOfBoundsException)
            {
            }
        }
        
        return CompactToFullMaster(mod);
    }

    private IReadOnlyDictionary<FormKey, FormKey> DoCompacting(IMod mod, RangeUInt32 range)
    {
        return (IReadOnlyDictionary<FormKey, FormKey>)ModToGenericCallHelper.InvokeFromCategory(
            this,
            mod.GameRelease.ToCategory(),
            _methodInfo,
            new object[] { mod, range })!;
    }
    
    private IReadOnlyDictionary<FormKey, FormKey> DoCompactingGeneric<TMod, TModGetter>(TMod mod, RangeUInt32 range)
        where TModGetter : IModGetter
        where TMod : IMod, TModGetter, IMajorRecordContextEnumerable<TMod, TModGetter>
    {
        var linkCache = mod.ToUntypedImmutableLinkCache();
        var originatingRecords = mod.EnumerateMajorRecordContexts<IMajorRecord, IMajorRecordGetter>(linkCache)
            .Where(x => x.Record.FormKey.ModKey == mod.ModKey)
            .ToDictionary(x => x.Record.FormKey, x => x);

        var outOfRange = originatingRecords.Values
            .Where(x => !range.IsInRange(x.Record.FormKey.ID))
            .ToList();

        if (outOfRange.Count == 0) return new Dictionary<FormKey, FormKey>();
        
        if (originatingRecords.Count > range.Difference)
        {
            throw new FormIDCompactionOutOfBoundsException(
                small: mod.IsSmallMaster,
                medium: mod.IsMediumMaster,
                range: range
            );
        }

        // An ID that a link names although the mod has no such record goes last: a record that got it would become what the link means
        var dangling = mod.EnumerateFormLinks()
            .Select(x => x.FormKey)
            .Where(x => x.ModKey == mod.ModKey && !originatingRecords.ContainsKey(x))
            .ToHashSet();
        var passedOver = new Queue<FormKey>();

        var remapped = new Dictionary<FormKey, FormKey>();
        var nextId = Math.Max(
            mod.GetDefaultInitialNextFormID(),
            range.Min);
        foreach (var rec in outOfRange)
        {
            FormKey nextFormKey;
            
            do
            {
                if (nextId > range.Max && passedOver.TryDequeue(out nextFormKey))
                {
                    break;
                }
                if (nextId > range.Max)
                {
                    throw new FormIDCompactionOutOfBoundsException(
                        small: mod.IsSmallMaster,
                        medium: mod.IsMediumMaster,
                        range: range
                    );
                }
                nextFormKey = new FormKey(mod.ModKey, nextId++);
                if (dangling.Contains(nextFormKey))
                {
                    passedOver.Enqueue(nextFormKey);
                }
            } while (originatingRecords.ContainsKey(nextFormKey) || dangling.Contains(nextFormKey));

            remapped.Add(rec.Record.FormKey, nextFormKey);
        }

        // Nested records first, so they move along when the record they are in is replaced by its copy
        foreach (var rec in outOfRange.OrderByDescending(GetDepth))
        {
            // They get their new FormKey where they are.  Moved like the others, their parent would be looked up by the number of
            // the block it is in: with two blocks of one number, as new ones have, that can be another block, and the record was lost
            if (rec.Parent != null && rec.Record is IMajorRecordInternal nested)
            {
                nested.FormKey = remapped[nested.FormKey];
                continue;
            }
            mod.Remove(rec.Record);
            // What is nested in it has its new FormKeys already
            using var _ = NestedRecordDuplication.KeepFormKeys();
            var dup = rec.DuplicateIntoAsNewRecord(mod, remapped[rec.Record.FormKey]);
            // The original is handed back if it could not be removed
            if (!ReferenceEquals(dup, rec.Record))
            {
                // Some duplications leave out nested records (Cell refs, etc).
                // When compacting they belong to the same mod, and should move along to the new FormKey
                ((IMajorRecordInternal)dup).DeepCopyIn(rec.Record);
            }
        }
        // What the allocators know of the mod's IDs is from before the renumbering
        if (mod is AMod aMod)
        {
            lock (mod)
            {
                aMod.Ids.Reset();
            }
        }

        mod.RemapLinks(remapped);
        (mod as AMod)?.FollowNewFormKeys(remapped.Values.ToHashSet());
        return remapped;
    }

    private static int GetDepth(IModContext context)
    {
        var depth = 0;
        while (context.Parent is { } parent)
        {
            depth++;
            context = parent;
        }
        return depth;
    }
}