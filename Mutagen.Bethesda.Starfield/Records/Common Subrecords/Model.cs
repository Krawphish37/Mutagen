using System.Buffers.Binary;
using Mutagen.Bethesda.Starfield.Internals;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Binary.Headers;
using Mutagen.Bethesda.Plugins.Binary.Overlay;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Mutagen.Bethesda.Plugins.Records;
using Mutagen.Bethesda.Strings;
using Noggog;

namespace Mutagen.Bethesda.Starfield;

public partial class Model
{
    [Flags]
    public enum Flag
    {
        HasFaceBonesModel = 0x01,
        /// <summary>
        /// The model uses its own material swap (MOLM) in place of the object's. The Creation Kit's checkbox for this
        /// bit, in "Select Model and Optional Material Swap", is labelled "Support Model Only Swap" (its handler sets
        /// and clears 0x02, CK +ECF580); the game takes the model's own layered swaps when the bit is set (+4452C0,
        /// +566A00). Was HasFirstPersonModel, a name no code supports.
        /// </summary>
        SupportModelOnlySwap = 0x02
    }
}

public partial class ModelMaterialPermutationEntry
{
    /// <summary>One material of a permutation in an old MOLM (below form version 259)</summary>
    internal static ModelMaterialPermutationEntry ReadMolm(ReadOnlySpan<byte> data, ref int pos, int formVersion, IMutagenEncoding encoding)
    {
        var entry = new ModelMaterialPermutationEntry { MeshPart = MaterialSwapsBinary.ReadString(data, ref pos, encoding) };
        if (formVersion < MaterialSwapsBinary.MaterialIdFrom)
        {
            entry.MaterialPath = MaterialSwapsBinary.ReadString(data, ref pos, encoding);
            return entry;
        }
        entry.FileHash = BinaryPrimitives.ReadUInt32LittleEndian(data[pos..]);
        var extension = data.Slice(pos + 4, 4);
        var end = extension.IndexOf((byte)0);
        entry.Extension = encoding.GetString(end < 0 ? extension : extension[..end]);
        entry.FolderHash = BinaryPrimitives.ReadUInt32LittleEndian(data[(pos + 8)..]);
        pos += 12;
        return entry;
    }
}

public partial class ModelMaterialPermutation
{
    /// <summary>One permutation in an old MOLM (below form version 259): its materials, counted</summary>
    internal static ModelMaterialPermutation ReadMolm(ReadOnlySpan<byte> data, ref int pos, string name, int formVersion, IMutagenEncoding encoding)
    {
        var permutation = new ModelMaterialPermutation { Name = name };
        var count = BinaryPrimitives.ReadUInt16LittleEndian(data[pos..]);
        pos += 2;
        for (int i = 0; i < count; i++)
        {
            permutation.Materials.Add(ModelMaterialPermutationEntry.ReadMolm(data, ref pos, formVersion, encoding));
        }
        return permutation;
    }
}

/// <summary>
/// MOLM (and MLM1 to MLM4) by the record's form version, as the game's model reader (+5EF850) takes it
/// (roundtrip/overnight/ol, item 4). Shared by Model and ArmorModel.
/// </summary>
internal static class MaterialSwapsBinary
{
    /// <summary>Below this form version MOLM holds material permutations, not swaps</summary>
    public const int SwapsFrom = 0x103;
    /// <summary>From this form version the permutations are counted and named</summary>
    public const int NamedPermutationsFrom = 0xEE;
    /// <summary>From this form version a permutation's material is a 12-byte id, below it a path</summary>
    public const int MaterialIdFrom = 0xCE;
    /// <summary>A second counted list of 4-byte values the game skips, from 279 to 348</summary>
    public const int SecondListFrom = 0x117;
    public const int SecondListTo = 0x15C;

    public static bool HoldsPermutations(int? formVersion) => formVersion is < SwapsFrom;
    public static bool HasSecondList(int? formVersion) => formVersion is >= SecondListFrom and <= SecondListTo;

    internal static string ReadString(ReadOnlySpan<byte> data, ref int pos, IMutagenEncoding encoding)
    {
        var length = BinaryPrimitives.ReadUInt16LittleEndian(data[pos..]);
        pos += 2;
        var ret = encoding.GetString(data.Slice(pos, length));
        pos += length;
        return ret;
    }

