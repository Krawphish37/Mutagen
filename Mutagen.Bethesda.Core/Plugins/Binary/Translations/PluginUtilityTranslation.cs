using Loqui;
using Mutagen.Bethesda.Plugins.Binary.Overlay;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Exceptions;
using Mutagen.Bethesda.Plugins.Internals;
using Mutagen.Bethesda.Plugins.Meta;
using Mutagen.Bethesda.Plugins.Records;
using Noggog;
using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using System.IO.Abstractions;
using Mutagen.Bethesda.Assets;
using Mutagen.Bethesda.Plugins.Assets;
using Mutagen.Bethesda.Plugins.Binary.Headers;
using Mutagen.Bethesda.Plugins.Binary.Parameters;
using Mutagen.Bethesda.Plugins.Records.Internals;
using Mutagen.Bethesda.Strings;
using Mutagen.Bethesda.Strings.DI;

namespace Mutagen.Bethesda.Plugins.Binary.Translations;

internal static class PluginUtilityTranslation
{
    internal delegate bool BinaryMasterParseDelegate<TItem>(
        MutagenFrame reader,
        [MaybeNullWhen(false)] out TItem item,
        TypedParseParams translationParams);

    internal delegate void BinaryMasterFillDelegate<TItem>(
        MutagenFrame reader,
        TItem item,
        TypedParseParams translationParams);

    internal delegate bool BinarySubParseRecordDelegate<TItem>(
        MutagenFrame reader,
        RecordType header,
        [MaybeNullWhen(false)] out TItem item);

    internal delegate bool BinaryMasterParseRecordDelegate<TItem>(
        MutagenFrame reader,
        RecordType header,
        [MaybeNullWhen(false)] out TItem item,
        TypedParseParams translationParams);

    internal delegate void BinaryMasterWriteDelegate<TItem>(
        MutagenWriter writer,
        TItem item,
        TypedWriteParams translationParams);

    internal delegate void RecordStructFill<R>(
        R record,
        MutagenFrame frame);

    internal delegate ParseResult RecordTypeFill<R>(
        R record,
        MutagenFrame frame,
        Dictionary<RecordType, int>? recordParseCount,
        RecordType nextRecordType,
        int contentLength,
        TypedParseParams translationParams);

    internal delegate ParseResult MajorRecordFill<R>(
        R record,
        MutagenFrame frame,
        PreviousParse lastParsed,
        Dictionary<RecordType, int>? recordParseCount,
        RecordType nextRecordType,
        int contentLength,
        TypedParseParams translationParams);

    internal delegate ParseResult SubrecordFill<R>(
        R record,
        MutagenFrame frame,
        PreviousParse previousSubrecordParse,
        Dictionary<RecordType, int>? recordParseCount,
        RecordType nextRecordType,
        int contentLength,
        TypedParseParams translationParams);

    internal delegate ParseResult ModRecordTypeFill<TRecord, TImportMask>(
        TRecord record,
        MutagenFrame frame,
        RecordType nextRecordType,
        int contentLength,
        TImportMask importMask,
        TypedParseParams translationParams);

    internal static M MajorRecordParse<M>(
        M record,
        MutagenFrame frame,
        TypedParseParams translationParams,
        RecordStructFill<M> fillStructs,
        MajorRecordFill<M> fillTyped)
        where M : IMajorRecordGetter
    {
        // The fields the record's subrecords are read into, for PartialFormMixIn.TryGetPresentFields (C58/W7): the
        // reader's report of each subrecord, and what every reader notes it fills, hand-written ones included (C75,
        // through the value-position notes)
        var present = PresentFields.Begin(record);
        if (present == null) return MajorRecordParse(record, frame, translationParams, fillStructs, fillTyped, present: null, recording: null);
        var started = ValuePositionRecorder.Current == null ? ValuePositionRecorder.StartPresence() : null;
        try
        {
            return MajorRecordParse(record, frame, translationParams, fillStructs, fillTyped, present, ValuePositionRecorder.Current);
        }
        finally
        {
            if (started != null) ValuePositionRecorder.Stop(started);
        }
    }

