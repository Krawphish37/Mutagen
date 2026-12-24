using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Mutagen.Bethesda.Plugins.Records;
using Mutagen.Bethesda.Plugins.Records.Internals;
using Noggog;
using System.Diagnostics;
using Mutagen.Bethesda.Plugins;

namespace Mutagen.Bethesda.Fallout4;

public partial class Fallout4ModHeader
{
    [Flags]
    public enum HeaderFlag
    {
        Master = 0x0000_0001,
        Localized = 0x0000_0080,
        Small = 0x0000_0200,
    }

    [DebuggerBrowsable(DebuggerBrowsableState.Never)]
    int IModHeaderCommon.RawFlags
    {
        get => (int)this.Flags;
        set => this.Flags = (HeaderFlag)value;
    }

    [DebuggerBrowsable(DebuggerBrowsableState.Never)]
    uint IModHeaderCommon.NumRecords
    {
        get => this.Stats.NumRecords;
        set => this.Stats.NumRecords = value;
    }

    [DebuggerBrowsable(DebuggerBrowsableState.Never)]
    uint IModHeaderCommon.NextFormID
    {
        get => this.Stats.NextFormID;
        set => this.Stats.NextFormID = value;
    }

    [DebuggerBrowsable(DebuggerBrowsableState.Never)]
    float IModHeaderCommon.HeaderVersion
    {
        get => this.Stats.Version;
        set => this.Stats.Version = value;
    }

    IExtendedList<MasterReference> IModHeaderCommon.MasterReferences => this.MasterReferences;

    public void SetOverriddenForms(IEnumerable<FormKey>? formKeys)
    {
        if (formKeys == null)
        {
            this.OverriddenForms = null;
        }
        else
        {
            this.OverriddenForms ??= new();
            this.OverriddenForms.SetTo(formKeys.Select(f => f.ToLink<IFallout4MajorRecordGetter>()));
        }
    }
}

public partial class Fallout4ModHeader : IModHeaderTransientTypes
{
    IEnumerable<IFormLinkGetter> IModHeaderTransientTypes.TransientTypeLinks => this.TransientTypes.SelectMany(x => x.EnumerateFormLinks());

    // The numbers this game's own plugins list them under
    uint? IModHeaderTransientTypes.TransientTypeNumber(RecordType type) =>
        type == RecordTypes.DIAL ? 78
        : type == RecordTypes.SCEN ? 126
        : null;

    void IModHeaderTransientTypes.AddTransientTypeLinks(uint formType, IReadOnlyCollection<FormKey> formKeys)
    {
        // A subrecord holds 64 KB at most: the number of the type and 16,382 links
        foreach (var links in formKeys.Chunk((ushort.MaxValue - 4) / 4))
        {
            var list = this.TransientTypes.LastOrDefault(x => x.FormType == formType);
            if (list == null || list.Links.Count + links.Length > (ushort.MaxValue - 4) / 4)
            {
                list = new TransientType() { FormType = formType };
                this.TransientTypes.Add(list);
            }
            list.Links.AddRange(links.Select(x => x.ToLink<IFallout4MajorRecordGetter>()));
        }
    }
}

public partial class Fallout4ModHeader : IModHeaderInteriorCellCount
{
    void IModHeaderInteriorCellCount.SyncInteriorCellCount(IModGetter mod)
    {
        // All 50 plugins installed that have it hold the number of their cells in the top CELL group, overrides included. Of those
        // without it 225 have such cells, so none is added
        if (this.INCC == null || mod is not IFallout4ModGetter source) return;
        this.INCC = source.Cells.Records
            .SelectMany(block => block.SubBlocks)
            .Sum(subBlock => subBlock.Cells.Count);
    }
}

public partial interface IFallout4ModHeader : IModHeaderCommon
{
}

partial class Fallout4ModHeaderBinaryCreateTranslation
{
    public static partial void FillBinaryMasterReferencesCustom(MutagenFrame frame, IFallout4ModHeader item, PreviousParse lastParsed)
    {
        // C82: the masters as a list of their own (the generated step around this call is transparent for paths)
        if (ValuePositionRecorder.On) ValuePositionRecorder.List(frame, nameof(item.MasterReferences));
        item.MasterReferences.SetTo(
            ListBinaryTranslation<MasterReference>.Instance.Parse(
                reader: frame.SpawnAll(),
                triggeringRecord: RecordTypes.MAST,
                transl: MasterReference.TryCreateFromBinary));
        if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
    }
}

partial class Fallout4ModHeaderBinaryWriteTranslation
{
    public static partial void WriteBinaryMasterReferencesCustom(MutagenWriter writer, IFallout4ModHeaderGetter item)
    {
        ListBinaryTranslation<IMasterReferenceGetter>.Instance.Write(
            writer: writer,
            items: item.MasterReferences,
            transl: (MutagenWriter subWriter, IMasterReferenceGetter subItem, TypedWriteParams conv) =>
            {
                var Item = subItem;
                ((MasterReferenceBinaryWriteTranslation)((IBinaryItem)Item).BinaryWriteTranslator).Write(
                    item: Item,
                    writer: subWriter,
                    translationParams: conv);
            });
    }
}

partial class Fallout4ModHeaderSetterCommon
{
    // Left as it is, as that of every record
    private static void FormVersionCustomClear(IFallout4ModHeader item) { }
}