    /// <summary>The permutations one MOLM below form version 259 holds</summary>
    public static IEnumerable<ModelMaterialPermutation> ReadPermutations(ReadOnlySpan<byte> content, int formVersion, IMutagenEncoding encoding)
    {
        var ret = new List<ModelMaterialPermutation>();
        int pos = 0;
        if (formVersion < NamedPermutationsFrom)
        {
            ret.Add(ModelMaterialPermutation.ReadMolm(content, ref pos, string.Empty, formVersion, encoding));
            return ret;
        }
        var count = BinaryPrimitives.ReadUInt16LittleEndian(content);
        pos += 2;
        for (int i = 0; i < count; i++)
        {
            var name = ReadString(content, ref pos, encoding);
            ret.Add(ModelMaterialPermutation.ReadMolm(content, ref pos, name, formVersion, encoding));
        }
        return ret;
    }

    private static void WriteString(MutagenWriter writer, string? value)
    {
        writer.Write(value ?? string.Empty, StringBinaryType.PrependLengthUShort, encoding: writer.MetaData.Encodings.NonTranslated);
    }

    private static void WriteMaterials(MutagenWriter writer, IModelMaterialPermutationGetter permutation, int formVersion)
    {
        writer.Write(checked((ushort)permutation.Materials.Count));
        foreach (var entry in permutation.Materials)
        {
            WriteString(writer, entry.MeshPart);
            if (formVersion < MaterialIdFrom)
            {
                WriteString(writer, entry.MaterialPath);
                continue;
            }
            writer.Write(entry.FileHash);
            Span<byte> extension = stackalloc byte[4];
            writer.MetaData.Encodings.NonTranslated.GetBytes((entry.Extension ?? string.Empty).AsSpan(0, Math.Min(4, entry.Extension?.Length ?? 0)), extension);
            writer.Write(extension);
            writer.Write(entry.FolderHash);
        }
    }

    private static void WriteSwaps(MutagenWriter writer, RecordType type, IReadOnlyList<IFormLinkGetter<ILayeredMaterialSwapGetter>> swaps, int? formVersion)
    {
        using (HeaderExport.Subrecord(writer, type))
        {
            writer.Write(checked((ushort)swaps.Count));
            foreach (var swap in swaps)
            {
                FormLinkBinaryTranslation.Instance.Write(writer: writer, item: swap);
            }
            if (HasSecondList(formVersion))
            {
                // The second list the game skips: not kept, written empty
                writer.Write((ushort)0);
            }
        }
    }

    public static void Write(
        MutagenWriter writer,
        RecordType type,
        IReadOnlyList<IFormLinkGetter<ILayeredMaterialSwapGetter>>? swaps,
        IReadOnlyList<IFormLinkGetter<ILayeredMaterialSwapGetter>>? swaps2,
        IReadOnlyList<IModelMaterialPermutationGetter>? permutations)
    {
        int? formVersion = writer.MetaData.FormVersion;
        if (HoldsPermutations(formVersion))
        {
            // Swaps have no place in these forms
            if (permutations is not { Count: > 0 }) return;
            var version = formVersion!.Value;
            if (version >= NamedPermutationsFrom)
            {
                using (HeaderExport.Subrecord(writer, type))
                {
                    writer.Write(checked((ushort)permutations.Count));
                    foreach (var permutation in permutations)
                    {
                        WriteString(writer, permutation.Name);
                        WriteMaterials(writer, permutation, version);
                    }
                }
                return;
            }
            // One unnamed permutation per MOLM
            foreach (var permutation in permutations)
            {
                using (HeaderExport.Subrecord(writer, type))
                {
                    WriteMaterials(writer, permutation, version);
                }
            }
            return;
        }
        if (swaps != null) WriteSwaps(writer, type, swaps, formVersion);
        if (swaps2 != null) WriteSwaps(writer, type, swaps2, formVersion);
    }

