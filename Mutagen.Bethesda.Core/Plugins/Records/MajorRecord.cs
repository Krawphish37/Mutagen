using Noggog;
using System.Diagnostics;
using Mutagen.Bethesda.Assets;
using Mutagen.Bethesda.Plugins.Assets;
using Mutagen.Bethesda.Plugins.Cache;
using Mutagen.Bethesda.Plugins.Exceptions;
using Mutagen.Bethesda.Plugins.Binary.Overlay;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Mutagen.Bethesda.Plugins.Internals;
using Mutagen.Bethesda.Plugins.Masters;

namespace Mutagen.Bethesda.Plugins.Records;

public partial interface IMajorRecord : IFormLinkContainer, IAssetLinkContainer, IMajorRecordQueryable
{
    new FormKey FormKey { get; }
        
    /// <summary>
    /// Marker of whether the content is compressed
    /// </summary>
    new bool IsCompressed { get; set; }

    /// <summary>
    /// Marker of whether the content is deleted
    /// </summary>
    new bool IsDeleted { get; set; }

    /// <summary>
    /// Disables the record by setting the RecordFlag to Initially Disabled.
    /// <returns>Returns true if the disable was successful.</returns>
    /// </summary>
    bool Disable();
}
    
public partial interface IMajorRecordInternal
{
    new FormKey FormKey { get; set; }
}

public partial interface IMajorRecordGetter : 
    IFormVersionGetter, 
    IMajorRecordIdentifierGetter,
    IFormLinkContainerGetter,
    IAssetLinkContainerGetter,
    IFormLinkIdentifier,
    IEquatable<IFormLinkGetter>,
    IMajorRecordQueryableGetter
{
    /// <summary>
    /// Marker of whether the content is compressed
    /// </summary>
    bool IsCompressed { get; }

    /// <summary>
    /// Marker of whether the content is deleted
    /// </summary>
    bool IsDeleted { get; }

    /// <summary>
    /// Form Version of the record
    /// </summary>
    new ushort? FormVersion { get; }
}

[DebuggerDisplay("{GetType().Name} {this.EditorID?.ToString()} {this.FormKey.ToString()}")]
public partial class MajorRecord : IFormLinkContainer
{
    #region EditorID
    public virtual String? EditorID { get; set; }
    [DebuggerBrowsable(DebuggerBrowsableState.Never)]
    String? IMajorRecordGetter.EditorID => EditorID;
    #endregion

    #region FormKey
    // Every record is given its FormKey here, so the mod's allocator can know which IDs to look for: by the constructors and
    // subclasses through the property, by reading, copying and renumbering through the interface
    private FormKey _formKey = FormKey.Null;
    public FormKey FormKey
    {
        get => _formKey;
        protected set => SetFormKey(value);
    }
    [DebuggerBrowsable(DebuggerBrowsableState.Never)]
    FormKey IMajorRecordInternal.FormKey
    {
        get => _formKey;
        set => SetFormKey(value);
    }

    private void SetFormKey(FormKey value)
    {
        var renumbered = AssignedFormKeys.NoteSet(this, _formKey, value);
        _formKey = value;
        if (!renumbered) return;
        // Again: another thread may have gone through the mod in between and seen the old one
        AssignedFormKeys.Note(value, renumbered);
        OrphanedSubgroupStandIns.Renumbered(this);
    }
    #endregion

    /// <summary>
    /// A convenience property to print "EditorID - FormKey"
    /// </summary>
    [DebuggerBrowsable(DebuggerBrowsableState.Never)]
    public string TitleString => $"{EditorID} - {FormKey}";

    public bool IsCompressed
    {
        get => Enums.HasFlag(MajorRecordFlagsRaw, Constants.CompressedFlag);
        set => MajorRecordFlagsRaw = Enums.SetFlag(MajorRecordFlagsRaw, Constants.CompressedFlag, value);
    }

    public bool IsDeleted
    {
        get => Enums.HasFlag(MajorRecordFlagsRaw, Constants.DeletedFlag);
        set => MajorRecordFlagsRaw = Enums.SetFlag(MajorRecordFlagsRaw, Constants.DeletedFlag, value);
    }

    protected abstract ushort? FormVersionAbstract { get; }
    ushort? IMajorRecordGetter.FormVersion => FormVersionAbstract;
    ushort? IFormVersionGetter.FormVersion => FormVersionAbstract;

    public virtual bool Disable()
    {
        if (IsDeleted) return false;
        MajorRecordFlagsRaw = Enums.SetFlag(MajorRecordFlagsRaw, (int)Constants.InitiallyDisabled, true);
        return true;
    }

    #region Comparers
    public static IEqualityComparer<IMajorRecordGetter> FormKeyEqualityComparer => _formKeyEqualityComparer;

    private static readonly MajorRecordFormKeyComparer _formKeyEqualityComparer = new();

    class MajorRecordFormKeyComparer : IEqualityComparer<IMajorRecordGetter>
    {
        public bool Equals(IMajorRecordGetter? x, IMajorRecordGetter? y)
        {
            return x?.FormKey == y?.FormKey;
        }