    private static M MajorRecordParse<M>(
        M record,
        MutagenFrame frame,
        TypedParseParams translationParams,
        RecordStructFill<M> fillStructs,
        MajorRecordFill<M> fillTyped,
        List<int>? present,
        ValuePositionRecorder.Recording? recording)
        where M : IMajorRecordGetter
    {
        var recordingFrom = recording?.Nodes.Count ?? 0;
        if (ValuePositionRecorder.On) ValuePositionRecorder.RecordStart(record, frame);
        var majorHeader = frame.Reader.GetMajorRecordHeader();
        frame.MetaData.FormVersion = (ushort?)majorHeader.FormVersion;
        var rawFormId = majorHeader.FormID.Raw;
        // The record's subrecords are kept as read, to write them back while unchanged (ContentOriginals)
        var keepContent = frame.MetaData.Constants.KeepUnchangedRecordBytes
            && frame.MetaData.KeepCompressedRecords
            && !frame.MetaData.ChildRecordsHeadersOnly;
        byte[]? keptHeaderRest = keepContent
            ? majorHeader.HeaderData.Slice(frame.MetaData.Constants.MajorConstants.TypeAndLengthLength).ToArray()
            : null;
        frame = frame.SpawnWithFinalPosition(HeaderTranslation.ParseRecord(frame.Reader));
        var structsMark = ValuePositionRecorder.On ? ValuePositionRecorder.Mark() : 0;
        fillStructs(
            record: record,
            frame: frame);
        if (ValuePositionRecorder.On) ValuePositionRecorder.CloseTo(frame, structsMark);
        // A header FormID that isn't the one Mutagen writes for this FormKey is written back as read (RawHeaderFormIds)
        RawHeaderFormIds.Remember(record, rawFormId, frame.MetaData);
        if (frame.MetaData.ChildRecordsHeadersOnly)
        {
            if (frame.MetaData.HeadersOnlyParentRead)
            {
                // MajorRecordReader's ChildRecordRead.Headers (C58/W9): a child is read from its header alone
                frame.SetToFinalPosition();
                frame.MetaData.FormVersion = null;
                return record;
            }
            frame.MetaData.HeadersOnlyParentRead = true;
        }
        // Where each field's subrecords start, to note records whose subrecords come in an order Mutagen does not write
        var fieldStarts = frame.MetaData.Constants.KeepSubrecordOrder ? SubrecordOrder.FieldStarts : null;
        var firstField = fieldStarts?.Count ?? 0;
        // Where the record held FormIDs Mutagen writes differently (matched by type and field only, see SubrecordOrder)
        var rewritten = fieldStarts != null ? SubrecordOrder.Rewritten : null;
        var firstRewritten = rewritten?.Count ?? 0;
        try
        {
            MutagenFrame targetFrame = frame;
            if (record.IsCompressed
                && !(ValuePositionRecorder.On && ValuePositionRecorder.Decompress(record, frame, out targetFrame)))
            {
                if (fieldStarts != null && frame.MetaData.KeepCompressedRecords)
                {
                    // Keep the compressed content as read, to write it back while the record is unchanged (CompressedOriginals)
                    var compressedStart = frame.Position;
                    CompressedOriginals.Remember(record, frame.ReadMemory(checked((int)frame.Remaining), readSafe: true));
                    frame.Position = compressedStart;
                }
                targetFrame = frame.Decompress();
            }

            if (keptHeaderRest != null && !ValuePositionRecorder.On)
            {
                var keptStart = targetFrame.Position;
                ContentOriginals.Remember(
                    record,
                    keptHeaderRest,
                    targetFrame.ReadMemory(checked((int)targetFrame.Remaining), readSafe: true),
                    frame.MetaData);
                targetFrame.Position = keptStart;
            }

            Dictionary<RecordType, int>? recordParseCount = null;
            var lastParsed = new PreviousParse();
            var contentStart = targetFrame.Position;
            if (ValuePositionRecorder.On) ValuePositionRecorder.ContentStart(record, targetFrame);
            var highestIndex = -1;
            var outOfOrder = false;
            while (!targetFrame.Complete)
            {
                var subMeta = targetFrame.GetSubrecordHeader();
                var finalPos = targetFrame.Position + subMeta.TotalLength;
                var subrecordStart = targetFrame.Position;
                ParseResult parsed;
                var unknownBefore = fieldStarts != null ? SubrecordOrder.UnknownLength(record) : 0;
                var positionsMark = ValuePositionRecorder.On ? ValuePositionRecorder.Mark() : 0;
                try
                {
                    if (rewritten != null) SubrecordOrder.NonCanonicalFormIdRead = false;
                    parsed = fillTyped(
                        record: record,
                        frame: targetFrame,
                        lastParsed: lastParsed,
                        recordParseCount: recordParseCount,
                        nextRecordType: subMeta.RecordType,
                        contentLength: lastParsed.LengthOverride ?? subMeta.ContentLength,
                        translationParams: translationParams);
                    if (ValuePositionRecorder.On) ValuePositionRecorder.CloseTo(targetFrame, positionsMark);
                }
                catch (Exception ex)
                    when (ex is not SubrecordException)
                {
                    throw new SubrecordException(
                        subMeta.RecordType,
                        record.FormKey,
                        majorRecordType: record.Registration.ClassType,
                        modKey: frame.Reader.MetaData.ModKey,
                        edid: record.EditorID,
                        innerException: ex);
                }

                if (!parsed.KeepParsing) break;
                if (present != null && parsed.ParsedIndex is { } presentIndex) present.Add(presentIndex);
                if (rewritten != null && SubrecordOrder.NonCanonicalFormIdRead)
                {
                    rewritten.Add((checked((int)(subrecordStart - contentStart)), checked((int)(Math.Max(targetFrame.Position, finalPos) - contentStart))));
                }
                if (parsed.ParsedIndex is { } parsedIndex)
                {
                    fieldStarts?.Add((checked((int)(subrecordStart - contentStart)), parsedIndex));
                    // A field read before one that comes earlier, or read again (a gendered field whose parts are split,
                    // MOD2 MO2F FLLD XFLG FLLD): Mutagen may write its subrecords in another order
                    if (parsedIndex <= highestIndex)
                    {
                        outOfOrder = true;
                    }
                    else
                    {
                        highestIndex = parsedIndex;
                    }
                }
                else if (fieldStarts != null && SubrecordOrder.UnknownLength(record) > unknownBefore)
                {
                    // A subrecord no field claims, kept as unknown: it is written after every field
                    fieldStarts.Add((checked((int)(subrecordStart - contentStart)), SubrecordOrder.UnknownField));
                    highestIndex = SubrecordOrder.UnknownField;
                }
                if (parsed.DuplicateParseMarker != null)
                {
                    if (recordParseCount == null)
                    {
                        recordParseCount = new Dictionary<RecordType, int>();
                    }

                    recordParseCount[parsed.DuplicateParseMarker!.Value] =
                        recordParseCount.GetOrAdd(parsed.DuplicateParseMarker!.Value) + 1;
                }

                if (targetFrame.Position < finalPos)
                {
                    targetFrame.Position = finalPos;
                }

                lastParsed = parsed;
            }
            if (present != null)
            {
                PresentFields.Remember(record, present, recording == null ? [] : ValuePositionRecorder.FieldsNoted(recording, recordingFrom));
            }

            if (outOfOrder && fieldStarts != null)
            {
                targetFrame.Position = contentStart;
                SubrecordOrder.Remember(
                    record,
                    targetFrame.ReadSpan(checked((int)(targetFrame.FinalLocation - contentStart))),
                    frame.MetaData.Constants,
                    fieldStarts,
                    firstField,
                    rewritten,
                    firstRewritten);
            }
            if (rewritten != null && rewritten.Count > firstRewritten)
            {
                // Own FormIDs in links stored in another form than Mutagen writes (a Small/Medium plugin mixing its full
                // index and its FE/FD form): kept, to write unchanged links back as stored (OwnFormIdForms, C163)
                targetFrame.Position = contentStart;
                Mutagen.Bethesda.Plugins.Masters.OwnFormIdForms.Remember(
                    record,
                    targetFrame.ReadSpan(checked((int)(targetFrame.FinalLocation - contentStart))),
                    frame.MetaData.Constants,
                    frame.MetaData.MasterReferences,
                    rewritten,
                    firstRewritten);
            }

            frame.SetToFinalPosition();
            frame.MetaData.FormVersion = null;
            return record;
        }
        catch (Exception ex)
        {
            RecordException.EnrichAndThrow(ex, record);
            throw;
        }
        finally
        {
            fieldStarts?.RemoveRange(firstField, fieldStarts.Count - firstField);
            rewritten?.RemoveRange(firstRewritten, rewritten.Count - firstRewritten);
        }
    }

