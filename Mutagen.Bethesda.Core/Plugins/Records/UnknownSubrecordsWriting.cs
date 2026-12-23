using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Text;
using Mutagen.Bethesda.Plugins.Binary.Parameters;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Masters;
using Mutagen.Bethesda.Plugins.Meta;
using Mutagen.Bethesda.Plugins.Records.Internals;
using Noggog;

namespace Mutagen.Bethesda.Plugins.Records;

/// <summary>Why a record's unread subrecords (<see cref="IMajorRecordGetter.UnknownSubrecords"/>) are not written (M1)</summary>
public enum UnknownSubrecordsDropReason
{
    /// <summary>The record has no note of the plugin and masters its bytes were read under</summary>
    NoSource,
    /// <summary>The record is written to another plugin than the one it was read from</summary>
    AnotherPlugin,
    /// <summary>The master list changed other than by masters added at its end (or, in Starfield, at the end of each
    /// size's list), so a FormID in the bytes may name another plugin</summary>
    ChangedMasters,
    /// <summary>Masters were added at the end, and a 4-byte window of the bytes reads as one of the plugin's own
    /// FormIDs, whose stored form the added masters change</summary>
    OwnFormIdMoved,
    /// <summary>A renumbering (RemapLinks) covered an ID whose 4 bytes appear in the bytes</summary>
    RenumberedId,
}

/// <summary>A record whose unread subrecords were not written, and why (M1)</summary>
public sealed record DroppedUnknownSubrecords(
    FormKey FormKey,
    Type? RecordType,
    string? EditorID,
    UnknownSubrecordsDropReason Reason,
    string Detail)
{
    public override string ToString() => $"{RecordType?.Name} {EditorID} {FormKey}: {Reason} ({Detail})";
}

/// <summary>What a write does with records' unread subrecords it can't write back (M1)</summary>
public enum UnknownSubrecordsDropOption
{
    /// <summary>Leave them out, and list the record in the report (the default)</summary>
    Drop,
    /// <summary>Refuse the write instead (<see cref="UnknownSubrecordsDroppedException"/>)</summary>
    Refuse,
}

/// <summary>Filled by a write: the records whose unread subrecords were not written (M1). Safe for parallel writes.</summary>
public sealed class UnknownSubrecordsReport
{
    private readonly ConcurrentQueue<DroppedUnknownSubrecords> _dropped = new();

    /// <summary>The records, by FormKey</summary>
    public IReadOnlyList<DroppedUnknownSubrecords> Dropped =>
        _dropped.OrderBy(x => x.FormKey.ModKey.FileName.String, StringComparer.OrdinalIgnoreCase)
            .ThenBy(x => x.FormKey.ID)
            .ToArray();

    internal void Add(DroppedUnknownSubrecords drop) => _dropped.Enqueue(drop);
}

/// <summary>A write refused because a record's unread subrecords could not be written back (M1)</summary>
public sealed class UnknownSubrecordsDroppedException : Exception
{
    public DroppedUnknownSubrecords Drop { get; }

    public UnknownSubrecordsDroppedException(DroppedUnknownSubrecords drop)
        : base($"The unread subrecords of {drop} would not be written")
    {
        Drop = drop;
    }
}

/// <summary>
/// What a mod's write knows about unread subrecords (M1): the mod (for its own FormIDs), the setting, the report, and
/// a verdict per source note. Shared by the writers of a parallel write.
/// </summary>
internal sealed class UnknownSubrecordsWriteContext
{
    public readonly IModGetter? Mod;
    public readonly UnknownSubrecordsDropOption Option;
    public readonly UnknownSubrecordsReport? Report;
    public readonly ConcurrentDictionary<string, UnknownSubrecordsWriting.Verdict> Verdicts = new();
    private readonly Lazy<HashSet<uint>> _ownIds;

    public UnknownSubrecordsWriteContext(IModGetter? mod, BinaryWriteParameters param)
    {
        Mod = mod;
        Option = param.UnknownSubrecordsDrop;
        Report = param.UnknownSubrecordsReport;
        _ownIds = new Lazy<HashSet<uint>>(() =>
        {
            var ret = new HashSet<uint>();
            if (Mod == null) return ret;
            foreach (var rec in Mod.EnumerateMajorRecords())
            {
                if (rec.FormKey.ModKey == Mod.ModKey) ret.Add(rec.FormKey.ID);
            }
            return ret;
        }, LazyThreadSafetyMode.ExecutionAndPublication);
    }

