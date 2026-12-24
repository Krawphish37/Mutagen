using System.Buffers.Binary;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Binary.Overlay;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Mutagen.Bethesda.Plugins.Records;
using Noggog;

namespace Mutagen.Bethesda.Oblivion;

// A condition's parameter is a record or a number, by the function; its comparison value is a global or a number, by the
// flag. Only the one it is gets filled, so a record is a link (listed, and given its master's index again on writing)
// and a number isn't.
// Official has the number alone, for both. So a number that is set where a record belongs (GetIsID's FirstParameter) is that
// record's FormID, as this plugin's own master list numbers it: it takes the link away and is written as it is, also in a
// condition that was read with a link (047CE2:Fallout3.esm, 061C56:Oblivion.esm). While the link holds a record, the
// number is 0; but where the value is a number, it is what was set, whatever the link beside it holds.
// The functions are those of Oblivion.
public partial class Condition
{
    /// <summary>True where the function's first parameter is a record</summary>
    public static bool FirstParameterIsRecord(Function f) => ((int)f & 0xFFFF) is
            1 or 27 or 32 or 42 or 43 or 44 or 45 or 47 or 53 or 56 or 58 or 59 or 60 or 66 or 67 or 68 or 69 or
            71 or 72 or 73 or 74 or 76 or 79 or 84 or 99 or 122 or 129 or 130 or 132 or 136 or 149 or 161 or 162 or
            163 or 172 or 180 or 182 or 193 or 195 or 197 or 199 or 201 or 214 or 223 or 224 or 228 or 230 or 246 or
            278 or 280 or 288 or 310 or 1107 or 1122 or 2213 or 2214 or 2215 or 2216 or 2217 or 2218 or 2219 or
            2220 or 2221 or 2222 or 2223 or 2224 or 2225 or 2226 or 2227 or 2228 or 2229 or 2230 or 2231 or 2232 or
            2233;

    /// <summary>True where the function's second parameter is a record</summary>
    public static bool SecondParameterIsRecord(Function f, int first)
    {
        var function = (int)f & 0xFFFF;
        return function is
            60 or 230 or 280 or 1124;
    }

    private Single _ComparisonValue;

    /// <summary>
    /// The number compared with; 0 while UseGlobal is set and <see cref="ComparisonGlobal"/> holds a global. Setting it
    /// clears that link. Set together with the flag UseGlobal, its bits are written as the global's FormID
    /// </summary>
    public Single ComparisonValue
    {
        get => _ComparisonGlobal.IsNull || !Flags.HasFlag(Flag.UseGlobal) ? _ComparisonValue : 0;
        set
        {
            _ComparisonValue = value;
            _ComparisonGlobal.Clear();
        }
    }

    private Int32 _FirstParameter;

    /// <summary>
    /// The function's first parameter as a number; 0 where it is a record and <see cref="FirstParameterRecord"/> holds one.
    /// Setting it clears that link. Set where the parameter is a record, it is written as that record's FormID
    /// </summary>
    public Int32 FirstParameter
    {
        get => _FirstParameterRecord.IsNull || !FirstParameterIsRecord(Function) ? _FirstParameter : 0;
        set
        {
            _FirstParameter = value;
            _FirstParameterRecord.Clear();
        }
    }

    private Int32 _SecondParameter;

    /// <summary>
    /// The function's second parameter as a number; 0 where it is a record and <see cref="SecondParameterRecord"/> holds one.
    /// Setting it clears that link. Set where the parameter is a record, it is written as that record's FormID
    /// </summary>
    public Int32 SecondParameter
    {
        get => _SecondParameterRecord.IsNull || !SecondParameterIsRecord(Function, FirstParameter) ? _SecondParameter : 0;
        set
        {
            _SecondParameter = value;
            _SecondParameterRecord.Clear();
        }
    }
}

partial class ConditionBinaryCreateTranslation
{
    private static FormKey Link(MutagenFrame frame) =>
        FormKey.Factory(frame.MetaData.MasterReferences, new FormID(frame.ReadUInt32()), reference: true);

    public static partial void FillBinaryComparisonValueCustom(MutagenFrame frame, ICondition item)
    {
        var at = ValuePositionRecorder.Here(frame);
        var isRecord = item.Flags.HasFlag(Condition.Flag.UseGlobal);
        if (isRecord) item.ComparisonGlobal.FormKey = Link(frame);
        else item.ComparisonValue = frame.ReadFloat();
        ValuePositionRecorder.Value(frame, isRecord ? nameof(item.ComparisonGlobal) : nameof(item.ComparisonValue), at);
    }

