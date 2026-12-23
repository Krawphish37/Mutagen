using System.Buffers.Binary;
using System.Diagnostics;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Mutagen.Bethesda.Plugins.Masters;
using Mutagen.Bethesda.Plugins.Records;
using Noggog;

namespace Mutagen.Bethesda.Starfield;

/// <summary>
/// A reflection subrecord (REFL, and PTCL, RDIF, PSDF, PCCC, XNSE where a record uses those signatures).<br/>
/// <see cref="IReflectionGetter.Data"/> holds the subrecord's exact bytes; <see cref="ReflectionMixIn.Parse"/> gives a
/// parsed view of them (<see cref="ReflectionData"/>).<br/>
/// <see cref="IReflectionGetter.FormLinks"/> are the FormIDs stored inside the data (pointers to forms), in order.
/// They are read as FormKeys and written back from the FormKeys with the writer's master list, so they take part in
/// link enumeration and remapping like any other link. When you replace <see cref="IReflectionGetter.Data"/> with bytes
/// that hold other FormIDs, the links of the old ones go, and the data's own FormIDs are written unchanged; set
/// FormLinks to the new ones to have them follow the master list again, best after Data (see there). To take over
/// another record's reflection, copy the whole object (DeepCopyIn).
/// </summary>
public partial class Reflection
{
    private MemorySlice<byte> _data = Array.Empty<byte>();

    /// <summary>
    /// The subrecord's exact bytes. Replacing them clears <see cref="FormLinks"/> when these were the links of the old
    /// bytes and the new ones hold other FormIDs; the same FormIDs keep them, whatever else has changed. Links that were
    /// set for the new bytes beforehand stay too, unless every one has the ID of the old link at its place (then only the
    /// plugin differs, which the bytes alone don't tell). Setting them after Data always holds.
    /// </summary>
    public MemorySlice<byte> Data
    {
        get => _data;
        set
        {
            // The old links would be written over the new data's FormIDs
            if (FormLinks.Count > 0
                && ReflectionMixIn.AreLinksOfOldData(FormLinks, ReflectionMixIn.StoredFormIds(_data), ReflectionMixIn.StoredFormIds(value)))
            {
                FormLinks.Clear();
            }
            _data = value;
        }
    }

    [DebuggerBrowsable(DebuggerBrowsableState.Never)]
    ReadOnlyMemorySlice<byte> IReflectionGetter.Data => Data;
}

public static partial class ReflectionMixIn
{
    /// <summary>A parsed view of the reflection data, or null if the bytes aren't a reflection blob.</summary>
    /// <param name="item">The reflection field</param>
    /// <param name="textEncoding">How the text values in it are read; Latin-1 when none is given</param>
    public static ReflectionData? Parse(this IReflectionGetter item, Mutagen.Bethesda.Strings.IMutagenEncoding? textEncoding = null) =>
        ReflectionData.TryParse(item.Data, textEncoding);

    /// <summary>The FormIDs in the data as they are stored, in order</summary>
    internal static uint[] StoredFormIds(ReadOnlySpan<byte> data)
    {
        var locations = ReflectionData.FindFormIds(data);
        var ret = new uint[locations.Count];
        for (int i = 0; i < ret.Length; i++)
        {
            ret[i] = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(locations[i].Position));
        }
        return ret;
    }

    /// <summary>
    /// Whether the links beside data that is being replaced are those of the old data, and so have to go: they are as many
    /// as its FormIDs, and the new data holds other ones. In an object initializer that sets the links first there is no
    /// old data. Links that a caller has set for the new data have its IDs (LMSW 0008E0:Starfield.esm given the links of
    /// 0008FC and then its data) and stay. When they have those of the old data as well, only master indexes differ:
    /// nothing here tells whose links they are, and the new data is written as it was given.
    /// </summary>
    internal static bool AreLinksOfOldData(
        IReadOnlyList<IFormLinkGetter<IStarfieldMajorRecordGetter>> links,
        ReadOnlySpan<uint> oldFormIds,
        ReadOnlySpan<uint> newFormIds)
    {
        return links.Count == oldFormIds.Length
               && !oldFormIds.SequenceEqual(newFormIds)
               && (HaveIdsOf(links, oldFormIds) || !HaveIdsOf(links, newFormIds));
    }

    /// <summary>Whether each link has the ID of the stored FormID at its place, whatever master that one's index means</summary>
    private static bool HaveIdsOf(IReadOnlyList<IFormLinkGetter<IStarfieldMajorRecordGetter>> links, ReadOnlySpan<uint> formIds)
    {
        if (links.Count != formIds.Length) return false;
        for (int i = 0; i < formIds.Length; i++)
        {
            var formId = new FormID(formIds[i]);
            var id = formId.FullMasterIndex switch
            {
                FormID.SmallMasterMarker => formId.LightId,
                FormID.MediumMasterMarker => formId.MediumId,
                _ => formId.FullId,
            };
            if (links[i].FormKey.ID != id) return false;
        }
        return true;
    }

    internal static IReadOnlyList<IFormLinkGetter<IStarfieldMajorRecordGetter>> ReadFormLinks(
        ReadOnlySpan<byte> data,
        IReadOnlySeparatedMasterPackage masters)
    {
        return ReadFormLinks(data, ReflectionData.FindFormIds(data), masters);
    }

    internal static IReadOnlyList<IFormLinkGetter<IStarfieldMajorRecordGetter>> ReadFormLinks(
        ReadOnlySpan<byte> data,
        IReadOnlyList<ReflectionFormIdLocation> locations,
        IReadOnlySeparatedMasterPackage masters)
    {
        if (locations.Count == 0) return Array.Empty<IFormLinkGetter<IStarfieldMajorRecordGetter>>();
        var ret = new IFormLinkGetter<IStarfieldMajorRecordGetter>[locations.Count];
        for (int i = 0; i < ret.Length; i++)
        {
            ret[i] = new FormLink<IStarfieldMajorRecordGetter>(
                FormKeyBinaryTranslation.Instance.Parse(data.Slice(locations[i].Position, 4), masters));
        }
        return ret;
    }
}