    public HashSet<uint>? OwnIds => Mod == null ? null : _ownIds.Value;
}

/// <summary>
/// Unread subrecords (M1): where each stood (the place note), whether a write can put them back, and how.
/// <para>The place note (<see cref="IMajorRecordGetter.UnknownSubrecordsPlace"/>) holds one entry per run of unread
/// subrecords that stood together, in order, separated by ';': "A:k&gt;B:j*n", the subrecord before the run (its type
/// and which of that type it was, from 0; "^" when the run opened the record), the subrecord after it ("$" when it ended
/// the record), and the number of subrecords in the run (an XXXX counts with the subrecord it gives the length of). A
/// type is written as its four letters, or as # and 8 hex digits when they aren't letters, digits or _.</para>
/// <para>A write puts each run back after the same occurrence of the type before it; else after the last one of that
/// type; else before the same occurrence of the type after it (else before the first of that type); else at the end
/// of the record.</para>
/// </summary>
public static class UnknownSubrecordsWriting
{
    internal const string RenumberedMark = "!renumbered|";

    /// <summary>
    /// The records of a mod whose unread subrecords a write with these parameters would not write, with the reason. It
    /// runs the write to nowhere (a whole write's time), so the answer is the write's own.
    /// </summary>
    public static IReadOnlyList<DroppedUnknownSubrecords> ListDropped(IModGetter mod, BinaryWriteParameters? param = null)
    {
        var report = new UnknownSubrecordsReport();
        param = (param ?? BinaryWriteParameters.Default) with
        {
            UnknownSubrecordsReport = report,
            UnknownSubrecordsDrop = UnknownSubrecordsDropOption.Drop,
            UnencodableText = Mutagen.Bethesda.Plugins.Binary.Translations.UnencodableTextOption.List,
            // The texts aren't asked for here, and without strings files the list wouldn't be the write's own
            UnencodableTextReport = null,
            StringsWriter = null,
        };
        mod.WriteToBinary(Stream.Null, param);
        return report.Dropped;
    }

    #region Source note
    /// <summary>
    /// The plugin and masters bytes are read under: "Mod|Master1|Master2…". Where masters are numbered by size
    /// (Starfield), each name carries its size: "@F", "@M" or "@S", the plugin's own included.
    /// </summary>
    internal static string SourceKey(IReadOnlySeparatedMasterPackage package)
    {
        var raw = package.Raw;
        if (package is not SeparatedMasterPackage separated)
        {
            return raw.CurrentMod + "|" + string.Join("|", raw.Masters.Select(x => x.Master.ToString()));
        }
        var sb = new StringBuilder();
        sb.Append(raw.CurrentMod).Append('@').Append(StyleLetter(separated.OwnHeaderStyle));
        foreach (var m in raw.Masters)
        {
            sb.Append('|').Append(m.Master);
            if (separated.TryLookupModKey(m.Master, reference: true, out var style, out _))
            {
                sb.Append('@').Append(StyleLetter(style));
            }
        }
        return sb.ToString();
    }

    private static char StyleLetter(MasterStyle style) => style switch
    {
        MasterStyle.Small => 'S',
        MasterStyle.Medium => 'M',
        _ => 'F',
    };

    internal sealed record ParsedSource(
        ModKey Mod,
        MasterStyle? OwnStyle,
        IReadOnlyList<ModKey> Masters,
        IReadOnlyList<MasterStyle?> Styles,
        bool Renumbered);

    internal static ParsedSource? ParseSource(string? source)
    {
        if (source == null) return null;
        var renumbered = source.StartsWith(RenumberedMark, StringComparison.Ordinal);
        if (renumbered) source = source.Substring(RenumberedMark.Length);
        var parts = source.Split('|');
        if (!TryParseName(parts[0], out var mod, out var ownStyle)) return null;
        var masters = new List<ModKey>();
        var styles = new List<MasterStyle?>();
        for (int i = 1; i < parts.Length; i++)
        {
            if (parts[i].Length == 0) continue;
            if (!TryParseName(parts[i], out var m, out var s)) return null;
            masters.Add(m);
            styles.Add(s);
        }
        return new ParsedSource(mod, ownStyle, masters, styles, renumbered);
    }

