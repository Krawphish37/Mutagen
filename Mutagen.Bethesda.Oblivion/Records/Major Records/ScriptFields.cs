using Mutagen.Bethesda.Oblivion.Internals;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Binary.Overlay;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Mutagen.Bethesda.Plugins.Internals;
using Noggog;
using System.Diagnostics;

namespace Mutagen.Bethesda.Oblivion;

public partial class ScriptFields
{
    public enum ScriptType
    {
        Object = 0,
        Quest = 1,
        MagicEffect = 0x100
    }

    public IEnumerable<ScriptObjectReference>? ObjectReferences => this.References?.WhereCastable<AScriptReference, ScriptObjectReference>();
    public IEnumerable<ScriptVariableReference>? VariableReferences => this.References?.WhereCastable<AScriptReference, ScriptVariableReference>();

    #region CompiledScript
    protected MemorySlice<byte>? _CompiledScript;
    [DebuggerBrowsable(DebuggerBrowsableState.Never)]
    public MemorySlice<byte>? CompiledScript
    {
        get => this._CompiledScript;
        set
        {
            this._CompiledScript = value;
            this.MetadataSummary.CompiledSizeInternal = value?.Length ?? 0;
        }
    }
    [DebuggerBrowsable(DebuggerBrowsableState.Never)]
    ReadOnlyMemorySlice<byte>? IScriptFieldsGetter.CompiledScript => this.CompiledScript ?? default(ReadOnlyMemorySlice<byte>?);
    #endregion
}

partial class ScriptFieldsBinaryWriteTranslation
{
    public static partial void WriteBinaryMetadataSummaryOldCustom(MutagenWriter writer, IScriptFieldsGetter item)
    {
    }

    /// <summary>
    /// New Vegas doesn't run a script whose number of references isn't that of the SCRO and SCRV behind it, so it is the
    /// list's own, as in the installed scripts of all three games that have compiled code.
    /// </summary>
    private static uint RefCount(IScriptFieldsGetter item)
    {
        var count = (uint)item.References.Count;
        // Without compiled code there is nothing to run, and New Vegas doesn't compare them. Four installed ones of the
        // Fallout games say more than they hold, and that stays
        return item.CompiledScript is { Length: > 0 } ? count : Math.Max(count, item.MetadataSummary.RefCount);
    }

    /// <summary>
    /// The last number given to a variable is never below the highest number in the list, in any installed script; it can be above it,
    /// where a variable was removed (08D302:Oblivion.esm: 15 and 13). A new script that says nothing gets the highest number
    /// </summary>
    private static uint LastVariableIndex(IScriptFieldsGetter item)
    {
        var last = item.MetadataSummary.LastVariableIndex;
        foreach (var variable in item.LocalVariables)
        {
            if (variable.Data is { Index: > 0 } data && (uint)data.Index > last) last = (uint)data.Index;
        }
        return last;
    }

    public static partial void WriteBinaryMetadataSummaryCustom(MutagenWriter writer, IScriptFieldsGetter item)
    {
        var summary = item.MetadataSummary;
        using (HeaderExport.Subrecord(writer, RecordTypes.SCHR))
        {
            writer.Write(summary.Unknown);
            writer.Write(RefCount(item));
            ScriptMetaSummaryBinaryWriteTranslation.WriteBinaryCompiledSize(writer, summary);
            writer.Write(LastVariableIndex(item));
            writer.Write((int)summary.Type);
        }
    }
}

partial class ScriptFieldsBinaryCreateTranslation
{
    private readonly static RecordTypeConverter metaConverter = new RecordTypeConverter(
        new KeyValuePair<RecordType, RecordType>(
            new RecordType("SCHR"),
            new RecordType("SCHD")));

    public static partial ParseResult FillBinaryMetadataSummaryOldCustom(MutagenFrame frame, IScriptFields item, PreviousParse lastParsed)
    {
        if (ValuePositionRecorder.On) ValuePositionRecorder.Field(frame, "MetadataSummary");
        item.MetadataSummary.CopyInFromBinary(
            frame: frame,
            translationParams: metaConverter);
        if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
        return lastParsed;
    }

    public static partial void FillBinaryMetadataSummaryCustom(MutagenFrame frame, IScriptFields item, PreviousParse lastParsed)
    {
        if (ValuePositionRecorder.On) ValuePositionRecorder.Field(frame, "MetadataSummary");
        item.MetadataSummary.CopyInFromBinary(frame: frame);
        if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
    }
}

partial class ScriptFieldsBinaryOverlay
{
    public partial ParseResult MetadataSummaryOldCustomParse(OverlayStream stream, int offset, PreviousParse lastParsed)
    {
        return lastParsed;
    }
}