partial class ReflectionBinaryCreateTranslation
{
    public static partial void CustomBinaryEndImport(MutagenFrame frame, IReflection obj)
    {
        var data = obj.Data;
        var locations = ReflectionData.FindFormIds(data);
        obj.FormLinks.SetTo(ReflectionMixIn.ReadFormLinks(data, locations, frame.MetaData.MasterReferences));
        if (!ValuePositionRecorder.On) return;
        // C83: each link is the 4 bytes of a FormID inside Data, which was read just before (it ends here)
        var dataStart = ValuePositionRecorder.Pos(frame) - data.Length;
        ValuePositionRecorder.ListFrom(nameof(obj.FormLinks), dataStart);
        for (int i = 0; i < locations.Count; i++)
        {
            ValuePositionRecorder.ItemAt(i, dataStart + locations[i].Position, 4);
        }
        ValuePositionRecorder.End(frame);
    }
}

partial class ReflectionBinaryWriteTranslation
{
    public static partial void CustomBinaryEndExport(MutagenWriter writer, IReflectionGetter obj)
    {
        var links = obj.FormLinks;
        if (links.Count == 0) return;
        var data = obj.Data;
        var locations = ReflectionData.FindFormIds(data);
        if (locations.Count != links.Count)
        {
            throw new ArgumentException(
                $"Reflection data holds {locations.Count} FormIDs but FormLinks has {links.Count}. "
                + "Set FormLinks to match Data, or clear them to write Data's own FormIDs.");
        }
        // Data has just been written, so its bytes end at the writer's position.
        // Each FormID in it is written again from its FormKey, with the master list of the plugin being written.
        var end = writer.Position;
        var start = end - data.Length;
        for (int i = 0; i < locations.Count; i++)
        {
            writer.Position = start + locations[i].Position;
            if (OwnSizeForm(writer, links[i].FormKey) is { } own)
            {
                writer.Write(own);
            }
            else
            {
                FormKeyBinaryTranslation.Instance.Write(writer, links[i]);
            }
        }
        writer.Position = end;
    }

    /// <summary>
    /// A link to the plugin's own record, when the plugin being written is Medium: the FormID in the Medium form (FD, then
    /// its index among its Medium masters, then the ID), or null to write it as any link. Reflection data in the Medium
    /// plugins stores the plugin's own records this way (kgcdoom.esm, no Medium master: FD0076CA; sfta04.esm, one Medium
    /// master: FD0152D9); a Small plugin's stores the full index (N12_EnergyShields.esm EffectSequence 000881:
    /// 010008D6), so a Small plugin's links are written as any link. The game reading the other form inside reflection
    /// data is not shown. The size and index come from the plugin being written.
    /// </summary>
    internal static uint? OwnSizeForm(MutagenWriter writer, FormKey formKey)
    {
        if (writer.MetaData.SeparatedMasterPackage is not SeparatedMasterPackage masters) return null;
        if (formKey.ModKey != masters.CurrentMod || masters.OwnHeaderStyle != MasterStyle.Medium) return null;
        var marker = FormID.MediumMasterMarker;
        foreach (var form in masters.EnumerateStoredForms(formKey))
        {
            if (form.Raw >> 24 == marker) return form.Raw;
        }
        return null;
    }
}

partial class ReflectionBinaryOverlay
{
    private IReadOnlyList<IFormLinkGetter<IStarfieldMajorRecordGetter>>? _formLinks;

    public IReadOnlyList<IFormLinkGetter<IStarfieldMajorRecordGetter>> FormLinks =>
        _formLinks ??= ReflectionMixIn.ReadFormLinks(Data, _package.MetaData.MasterReferences);
}