    private static bool TryParseName(string text, out ModKey modKey, out MasterStyle? style)
    {
        style = null;
        var at = text.LastIndexOf('@');
        if (at > 0 && at == text.Length - 2)
        {
            style = text[^1] switch
            {
                'S' => MasterStyle.Small,
                'M' => MasterStyle.Medium,
                'F' => MasterStyle.Full,
                _ => null,
            };
            if (style != null) text = text.Substring(0, at);
        }
        return ModKey.TryFromFileName(text, out modKey);
    }

    /// <summary>The masters a source note names for the mod given, when it is that mod's and not renumbered</summary>
    internal static IReadOnlyList<ModKey>? MastersToCount(string? source, ModKey mod)
    {
        var parsed = ParseSource(source);
        if (parsed == null || parsed.Renumbered || parsed.Mod != mod) return null;
        return parsed.Masters;
    }
    #endregion

    #region Place note (read)
    [ThreadStatic] private static PlaceScan? _scan;

    /// <summary>Another content of the same record comes: the scan of the last one doesn't count</summary>
    internal static void ForgetPlaces()
    {
        if (_scan != null) _scan.Item = null;
    }

    private sealed class PlaceScan
    {
        public object? Item;
        public int ScannedTo;
        public int KeptEnd = -1;
        public readonly Dictionary<int, int> Counts = new();
        public int LastType;
        public int LastOccurrence = -1;

        public void Reset(object item)
        {
            Item = item;
            ScannedTo = 0;
            KeptEnd = -1;
            Counts.Clear();
            LastType = 0;
            LastOccurrence = -1;
        }
    }

    // A subrecord at pos, with the XXXX before it if any: its type and end. False when it runs past the content.
    private static bool TryReadUnit(ReadOnlySpan<byte> content, int pos, GameConstants constants, out int type, out int end)
    {
        type = 0;
        end = pos;
        var headerLength = constants.SubConstants.HeaderLength;
        if (pos + headerLength > content.Length) return false;
        type = BinaryPrimitives.ReadInt32LittleEndian(content.Slice(pos));
        int length = constants.SubConstants.LengthLength == 2
            ? BinaryPrimitives.ReadUInt16LittleEndian(content.Slice(pos + 4))
            : checked((int)BinaryPrimitives.ReadUInt32LittleEndian(content.Slice(pos + 4)));
        if (type == RecordTypeInts.XXXX && length == 4 && pos + headerLength + 4 + headerLength <= content.Length)
        {
            var real = checked((int)BinaryPrimitives.ReadUInt32LittleEndian(content.Slice(pos + headerLength)));
            var next = pos + headerLength + 4;
            type = BinaryPrimitives.ReadInt32LittleEndian(content.Slice(next));
            end = next + headerLength + real;
        }
        else
        {
            end = pos + headerLength + length;
        }
        return end <= content.Length;
    }

    /// <summary>
    /// Notes where a kept subrecord stood. content is the record's content (decompressed); unitStart is where the
    /// kept bytes start in it (at the XXXX, when there is one), unitEnd where they end.
    /// </summary>
    internal static string NotePlace(object item, ReadOnlySpan<byte> content, int unitStart, int unitEnd,
        GameConstants constants, string? existing)
    {
        var scan = _scan ??= new PlaceScan();
        if (!ReferenceEquals(scan.Item, item) || unitStart < scan.ScannedTo) scan.Reset(item);
        var pos = scan.ScannedTo;
        while (pos < unitStart)
        {
            if (!TryReadUnit(content, pos, constants, out var type, out var end) || end > unitStart) break;
            Count(scan, type);
            pos = end;
        }
        var adjacent = scan.KeptEnd == unitStart && existing != null;
        var prevType = scan.LastType;
        var prevOccurrence = scan.LastOccurrence;
        TryReadUnit(content, unitStart, constants, out var ownType, out _);
        Count(scan, ownType);
        scan.ScannedTo = unitEnd;
        scan.KeptEnd = unitEnd;
        string next = "$";
        if (unitEnd < content.Length && TryReadUnit(content, unitEnd, constants, out var nextType, out _))
        {
            next = TypeText(nextType) + ":" + scan.Counts.GetValueOrDefault(nextType);
        }
        if (adjacent)
        {
            // The run goes on: one more subrecord in the last entry, and what follows it now
            var lastStart = existing!.LastIndexOf(';') + 1;
            var last = existing.Substring(lastStart);
            var gt = last.IndexOf('>');
            var star = last.LastIndexOf('*');
            if (gt > 0 && star > gt && int.TryParse(last.Substring(star + 1), out var n))
            {
                return existing.Substring(0, lastStart) + last.Substring(0, gt) + ">" + next + "*" + (n + 1);
            }
        }
        var prev = prevOccurrence < 0 ? "^" : TypeText(prevType) + ":" + prevOccurrence;
        var entry = prev + ">" + next + "*1";
        return existing == null ? entry : existing + ";" + entry;
    }