    internal static M RecordParse<M>(
        M record,
        MutagenFrame frame,
        RecordTypeConverter? recordTypeConverter,
        RecordStructFill<M> fillStructs)
    {
        fillStructs?.Invoke(
            record: record,
            frame: frame);
        return record;
    }

    internal static M RecordParse<M>(
        M record,
        MutagenFrame frame,
        TypedParseParams translationParams,
        RecordStructFill<M> fillStructs,
        MajorRecordFill<M> fillTyped)
    {
        var structsMark = ValuePositionRecorder.On ? ValuePositionRecorder.Mark() : 0;
        fillStructs?.Invoke(
            record: record,
            frame: frame);
        if (ValuePositionRecorder.On) ValuePositionRecorder.CloseTo(frame, structsMark);
        Dictionary<RecordType, int>? recordParseCount = null;
        var previousParse = new PreviousParse();
        while (!frame.Complete)
        {
            var subMeta = frame.GetSubrecordHeader();
            var finalPos = frame.Position + subMeta.TotalLength;
            var positionsMark = ValuePositionRecorder.On ? ValuePositionRecorder.Mark() : 0;
            var parsed = fillTyped(
                record: record,
                frame: frame,
                lastParsed: previousParse,
                recordParseCount: recordParseCount,
                nextRecordType: subMeta.RecordType,
                contentLength: previousParse.LengthOverride ?? subMeta.ContentLength,
                translationParams: translationParams);
            if (ValuePositionRecorder.On) ValuePositionRecorder.CloseTo(frame, positionsMark);
            if (!parsed.KeepParsing) break;
            if (parsed.DuplicateParseMarker != null)
            {
                if (recordParseCount == null)
                {
                    recordParseCount = new Dictionary<RecordType, int>();
                }

                recordParseCount[parsed.DuplicateParseMarker!.Value] =
                    recordParseCount.GetOrAdd(parsed.DuplicateParseMarker!.Value) + 1;
            }

            if (frame.Position < finalPos)
            {
                frame.Position = finalPos;
            }

            previousParse = parsed;
        }

        return record;
    }

    internal static M SubrecordParse<M>(
        M record,
        MutagenFrame frame,
        TypedParseParams translationParams,
        RecordStructFill<M> fillStructs)
    {
        fillStructs?.Invoke(
            record: record,
            frame: frame);
        return record;
    }

    internal static M SubrecordParse<M>(
        M record,
        MutagenFrame frame,
        TypedParseParams translationParams,
        SubrecordFill<M> fillTyped)
    {
        return SubrecordParse(
            record,
            frame,
            translationParams,
            fillStructs: null,
            fillTyped: fillTyped);
    }

