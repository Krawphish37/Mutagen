using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Masters;
using Mutagen.Bethesda.Plugins.Records;

namespace Mutagen.Bethesda.Plugins.Binary.Translations;

public class FormLinkOrIndexBinaryTranslation
{
    public static FormLinkOrIndexBinaryTranslation Instance = new();
    
    public void Write<T>(
        MutagenWriter writer,
        IFormLinkOrIndexGetter<T> item)
        where T : class, IMajorRecordGetter
    {
        if (!item.UsesLink() && !FormLinkOrIndex<T>.HoldsFormID(item))
        {
            writer.Write(item.Index ?? 0);
        }
        else
        {
            FormKeyBinaryTranslation.Instance.Write(
                writer,
                item.Link);
        }
    }

    private static bool IsPastTheList(uint raw, IReadOnlySeparatedMasterPackage masters) =>
        masters is SeparatedMasterPackage separated
            ? separated.Classify(raw, out _) == StoredFormIdForm.PastTheList
            : raw >> 24 > masters.Raw.Masters.Count;

    public void ParseInto<T>(
        MutagenFrame reader,
        IFormLinkOrIndex<T> item)
        where T : class, IMajorRecordGetter
    {
        var raw = reader.GetUInt32();
        item.Index = raw;
        item.Link.SetTo(FormLinkBinaryTranslation.Instance.Parse(reader));
        if (item is FormLinkOrIndex<T> value) value.ReadPastTheList = IsPastTheList(raw, reader.MetaData.MasterReferences);
    }
}