    private static void Count(PlaceScan scan, int type)
    {
        var count = scan.Counts.GetValueOrDefault(type);
        scan.Counts[type] = count + 1;
        scan.LastType = type;
        scan.LastOccurrence = count;
    }

    private static string TypeText(int type)
    {
        Span<char> chars = stackalloc char[4];
        for (int i = 0; i < 4; i++)
        {
            var c = (char)((type >> (8 * i)) & 0xFF);
            if (!(c is >= 'A' and <= 'Z' or >= 'a' and <= 'z' or >= '0' and <= '9' or '_'))
            {
                return "#" + ((uint)type).ToString("X8");
            }
            chars[i] = c;
        }
        return new string(chars);
    }

    private static bool TryParseType(string text, out int type)
    {
        type = 0;
        if (text.Length == 9 && text[0] == '#')
        {
            if (!uint.TryParse(text.Substring(1), System.Globalization.NumberStyles.HexNumber, null, out var u)) return false;
            type = unchecked((int)u);
            return true;
        }
        if (text.Length != 4) return false;
        for (int i = 0; i < 4; i++) type |= (text[i] & 0xFF) << (8 * i);
        return true;
    }

    private sealed record PlaceEntry(int? PrevType, int PrevOccurrence, int? NextType, int NextOccurrence, int Count);

    private static List<PlaceEntry>? ParsePlace(string? place)
    {
        if (string.IsNullOrEmpty(place)) return null;
        var ret = new List<PlaceEntry>();
        foreach (var e in place.Split(';'))
        {
            var gt = e.IndexOf('>');
            var star = e.LastIndexOf('*');
            if (gt < 0 || star < gt || !int.TryParse(e.Substring(star + 1), out var n) || n <= 0) return null;
            if (!TryParseSide(e.Substring(0, gt), '^', out var pt, out var po)) return null;
            if (!TryParseSide(e.Substring(gt + 1, star - gt - 1), '$', out var nt, out var no)) return null;
            ret.Add(new PlaceEntry(pt, po, nt, no, n));
        }
        return ret;
    }

    private static bool TryParseSide(string text, char none, out int? type, out int occurrence)
    {
        type = null;
        occurrence = 0;
        if (text.Length == 1 && text[0] == none) return true;
        var colon = text.LastIndexOf(':');
        if (colon < 0 || !int.TryParse(text.Substring(colon + 1), out occurrence)) return false;
        if (!TryParseType(text.Substring(0, colon), out var t)) return false;
        type = t;
        return true;
    }
    #endregion

    #region Write
    internal enum VerdictKind { Write, WriteChecked, Drop }

    internal sealed record Verdict(
        VerdictKind Kind,
        UnknownSubrecordsDropReason Reason,
        string Detail,
        ParsedSource? Source,
        IReadOnlySeparatedMasterPackage? OldPackage);

