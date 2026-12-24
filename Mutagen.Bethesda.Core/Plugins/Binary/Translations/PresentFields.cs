using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Runtime.CompilerServices;
using Loqui;
using Loqui.Internal;
using Mutagen.Bethesda.Plugins.Binary.Overlay;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Cache.Internals;
using Mutagen.Bethesda.Plugins.Internals;
using Mutagen.Bethesda.Plugins.Records;
using Mutagen.Bethesda.Plugins.Records.Internals;
using Mutagen.Bethesda.Plugins.Meta;
using Constants = Mutagen.Bethesda.Plugins.Internals.Constants;

namespace Mutagen.Bethesda.Plugins.Binary.Translations;

/// <summary>
/// Which fields a record's bytes held (PartialFormMixIn.TryGetPresentFields, C58/W7): the field index each subrecord was
/// read into, as the full import's reader reports it, and every
/// field the readers note they fill, hand-written readers included (C75: the value-position notes, ValuePositionRecorder,
/// with a presence-only recording while the record is read). Noted while a record of a type that can be a partial form
/// is read by a full import; worked out for an overlay record, when asked, by reading its bytes again with the full
/// import's reader.
/// </summary>
internal static class PresentFields
{
    private static readonly ConditionalWeakTable<object, int[]> Noted = new();

    // The types of the subrecords a partial form's bytes held, for its write (WithoutBlanks)
    private static readonly ConditionalWeakTable<object, HeldTypes> NotedTypes = new();

    /// <summary>The types of the subrecords a partial form's bytes held</summary>
    /// <param name="Whole">False for a copy of some of the fields only: one that was left out is blank, though the file held it</param>
    private sealed record HeldTypes(HashSet<int> Types, bool Whole);

    /// <summary>While a partial form is read by a full import: the types of its subrecords</summary>
    public static void RememberTypes(IMajorRecordGetter record, ReadOnlySpan<byte> content, GameConstants constants)
    {
        NotedTypes.AddOrUpdate(record, new HeldTypes(Units(content, constants).Select(x => x.Type).ToHashSet(), Whole: true));
    }

    /// <summary>For a record whose file held nothing of it (OrphanedSubgroupStandIns): whatever is blank on it is left out</summary>
    public static void RememberNothingHeld(object record) => NotedTypes.AddOrUpdate(record, new HeldTypes([], Whole: true));

    /// <summary>Whether a record's bytes held a subrecord of a type; null when that isn't known (a record made or copied in code)</summary>
    public static bool? Held(IMajorRecordGetter record, RecordType type) => TypesOf(record)?.Types.Contains(type.TypeInt);

    /// <summary>
    /// Whether a record holds only what it changes: a partial form, or a deleted record. A field without a value isn't written there,
    /// also where every other record has it (writeIfNull)
    /// </summary>
    public static bool IsSparse(IMajorRecordGetter record) => record.IsDeleted || record.IsPartialForm();

    /// <summary>What is written for a field of a record that every record has, when it has no value: zero, or nothing (IsSparse)</summary>
    public static T? ZeroOrNone<T>(IMajorRecordGetter record)
        where T : struct
    {
        return ValueOrNone(record, default(T));
    }

    /// <summary>As <see cref="ZeroOrNone{T}"/>, for a field that says nothing with zero (writeIfNullValue)</summary>
    public static T? ValueOrNone<T>(IMajorRecordGetter record, T value)
        where T : struct
    {
        return IsSparse(record) ? null : value;
    }

    /// <summary>
    /// A copy of a partial form knows as its original does what the file held, an override made without the child records too
    /// </summary>
    /// <param name="copyMask">The fields that were copied; null for all</param>
    public static void CopyTypes(IMajorRecordGetter from, IMajorRecordGetter to, TranslationCrystal? copyMask)
    {
        var whole = copyMask == null || from.IsPartialForm() && IsWholeCopy(from, copyMask);
        // Some fields copied onto a record that was read: what its own file held still says the most
        if (!whole && NotedTypes.TryGetValue(to, out _)) return;
        if (from.IsPartialForm() && TypesOf(from) is { } held) NotedTypes.AddOrUpdate(to, held with { Whole = held.Whole && whole });
        else NotedTypes.Remove(to);
    }

    /// <summary>
    /// Whether a copy takes the whole record: every field, or, as the mask an override is made with, every field but the child
    /// records and what belongs to their groups, none of which is written as a blank when it is left out
    /// </summary>
    /// <param name="copyMask">The fields that are copied; null for all</param>
    public static bool IsWholeCopy(IMajorRecordGetter record, TranslationCrystal? copyMask)
    {
        return copyMask == null || HasEveryField(record, copyMask) || IsOverrideMask(record, copyMask);
    }