    /// <summary>
    /// Reads one MOLM from the frame (at its header) for a full import. Returns which list it filled: 1, 2, or 0 for
    /// permutations; -1 (nothing read) when both lists are already filled.
    /// </summary>
    public static int Fill(
        MutagenFrame frame,
        Func<ExtendedList<IFormLinkGetter<ILayeredMaterialSwapGetter>>?> getSwaps,
        Action<ExtendedList<IFormLinkGetter<ILayeredMaterialSwapGetter>>> setSwaps,
        Func<ExtendedList<IFormLinkGetter<ILayeredMaterialSwapGetter>>?> getSwaps2,
        Action<ExtendedList<IFormLinkGetter<ILayeredMaterialSwapGetter>>> setSwaps2,
        Func<ExtendedList<ModelMaterialPermutation>?> getPermutations,
        Action<ExtendedList<ModelMaterialPermutation>> setPermutations)
    {
        int? formVersion = frame.MetaData.FormVersion;
        if (HoldsPermutations(formVersion))
        {
            var subrecord = frame.ReadSubrecord();
            var list = getPermutations() ?? new ExtendedList<ModelMaterialPermutation>();
            list.AddRange(ReadPermutations(subrecord.Content, formVersion!.Value, frame.MetaData.Encodings.NonTranslated));
            setPermutations(list);
            return 0;
        }
        var which = getSwaps() == null ? 1 : getSwaps2() == null ? 2 : -1;
        if (which < 0) return -1;
        var header = frame.ReadSubrecordHeader();
        var end = frame.Position + header.ContentLength;
        if (ValuePositionRecorder.On) ValuePositionRecorder.List(frame, which == 1 ? "MaterialSwaps" : "MaterialSwaps2");
        var swaps = ListBinaryTranslation<IFormLinkGetter<ILayeredMaterialSwapGetter>>.Instance.Parse(
                amount: ValuePositionRecorder.Counted(frame, frame.ReadUInt16(), 2),
                reader: frame,
                transl: FormLinkBinaryTranslation.Instance.Parse)
            .CastExtendedList<IFormLinkGetter<ILayeredMaterialSwapGetter>>();
        if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
        // 279 to 348: the second list, skipped
        frame.Position = end;
        if (which == 1) setSwaps(swaps); else setSwaps2(swaps);
        return which;
    }

    /// <summary>
    /// Reads one MOLM from the overlay stream (at its header). Returns which list it filled, as <see cref="Fill"/>.
    /// </summary>
    public static int Parse(
        OverlayStream stream,
        BinaryOverlayFactoryPackage package,
        bool haveSwaps,
        bool haveSwaps2,
        out IReadOnlyList<IFormLinkGetter<ILayeredMaterialSwapGetter>>? swaps,
        List<ModelMaterialPermutation> permutations)
    {
        swaps = null;
        int? formVersion = package.FormVersion?.FormVersion;
        if (HoldsPermutations(formVersion))
        {
            var subrecord = stream.ReadSubrecord();
            permutations.AddRange(ReadPermutations(subrecord.Content, formVersion!.Value, package.MetaData.Encodings.NonTranslated));
            return 0;
        }
        var which = !haveSwaps ? 1 : !haveSwaps2 ? 2 : -1;
        if (which < 0) return -1;
        var header = stream.ReadSubrecordHeader();
        var end = stream.Position + header.ContentLength;
        var count = stream.ReadUInt16();
        swaps = BinaryOverlayList.FactoryByCountLength<IFormLinkGetter<ILayeredMaterialSwapGetter>>(
            stream: stream,
            package: package,
            itemLength: 4,
            count: count,
            getter: (s, p) => FormLinkBinaryTranslation.Instance.OverlayFactory<ILayeredMaterialSwapGetter>(p, s));
        stream.Position = end;
        return which;
    }
}

partial class ModelBinaryCreateTranslation
{
    public static partial ParseResult FillBinaryMaterialSwapsLogicCustom(MutagenFrame frame, IModel item, PreviousParse lastParsed)
    {
        var which = MaterialSwapsBinary.Fill(frame,
            () => item.MaterialSwaps, x => item.MaterialSwaps = x,
            () => item.MaterialSwaps2, x => item.MaterialSwaps2 = x,
            () => item.MaterialPermutations, x => item.MaterialPermutations = x);
        // A further MOLM may follow until both lists are filled
        return which switch
        {
            -1 => ParseResult.Stop,
            _ => (int)Model_FieldIndex.TextureFileHashes,
        };
    }
}