    private static Verdict Decide(string? sourceText, WritingBundle meta)
    {
        var source = ParseSource(sourceText);
        if (source == null)
        {
            return new Verdict(VerdictKind.Drop, UnknownSubrecordsDropReason.NoSource, "no source note", null, null);
        }
        if (source.Renumbered)
        {
            return new Verdict(VerdictKind.Drop, UnknownSubrecordsDropReason.RenumberedId,
                "a renumbering covered an ID in the bytes", source, null);
        }
        var masters = meta.MasterReferences;
        if (masters == null)
        {
            return new Verdict(VerdictKind.Drop, UnknownSubrecordsDropReason.ChangedMasters,
                "the write has no master list to compare", source, null);
        }
        if (masters.CurrentMod != source.Mod)
        {
            return new Verdict(VerdictKind.Drop, UnknownSubrecordsDropReason.AnotherPlugin,
                $"read from {source.Mod}, written to {masters.CurrentMod}", source, null);
        }
        var newMasters = masters.Masters.Select(m => m.Master).ToArray();
        if (meta.SeparatedMasterPackage is SeparatedMasterPackage separated)
        {
            return DecideSeparated(source, separated, newMasters);
        }
        if (source.Masters.Count == newMasters.Length && source.Masters.SequenceEqual(newMasters))
        {
            return new Verdict(VerdictKind.Write, default, "same masters", source, null);
        }
        if (IsPrefix(source.Masters, newMasters))
        {
            var old = new MasterReferenceCollection(source.Mod,
                source.Masters.Select(m => new MasterReference { Master = m }));
            return new Verdict(VerdictKind.WriteChecked, default, "masters added at the end", source,
                SeparatedMasterPackage.NotSeparate(old));
        }
        return new Verdict(VerdictKind.Drop, UnknownSubrecordsDropReason.ChangedMasters,
            $"masters were {string.Join(", ", source.Masters)}; now {string.Join(", ", newMasters)}", source, null);
    }

    private static Verdict DecideSeparated(ParsedSource source, SeparatedMasterPackage now, IReadOnlyList<ModKey> newMasters)
    {
        // Each size has its own numbering: the bytes keep their meaning when each size's list only grew at its end,
        // and the plugin's own size is the same
        if (source.OwnStyle == null || source.Styles.Any(s => s == null))
        {
            return new Verdict(VerdictKind.Drop, UnknownSubrecordsDropReason.ChangedMasters,
                "the source note holds no master sizes", source, null);
        }
        if (source.OwnStyle != now.OwnHeaderStyle)
        {
            return new Verdict(VerdictKind.Drop, UnknownSubrecordsDropReason.ChangedMasters,
                $"the plugin's size was {source.OwnStyle}; now {now.OwnHeaderStyle}", source, null);
        }
        bool same = true;
        foreach (var style in new[] { MasterStyle.Full, MasterStyle.Medium, MasterStyle.Small })
        {
            var oldList = source.Masters.Where((_, i) => source.Styles[i] == style).ToArray();
            var newList = style switch
            {
                MasterStyle.Full => now.Full,
                MasterStyle.Medium => now.Medium,
                _ => now.Small,
            };
            if (!IsPrefix(oldList, newList))
            {
                return new Verdict(VerdictKind.Drop, UnknownSubrecordsDropReason.ChangedMasters,
                    $"{style} masters were {string.Join(", ", oldList)}; now {string.Join(", ", newList)}", source, null);
            }
            if (oldList.Length != newList.Count) same = false;
        }
        if (same)
        {
            return new Verdict(VerdictKind.Write, default, "same masters", source, null);
        }
        var oldPackage = SeparatedMasterPackage.FromMasterStyles(source.Mod, source.OwnStyle.Value,
            source.Masters.Select((m, i) => new KeyedMasterStyle(m, source.Styles[i]!.Value)).ToArray());
        return new Verdict(VerdictKind.WriteChecked, default, "masters added at the end of their sizes", source, oldPackage);
    }

    private static bool IsPrefix(IReadOnlyList<ModKey> prefix, IReadOnlyList<ModKey> list)
    {
        if (prefix.Count > list.Count) return false;
        for (int i = 0; i < prefix.Count; i++)
        {
            if (prefix[i] != list[i]) return false;
        }
        return true;
    }

