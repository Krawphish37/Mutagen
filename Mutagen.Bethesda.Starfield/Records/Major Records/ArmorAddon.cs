using System.Runtime.CompilerServices;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Binary.Headers;
using Mutagen.Bethesda.Plugins.Binary.Overlay;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Mutagen.Bethesda.Plugins.Records;
using Mutagen.Bethesda.Starfield.Internals;
using Noggog;

namespace Mutagen.Bethesda.Starfield;

partial class ArmorAddon
{
    [Flags]
    public enum MajorFlag
    {
        NoUnderarmorScaling = 0x0000_0040,
        IsSkin = 0x0000_0080,
        IsSkinHands = 0x0000_0100,
        NoModel = 0x0000_0400,
        HiResFirstPersonOnly = 0x4000_0000
    }
}

/// <summary>
/// The BSMP blocks at the end of an ARMA: BSMP (an int32, 0 male, 1 female), then that sex's bone scale modifiers (BSMB
/// then BSMS) and bone modifiers (BNAM), until the next BSMP (the game's loader +A77370).
/// </summary>
internal static class ArmorAddonBoneData
{
    public const int Male = 0;
    public const int Female = 1;

    // Per record read: the BSMP markers met (bit 0 male, bit 1 female) and the sex the last one set. A record that
    // holds one sex's marker only (starfield_crowd_overhaul_z.esm's ARMA 000DB8 has a male BSMP and no female one) is
    // written back that way while the other half is still empty. Not kept: a record never read, or a copy, is
    // written with both.
    private sealed class ReadState
    {
        public byte Seen;
        public int? Sex = Male;
    }

    private static readonly ConditionalWeakTable<object, ReadState> _read = new();

    /// <summary>
    /// The sex the subrecords from here on belong to: a BSMP's (read here, at the stream's position), or the last
    /// one's, male before the first. Null for a BSMP of another value: what follows it is not read (as the generated
    /// reader did; the game would index past its two slots).
    /// </summary>
    public static int? Enter(object record, RecordType next, ReadOnlySpan<byte> bsmpContent)
    {
        var state = _read.GetValue(record, _ => new ReadState());
        if (next != RecordTypes.BSMP) return state.Sex;
        var value = bsmpContent.Length >= 4 ? BitConverter.ToInt32(bsmpContent) : -1;
        state.Sex = value is Male or Female ? value : null;
        if (state.Sex is { } sex) state.Seen |= (byte)(1 << sex);
        return state.Sex;
    }

    /// <summary>Whether to write a sex's block</summary>
    private static bool Writes(object record, int sex, int scaleCount, int modifierCount)
    {
        if (scaleCount > 0 || modifierCount > 0) return true;
        return !_read.TryGetValue(record, out var state) || (state.Seen & (1 << sex)) != 0;
    }

    public static void Write(MutagenWriter writer, IArmorAddonGetter item)
    {
        WriteHalf(writer, item, Male, item.BoneScaleModifiers.Male, item.BoneDataModifiers.Male);
        WriteHalf(writer, item, Female, item.BoneScaleModifiers.Female, item.BoneDataModifiers.Female);
    }

    private static void WriteHalf(
        MutagenWriter writer,
        IArmorAddonGetter item,
        int sex,
        IReadOnlyList<IArmorAddonBoneScaleModifierGetter> scales,
        IReadOnlyList<IFormLinkGetter<IBoneModifierGetter>> modifiers)
    {
        if (!Writes(item, sex, scales.Count, modifiers.Count)) return;
        using (HeaderExport.Subrecord(writer, RecordTypes.BSMP))
        {
            writer.Write(sex);
        }
        foreach (var scale in scales)
        {
            ((ArmorAddonBoneScaleModifierBinaryWriteTranslation)((IBinaryItem)scale).BinaryWriteTranslator).Write(
                item: scale,
                writer: writer);
        }
        foreach (var modifier in modifiers)
        {
            FormLinkBinaryTranslation.Instance.Write(writer: writer, item: modifier, header: RecordTypes.BNAM);
        }
    }
}

