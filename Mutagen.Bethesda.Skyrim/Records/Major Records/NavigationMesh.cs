using System.Buffers.Binary;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Binary.Headers;
using Mutagen.Bethesda.Plugins.Binary.Overlay;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Mutagen.Bethesda.Plugins.Records;
using Mutagen.Bethesda.Skyrim.Internals;
using Noggog;

namespace Mutagen.Bethesda.Skyrim;

public partial class NavigationMesh
{
    [Flags]
    public enum MajorFlag : uint
    {
        AutoGen = 0x0400_0000,
        NavmeshGenCell = 0x8000_0000,
    }
}

// ONAM is one or more FormIDs on 462 of the 463 navmeshes of Skyrim.esm that have it. 01CD4A holds 128 bytes that are
// something else (they start 0, 2, 3, 5, 25, 3F as numbers): taken as links they would be changed when masters move, so
// they are kept as bytes. A list is taken as links when every entry can be a record's FormID: its number is 800 or more.
// One entry alone is a link whatever its number: the game's own records go below 800, and so can a light plugin's.
partial class NavigationMeshBinaryCreateTranslation
{
    internal static bool AreFormIDs(ReadOnlySpan<byte> content)
    {
        if (content.Length == 0 || content.Length % 4 != 0) return false;
        if (content.Length == 4) return true;
        for (var i = 0; i < content.Length; i += 4)
        {
            if ((BinaryPrimitives.ReadUInt32LittleEndian(content.Slice(i)) & 0xFF_FFFF) < 0x800) return false;
        }
        return true;
    }

    internal static IEnumerable<IFormLinkGetter<ISkyrimMajorRecordGetter>> ReadLinks(ReadOnlyMemorySlice<byte> content, ParsingMeta meta)
    {
        for (var i = 0; i < content.Length; i += 4)
        {
            yield return new FormLink<ISkyrimMajorRecordGetter>(
                FormKeyBinaryTranslation.Instance.Parse(content.Span.Slice(i, 4), meta.MasterReferences));
        }
    }

    public static partial void FillBinaryONAMCustom(MutagenFrame frame, INavigationMeshInternal item, PreviousParse lastParsed)
    {
        var content = frame.ReadSubrecord(RecordTypes.ONAM).Content;
        if (AreFormIDs(content))
        {
            item.ONAM = new ExtendedList<IFormLinkGetter<ISkyrimMajorRecordGetter>>(ReadLinks(content, frame.MetaData));
            // A second ONAM replaces the first, as in the overlay
            item.ONAMUnknown = null;
        }
        else
        {
            item.ONAMUnknown = content.ToArray();
            item.ONAM = null;
        }
    }
}

partial class NavigationMeshBinaryWriteTranslation
{
    public static partial void WriteBinaryONAMCustom(MutagenWriter writer, INavigationMeshGetter item)
    {
        if (item.ONAM is { } links)
        {
            if (item.ONAMUnknown.HasValue)
            {
                throw new ArgumentException("A navigation mesh's ONAM is either links or ONAMUnknown's bytes, not both.");
            }
            using (HeaderExport.Subrecord(writer, RecordTypes.ONAM))
            {
                foreach (var link in links) FormLinkBinaryTranslation.Instance.Write(writer, link);
            }
        }
        else if (item.ONAMUnknown is { } bytes)
        {
            using (HeaderExport.Subrecord(writer, RecordTypes.ONAM))
            {
                writer.Write(bytes);
            }
        }
    }
}

partial class NavigationMeshBinaryOverlay
{
    private ReadOnlyMemorySlice<byte>? _onam;

    public IReadOnlyList<IFormLinkGetter<ISkyrimMajorRecordGetter>>? ONAM =>
        _onam is { } content && NavigationMeshBinaryCreateTranslation.AreFormIDs(content)
            ? NavigationMeshBinaryCreateTranslation.ReadLinks(content, _package.MetaData).ToArray()
            : null;

    public ReadOnlyMemorySlice<byte>? ONAMUnknown =>
        _onam is { } content && !NavigationMeshBinaryCreateTranslation.AreFormIDs(content) ? content : default(ReadOnlyMemorySlice<byte>?);

    partial void ONAMCustomParse(OverlayStream stream, int finalPos, int offset, RecordType type, PreviousParse lastParsed)
    {
        _onam = stream.ReadSubrecord(RecordTypes.ONAM).Content;
    }
}
