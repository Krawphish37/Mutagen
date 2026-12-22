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
/// link enumeration and remapping like any other link. When you replace <see cref="IReflectionGetter.Data"/>, set
/// FormLinks to match it, or clear them to write the data's own FormIDs unchanged.
/// </summary>
public partial class Reflection
{
}

public static partial class ReflectionMixIn
{
    /// <summary>A parsed view of the reflection data, or null if the bytes aren't a reflection blob.</summary>
    /// <param name="item">The reflection field</param>
    /// <param name="textEncoding">How the text values in it are read; Latin-1 when none is given</param>
    public static ReflectionData? Parse(this IReflectionGetter item, Mutagen.Bethesda.Strings.IMutagenEncoding? textEncoding = null) =>
        ReflectionData.TryParse(item.Data, textEncoding);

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