    private static bool HasEveryField(IMajorRecordGetter record, TranslationCrystal copyMask)
    {
        for (ushort i = 0; i < record.Registration.FieldCount; i++)
        {
            if (!copyMask.GetShouldTranslate(i) || copyMask.GetSubCrystal(i) != null) return false;
        }
        return true;
    }

    private static bool IsOverrideMask(IMajorRecordGetter record, TranslationCrystal copyMask)
    {
        if (OverrideMaskRegistrations.Get(record.Registration.ClassType) is not MajorRecord.TranslationMask mask) return false;
        // By what they hold: two threads that make the first override at once can get a crystal each
        var overrides = mask.GetCrystal();
        for (ushort i = 0; i < record.Registration.FieldCount; i++)
        {
            var isCopied = copyMask.GetShouldTranslate(i);
            if (isCopied != overrides.GetShouldTranslate(i)) return false;
            // A field copied in part
            if (isCopied && copyMask.GetSubCrystal(i) != null) return false;
        }
        return true;
    }

    private static HeldTypes? TypesOf(IMajorRecordGetter record)
    {
        if (NotedTypes.TryGetValue(record, out var found)) return found;
        return record is PluginBinaryOverlay overlay
            ? new HeldTypes(Units(overlay._recordData.Span, overlay._package.MetaData.Constants).Select(x => x.Type).ToHashSet(), Whole: true)
            : null;
    }

    /// <summary>
    /// A partial form's content without what the file didn't hold: a partial form holds only what it changes, but the fields
    /// that are never absent (a Fallout 4 topic's quest, priority and subtype) are written all the same, and laid over the
    /// record's earlier version they would take its values away (WhoIsTheGeneral.esp: 1EC570 has no subrecord at all). So a
    /// subrecord goes when the record's bytes had none of its type and a blank record writes the very same one.<br/>
    /// Of a record made in code it isn't known what the bytes had: there only a subrecord of nothing but zeros goes (the null quest),
    /// and a default that is a value stays. The same for a field the bytes held and a copy left out.<br/>
    /// So a value that is the field's default can't be set in code on a partial form read without it (a priority of 50): it isn't written.
    /// </summary>
    public static byte[] WithoutBlanks(IMajorRecordGetter record, ReadOnlySpan<byte> content, ReadOnlySpan<byte> blank, GameConstants constants)
    {
        var held = TypesOf(record);
        var blanks = Subrecords(blank, constants);
        using var ret = new MemoryStream(content.Length);
        foreach (var unit in Units(content, constants))
        {
            var bytes = content.Slice(unit.Start, unit.End - unit.Start);
            var isUnheld = held?.Types.Contains(unit.Type) == false
                || held is not { Whole: true } && bytes.Slice(constants.SubConstants.HeaderLength).IndexOfAnyExcept((byte)0) < 0;
            if (isUnheld && IsOneOf(blanks, bytes)) continue;
            ret.Write(bytes);
        }
        return ret.ToArray();
    }

    /// <summary>Whether each of a record's subrecords is one that a blank record writes too</summary>
    public static bool HoldsOnlyBlanks(ReadOnlySpan<byte> content, ReadOnlySpan<byte> blank, GameConstants constants)
    {
        var blanks = Subrecords(blank, constants);
        foreach (var unit in Units(content, constants))
        {
            if (!IsOneOf(blanks, content.Slice(unit.Start, unit.End - unit.Start))) return false;
        }
        return true;
    }

    private static List<byte[]> Subrecords(ReadOnlySpan<byte> content, GameConstants constants)
    {
        var ret = new List<byte[]>();
        foreach (var unit in Units(content, constants)) ret.Add(content.Slice(unit.Start, unit.End - unit.Start).ToArray());
        return ret;
    }

    private static bool IsOneOf(List<byte[]> blanks, ReadOnlySpan<byte> bytes)
    {
        foreach (var blank in blanks)
        {
            if (bytes.SequenceEqual(blank)) return true;
        }
        return false;
    }

    // A record's subrecords, an XXXX with the one it is for
    private static List<(int Type, int Start, int End)> Units(ReadOnlySpan<byte> content, GameConstants constants)
    {
        var ret = new List<(int, int, int)>();
        var header = constants.SubConstants.HeaderLength;
        for (var pos = 0; pos + header <= content.Length;)
        {
            var start = pos;
            var type = BinaryPrimitives.ReadInt32LittleEndian(content.Slice(pos));
            long length = BinaryPrimitives.ReadUInt16LittleEndian(content.Slice(pos + 4));
            if (type == RecordTypeInts.XXXX && length == 4 && pos + 2 * header + 4 <= content.Length)
            {
                length = BinaryPrimitives.ReadUInt32LittleEndian(content.Slice(pos + header));
                pos += header + 4;
                type = BinaryPrimitives.ReadInt32LittleEndian(content.Slice(pos));
            }
            pos = (int)Math.Min(content.Length, pos + header + length);
            ret.Add((type, start, pos));
        }
        return ret;
    }