        public int GetHashCode(IMajorRecordGetter obj)
        {
            return obj.FormKey.GetHashCode();
        }
    }
    #endregion

    public bool Equals(IFormLinkGetter? other)
    {
        if (other == null) return false;
        return other.Equals(this);
    }

    Type ILinkIdentifier.Type => LinkType;
    protected abstract Type LinkType { get; }
}

public static class IMajorRecordGetterExt
{
    public static FormLinkInformation ToFormLinkInformation(this IMajorRecordGetter majorRec)
    {
        return FormLinkInformation.Factory(majorRec);
    }
    
    public static bool IsInjected(this IMajorRecordGetter majorRec, ILinkCache linkCache)
    {
        return !linkCache.TryResolveSimpleContext(majorRec, out var context, target: ResolveTarget.Origin)
            || context.ModKey != majorRec.FormKey.ModKey;
    }
}
    
/// <summary>
/// Subrecords a record holds but no field claims. They're kept as raw bytes (UnknownSubrecords), with the plugin and
/// master list they were read under (UnknownSubrecordsSource) and where each stood (UnknownSubrecordsPlace). A write
/// puts them back where it can (<see cref="UnknownSubrecordsWriting"/>, M1).
/// </summary>
public static class MajorRecordUnknownSubrecords
{
    internal static string SourceKey(IReadOnlySeparatedMasterPackage masters) => UnknownSubrecordsWriting.SourceKey(masters);

    internal static byte[] Append(byte[]? existing, ReadOnlySpan<byte> subrecord)
    {
        var ret = new byte[(existing?.Length ?? 0) + subrecord.Length];
        existing?.CopyTo(ret, 0);
        subrecord.CopyTo(ret.AsSpan(existing?.Length ?? 0));
        return ret;
    }

    /// <summary>The record is being read from its content alone (<see cref="ForeignSubrecords"/>)</summary>
    [ThreadStatic] internal static bool ContentAlone;

    /// <summary>Another content of the same record comes: what was noted of the last one doesn't count</summary>
    internal static void Forget()
    {
        _contentOf = null;
        _content = null;
        UnknownSubrecordsWriting.ForgetPlaces();
    }

    /// <summary>The frame of the record being read (full read), for <see cref="KeepRepeat"/></summary>
    [ThreadStatic] internal static MutagenFrame? RecordFrame;

    /// <summary>
    /// For a hand-read field given its subrecord alone (frame starts at the subrecord's header): keeps that subrecord as
    /// unread, in its place, as a subrecord no field claims. Used where a field's subrecord comes a second time and
    /// reading it would overwrite the first (Oblivion OBME spells, M61). False if the record's frame is not known.
    /// </summary>
    internal static bool KeepRepeat(IMajorRecordInternal item, MutagenFrame subrecordFrame)
    {
        // A struct over the record's reader: moving it moves the reader the subrecord's frame shares
        if (RecordFrame is not { } recordFrame) return false;
        var pos = recordFrame.Position;
        try
        {
            recordFrame.Position = subrecordFrame.Position;
            var header = recordFrame.GetSubrecordHeader();
            Keep(item, recordFrame, header.ContentLength);
        }
        finally
        {
            recordFrame.Position = pos;
        }
        subrecordFrame.SetToFinalPosition();
        return true;
    }

    internal static void Keep(IMajorRecordInternal item, MutagenFrame frame, int contentLength)
    {
        var constants = frame.MetaData.Constants;
        var total = constants.SubConstants.HeaderLength + contentLength;
        // A length that runs past the record's end is no whole subrecord (the bytes before it were read wrong, or the
        // file is damaged): nothing is kept, and the read goes on as official's did, past the end
        if (total > frame.Remaining) return;
        var pos = frame.Position;
        // After an XXXX the real length was handed over: the XXXX is kept with its subrecord
        var overflow = frame.GetSubrecordHeader().ContentLength != contentLength
            ? constants.SubConstants.HeaderLength + 4
            : 0;
        // Where the record's content starts in this frame: a decompressed record's frame holds the content alone; else
        // the frame starts after the record's type and length
        var contentStart = item.IsCompressed || ContentAlone
            ? frame.InitialPosition
            : frame.InitialPosition + constants.MajorConstants.HeaderLength - constants.MajorConstants.TypeAndLengthLength;
        var unitStart = pos - overflow;
        if (unitStart < contentStart) overflow = 0;
        frame.Position = pos - overflow;
        // Bytes, not memory: a file stream's memory read gives no more than its buffer holds
        var memory = frame.ReadBytes(total + overflow);
        frame.Position = pos;
        item.UnknownSubrecords = Append(item.UnknownSubrecords?.ToArray(), memory);
        item.UnknownSubrecordsSource = SourceKey(frame.MetaData.MasterReferences);
        if (pos - overflow >= contentStart && frame.FinalLocation > contentStart)
        {
            var content = ContentOf(item, frame, contentStart);
            ForeignSubrecords.Kept?.Add(new(checked((int)(pos - overflow - contentStart)), checked((int)(pos + total - contentStart))));
            item.UnknownSubrecordsPlace = UnknownSubrecordsWriting.NotePlace(item, content.Span,
                checked((int)(pos - overflow - contentStart)), checked((int)(pos + total - contentStart)),
                constants, item.UnknownSubrecordsPlace);
        }
    }

