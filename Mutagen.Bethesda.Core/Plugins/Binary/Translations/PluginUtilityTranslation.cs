using Loqui;
using Mutagen.Bethesda.Plugins.Binary.Overlay;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Exceptions;
using Mutagen.Bethesda.Plugins.Internals;
using Mutagen.Bethesda.Plugins.Masters;
using Mutagen.Bethesda.Plugins.Meta;
using Mutagen.Bethesda.Plugins.Records;
using Mutagen.Bethesda.Plugins.Utility;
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
        frame.MetaData.FormVersion = (ushort?)frame.Reader.GetMajorRecordHeader().FormVersion;
        frame = frame.SpawnWithFinalPosition(HeaderTranslation.ParseRecord(frame.Reader));
        var structsMark = ValuePositionRecorder.On ? ValuePositionRecorder.Mark() : 0;
        fillStructs(
            record: record,
            frame: frame);
        if (ValuePositionRecorder.On) ValuePositionRecorder.CloseTo(frame, structsMark);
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
        try
        {
            MutagenFrame targetFrame = frame;
            if (record.IsCompressed
                && !(ValuePositionRecorder.On && ValuePositionRecorder.Decompress(record, frame, out targetFrame)))
            {
                targetFrame = frame.Decompress();
            }

            if (ValuePositionRecorder.On) ValuePositionRecorder.ContentStart(record, targetFrame);
            if (present != null && record.IsPartialForm())
            {
                PresentFields.RememberTypes(record,
                    targetFrame.Reader.GetSpan(checked((int)targetFrame.Remaining), readSafe: false), targetFrame.MetaData.Constants);
            }
            if (record is IMajorRecordInternal item
                && ForeignSubrecords.Find(targetFrame, targetFrame.FinalLocation, record) is { } foreign)
            {
                ReadWithoutForeign(record, item, targetFrame, foreign, translationParams, fillTyped, present);
            }
            else
            {
                ReadSubrecords(record, targetFrame, translationParams, fillTyped, present);
            }
            if (present != null)
            {
                PresentFields.Remember(record, present, recording == null ? [] : ValuePositionRecorder.FieldsNoted(recording, recordingFrom));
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
    }

    private static void ReadWithoutForeign<M>(
        M record,
        IMajorRecordInternal item,
        MutagenFrame targetFrame,
        List<ForeignSubrecords.Unit> foreign,
        TypedParseParams translationParams,
        MajorRecordFill<M> fillTyped,
        List<int>? present)
        where M : IMajorRecordGetter
    {
        var contentAt = targetFrame.PositionWithOffset;
        var content = targetFrame.ReadBytes(checked((int)targetFrame.Remaining));
        var meta = targetFrame.MetaData;
        var recording = ValuePositionRecorder.On ? ValuePositionRecorder.Current : null;
        var notedFrom = recording?.Nodes.Count ?? 0;
        var outerKept = ForeignSubrecords.Kept;
        var outerAlone = MajorRecordUnknownSubrecords.ContentAlone;
        var kept = ForeignSubrecords.Kept = new List<ForeignSubrecords.Unit>();
        MajorRecordUnknownSubrecords.ContentAlone = true;
        MajorRecordUnknownSubrecords.Forget();
        try
        {
            ReadSubrecords(
                record,
                new MutagenFrame(new MutagenMemoryReadStream(ForeignSubrecords.Without(content, foreign), meta, offsetReference: contentAt)),
                translationParams,
                fillTyped,
                present);
        }
        finally
        {
            ForeignSubrecords.Kept = outerKept;
            MajorRecordUnknownSubrecords.ContentAlone = outerAlone;
        }
        if (recording != null)
        {
            ValuePositionRecorder.Move(recording, notedFrom, pos => contentAt + ForeignSubrecords.InWhole((int)(pos - contentAt), foreign));
        }
        var (bytes, place) = ForeignSubrecords.Keep(item, content, foreign, kept, meta.Constants);
        item.UnknownSubrecords = bytes;
        item.UnknownSubrecordsSource = MajorRecordUnknownSubrecords.SourceKey(meta.MasterReferences);
        item.UnknownSubrecordsPlace = place;
    }

    private static void ReadSubrecords<M>(
        M record,
        MutagenFrame targetFrame,
        TypedParseParams translationParams,
        MajorRecordFill<M> fillTyped,
        List<int>? present)
        where M : IMajorRecordGetter
    {
        Dictionary<RecordType, int>? recordParseCount = null;
        var lastParsed = new PreviousParse();
        // A hand-read field is given its subrecord alone: this lets it keep one as unread (KeepRepeat)
        var outerRecordFrame = MajorRecordUnknownSubrecords.RecordFrame;
        MajorRecordUnknownSubrecords.RecordFrame = targetFrame;
        try
        {
            while (!targetFrame.Complete)
            {
                var subMeta = targetFrame.GetSubrecordHeader();
                var finalPos = targetFrame.Position + subMeta.TotalLength;
                ParseResult parsed;
                var positionsMark = ValuePositionRecorder.On ? ValuePositionRecorder.Mark() : 0;
                var subStart = targetFrame.Position;
                try
                {
                    parsed = fillTyped(
                        record: record,
                        frame: targetFrame,
                        lastParsed: lastParsed,
                        recordParseCount: recordParseCount,
                        nextRecordType: subMeta.RecordType,
                        contentLength: lastParsed.LengthOverride ?? subMeta.ContentLength,
                        translationParams: translationParams);
                    if (ValuePositionRecorder.On) ValuePositionRecorder.CloseTo(targetFrame, positionsMark);
                    if (targetFrame.Position > finalPos)
                    {
                        var length = lastParsed.LengthOverride ?? subMeta.ContentLength;
                        ForeignSubrecords.CheckEnd(targetFrame, subStart, subStart + subMeta.HeaderLength + length, targetFrame.FinalLocation);
                    }
                }
                catch (Exception ex)
                    when (ex is not SubrecordException)
                {
                    throw new SubrecordException(
                        subMeta.RecordType,
                        record.FormKey,
                        majorRecordType: record.Registration.ClassType,
                        modKey: targetFrame.Reader.MetaData.ModKey,
                        edid: record.EditorID,
                        innerException: MalformedDataException.RecordEnded(ex, targetFrame.Reader.Position, targetFrame.FinalLocation, subMeta.RecordType, targetFrame.MetaData.Constants) ?? ex);
                }

                if (!parsed.KeepParsing) break;
                if (present != null && parsed.ParsedIndex is { } presentIndex) present.Add(presentIndex);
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
        }
        finally
        {
            MajorRecordUnknownSubrecords.RecordFrame = outerRecordFrame;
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
        fillTyped(
            record: record,
            frame: frame,
            importMask: importMask,
            nextRecordType: modHeader.RecordType,
            contentLength: checked((int)modHeader.ContentLength),
            translationParams: null);
        while (!frame.Complete)
        {
            var groupHeader = frame.GetGroupHeader();
            if (!groupHeader.IsGroup)
            {
                throw new ArgumentException("Did not see GRUP header as expected.");
            }

            var len = checked((int)groupHeader.ContentLength);
            var finalPos = frame.Position + groupHeader.TotalLength;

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

        frame.SetToFinalPosition();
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
        return RegistrationCapability.Get<ITriggeringRecordRegistration, T>().TriggeringRecordType;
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

    /// <summary>
    /// Writes a mod to a file: the plugin in memory first, then its file, then its strings files
    /// </summary>
    internal static void WriteModToPath(
        FilePath path,
        WritingBundle bundle,
        BinaryWriteParameters param,
        Action<MutagenWriter, BinaryWriteParameters> write)
    {
        WriteModThroughMemory(bundle, param, write, memStream =>
        {
            using var fs = param.FileSystem.GetOrDefault().FileStream.New(path, FileMode.Create, FileAccess.Write);
            memStream.CopyTo(fs);
        });
        param.StringsWriter?.Dispose();
    }

    /// <summary>
    /// Writes a mod to a stream. A localized mod's texts go to the caller's StringsWriter, which the caller disposes. Without one the plugin
    /// is written as one that isn't localized (<see cref="ModHeaderWriteLogic.WriteHeader"/>)
    /// </summary>
    internal static void WriteModToStream(
        IModGetter mod,
        Stream stream,
        WritingBundle bundle,
        BinaryWriteParameters? param,
        Action<MutagenWriter, BinaryWriteParameters> write)
    {
        param ??= BinaryWriteParameters.Default;
        // As a write to a path has it. The language and the encodings come with the header (ModHeaderWriteLogic)
        bundle.CleanNulls = param.CleanNulls;
        if (param.StringsWriter != null && mod.UsingLocalization)
        {
            bundle.StringsWriter = param.StringsWriter;
            WriteModThroughMemory(bundle, param, write, memStream => memStream.CopyTo(stream));
            return;
        }
        using var writer = new MutagenWriter(stream, bundle, dispose: false);
        write(writer, param);
    }

    /// <summary>
    /// Writes the records, then hands them to <paramref name="save"/>. When a string ID to keep turns out to be given to another text
    /// already, the records are written once more with that number left free (<see cref="StringsWriter.RegisterOrKeep"/>).<br/>
    /// When it fails, the strings files stay as they are, also those of a StringsWriter that the caller disposes: they belong to the
    /// plugin that is still on disk
    /// </summary>
    private static void WriteModThroughMemory(
        WritingBundle bundle,
        BinaryWriteParameters param,
        Action<MutagenWriter, BinaryWriteParameters> write,
        Action<Stream> save)
    {
        MemoryTributary Pass(BinaryWriteParameters passParam)
        {
            var memStream = new MemoryTributary();
            using (var writer = new MutagenWriter(memStream, bundle with { }, dispose: false))
            {
                write(writer, passParam);
            }
            memStream.Position = 0;
            return memStream;
        }

        var strings = bundle.StringsWriter;
        var mark = strings?.BeginSave() ?? default;
        try
        {
            var memStream = Pass(param);
            if (strings?.NeedsAnotherPass(mark) ?? false)
            {
                memStream.Dispose();
                // The first pass has filled the reports, and has refused what is to be refused
                memStream = Pass(param with
                {
                    UnencodableText = UnencodableTextOption.List,
                    UnencodableTextReport = null,
                    UnknownSubrecordsReport = null,
                });
            }
            using (memStream)
            {
                if (strings != null) ModHeaderWriteLogic.RaiseNextStringsId(memStream, bundle.Constants, strings);
                save(memStream);
            }
            strings?.SaveDone();
        }
        catch
        {
            strings?.SaveFailed(mark);
            throw;
        }
    }

    /// <summary>
    /// Writes a localized mod to a MutagenWriter of the caller's. When it fails, the strings files stay as they are, as with a path or a
    /// stream. The records are written once only, as they are the caller's as soon as they are written
    /// </summary>
    internal static void WriteModToWriter(
        IModGetter mod,
        MutagenWriter writer,
        BinaryWriteParameters? param,
        Action write)
    {
        // The one that ModHeaderWriteLogic.WriteHeader will use
        var strings = mod.UsingLocalization ? writer.MetaData.StringsWriter ?? param?.StringsWriter : null;
        var mark = strings?.BeginSave() ?? default;
        try
        {
            write();
            strings?.SaveDone();
        }
        catch
        {
            strings?.SaveFailed(mark);
            throw;
        }
    }

    internal static BinaryWriteParameters SetStringsWriter(
        IModGetter mod,
        BinaryWriteParameters writeParameters,
        string path,
        ModKey modKey)
    {
        // A writer given for a mod that isn't localized isn't used. The caller, who made it, disposes it
        if (!mod.UsingLocalization) return writeParameters with { StringsWriter = null };
        if (writeParameters.StringsWriter != null) return writeParameters;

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

    // See PresentFields.WithoutBlanks
    private static Action<TMajor, MutagenWriter, TypedWriteParams> WithoutBlanks<TMajor>(
        Action<TMajor, MutagenWriter, TypedWriteParams> writeRecordTypes)
        where TMajor : IMajorRecordGetter
    {
        return (item, writer, translationParams) =>
        {
            byte[] Written(TMajor record) => Content(record, writer.MetaData, writeRecordTypes, translationParams);

            var blank = MajorRecordInstantiator.Activator(item.FormKey, writer.MetaData.Constants.Release, item.Registration.ClassType);
            // As a partial form: it too writes nothing for a field that can be null. So a zero that was read or set there stays
            blank.MajorRecordFlagsRaw |= Constants.PartialFormFlag;
            writer.Write(PresentFields.WithoutBlanks(
                item, Written(item), blank is TMajor made ? Written(made) : [], writer.MetaData.Constants));
        };
    }

    // The subrecords a record's own writer writes
    private static byte[] Content<TMajor>(
        TMajor record,
        WritingBundle metaData,
        Action<TMajor, MutagenWriter, TypedWriteParams> writeRecordTypes,
        TypedWriteParams translationParams)
        where TMajor : IMajorRecordGetter
    {
        using var buffer = new MemoryStream();
        using (var bufferWriter = new MutagenWriter(buffer, metaData, dispose: false))
        {
            writeRecordTypes(record, bufferWriter, translationParams);
        }
        return buffer.ToArray();
    }

    /// <summary>
    /// Whether a record has no value of its own: its writer writes nothing that it doesn't write for a new, deleted record of
    /// its type and form version too. Decided from the values, not from what the record's file held.
    /// </summary>
    private static bool IsBlank<TMajor>(
        TMajor item,
        WritingBundle metaData,
        Action<TMajor, MutagenWriter, TypedWriteParams> writeRecordTypes,
        TypedWriteParams translationParams)
        where TMajor : IMajorRecordGetter
    {
        var blank = MajorRecordInstantiator.Activator(item.FormKey, metaData.Constants.Release, item.Registration.ClassType);
        if (blank is not TMajor made) return false;
        // Neither goes to the plugin: nothing is registered for the strings files or listed in a report
        var comparing = metaData with { ComparesContent = true, StringsWriter = null, TextWriting = null };
        var content = Content(item, comparing, writeRecordTypes, translationParams);
        // As deleted: some writers refuse a live record without its data (a note)
        blank.IsDeleted = true;
        if (item.FormVersion is { } formVersion && blank is IFormVersionSetter versioned) versioned.FormVersion = formVersion;
        if (PresentFields.HoldsOnlyBlanks(content, Content(made, comparing, writeRecordTypes, translationParams), metaData.Constants)) return true;
        // The overlay of a bare record has 0 where a new object has a value that its constructor gives it (the height of a
        // Fallout 4 race), and so has a copy of it
        return ContentOfBareOverlay(item.FormVersion, comparing, writeRecordTypes, translationParams) is { } bare
            && PresentFields.HoldsOnlyBlanks(content, bare, metaData.Constants);
    }

    /// <summary>
    /// What a record's writer writes for the overlay of a deleted record that is its header alone; null for a type that has no
    /// overlay of its own, or can't be asked without content (a Fallout 4 global, whose FNAM says what it is)
    /// </summary>
    private static byte[]? ContentOfBareOverlay<TMajor>(
        ushort? formVersion,
        WritingBundle metaData,
        Action<TMajor, MutagenWriter, TypedWriteParams> writeRecordTypes,
        TypedWriteParams translationParams)
        where TMajor : IMajorRecordGetter
    {
        if (!RegistrationCapability.TryGet<IBinaryOverlayFactory<TMajor>, TMajor>(out var factory)) return null;
        var constants = metaData.Constants;
        var bytes = new byte[constants.MajorConstants.HeaderLength];
        var header = new MajorRecordHeaderWritable(constants, bytes) { MajorRecordFlags = Constants.DeletedFlag };
        if (formVersion != null) header.FormVersion = formVersion;
        var package = new BinaryOverlayFactoryPackage(new ParsingMeta(constants, ModKey.Null, SeparatedMasterPackage.EmptyNull));
        try
        {
            var bare = factory.CreateBinaryOverlay(new OverlayStream(bytes, package.MetaData), package, default);
            return Content(bare, metaData, writeRecordTypes, translationParams);
        }
        catch (MalformedDataException)
        {
            return null;
        }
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
        // A stand-in for an orphaned child group: only its group is written (by the record's own writer, after this), and
        // once a program has set something on it, a partial form with that
        var isStandIn = OrphanedSubgroupStandIns.IsStandIn(item);
        if (isStandIn && OrphanedSubgroupStandIns.IsBlank(item)) return;
        var outer = TextWriteContext.Record;
        TextWriteContext.Record = item;
        var recordAt = writer.Position;
        try
        {
            using (HeaderExport.Record(
                       writer: writer,
                       record: translationParams.ConvertToCustom(type)))
            {
                writeEmbedded(item, writer);
                if (isStandIn)
                {
                    var contentAt = writer.Position;
                    writer.Position = recordAt + writer.MetaData.Constants.MajorConstants.FlagLocationOffset;
                    writer.Write(item.MajorRecordFlagsRaw | Constants.PartialFormFlag);
                    writer.Position = contentAt;
                }
                // A deleted record keeps what it holds, in every game: files hold deleted records with content, e.g.
                // Skyrim's Update.esm (placed references with their base object) and Fallout 4's DLCCoast.esm
                // (REFR 1DFB9E:Fallout4.esm, flags 0x20000020, NAME 8D0E06). Official wrote the header only.
                // One without a value of its own is its header alone: the fields that are never absent, written blank,
                // would be laid over the master's values (DustAdeptTweaksPersonal.esp: NPC_ 00080A:1DustAdeptArmor.esl,
                // 0 bytes, gained ten subrecords)
                writer.MetaData.FormVersion = item.FormVersion;
                // Unread subrecords (M1): checked before anything of the record's content is written, since the write
                // may be refused
                var unknown = item.UnknownSubrecords;
                if (unknown != null && !UnknownSubrecordsWriting.ShouldWrite(item, unknown.Value.Span, writer.MetaData))
                {
                    unknown = null;
                }
                if (item.IsDeleted && unknown == null && IsBlank(item, writer.MetaData, writeRecordTypes, translationParams))
                {
                    writeRecordTypes = static (_, _, _) => { };
                    endMarker = null;
                }
                else if (isStandIn || item.IsPartialForm())
                {
                    writeRecordTypes = WithoutBlanks(writeRecordTypes);
                }
                using (CompressionExport.Compression(item.IsCompressed, writer, out var writerToUse))
                {
                    if (unknown == null)
                    {
                        writeRecordTypes(item, writerToUse, translationParams);
                    }
                    else
                    {
                        // The record's subrecords go to a buffer, then out with the unread ones put back in their places
                        using var buffer = new MemoryStream();
                        using (var bufferWriter = new MutagenWriter(buffer, writerToUse.MetaData, dispose: false))
                        {
                            writeRecordTypes(item, bufferWriter, translationParams);
                            // One can stand after the end marker (made: Starfield FURN, after its STOP)
                            if (endMarker != null && item.UnknownSubrecordsPlace != null)
                            {
                                using (HeaderExport.Subrecord(bufferWriter, endMarker.Value)) {}
                                endMarker = null;
                            }
                        }
                        UnknownSubrecordsWriting.Splice(writerToUse, buffer.GetBuffer().AsSpan(0, checked((int)buffer.Length)),
                            unknown.Value.Span, item.UnknownSubrecordsPlace, writerToUse.MetaData.Constants);
                    }
                    if (endMarker != null)
                    {
                        using (HeaderExport.Subrecord(writerToUse, endMarker.Value)) {}
                    }
                }
                writer.MetaData.FormVersion = null;
            }
        }
        catch (Exception ex)
        {
            RecordException.EnrichAndThrow(ex, item);
            throw;
        }
        finally
        {
            TextWriteContext.Record = outer;
        }
    }

    /// <summary>
    /// Writes a world's persistent cell (Worldspace.TopCell) with its header flag Persistent (0x400), also where a program made the cell and didn't
    /// set it. By the code of Fallout 4 and New Vegas only the flag says which cell it is: without it the cell is the outdoor one at 0, 0.
    /// All 1,286 installed ones of the six games have it
    /// </summary>
    internal static void WriteTopCell<TCell>(MutagenWriter writer, TCell? topCell, Action<TCell, MutagenWriter> write)
        where TCell : class, IMajorRecordGetter
    {
        if (topCell == null) return;
        var recordAt = writer.Position;
        write(topCell, writer);
        const int persistent = 0x400;
        if ((topCell.MajorRecordFlagsRaw & persistent) != 0) return;
        var end = writer.Position;
        writer.Position = recordAt + writer.MetaData.Constants.MajorConstants.FlagLocationOffset;
        writer.Write(topCell.MajorRecordFlagsRaw | persistent);
        writer.Position = end;
    }
}