    internal static M SubrecordParse<M>(
        M record,
        MutagenFrame frame,
        TypedParseParams translationParams,
        RecordStructFill<M>? fillStructs,
        SubrecordFill<M> fillTyped)
    {
        var structsMark = ValuePositionRecorder.On ? ValuePositionRecorder.Mark() : 0;
        fillStructs?.Invoke(
            record: record,
            frame: frame);
        if (ValuePositionRecorder.On) ValuePositionRecorder.CloseTo(frame, structsMark);
        // A parent that read an overflow (XXXX) hands the real length of our first subrecord over in LengthOverride
        // (that subrecord's own header says 0). Apply it to the first subrecord only, like the parent's own loop does.
        var lastParsed = new PreviousParse(parsedIndex: null, lengthOverride: translationParams.LengthOverride);
        Dictionary<RecordType, int>? recordParseCount = null;

        // Keep going past the frame, as subrecord frames might not contain followup subrecords
        // when bundled.  Rely on Stop commands to break accordingly
        while (!frame.Reader.Complete)
        {
            var subMeta = frame.GetSubrecordHeader();
            var finalPos = frame.Position + subMeta.TotalLength;
            var positionsMark = ValuePositionRecorder.On ? ValuePositionRecorder.Mark() : 0;
            var parsed = fillTyped(
                record: record,
                frame: frame,
                previousSubrecordParse: lastParsed,
                recordParseCount: recordParseCount,
                nextRecordType: subMeta.RecordType,
                contentLength: lastParsed.LengthOverride ?? subMeta.ContentLength,
                translationParams: translationParams);
            if (ValuePositionRecorder.On) ValuePositionRecorder.CloseTo(frame, positionsMark);
            if (!parsed.KeepParsing)
            {
                if (lastParsed.LengthOverride.HasValue)
                {
                    frame.Position -= frame.MetaData.Constants.SubConstants.HeaderLength + 4;
                }
                break;
            }
            if (frame.Position < finalPos)
            {
                frame.Position = finalPos;
            }

            if (parsed.DuplicateParseMarker != null)
            {
                if (recordParseCount == null)
                {
                    recordParseCount = new Dictionary<RecordType, int>();
                }

                recordParseCount[parsed.DuplicateParseMarker!.Value] =
                    recordParseCount.GetOrAdd(parsed.DuplicateParseMarker!.Value) + 1;
            }

            lastParsed = parsed;
        }

        return record;
    }

    internal static G GroupParse<G>(
        G record,
        MutagenFrame frame,
        TypedParseParams translationParams,
        RecordStructFill<G> fillStructs,
        RecordTypeFill<G> fillTyped)
    {
        var groupMeta = frame.GetGroupHeader();
        if (!groupMeta.IsGroup)
        {
            throw new ArgumentException($"Expected GRUP header was not read in: {frame.Position}");
        }

        frame.Position += groupMeta.TypeAndLengthLength;
        frame = frame.ReadAndReframe(checked((int)(groupMeta.TotalLength - groupMeta.TypeAndLengthLength)));

        fillStructs?.Invoke(
            record: record,
            frame: frame);
        while (!frame.Complete)
        {
            // Group contents are major records and subgroups, whose lengths are 4 bytes wide
            var nextHeader = frame.Reader.GetVariableHeader(subRecords: false);
            var nextRecordType = nextHeader.RecordType;
            var contentLength = checked((int)nextHeader.ContentLength);
            var finalPos = frame.Position + nextHeader.TotalLength;
            var parsed = fillTyped(
                record: record,
                frame: frame,
                recordParseCount: null,
                nextRecordType: nextRecordType,
                contentLength: contentLength,
                translationParams: translationParams);
            if (!parsed.KeepParsing) break;
            if (frame.Position < finalPos)
            {
                frame.Position = finalPos;
            }
        }

        frame.SetToFinalPosition();
        return record;
    }

    internal static TGroup GroupParse<TGroup, TRecord>(
        TGroup record,
        MutagenFrame frame,
        TypedParseParams translationParams,
        RecordType expectedRecordType,
        RecordStructFill<TGroup> fillStructs)
        where TGroup : IGroup<TRecord>
        where TRecord : class, IMajorRecord
    {
        return GroupParse(
            record,
            frame,
            translationParams,
            fillStructs,
            (rec, frame, rpCount, next, contLen, translParam) =>
            {
                if (next.Equals(expectedRecordType))
                {
                    Mutagen.Bethesda.Plugins.Binary.Translations.ListBinaryTranslation<TRecord>.Instance.Parse(
                        reader: frame,
                        triggeringRecord: expectedRecordType,
                        item: rec.RecordCache,
                        transl: LoquiBinaryTranslation<TRecord>.Instance.Parse);
                }
                else if (SubgroupsBinaryTranslation<TRecord>.TryReadOrphanedSubgroups(frame, out var record))
                {
                    rec.RecordCache.Add(record);
                }
                else
                {
                    frame.Position += contLen + frame.MetaData.Constants.MajorConstants.HeaderLength;
                }
                return default(int?);
            });
    }