    // The record's content, read once per record (a record with many unread subrecords reads it for each)
    [ThreadStatic] private static object? _contentOf;
    [ThreadStatic] private static byte[]? _content;

    private static ReadOnlyMemorySlice<byte> ContentOf(object item, MutagenFrame frame, long contentStart)
    {
        if (!ReferenceEquals(_contentOf, item) || _content == null)
        {
            var pos = frame.Position;
            frame.Position = contentStart;
            _content = frame.ReadBytes(checked((int)(frame.FinalLocation - contentStart)));
            frame.Position = pos;
            _contentOf = item;
        }
        return _content;
    }
}

[DebuggerDisplay("{GetType().Name} {this.EditorID?.ToString()} {this.FormKey.ToString()}")]
internal abstract partial class MajorRecordBinaryOverlay : IMajorRecordGetter
{
    public bool IsCompressed => Enums.HasFlag(MajorRecordFlagsRaw, Constants.CompressedFlag);
    public bool IsDeleted => Enums.HasFlag(MajorRecordFlagsRaw, Constants.DeletedFlag);

    public ReadOnlyMemorySlice<byte>? UnknownSubrecords => _unknownSubrecords;
    private byte[]? _unknownSubrecords;
    public string? UnknownSubrecordsSource { get; private set; }
    public string? UnknownSubrecordsPlace { get; private set; }

    /// <summary>
    /// Keeps a subrecord no field claimed, with its header, and notes where it stood. The stream stays where it is.
    /// After an XXXX the real length is the one the XXXX gave (lengthOverride), as in the full read, and the XXXX is
    /// kept with it. offset: where the record's content starts in the stream.
    /// </summary>
    protected void KeepUnknownSubrecord(OverlayStream stream, int offset, int? lengthOverride = null)
    {
        var header = stream.GetSubrecordHeader();
        var total = lengthOverride is { } length ? header.HeaderLength + length : header.TotalLength;
        // As the full read: a length past the record's end is no whole subrecord, and nothing is kept
        if (total > stream.Remaining) return;
        var start = stream.Position - offset;
        var overflow = lengthOverride != null && start >= header.HeaderLength + 4 ? header.HeaderLength + 4 : 0;
        var unitStart = start - overflow;
        if (unitStart < 0 || unitStart + overflow + total > _recordData.Length) return;
        _unknownSubrecords = MajorRecordUnknownSubrecords.Append(_unknownSubrecords,
            _recordData.Span.Slice(unitStart, overflow + total));
        UnknownSubrecordsSource = MajorRecordUnknownSubrecords.SourceKey(_package.MetaData.MasterReferences);
        UnknownSubrecordsPlace = UnknownSubrecordsWriting.NotePlace(this, _recordData.Span, unitStart,
            unitStart + overflow + total, _package.MetaData.Constants, UnknownSubrecordsPlace);
        ForeignSubrecords.Kept?.Add(new(unitStart, unitStart + overflow + total));
    }

    /// <summary>The record's content as the file holds it, when it was read without its foreign subrecords</summary>
    internal ReadOnlyMemorySlice<byte>? WholeContent { get; private set; }

    /// <summary>The record is read from content, its own without the foreign subrecords</summary>
    internal void ReadFrom(ReadOnlyMemorySlice<byte> content)
    {
        WholeContent = _recordData;
        _recordData = content;
        MajorRecordUnknownSubrecords.Forget();
    }

    internal void SetUnread(byte[] bytes, string? place)
    {
        _unknownSubrecords = bytes;
        UnknownSubrecordsSource = MajorRecordUnknownSubrecords.SourceKey(_package.MetaData.MasterReferences);
        UnknownSubrecordsPlace = place;
    }

    protected abstract ushort? FormVersionAbstract { get; }
    ushort? IMajorRecordGetter.FormVersion => FormVersionAbstract;
    ushort? IFormVersionGetter.FormVersion => FormVersionAbstract;

    Type ILinkIdentifier.Type => LinkType;
    protected abstract Type LinkType { get; }

    public bool Equals(IFormLinkGetter? other)
    {
        if (other == null) return false;
        return other.Equals(this);
    }
}

internal partial class MajorRecordSetterTranslationCommon
{
    partial void DeepCopyInCustom(
        IMajorRecord item,
        IMajorRecordGetter rhs,
        global::Loqui.Internal.ErrorMaskBuilder? errorMask,
        global::Loqui.Internal.TranslationCrystal? copyMask,
        bool deepCopy)
    {
        PresentFields.CopyTypes(rhs, item, copyMask);
        OrphanedSubgroupStandIns.Copied(rhs, item, copyMask);
    }
}