    // Masters added at the end: drop when a 4-byte window reads as one of the plugin's own FormIDs and no longer reads
    // as it under the new list (a Starfield Small plugin's own FE form still does when a Full master is added)
    private static string? CheckOwnWindows(ReadOnlySpan<byte> bytes, Verdict verdict, WritingBundle meta,
        UnknownSubrecordsWriteContext? context)
    {
        var ownIds = context?.OwnIds;
        if (ownIds == null || verdict.OldPackage == null || meta.SeparatedMasterPackage == null)
        {
            return "masters were added, and the write can't see the plugin's own FormIDs";
        }
        var oldPackage = verdict.OldPackage;
        var newPackage = meta.SeparatedMasterPackage;
        var mod = verdict.Source!.Mod;
        var constants = meta.Constants;
        int pos = 0;
        while (pos < bytes.Length)
        {
            if (!TryReadUnit(bytes, pos, constants, out _, out var end)) break;
            // The content of the subrecord (after the XXXX, when there is one)
            var contentStart = end - ContentLength(bytes, pos, constants);
            var content = bytes.Slice(contentStart, end - contentStart);
            for (int i = 0; i + 4 <= content.Length; i++)
            {
                var raw = BinaryPrimitives.ReadUInt32LittleEndian(content.Slice(i));
                if (raw == 0) continue;
                FormKey fk;
                try
                {
                    fk = oldPackage.GetFormKey(new FormID(raw), reference: true);
                }
                catch (Exception)
                {
                    continue;
                }
                if (fk.ModKey != mod || !ownIds.Contains(fk.ID)) continue;
                FormKey now;
                try
                {
                    now = newPackage.GetFormKey(new FormID(raw), reference: true);
                }
                catch (Exception)
                {
                    return $"0x{raw:X8} at byte {contentStart + i} reads as {fk}, and as nothing under the new list";
                }
                if (now != fk)
                {
                    return $"0x{raw:X8} at byte {contentStart + i} reads as {fk}, under the new list as {now}";
                }
            }
            pos = end;
        }
        return null;
    }

    private static int ContentLength(ReadOnlySpan<byte> bytes, int pos, GameConstants constants)
    {
        var headerLength = constants.SubConstants.HeaderLength;
        var type = BinaryPrimitives.ReadInt32LittleEndian(bytes.Slice(pos));
        if (type == RecordTypeInts.XXXX)
        {
            return checked((int)BinaryPrimitives.ReadUInt32LittleEndian(bytes.Slice(pos + headerLength)));
        }
        return constants.SubConstants.LengthLength == 2
            ? BinaryPrimitives.ReadUInt16LittleEndian(bytes.Slice(pos + 4))
            : checked((int)BinaryPrimitives.ReadUInt32LittleEndian(bytes.Slice(pos + 4)));
    }

    /// <summary>
    /// Whether the record's unread subrecords are written. When not, the record is listed in the report, or the write
    /// refused, as the write's setting says.
    /// </summary>
    internal static bool ShouldWrite(IMajorRecordGetter item, ReadOnlySpan<byte> bytes, WritingBundle meta)
    {
        var context = meta.UnknownSubrecords;
        var source = item.UnknownSubrecordsSource;
        Verdict verdict;
        if (context != null && source != null)
        {
            verdict = context.Verdicts.GetOrAdd(source, s => Decide(s, meta));
        }
        else
        {
            verdict = Decide(source, meta);
        }
        UnknownSubrecordsDropReason reason;
        string detail;
        switch (verdict.Kind)
        {
            case VerdictKind.Write:
                return true;
            case VerdictKind.WriteChecked:
                var problem = CheckOwnWindows(bytes, verdict, meta, context);
                if (problem == null) return true;
                reason = UnknownSubrecordsDropReason.OwnFormIdMoved;
                detail = problem;
                break;
            default:
                reason = verdict.Reason;
                detail = verdict.Detail;
                break;
        }
        var drop = new DroppedUnknownSubrecords(
            item.FormKey,
            (item as global::Loqui.ILoquiObject)?.Registration.GetterType,
            item.EditorID,
            reason,
            detail);
        if (context?.Option == UnknownSubrecordsDropOption.Refuse)
        {
            throw new UnknownSubrecordsDroppedException(drop);
        }
        context?.Report?.Add(drop);
        return false;
    }

    private readonly record struct Unit(int Start, int End, int Type);

    private static List<Unit> Units(ReadOnlySpan<byte> bytes, GameConstants constants)
    {
        var ret = new List<Unit>();
        int pos = 0;
        while (pos < bytes.Length)
        {
            if (!TryReadUnit(bytes, pos, constants, out var type, out var end))
            {
                // Not whole subrecords: kept as one piece
                ret.Add(new Unit(pos, bytes.Length, 0));
                break;
            }
            ret.Add(new Unit(pos, end, type));
            pos = end;
        }
        return ret;
    }