    internal static TMod ModParse<TMod, TImportMask>(
        TMod record,
        MutagenFrame frame,
        TImportMask importMask,
        ModRecordTypeFill<TMod, TImportMask> fillTyped)
        where TMod : IMod, IClearable
    {
        record.Clear();
        var modHeader = frame.Reader.GetModHeader();
        // How the mod stores its own FormIDs, if read from its file, to write it back the same way
        Mutagen.Bethesda.Plugins.Masters.OwnFormIdStyle.Set(record,
            (frame.MetaData.MasterReferences as Mutagen.Bethesda.Plugins.Masters.SeparatedMasterPackage)?.OwnFormIdsStyled);
        // Records a later record with the same FormKey replaces while reading are collected here (DuplicateRecords)
        DuplicateRecords.Attach(record, frame.MetaData);
        fillTyped(
            record: record,
            frame: frame,
            importMask: importMask,
            nextRecordType: modHeader.RecordType,
            contentLength: checked((int)modHeader.ContentLength),
            translationParams: null);
        var emptyGroups = new EmptyTopLevelGroups.Collector(frame.MetaData.Constants);
        while (!frame.Complete)
        {
            var groupHeader = frame.GetGroupHeader();
            if (!groupHeader.IsGroup)
            {
                throw new ArgumentException("Did not see GRUP header as expected.");
            }
            emptyGroups.Saw(groupHeader);

            var len = checked((int)groupHeader.ContentLength);
            var finalPos = frame.Position + groupHeader.TotalLength;
            if (len == 0 && frame.MetaData.Constants.KeepUnchangedRecordBytes)
            {
                // An empty top-level group holds nothing to read, and is written back from its header as noted above.
                // Read into its record type's group, its header would replace the one of a group of the same type
                // that holds records (Skyrim.esm: two HAZD groups, the second empty)
                frame.Position = finalPos;
                continue;
            }

            var parsed = fillTyped(
                record: record,
                frame: frame,
                importMask: importMask,
                nextRecordType: groupHeader.ContainedRecordType,
                contentLength: len,
                translationParams: null);
            if (!parsed.KeepParsing) break;
            if (frame.Position < finalPos)
            {
                frame.Position = finalPos;
            }
        }

        emptyGroups.Finish(record);
        frame.SetToFinalPosition();
        // Starfield: which records met the overridden-forms rule when read, so the file's list is written back as it
        // was while they are unchanged (OverriddenFormsBaseline)
        OverriddenFormsBaseline.RememberRead(record);
        return record;
    }

    internal static async Task CompileStreamsInto(IEnumerable<Task<IEnumerable<Stream>>> inStreams, Stream outStream)
    {
        var streams = await Task.WhenAll(inStreams).ConfigureAwait(false);
        foreach (var s in streams.SelectMany(s => s))
        {
            s.Position = 0;
            s.CopyTo(outStream);
        }
    }

    internal static async Task CompileStreamsInto(Task<IEnumerable<Stream>> inStreams, Stream outStream)
    {
        var streams = await inStreams.ConfigureAwait(false);
        foreach (var s in streams)
        {
            s.Position = 0;
            s.CopyTo(outStream);
        }
    }

    internal static async Task CompileStreamsInto(IEnumerable<Task<Stream>> inStreams, Stream outStream)
    {
        foreach (var sTask in inStreams)
        {
            var s = await sTask.ConfigureAwait(false);
            s.Position = 0;
            s.CopyTo(outStream);
        }
    }

    /// <summary>
    /// Writes a mod's top-level group streams, with the empty top-level groups it was read with in their places
    /// </summary>
    internal static void CompileStreamsInto(object mod, IEnumerable<Stream> inStreams, Stream outStream)
        => EmptyTopLevelGroups.Compile(mod, inStreams, outStream);

    internal static bool HasKeptEmptyGroups(object mod) => EmptyTopLevelGroups.TryGet(mod, out _);

    internal static void CompileStreamsInto(IEnumerable<Stream> inStreams, Stream outStream)
    {
        foreach (var s in inStreams)
        {
            s.Position = 0;
            s.CopyTo(outStream);
        }
    }

    internal static void SetGroupLength(
        byte[] bytes,
        uint len)
    {
        var bytesSpan = bytes.AsSpan();
        BinaryPrimitives.WriteUInt32LittleEndian(bytesSpan.Slice(4), len);
    }

    internal static async Task<IEnumerable<Stream>> CompileSetGroupLength(
        IEnumerable<Task<Stream>> streams,
        byte[] bytes)
    {
        var ret = await Task.WhenAll(streams).ConfigureAwait(false);
        SetGroupLength(bytes, (uint)ret.Sum(i => i.Length));
        return ret;
    }

    internal static void CompileSetGroupLength(
        IEnumerable<Stream> streams,
        byte[] bytes)
    {
        SetGroupLength(bytes, (uint)streams.WhereNotNull().Sum(i => i.Length));
    }

    internal static void SkipPastAll(IBinaryReadStream stream, GameConstants meta, RecordType recordType)
    {
        while (stream.TryReadSubrecord(meta, recordType, out var _))
        {
        }
    }

    internal static RecordType GetRecordType<T>()
    {
        return (RecordType)LoquiRegistration.GetRegister(typeof(T))!.GetType()
            .GetField(Constants.TriggeringRecordTypeMember)!.GetValue(null)!;
    }