partial class ModelBinaryWriteTranslation
{
    public static partial void WriteBinaryMaterialSwapsLogicCustom(MutagenWriter writer, IModelGetter item, TypedWriteParams translationParams)
    {
        MaterialSwapsBinary.Write(writer, translationParams.ConvertToCustom(RecordTypes.MOLM), item.MaterialSwaps, item.MaterialSwaps2, item.MaterialPermutations);
    }
}

partial class ModelBinaryOverlay
{
    private List<ModelMaterialPermutation>? _materialPermutations;
    public IReadOnlyList<IFormLinkGetter<ILayeredMaterialSwapGetter>>? MaterialSwaps { get; private set; }
    public IReadOnlyList<IFormLinkGetter<ILayeredMaterialSwapGetter>>? MaterialSwaps2 { get; private set; }
    public IReadOnlyList<IModelMaterialPermutationGetter>? MaterialPermutations => _materialPermutations;

    public partial ParseResult MaterialSwapsLogicCustomParse(OverlayStream stream, int offset, PreviousParse lastParsed)
    {
        var permutations = _materialPermutations ?? new List<ModelMaterialPermutation>();
        var which = MaterialSwapsBinary.Parse(stream, _package, MaterialSwaps != null, MaterialSwaps2 != null, out var swaps, permutations);
        switch (which)
        {
            case -1: return ParseResult.Stop;
            case 0: _materialPermutations = permutations; return (int)Model_FieldIndex.TextureFileHashes;
            case 1: MaterialSwaps = swaps; return (int)Model_FieldIndex.TextureFileHashes;
            default: MaterialSwaps2 = swaps; return (int)Model_FieldIndex.TextureFileHashes;
        }
    }
}

partial class ArmorModelBinaryCreateTranslation
{
    public static partial ParseResult FillBinaryMaterialSwapsLogicCustom(MutagenFrame frame, IArmorModel item, PreviousParse lastParsed)
    {
        var which = MaterialSwapsBinary.Fill(frame,
            () => item.MaterialSwaps, x => item.MaterialSwaps = x,
            () => item.MaterialSwaps2, x => item.MaterialSwaps2 = x,
            () => item.MaterialPermutations, x => item.MaterialPermutations = x);
        return which switch
        {
            -1 => ParseResult.Stop,
            _ => (int)ArmorModel_FieldIndex.TextureFileHashes,
        };
    }
}

partial class ArmorModelBinaryWriteTranslation
{
    public static partial void WriteBinaryMaterialSwapsLogicCustom(MutagenWriter writer, IArmorModelGetter item, TypedWriteParams translationParams)
    {
        MaterialSwapsBinary.Write(writer, translationParams.ConvertToCustom(RecordTypes.MOLM), item.MaterialSwaps, item.MaterialSwaps2, item.MaterialPermutations);
    }
}

partial class ArmorModelBinaryOverlay
{
    private List<ModelMaterialPermutation>? _materialPermutations;
    public IReadOnlyList<IFormLinkGetter<ILayeredMaterialSwapGetter>>? MaterialSwaps { get; private set; }
    public IReadOnlyList<IFormLinkGetter<ILayeredMaterialSwapGetter>>? MaterialSwaps2 { get; private set; }
    public IReadOnlyList<IModelMaterialPermutationGetter>? MaterialPermutations => _materialPermutations;

    public partial ParseResult MaterialSwapsLogicCustomParse(OverlayStream stream, int offset, PreviousParse lastParsed)
    {
        var permutations = _materialPermutations ?? new List<ModelMaterialPermutation>();
        var which = MaterialSwapsBinary.Parse(stream, _package, MaterialSwaps != null, MaterialSwaps2 != null, out var swaps, permutations);
        switch (which)
        {
            case -1: return ParseResult.Stop;
            case 0: _materialPermutations = permutations; return (int)ArmorModel_FieldIndex.TextureFileHashes;
            case 1: MaterialSwaps = swaps; return (int)ArmorModel_FieldIndex.TextureFileHashes;
            default: MaterialSwaps2 = swaps; return (int)ArmorModel_FieldIndex.TextureFileHashes;
        }
    }
}