    // Set while an overlay record's bytes are read again: the next record parsed on this thread notes its fields
    [ThreadStatic] private static bool _noteNext;

    /// <summary>
    /// At the start of a full import's read of a record: a list to note its fields in, or null when they aren't noted
    /// </summary>
    public static List<int>? Begin(IMajorRecordGetter record)
    {
        if (_noteNext)
        {
            _noteNext = false;
            return new List<int>();
        }
        return record.CanBePartialForm() ? new List<int>() : null;
    }

    public static void Remember(object record, IEnumerable<int> fields)
    {
        Noted.AddOrUpdate(record, fields.Distinct().OrderBy(x => x).ToArray());
    }

    /// <summary>
    /// A record's fields: the reader's reported indices, and the fields its readers noted by name (the property names of
    /// its class, as its FieldIndex enum names them)
    /// </summary>
    public static void Remember(IMajorRecordGetter record, IEnumerable<int> fields, IEnumerable<string> noted)
    {
        var byName = FieldIndices(record.Registration);
        var all = new List<int>(fields);
        foreach (var name in noted)
        {
            if (byName.TryGetValue(name, out var index)) all.Add(index);
        }
        Remember(record, all);
    }

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<Type, IReadOnlyDictionary<string, int>> FieldIndexCache = new();

    // A record class's field names and indices, from its FieldIndex enum (Location_FieldIndex, ...)
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "Each record class's <Class>_FieldIndex enum (internal, in the class's own assembly) is used by the class's generated code, so the trimmer keeps it with its members; were it missing, the record would report no present fields, never wrong ones")]
    [UnconditionalSuppressMessage("Trimming", "IL2072", Justification = "Each record class's <Class>_FieldIndex enum (internal, in the class's own assembly) is used by the class's generated code, so the trimmer keeps it with its members; were it missing, the record would report no present fields, never wrong ones")]
    private static IReadOnlyDictionary<string, int> FieldIndices(ILoquiRegistration registration)
    {
        return FieldIndexCache.GetOrAdd(registration.ClassType, static cls =>
        {
            var ret = new Dictionary<string, int>(StringComparer.Ordinal);
            if (cls.Assembly.GetType($"{cls.Namespace}.{cls.Name}_FieldIndex") is { IsEnum: true } fieldIndex)
            {
                var names = Enum.GetNames(fieldIndex);
                var values = Enum.GetValuesAsUnderlyingType(fieldIndex);
                for (int i = 0; i < names.Length; i++)
                {
                    ret[names[i]] = Convert.ToInt32(values.GetValue(i));
                }
            }
            return ret;
        });
    }

    public static bool TryGet(object record, [MaybeNullWhen(false)] out int[] fields)
    {
        return Noted.TryGetValue(record, out fields);
    }

    /// <summary>
    /// An overlay record's fields: its bytes (header and content, decompressed) read again by the full import's reader of
    /// its class, which notes them. Kept with the overlay record.
    /// </summary>
    [UnconditionalSuppressMessage("Trimming", "IL2075", Justification = "The record classes are registered with Loqui and their registrations' fields are public")]
    public static int[]? FromOverlay(PluginBinaryOverlay overlay, IMajorRecordGetter record)
    {
        var meta = overlay._package.MetaData;
        var constants = meta.Constants;
        if (record.Registration.GetType().GetField(Constants.TriggeringRecordTypeMember, BindingFlags.Public | BindingFlags.Static)
                ?.GetValue(null) is not RecordType recordType)
        {
            return null;
        }
        var create = MajorRecordReader.GetCreator(constants.Release.ToCategory(), recordType);
        if (create == null) return null;
        var header = overlay._structData;
        var content = overlay._recordData;
        var majorConstants = constants.MajorConstants;
        if (header.Length != majorConstants.HeaderLength - majorConstants.TypeAndLengthLength) return null;
        var bytes = new byte[majorConstants.HeaderLength + content.Length];
        BinaryPrimitives.WriteInt32LittleEndian(bytes, recordType.TypeInt);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(majorConstants.TypeAndLengthLength - majorConstants.LengthLength), checked((uint)content.Length));
        header.Span.CopyTo(bytes.AsSpan(majorConstants.TypeAndLengthLength));
        content.Span.CopyTo(bytes.AsSpan(majorConstants.HeaderLength));
        // The overlay holds the content decompressed
        var flagsAt = majorConstants.FlagLocationOffset;
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(flagsAt),
            BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(flagsAt)) & ~Constants.CompressedFlag);
        IMajorRecord read;
        _noteNext = true;
        try
        {
            read = create(new MutagenFrame(new MutagenMemoryReadStream(bytes, meta.CloneForParallelParse())));
        }
        finally
        {
            _noteNext = false;
        }
        if (!TryGet(read, out var fields)) return null;
        Noted.AddOrUpdate(record, fields);
        return fields;
    }
}
