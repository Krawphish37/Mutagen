using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using Loqui.Internal;
using Mutagen.Bethesda.Plugins.Binary.Headers;
using Mutagen.Bethesda.Plugins.Binary.Overlay;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Cache.Internals;
using Mutagen.Bethesda.Plugins.Internals;
using Mutagen.Bethesda.Plugins.Records;
using Mutagen.Bethesda.Plugins.Utility;
using Noggog;

namespace Mutagen.Bethesda.Plugins.Binary.Translations;

internal sealed class SubgroupsBinaryTranslation<T>
    where T : IMajorRecordGetter
{
    // Records without the capability never have orphaned subgroups, so null is expected here.
    private static readonly ISubgroupRegistration? Subgroups =
        RegistrationCapability.TryGet<ISubgroupRegistration, T>(out var subgroups) ? subgroups : null;

    public static bool TryReadOrphanedSubgroups(MutagenFrame frame, [MaybeNullWhen(false)] out T record)
    {
        if (Subgroups == null
            || !frame.TryGetGroupHeader(out var group)
            || !Subgroups.SubgroupTypes.Contains(group.GroupType))
        {
            record = default;
            return false;
        }
        var fk = FormKeyBinaryTranslation.Instance.Parse(group.ContainedRecordTypeData, frame.MetaData.MasterReferences);
        record = MajorRecordInstantiator<T>.Activator(fk, frame.MetaData.Constants.Release);
        Subgroups.ParseSubgroups(frame, (IMajorRecord)record);
        OrphanedSubgroupStandIns.Mark(record, frame.MetaData.Constants.Release);
        return true;
    }

    public static bool TryReadOrphanedSubgroupWrappers(ReadOnlyMemorySlice<byte> sourceBytes, BinaryOverlayFactoryPackage package, [MaybeNullWhen(false)] out T record)
    {
        if (Subgroups == null
            || !package.MetaData.Constants.TryGroup(sourceBytes, out var group)
            || !Subgroups.SubgroupTypes.Contains(group.GroupType))
        {
            record = default;
            return false;
        }

        // ToDo
        // Avoid array copy by using MemoryPair
        var formId = new FormID(BinaryPrimitives.ReadUInt32LittleEndian(group.ContainedRecordTypeData));
        byte[] bytes = new byte[package.MetaData.Constants.MajorConstants.HeaderLength + group.TotalLength];
        MajorRecordHeaderWritable majorWritable = new MajorRecordHeaderWritable(package.MetaData, bytes);
        majorWritable.FormID = formId;
        majorWritable.FormVersion = package.MetaData.Constants.DefaultFormVersion!.Value;
        group.HeaderAndContentData.Span.CopyTo(bytes.AsSpan().Slice(majorWritable.HeaderLength));
        record = LoquiBinaryOverlayTranslation<T>.Create(new OverlayStream(bytes, package.MetaData), package, recordTypeConverter: null);
        OrphanedSubgroupStandIns.Mark(record, package.MetaData.Constants.Release);
        return true;
    }
}

/// <summary>
/// The records made to hold a child group whose own record the plugin doesn't have (Fallout 4's DLCRobot.esm holds the
/// scenes of two Fallout4.esm quests without the quests). The stand-in only carries the group: writing it as a record
/// would add an empty override of the master's record, which blanks that record in the game. So the writer writes its
/// child group alone, and a look-up gives it only where no mod holds the record itself. A copy of a stand-in under the same
/// FormKey (DeepCopy, an override copied into another mod) is one too; a real record copied over it makes it real.<br/>
/// Once a program sets something on it, it is written, as a partial form: with what was set, and nothing of what its type
/// always writes.
/// </summary>
internal static class OrphanedSubgroupStandIns
{
    private sealed record StandIn(GameRelease Release);

    private static readonly ConditionalWeakTable<object, StandIn> StandIns = new();

    // Every record written or looked up is asked, and hardly any plugin has one
    private static volatile bool _any;

    // The FormKeys stand-ins have or had. Nearly every Fallout 4 load order has a plugin with some (DLCRobot.esm)
    private static readonly ConcurrentDictionary<FormKey, byte> FormKeys = new();

    /// <summary>
    /// Whether a record under the FormKey was ever made a stand-in, for a caller that has to look the record up to ask about it
    /// </summary>
    public static bool MayBe(FormKey formKey) => _any && FormKeys.ContainsKey(formKey);

    public static void Mark(IMajorRecordGetter record, GameRelease release)
    {
        StandIns.AddOrUpdate(record, new StandIn(release));
        FormKeys.TryAdd(record.FormKey, 0);
        PresentFields.RememberNothingHeld(record);
        _any = true;
    }

    /// <summary>A record has another FormKey now</summary>
    public static void Renumbered(IMajorRecordGetter record)
    {
        if (IsStandIn(record)) FormKeys.TryAdd(record.FormKey, 0);
    }

    /// <summary>A record was copied onto another. Some of its fields only change nothing about what the other is</summary>
    /// <param name="copyMask">The fields that were copied; null for all</param>
    public static void Copied(IMajorRecordGetter from, IMajorRecord to, TranslationCrystal? copyMask)
    {
        if (!_any) return;
        var isFrom = StandIns.TryGetValue(from, out var standIn);
        if (!isFrom && !IsStandIn(to)) return;
        if (!PresentFields.IsWholeCopy(from, copyMask)) return;
        // Under another FormKey (Duplicate) it is a record of its own
        if (isFrom && from.FormKey == to.FormKey) Mark(to, standIn!.Release);
        else StandIns.Remove(to);
    }

    /// <summary>Whether the record was made to hold a child group, or is a copy of one that was</summary>
    public static bool IsStandIn(object record) => _any && StandIns.TryGetValue(record, out _);

    /// <summary>Whether the record is a stand-in, and nothing was set on it: it stands for no record</summary>
    public static bool IsBlank(object? record)
    {
        if (!_any || record == null || !StandIns.TryGetValue(record, out var standIn)) return false;
        // Read from its group alone, and read-only
        if (record is PluginBinaryOverlay) return true;
        if (record is not IMajorRecordGetter major || major.UnknownSubrecords != null) return false;
        var blank = MajorRecordInstantiator.Activator(major.FormKey, standIn.Release, major.Registration.ClassType);
        // All but the child records and what belongs to their groups
        return major.Equals(blank, OverrideMaskRegistrations.Get(major.Registration.ClassType) as MajorRecord.TranslationMask);
    }

    /// <summary>The items in their order, with those of blank stand-ins at the end</summary>
    public static IEnumerable<TItem> Last<TItem>(IEnumerable<TItem> items, Func<TItem, object?> record)
    {
        List<TItem>? standIns = null;
        foreach (var item in items)
        {
            if (IsBlank(record(item))) (standIns ??= []).Add(item);
            else yield return item;
        }
        if (standIns == null) yield break;
        foreach (var item in standIns) yield return item;
    }

    /// <summary>The versions of one record in their order, without blank stand-ins unless there is nothing else</summary>
    public static IEnumerable<TItem> LastResort<TItem>(IEnumerable<TItem> versions, Func<TItem, object?> record)
    {
        var anyReal = false;
        foreach (var item in Last(versions, record))
        {
            var isBlank = IsBlank(record(item));
            if (isBlank && anyReal) yield break;
            anyReal |= !isBlank;
            yield return item;
        }
    }
}