    /// <summary>
    /// Writes the record's subrecords as written, with its unread subrecords put back in their places
    /// </summary>
    internal static void Splice(MutagenWriter writer, ReadOnlySpan<byte> written, ReadOnlySpan<byte> kept,
        string? place, GameConstants constants)
    {
        var writtenUnits = Units(written, constants);
        var keptUnits = Units(kept, constants);
        var entries = ParsePlace(place);
        if (entries == null || entries.Sum(e => e.Count) != keptUnits.Count)
        {
            // No usable note: all at the end
            entries = new List<PlaceEntry> { new(null, 0, null, 0, keptUnits.Count) };
        }
        // Where each run goes: before written unit i (writtenUnits.Count for the end)
        var inserts = new List<(int At, int Order, int From, int To)>();
        int keptIndex = 0;
        for (int e = 0; e < entries.Count; e++)
        {
            var entry = entries[e];
            var at = PlaceOf(entry, writtenUnits);
            var first = keptUnits[keptIndex];
            var last = keptUnits[keptIndex + entry.Count - 1];
            inserts.Add((at, e, first.Start, last.End));
            keptIndex += entry.Count;
        }
        inserts.Sort((a, b) => a.At != b.At ? a.At.CompareTo(b.At) : a.Order.CompareTo(b.Order));
        int ins = 0;
        for (int i = 0; i <= writtenUnits.Count; i++)
        {
            while (ins < inserts.Count && inserts[ins].At == i)
            {
                writer.Write(kept.Slice(inserts[ins].From, inserts[ins].To - inserts[ins].From));
                ins++;
            }
            if (i < writtenUnits.Count)
            {
                var u = writtenUnits[i];
                writer.Write(written.Slice(u.Start, u.End - u.Start));
            }
        }
    }

    private static int PlaceOf(PlaceEntry entry, List<Unit> written)
    {
        if (entry.PrevType is { } prev)
        {
            int seen = 0, lastIndex = -1;
            for (int i = 0; i < written.Count; i++)
            {
                if (written[i].Type != prev) continue;
                if (seen == entry.PrevOccurrence) return i + 1;
                seen++;
                lastIndex = i;
            }
            if (lastIndex >= 0) return lastIndex + 1;
        }
        if (entry.NextType is { } next)
        {
            int seen = 0, firstIndex = -1;
            for (int i = 0; i < written.Count; i++)
            {
                if (written[i].Type != next) continue;
                if (firstIndex < 0) firstIndex = i;
                if (seen == entry.NextOccurrence) return i;
                seen++;
            }
            if (firstIndex >= 0) return firstIndex;
        }
        return written.Count;
    }
    #endregion

    #region Renumbering
    /// <summary>
    /// A renumbering of links (RemapLinks): when it covers an ID whose 4 bytes, as the bytes were stored, appear
    /// anywhere in the record's unread subrecords, they are not written, and the write lists the record.
    /// </summary>
    internal static void NoteRemap(IMajorRecord obj, IReadOnlyDictionary<FormKey, FormKey> mapping)
    {
        if (obj.UnknownSubrecords is not { } bytes || mapping.Count == 0) return;
        var source = ParseSource(obj.UnknownSubrecordsSource);
        if (source == null || source.Renumbered) return;
        IReadOnlySeparatedMasterPackage package;
        try
        {
            if (source.OwnStyle != null && source.Styles.All(s => s != null))
            {
                package = SeparatedMasterPackage.FromMasterStyles(source.Mod, source.OwnStyle.Value,
                    source.Masters.Select((m, i) => new KeyedMasterStyle(m, source.Styles[i]!.Value)).ToArray());
            }
            else
            {
                package = SeparatedMasterPackage.NotSeparate(new MasterReferenceCollection(source.Mod,
                    source.Masters.Select(m => new MasterReference { Master = m })));
            }
        }
        catch (Exception)
        {
            return;
        }
        var span = bytes.Span;
        for (int i = 0; i + 4 <= span.Length; i++)
        {
            var raw = BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(i));
            if (raw == 0) continue;
            FormKey fk;
            try
            {
                fk = package.GetFormKey(new FormID(raw), reference: true);
            }
            catch (Exception)
            {
                continue;
            }
            if (mapping.TryGetValue(fk, out var to) && to != fk)
            {
                obj.UnknownSubrecordsSource = RenumberedMark + obj.UnknownSubrecordsSource;
                return;
            }
        }
    }
    #endregion
}