    internal static ReadOnlyMemorySlice<byte>? ReadByteArrayWithOverflow(
        ReadOnlyMemorySlice<byte> bytes,
        GameConstants constants,
        int? loc,
        int? lengthOverride)
    {
        if (!loc.HasValue) return null;
        var header = constants.Subrecord(bytes[loc.Value..]);
        if (lengthOverride != null)
        {
            return bytes.Slice(
                loc.Value + header.HeaderLength,
                lengthOverride.Value);
        }
        else
        {
            return header.Content;
        }
    }

    internal static int HandleOverlayRecordOverflow(
        int? existingLoc,
        OverlayStream stream,
        int offset,
        ReadOnlyMemorySlice<byte> data,
        GameConstants constants)
    {
        if (existingLoc.HasValue)
        {
            var overflowHeader = constants.Subrecord(data.Slice(existingLoc.Value));
            var len = checked((int)BinaryPrimitives.ReadUInt32LittleEndian(overflowHeader.Content));
            // Need to skip the data record, which doesn't have a proper length
            stream.Position += constants.SubConstants.HeaderLength + len;
            return existingLoc.Value;
        }
        else
        {
            return stream.Position - offset;
        }
    }

    internal static AssetLink<TAssetType>? AssetNullableDeepCopyIn<TAssetType>(AssetLink<TAssetType>? lhs, IAssetLinkGetter<TAssetType>? rhs)
        where TAssetType : class, IAssetType
    {
        if (rhs == null) return null;
        if (lhs == null)
        {
            return new AssetLink<TAssetType>(rhs.GivenPath);
        }

        lhs.GivenPath = rhs.GivenPath;
        return lhs;
    }

    internal static BinaryWriteParameters SetStringsWriter(
        IModGetter mod,
        BinaryWriteParameters writeParameters,
        string path,
        ModKey modKey)
    {
        if (writeParameters.StringsWriter != null) return writeParameters;
        if (!mod.UsingLocalization) return writeParameters;

        return writeParameters with
        {
            StringsWriter = new StringsWriter(
                release: mod.GameRelease,
                modKey: modKey,
                writeDirectory: Path.Combine(Path.GetDirectoryName(path)!, "Strings"),
                encodingProvider: MutagenEncoding.Default,
                fileSystem: writeParameters.FileSystem.GetOrDefault())
        };
    }

    internal static void WriteMajorRecord<TMajor>(
        MutagenWriter writer,
        TypedWriteParams translationParams,
        RecordType type,
        TMajor item,
        Action<TMajor, MutagenWriter> writeEmbedded,
        Action<TMajor, MutagenWriter, TypedWriteParams> writeRecordTypes,
        RecordType? endMarker = null)
        where TMajor : IMajorRecordGetter
    {
        try
        {
            // A record with the same FormKey that this one replaced while reading, and that came first (DuplicateRecords)
            DuplicateRecords.WriteBefore(item, writer);
            WriteMajorRecordItself(writer, translationParams, type, item, writeEmbedded, writeRecordTypes, endMarker);
            // ... or that came after this one
            DuplicateRecords.WriteAfter(item, writer);
        }
        catch (Exception ex)
        {
            RecordException.EnrichAndThrow(ex, item);
            throw;
        }
    }