    public static partial void FillBinaryFirstParameterCustom(MutagenFrame frame, ICondition item)
    {
        var at = ValuePositionRecorder.Here(frame);
        var isRecord = Condition.FirstParameterIsRecord(item.Function);
        if (isRecord) item.FirstParameterRecord.FormKey = Link(frame);
        else item.FirstParameter = frame.ReadInt32();
        ValuePositionRecorder.Value(frame, isRecord ? nameof(item.FirstParameterRecord) : nameof(item.FirstParameter), at);
    }

    public static partial void FillBinarySecondParameterCustom(MutagenFrame frame, ICondition item)
    {
        var at = ValuePositionRecorder.Here(frame);
        var isRecord = Condition.SecondParameterIsRecord(item.Function, item.FirstParameter);
        if (isRecord) item.SecondParameterRecord.FormKey = Link(frame);
        else item.SecondParameter = frame.ReadInt32();
        ValuePositionRecorder.Value(frame, isRecord ? nameof(item.SecondParameterRecord) : nameof(item.SecondParameter), at);
    }
}

partial class ConditionBinaryWriteTranslation
{
    public static partial void WriteBinaryComparisonValueCustom(MutagenWriter writer, IConditionGetter item)
    {
        // A number is there only when the link isn't used, see above
        if (item.Flags.HasFlag(Condition.Flag.UseGlobal) && item.ComparisonValue == 0) FormLinkBinaryTranslation.Instance.Write(writer, item.ComparisonGlobal);
        else writer.Write(item.ComparisonValue);
    }

    public static partial void WriteBinaryFirstParameterCustom(MutagenWriter writer, IConditionGetter item)
    {
        if (Condition.FirstParameterIsRecord(item.Function) && item.FirstParameter == 0) FormLinkBinaryTranslation.Instance.Write(writer, item.FirstParameterRecord);
        else writer.Write(item.FirstParameter);
    }

    public static partial void WriteBinarySecondParameterCustom(MutagenWriter writer, IConditionGetter item)
    {
        if (Condition.SecondParameterIsRecord(item.Function, item.FirstParameter) && item.SecondParameter == 0) FormLinkBinaryTranslation.Instance.Write(writer, item.SecondParameterRecord);
        else writer.Write(item.SecondParameter);
    }
}

partial class ConditionBinaryOverlay
{
    private const int ComparisonAt = 0x4, FirstAt = 0xC, SecondAt = 0x10;

    private bool ComparesGlobal => Flags.HasFlag(Condition.Flag.UseGlobal);
    private bool FirstIsRecord => Condition.FirstParameterIsRecord(Function);
    private bool SecondIsRecord => Condition.SecondParameterIsRecord(Function, FirstParameter);

    public Single ComparisonValue =>
        ComparesGlobal ? 0 : BinaryPrimitives.ReadSingleLittleEndian(_structData.Span.Slice(ComparisonAt, 4));

    public Int32 FirstParameter =>
        FirstIsRecord ? 0 : BinaryPrimitives.ReadInt32LittleEndian(_structData.Span.Slice(FirstAt, 4));

    public Int32 SecondParameter =>
        SecondIsRecord ? 0 : BinaryPrimitives.ReadInt32LittleEndian(_structData.Span.Slice(SecondAt, 4));

    public IFormLinkGetter<IGlobalGetter> ComparisonGlobal => ComparesGlobal
        ? FormLinkBinaryTranslation.Instance.OverlayFactory<IGlobalGetter>(_package, _structData.Span.Slice(ComparisonAt, 4))
        : FormLinkGetter<IGlobalGetter>.Null;

    public IFormLinkGetter<IOblivionMajorRecordGetter> FirstParameterRecord => FirstIsRecord
        ? FormLinkBinaryTranslation.Instance.OverlayFactory<IOblivionMajorRecordGetter>(_package, _structData.Span.Slice(FirstAt, 4))
        : FormLinkGetter<IOblivionMajorRecordGetter>.Null;

    public IFormLinkGetter<IOblivionMajorRecordGetter> SecondParameterRecord => SecondIsRecord
        ? FormLinkBinaryTranslation.Instance.OverlayFactory<IOblivionMajorRecordGetter>(_package, _structData.Span.Slice(SecondAt, 4))
        : FormLinkGetter<IOblivionMajorRecordGetter>.Null;
}
