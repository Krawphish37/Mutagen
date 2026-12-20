using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using Mutagen.Bethesda.Plugins.Binary.Headers;
using Mutagen.Bethesda.Plugins.Binary.Overlay;
using Mutagen.Bethesda.Plugins.Binary.Streams;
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
        OrphanedSubgroupStandIns.Mark(record);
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
        OrphanedSubgroupStandIns.Mark(record);
        return true;
    }
}

/// <summary>
/// The records made to hold a child group whose own record the plugin doesn't have (Fallout 4's DLCRobot.esm holds the
/// scenes of two Fallout4.esm quests without the quests). The stand-in only carries the group: writing it as a record
/// would add an empty override of the master's record, which blanks that record in the game. So the writer writes its
/// child group alone. A copy of a stand-in (DeepCopy, an override copied into another mod) is a real record.
/// </summary>
internal static class OrphanedSubgroupStandIns
{
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<object, object> StandIns = new();

    public static void Mark(object record) => StandIns.AddOrUpdate(record, StandIns);

    public static bool IsStandIn(object record) => StandIns.TryGetValue(record, out _);
}