    private static void WriteMajorRecordItself<TMajor>(
        MutagenWriter writer,
        TypedWriteParams translationParams,
        RecordType type,
        TMajor item,
        Action<TMajor, MutagenWriter> writeEmbedded,
        Action<TMajor, MutagenWriter, TypedWriteParams> writeRecordTypes,
        RecordType? endMarker)
        where TMajor : IMajorRecordGetter
    {
        {
            var headerPos = writer.Position;
            using (HeaderExport.Record(
                       writer: writer,
                       record: translationParams.ConvertToCustom(type)))
            {
                writeEmbedded(item, writer);
                // A header FormID read as stored, not as Mutagen would write it, goes back as read (RawHeaderFormIds)
                RawHeaderFormIds.Restore(item, writer, headerPos);
                // Starfield and Skyrim keep what a deleted record holds. Writing the header only would lose it:
                // a placed reference's base object, a global's value, a cell's data. (Skyrim's own plugins hold
                // deleted placed references with their base object: Update.esm, Dawnguard.esm, HearthFires.esm.)
                if (item.IsDeleted
                    && writer.MetaData.Constants.Release.ToCategory() is not (GameCategory.Starfield or GameCategory.Skyrim))
                {
                    if (item.IsCompressed)
                    {
                        // Deleted records are written without content, so there is nothing to compress.
                        // Leaving the flag on would mark an empty body as compressed, which cannot be read back
                        ClearCompressedFlag(writer, headerPos, item.MajorRecordFlagsRaw);
                    }
                    return;
                }

                writer.MetaData.FormVersion = item.FormVersion;
                // The compressed content the record was read with, written again if the record still holds exactly it
                ReadOnlyMemorySlice<byte>? compressedOriginal =
                    item.IsCompressed
                    && writer.MetaData.Constants.KeepSubrecordOrder
                    && CompressedOriginals.TryGet(item, out var original)
                        ? (ReadOnlyMemorySlice<byte>?)original
                        : null;
                // Own FormIDs in links stored in another form than Mutagen writes, put back where unchanged (C163)
                var ownForms = writer.MetaData.Constants.KeepSubrecordOrder
                    ? Mutagen.Bethesda.Plugins.Masters.OwnFormIdForms.Get(item)
                    : null;
                // An overlay reads its links while it is written; one read in a form Mutagen writes differently (a master
                // index past the list, decision 6.1 revised, C189) marks the record to look for such FormIDs afterwards
                var overlayKeepsForms = writer.MetaData.Constants.KeepSubrecordOrder
                    && item is Mutagen.Bethesda.Plugins.Binary.Overlay.PluginBinaryOverlay;
                // The subrecords the record was read with, written again where it is unchanged (ContentOriginals)
                ContentOriginals.Holder? keptContent =
                    writer.MetaData.Constants.KeepUnchangedRecordBytes
                    && UnchangedRecordBytes.Enabled
                    && ContentOriginals.TryGet(item, out var keptHolder)
                    && ContentOriginals.SameFormIds(keptHolder.Meta, writer.MetaData)
                        ? keptHolder
                        : null;
                using (CompressionExport.Compression(item.IsCompressed, writer, compressedOriginal, out var writerToUse))
                {
                    SubrecordOrder.Entry[]? order = null;
                    // StoredFormIdMixIn.GetStoredFormIds: this record is written to find where its FormIDs sit (C203)
                    var recording = FormIdPositionRecorder.IsTarget(item);
                    if (recording
                        || keptContent != null
                        || (writer.MetaData.Constants.KeepSubrecordOrder
                            && (SubrecordOrder.TryGet(item, out order) || ownForms != null || overlayKeepsForms)))
                    {
                        // Written as usual into a buffer, then in the order the record was read in, if it is unchanged
                        using var rented = RecordBuffer.Rent();
                        var buffer = rented.Stream;
                        if (overlayKeepsForms) SubrecordOrder.NonCanonicalFormIdRead = false;
                        if (recording) FormIdPositionRecorder.StartContent(item);
                        using (var bufferWriter = new MutagenWriter(buffer, writerToUse.MetaData, dispose: false))
                        {
                            writeRecordTypes(item, bufferWriter, translationParams);
                            // Subrecords no field claimed, kept from the read (written only to the same plugin and master list)
                            MajorRecordUnknownSubrecords.Write(item, writer, bufferWriter);
                            if (endMarker != null)
                            {
                                using (HeaderExport.Subrecord(bufferWriter, endMarker.Value)) {}
                            }
                        }
                        var written = buffer.GetBuffer().AsSpan(0, checked((int)buffer.Length));
                        // The write read such a FormID, or the overlay read one when the record was made: links it parsed
                        // then (a perk's effects) aren't read again by the write (C69)
                        if (overlayKeepsForms
                            && (SubrecordOrder.NonCanonicalFormIdRead
                                || Mutagen.Bethesda.Plugins.Masters.OwnFormIdForms.ReadNonCanonicalWhenMade(item)))
                        {
                            ownForms = Mutagen.Bethesda.Plugins.Masters.OwnFormIdForms.GetIncludingPastList(item) ?? ownForms;
                        }
                        if (ownForms != null)
                        {
                            Mutagen.Bethesda.Plugins.Masters.OwnFormIdForms.Restore(written, ownForms, writerToUse);
                        }
                        if (recording)
                        {
                            // The subrecords as they are written back (stored forms put back), and where each FormID sits
                            FormIdPositionRecorder.Capture(item, buffer, written);
                        }
                        if (keptContent != null)
                        {
                            if (order == null && writer.MetaData.Constants.KeepSubrecordOrder) SubrecordOrder.TryGet(item, out order);
                            WriteKeepingUnchanged(
                                item, written, order, keptContent, writer, writerToUse,
                                translationParams, type, writeRecordTypes, endMarker);
                        }
                        else if (order == null
                            || !SubrecordOrder.TryWriteInOrder(written, order, writerToUse,
                                unchangeable: item is Mutagen.Bethesda.Plugins.Binary.Overlay.PluginBinaryOverlay))
                        {
                            writerToUse.Write(written);
                        }
                    }
                    else
                    {
                        writeRecordTypes(item, writerToUse, translationParams);
                        MajorRecordUnknownSubrecords.Write(item, writer, writerToUse);
                        if (endMarker != null)
                        {
                            using (HeaderExport.Subrecord(writerToUse, endMarker.Value)) {}
                        }
                    }
                }
                writer.MetaData.FormVersion = null;
            }
        }
    }

    /// <summary>
    /// Writes a record's subrecords, with the bytes they were read with where the record is unchanged (ContentOriginals)
    /// </summary>
    private static void WriteKeepingUnchanged<TMajor>(
        TMajor item,
        ReadOnlySpan<byte> written,
        SubrecordOrder.Entry[]? order,
        ContentOriginals.Holder kept,
        MutagenWriter writer,
        MutagenWriter writerToUse,
        TypedWriteParams translationParams,
        RecordType type,
        Action<TMajor, MutagenWriter, TypedWriteParams> writeRecordTypes,
        RecordType? endMarker)
        where TMajor : IMajorRecordGetter
    {
        var unchangeable = item is Mutagen.Bethesda.Plugins.Binary.Overlay.PluginBinaryOverlay;
        using var rented = RecordBuffer.Rent();
        var ordered = rented.Stream;
        using (var orderedWriter = new MutagenWriter(ordered, writerToUse.MetaData, dispose: false))
        {
            if (order == null || !SubrecordOrder.TryWriteInOrder(written, order, orderedWriter, unchangeable: unchangeable))
            {
                orderedWriter.Write(written);
            }
        }
        ContentOriginals.Write(
            ordered.GetBuffer().AsSpan(0, checked((int)ordered.Length)),
            kept,
            unchangeable,
            content => WrittenFromKept(item, kept, content, writer, writerToUse, translationParams, type, writeRecordTypes, endMarker),
            writerToUse);
    }

