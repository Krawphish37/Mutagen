using System.Buffers.Binary;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Binary.Overlay;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Mutagen.Bethesda.Plugins.Records;
using Noggog;

namespace Mutagen.Bethesda.Fallout3;

// A condition's parameter is a record or a number, by the function; its comparison value is a global or a number, by the
// flag. Only the one it is gets filled, so a record is a link (listed, and given its master's index again on writing)
// and a number isn't.
// Official has the number alone, for both. So a number that is set where a record belongs (GetIsID's FirstParameter) is that
// record's FormID, as this plugin's own master list numbers it: it takes the link away and is written as it is, also in a
// condition that was read with a link (047CE2:Fallout3.esm, 061C56:Oblivion.esm). While the link holds a record, the
// number is 0; but where the value is a number, it is what was set, whatever the link beside it holds.
// The functions are those of Fallout 3 and New Vegas, with the script extenders' functions.
public partial class Condition
{
    /// <summary>True where the function's first parameter is a record</summary>
    public static bool FirstParameterIsRecord(Condition.FunctionEnum f) => ((int)f & 0xFFFF) is
            1 or 27 or 32 or 42 or 43 or 44 or 45 or 47 or 53 or 56 or 58 or 59 or 60 or 66 or 67 or 68 or 69 or
            71 or 72 or 73 or 74 or 76 or 79 or 84 or 99 or 122 or 129 or 130 or 132 or 136 or 149 or 161 or 162 or
            163 or 172 or 180 or 182 or 193 or 195 or 197 or 199 or 214 or 223 or 228 or 230 or 246 or 278 or 280 or
            310 or 370 or 372 or 382 or 399 or 409 or 410 or 411 or 415 or 420 or 421 or 427 or 446 or 449 or 450 or
            451 or 464 or 478 or 515 or 518 or 519 or 520 or 521 or 525 or 526 or 527 or 528 or 546 or 555 or 573 or
            574 or 575 or 607 or 610 or 612 or 614 or 1028 or 1030 or 1036 or 1038 or 1039 or 1040 or 1041 or 1042 or
            1044 or 1045 or 1046 or 1047 or 1048 or 1049 or 1050 or 1052 or 1053 or 1054 or 1055 or 1056 or 1057 or
            1058 or 1059 or 1060 or 1061 or 1062 or 1063 or 1064 or 1065 or 1066 or 1067 or 1068 or 1069 or 1070 or
            1071 or 1072 or 1073 or 1074 or 1075 or 1076 or 1089 or 1144 or 1145 or 1148 or 1165 or 1203 or 1212 or
            1213 or 1218 or 1219 or 1254 or 1256 or 1257 or 1271 or 1272 or 1274 or 1275 or 1276 or 1278 or 1291 or
            1292 or 1294 or 1297 or 1301 or 1475 or 1476 or 1587 or 1590 or 1623 or 1624 or 1625 or 1626 or 1631 or
            4352 or 4353 or 4355 or 4426 or 4640 or 4700 or 4708 or 4709 or 4715 or 4776 or 4832 or 4833 or 4897 or
            6065 or 6124 or 6167 or 6321 or 6361 or 6426 or 8549 or 8571 or 8575 or 9732 or 9753 or 11421 or 11423 or
            11425 or 11429 or 11431;

    /// <summary>True where the function's second parameter is a record</summary>
    public static bool SecondParameterIsRecord(Condition.FunctionEnum f, int first)
    {
        var function = (int)f & 0xFFFF;
        // GetVATSValue: what the second parameter is goes by the first (a weapon, a list of them, a target, a list, a critical effect, a list)
        if (function == 408) return first is 0 or 1 or 2 or 3 or 9 or 10;
        return function is
            60 or 230 or 280 or 411 or 1291 or 1475 or 1476 or 1631 or 11487 or 11488 or 11557;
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

    public IFormLinkGetter<IFallout3MajorRecordGetter> FirstParameterRecord => FirstIsRecord
        ? FormLinkBinaryTranslation.Instance.OverlayFactory<IFallout3MajorRecordGetter>(_package, _structData.Span.Slice(FirstAt, 4))
        : FormLinkGetter<IFallout3MajorRecordGetter>.Null;

    public IFormLinkGetter<IFallout3MajorRecordGetter> SecondParameterRecord => SecondIsRecord
        ? FormLinkBinaryTranslation.Instance.OverlayFactory<IFallout3MajorRecordGetter>(_package, _structData.Span.Slice(SecondAt, 4))
        : FormLinkGetter<IFallout3MajorRecordGetter>.Null;
}