partial class ArmorAddonBinaryCreateTranslation
{
    public static partial ParseResult FillBinaryBoneDataLogicCustom(MutagenFrame frame, IArmorAddonInternal item, PreviousParse lastParsed)
    {
        // Entered at a BSMP, or at a pair or BNAM of the sex the last BSMP set; that sex's subrecords follow
        var reader = new MutagenFrame(frame.Reader);
        var next = HeaderTranslation.GetNextRecordType(reader.Reader);
        int? entered;
        if (next == RecordTypes.BSMP)
        {
            var marker = reader.ReadSubrecord(RecordTypes.BSMP);
            entered = ArmorAddonBoneData.Enter(item, next, marker.Content);
        }
        else
        {
            entered = ArmorAddonBoneData.Enter(item, next, default);
        }
        if (entered is not { } sex)
        {
            // After a BSMP of another value: dropped, as the generated reader dropped them
            if (next != RecordTypes.BSMP) reader.ReadSubrecord();
            return (int)ArmorAddon_FieldIndex.BoneDataModifiers;
        }
        var scales = sex == ArmorAddonBoneData.Male ? item.BoneScaleModifiers.Male : item.BoneScaleModifiers.Female;
        var modifiers = sex == ArmorAddonBoneData.Male ? item.BoneDataModifiers.Male : item.BoneDataModifiers.Female;
        var itemParams = default(TypedParseParams).ShortCircuit();
        var header = reader.MetaData.Constants.SubConstants.HeaderLength;
        while (!reader.Complete && reader.Remaining >= header)
        {
            var type = HeaderTranslation.GetNextRecordType(reader.Reader);
            if (type == RecordTypes.BSMB || type == RecordTypes.BSMS)
            {
                var startingPos = reader.Position;
                if (ArmorAddonBoneScaleModifier.TryCreateFromBinary(reader, out var scale, itemParams))
                {
                    scales.Add(scale);
                }
                if (reader.Position == startingPos) break;
            }
            else if (type == RecordTypes.BNAM)
            {
                // Noted as the generated reader of the gendered list noted it (BoneDataModifiers, then the half)
                if (ValuePositionRecorder.On)
                {
                    ValuePositionRecorder.Field(reader, "BoneDataModifiers");
                    ValuePositionRecorder.Field(reader, sex == ArmorAddonBoneData.Male ? "Male" : "Female");
                }
                modifiers.AddRange(ListBinaryTranslation<IFormLinkGetter<IBoneModifierGetter>>.Instance.Parse(
                    reader: reader,
                    triggeringRecord: RecordTypes.BNAM,
                    transl: FormLinkBinaryTranslation.Instance.Parse));
                if (ValuePositionRecorder.On)
                {
                    ValuePositionRecorder.End(reader);
                    ValuePositionRecorder.End(reader);
                }
            }
            else
            {
                break;
            }
        }
        return (int)ArmorAddon_FieldIndex.BoneDataModifiers;
    }
}

partial class ArmorAddonBinaryWriteTranslation
{
    public static partial void WriteBinaryBoneDataLogicCustom(MutagenWriter writer, IArmorAddonGetter item)
    {
        ArmorAddonBoneData.Write(writer, item);
    }
}

partial class ArmorAddonBinaryOverlay
{
    private readonly GenderedItem<List<IArmorAddonBoneScaleModifierGetter>> _boneScaleModifiers = new([], []);
    private readonly GenderedItem<List<IFormLinkGetter<IBoneModifierGetter>>> _boneDataModifiers = new([], []);

    public IGenderedItemGetter<IReadOnlyList<IArmorAddonBoneScaleModifierGetter>> BoneScaleModifiers =>
        new GenderedItem<IReadOnlyList<IArmorAddonBoneScaleModifierGetter>>(_boneScaleModifiers.Male, _boneScaleModifiers.Female);

    public IGenderedItemGetter<IReadOnlyList<IFormLinkGetter<IBoneModifierGetter>>> BoneDataModifiers =>
        new GenderedItem<IReadOnlyList<IFormLinkGetter<IBoneModifierGetter>>>(_boneDataModifiers.Male, _boneDataModifiers.Female);

    public partial ParseResult BoneDataLogicCustomParse(OverlayStream stream, int offset, PreviousParse lastParsed)
    {
        var constants = _package.MetaData.Constants;
        var first = constants.Subrecord(stream.RemainingMemory);
        int? entered;
        if (first.RecordType == RecordTypes.BSMP)
        {
            stream.Position += first.TotalLength;
            entered = ArmorAddonBoneData.Enter(this, first.RecordType, first.Content);
        }
        else
        {
            entered = ArmorAddonBoneData.Enter(this, first.RecordType, default);
        }
        if (entered is not { } sex)
        {
            // After a BSMP of another value: dropped, as the generated reader dropped them
            if (first.RecordType != RecordTypes.BSMP) stream.Position += first.TotalLength;
            return (int)ArmorAddon_FieldIndex.BoneDataModifiers;
        }
        var scales = sex == ArmorAddonBoneData.Male ? _boneScaleModifiers.Male : _boneScaleModifiers.Female;
        var modifiers = sex == ArmorAddonBoneData.Male ? _boneDataModifiers.Male : _boneDataModifiers.Female;
        while (!stream.Complete && stream.Remaining >= constants.SubConstants.HeaderLength)
        {
            var mem = stream.RemainingMemory;
            var sub = constants.Subrecord(mem);
            var type = sub.RecordType;
            if (type == RecordTypes.BSMB || type == RecordTypes.BSMS)
            {
                // A pair: its name when it has one, then its values
                var length = sub.TotalLength;
                if (type == RecordTypes.BSMB && mem.Length >= length + constants.SubConstants.HeaderLength)
                {
                    var next = constants.Subrecord(mem.Slice(length));
                    if (next.RecordType == RecordTypes.BSMS) length += next.TotalLength;
                }
                scales.Add(ArmorAddonBoneScaleModifierBinaryOverlay.ArmorAddonBoneScaleModifierFactory(mem.Slice(0, length), _package));
                stream.Position += length;
            }
            else if (type == RecordTypes.BNAM)
            {
                modifiers.Add(FormLinkBinaryTranslation.Instance.OverlayFactory<IBoneModifierGetter>(_package, sub.Content));
                stream.Position += sub.TotalLength;
            }
            else
            {
                break;
            }
        }
        return (int)ArmorAddon_FieldIndex.BoneDataModifiers;
    }
}