    /// <summary>
    /// The subrecords Mutagen writes for a record's kept bytes (or for <paramref name="content"/>, read as that
    /// record's subrecords): the bytes read again by the full import's reader into a record of their own, and that
    /// record written the way <paramref name="item"/> is. Null when that can't be done.
    /// </summary>
    private static byte[]? WrittenFromKept<TMajor>(
        TMajor item,
        ContentOriginals.Holder kept,
        byte[]? content,
        MutagenWriter writer,
        MutagenWriter writerToUse,
        TypedWriteParams translationParams,
        RecordType type,
        Action<TMajor, MutagenWriter, TypedWriteParams> writeRecordTypes,
        RecordType? endMarker)
        where TMajor : IMajorRecordGetter
    {
        var recordType = translationParams.ConvertToCustom(type);
        var creator = Mutagen.Bethesda.Plugins.Binary.MajorRecordReader.GetCreator(kept.Meta.Constants.Release.ToCategory(), recordType);
        if (creator == null) return null;
        IMajorRecord again;
        try
        {
            // The reader sets the form version it reads on the file's metadata: one read at a time
            lock (kept.Meta)
            {
                var formVersion = kept.Meta.FormVersion;
                try
                {
                    again = creator(new MutagenFrame(new MutagenMemoryReadStream(
                        content == null ? kept.RecordBytes(recordType) : kept.RecordBytes(recordType, content), kept.Meta)));
                }
                finally
                {
                    kept.Meta.FormVersion = formVersion;
                }
            }
        }
        catch (Exception)
        {
            return null;
        }
        if (again is not TMajor typed || again.GetType() != item.GetType()) return null;
        // Written only to compare: a text isn't given a place in the string files a second time (OnlyAsk). A text
        // that kept the ID it was read with gives that ID again; any other gives 0, so its subrecord differs from
        // the record's own and is written from the record.
        var meta = writerToUse.MetaData;
        var writerFormVersion = meta.FormVersion;
        try
        {
            meta.FormVersion = typed.FormVersion;
            Mutagen.Bethesda.Strings.StringsWriter.OnlyAsk = true;
            using var rented = RecordBuffer.Rent();
            var buffer = rented.Stream;
            using (var bufferWriter = new MutagenWriter(buffer, meta, dispose: false))
            {
                writeRecordTypes(typed, bufferWriter, translationParams);
                MajorRecordUnknownSubrecords.Write(typed, writer, bufferWriter);
                if (endMarker != null)
                {
                    using (HeaderExport.Subrecord(bufferWriter, endMarker.Value)) {}
                }
            }
            var written = buffer.GetBuffer().AsSpan(0, checked((int)buffer.Length));
            if (writer.MetaData.Constants.KeepSubrecordOrder)
            {
                var ownForms = Mutagen.Bethesda.Plugins.Masters.OwnFormIdForms.Get(typed);
                if (ownForms != null) Mutagen.Bethesda.Plugins.Masters.OwnFormIdForms.Restore(written, ownForms, writerToUse);
            }
            using var result = new MemoryStream();
            using (var resultWriter = new MutagenWriter(result, meta, dispose: false))
            {
                if (!writer.MetaData.Constants.KeepSubrecordOrder
                    || !SubrecordOrder.TryGet(typed, out var order)
                    || !SubrecordOrder.TryWriteInOrder(written, order, resultWriter))
                {
                    resultWriter.Write(written);
                }
            }
            return result.ToArray();
        }
        finally
        {
            Mutagen.Bethesda.Strings.StringsWriter.OnlyAsk = false;
            meta.FormVersion = writerFormVersion;
        }
    }

    /// <summary>
    /// A buffer to write one record's subrecords into, reused on the thread (a nested use gets its own)
    /// </summary>
    private sealed class RecordBuffer : IDisposable
    {
        [ThreadStatic] private static RecordBuffer? _free;
        public readonly MemoryStream Stream = new();

        public static RecordBuffer Rent()
        {
            var ret = _free ?? new RecordBuffer();
            _free = null;
            ret.Stream.SetLength(0);
            return ret;
        }

        public void Dispose()
        {
            // Large buffers aren't kept
            if (Stream.Capacity <= 1 << 20) _free = this;
        }
    }

    private static void ClearCompressedFlag(MutagenWriter writer, long headerPos, int flags)
    {
        var endPos = writer.Position;
        writer.Position = headerPos + writer.MetaData.Constants.MajorConstants.FlagLocationOffset;
        writer.Write(flags & ~Constants.CompressedFlag);
        writer.Position = endPos;
    }
}