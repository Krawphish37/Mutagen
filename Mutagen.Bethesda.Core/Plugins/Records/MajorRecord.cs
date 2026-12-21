using Noggog;
using System.Diagnostics;
using Mutagen.Bethesda.Assets;
using Mutagen.Bethesda.Plugins.Assets;
using Mutagen.Bethesda.Plugins.Cache;
using Mutagen.Bethesda.Plugins.Exceptions;
using Mutagen.Bethesda.Plugins.Binary.Overlay;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Internals;
using Mutagen.Bethesda.Plugins.Masters;
using ErrorMaskBuilder = Loqui.Internal.ErrorMaskBuilder;
using TranslationCrystal = Loqui.Internal.TranslationCrystal;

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
    private FormKey _formKey = FormKey.Null;

    // Keeps what the register knows of the plugin's IDs while this record lives
    private AssignedFormKeys.Plugin? _ids;
    public FormKey FormKey
    {
        get => _formKey;
        protected set
        {
            // Every record is given its FormKey here, so the allocator can know which IDs may be taken
            var old = _formKey;
            bool mayBeListedElsewhere;
            if (old.ModKey.Name.Length != 0)
            {
                mayBeListedElsewhere = old != value;
                // A group may list it under the old one, and the next FormKey would look like its first
                if (value.ModKey.Name.Length == 0) Interlocked.Or(ref _origin, ListedUnderOtherKey);
            }
            else
            {
                mayBeListedElsewhere = (_origin & ListedUnderOtherKey) != 0;
                if (mayBeListedElsewhere && value.ModKey.Name.Length != 0) Interlocked.And(ref _origin, ~ListedUnderOtherKey);
            }
            _ids = AssignedFormKeys.Note(value, mayBeListedElsewhere);
            _formKey = value;
        }
    }
    [DebuggerBrowsable(DebuggerBrowsableState.Never)]
    FormKey IMajorRecordInternal.FormKey
    {
        get => this.FormKey;
        set => this.FormKey = value;
    }
    #endregion

    #region Origin
    // Which record this is, whatever is changed in it later: a copy under the same FormKey has the same number. 0 until
    // it is copied or its ID turns out to be an allocator's. The lowest two bits: the ID came from an allocator, and a
    // group may list the record under a FormKey it no longer has
    private long _origin;

    private const long AllocatedId = 1;
    private const long ListedUnderOtherKey = 2;
    private const int Flags = 2;

    private static long _lastBlock;
    [ThreadStatic] private static long _nextOrigin;

    private long EnsureOrigin()
    {
        var origin = Volatile.Read(ref _origin);
        if (origin >> Flags != 0) return origin;
        // Each thread takes 4,096 numbers at a time, so copying on many threads doesn't wait
        if ((_nextOrigin & 0xFFF) == 0) _nextOrigin = Interlocked.Increment(ref _lastBlock) << 12;
        var number = ++_nextOrigin << Flags;
        if ((_nextOrigin & 0xFFF) == 0xFFF) _nextOrigin = 0;
        while (true)
        {
            var there = Interlocked.CompareExchange(ref _origin, number | origin, origin);
            if (there == origin) return number | origin;
            if (there >> Flags != 0) return there;
            origin = there;
        }
    }

    /// <summary>
    /// Whether an allocator gave this record its object ID (known once it is in a top-level group)
    /// </summary>
    internal bool HasAllocatedId => (_origin & AllocatedId) != 0;

    internal void MarkAllocatedId()
    {
        EnsureOrigin();
        Interlocked.Or(ref _origin, AllocatedId);
    }

    /// <summary>
    /// A group lists this record without a FormKey: the first one it gets later is not where the group lists it
    /// </summary>
    internal void MarkListedWithoutFormKey() => Interlocked.Or(ref _origin, ListedUnderOtherKey);

    /// <summary>
    /// Whether both are the same record: one a copy of the other, or both of a third
    /// </summary>
    internal bool IsCopyOf(MajorRecord other) => _origin >> Flags != 0 && _origin >> Flags == other._origin >> Flags;

    /// <summary>
    /// This record was made a copy of another one. Under another FormKey it is a record of its own
    /// </summary>
    internal void NoteCopiedFrom(MajorRecord source)
    {
        if (ReferenceEquals(this, source) || _formKey != source._formKey) return;
        _origin = (source.EnsureOrigin() & ~ListedUnderOtherKey) | (_origin & (AllocatedId | ListedUnderOtherKey));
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

internal partial class MajorRecordSetterTranslationCommon
{
    partial void DeepCopyInCustom(
        IMajorRecord item,
        IMajorRecordGetter rhs,
        ErrorMaskBuilder? errorMask,
        TranslationCrystal? copyMask,
        bool deepCopy)
    {
        // Every copy of a record comes through here: DeepCopy, Duplicate, GetOrAddAsOverride, DeepCopyIn
        if (item is MajorRecord copy && rhs is MajorRecord source) copy.NoteCopiedFrom(source);
    }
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
/// master list they were read under (UnknownSubrecordsSource). They are not written.
/// </summary>
public static class MajorRecordUnknownSubrecords
{
    internal static string SourceKey(IReadOnlyMasterReferenceCollection masters)
    {
        return masters.CurrentMod + "|" + string.Join("|", masters.Masters.Select(x => x.Master.ToString()));
    }

    internal static byte[] Append(byte[]? existing, ReadOnlySpan<byte> subrecord)
    {
        var ret = new byte[(existing?.Length ?? 0) + subrecord.Length];
        existing?.CopyTo(ret, 0);
        subrecord.CopyTo(ret.AsSpan(existing?.Length ?? 0));
        return ret;
    }

    internal static void Keep(IMajorRecordInternal item, MutagenFrame frame, int contentLength)
    {
        var total = frame.MetaData.Constants.SubConstants.HeaderLength + contentLength;
        // A length that runs past the record's end is no whole subrecord (the bytes before it were read wrong, or the
        // file is damaged): nothing is kept, and the read goes on as official's did, past the end
        if (total > frame.Remaining) return;
        var pos = frame.Position;
        var memory = frame.ReadMemory(total);
        frame.Position = pos;
        item.UnknownSubrecords = Append(item.UnknownSubrecords?.ToArray(), memory);
        item.UnknownSubrecordsSource = SourceKey(frame.MetaData.MasterReferences.Raw);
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

    /// <summary>
    /// Keeps a subrecord no field claimed, with its header. The stream stays where it is. After an XXXX the real length
    /// is the one the XXXX gave (lengthOverride), as in the full read.
    /// </summary>
    protected void KeepUnknownSubrecord(OverlayStream stream, int? lengthOverride = null)
    {
        var header = stream.GetSubrecordHeader();
        var total = lengthOverride is { } length ? header.HeaderLength + length : header.TotalLength;
        // As the full read: a length past the record's end is no whole subrecord, and nothing is kept
        if (total > stream.Remaining) return;
        _unknownSubrecords = MajorRecordUnknownSubrecords.Append(_unknownSubrecords, stream.RemainingMemory.Slice(0, total));
        UnknownSubrecordsSource = MajorRecordUnknownSubrecords.SourceKey(_package.MetaData.MasterReferences.Raw);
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
