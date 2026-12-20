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
// and a number isn't. The functions are those of Oblivion.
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
}

partial class ConditionBinaryCreateTranslation
{
    private static FormKey Link(MutagenFrame frame) =>
        FormKey.Factory(frame.MetaData.MasterReferences, new FormID(frame.ReadUInt32()), reference: true);

    public static partial void FillBinaryComparisonValueCustom(MutagenFrame frame, ICondition item)
    {
        if (item.Flags.HasFlag(Condition.Flag.UseGlobal)) item.ComparisonGlobal.FormKey = Link(frame);
        else item.ComparisonValue = frame.ReadFloat();
    }

    public static partial void FillBinaryFirstParameterCustom(MutagenFrame frame, ICondition item)
    {
        if (Condition.FirstParameterIsRecord(item.Function)) item.FirstParameterRecord.FormKey = Link(frame);
        else item.FirstParameter = frame.ReadInt32();
    }

    public static partial void FillBinarySecondParameterCustom(MutagenFrame frame, ICondition item)
    {
        if (Condition.SecondParameterIsRecord(item.Function, item.FirstParameter)) item.SecondParameterRecord.FormKey = Link(frame);
        else item.SecondParameter = frame.ReadInt32();
    }
}

partial class ConditionBinaryWriteTranslation
{
    public static partial void WriteBinaryComparisonValueCustom(MutagenWriter writer, IConditionGetter item)
    {
        if (item.Flags.HasFlag(Condition.Flag.UseGlobal)) FormLinkBinaryTranslation.Instance.Write(writer, item.ComparisonGlobal);
        else writer.Write(item.ComparisonValue);
    }

    public static partial void WriteBinaryFirstParameterCustom(MutagenWriter writer, IConditionGetter item)
    {
        if (Condition.FirstParameterIsRecord(item.Function)) FormLinkBinaryTranslation.Instance.Write(writer, item.FirstParameterRecord);
        else writer.Write(item.FirstParameter);
    }

    public static partial void WriteBinarySecondParameterCustom(MutagenWriter writer, IConditionGetter item)
    {
        if (Condition.SecondParameterIsRecord(item.Function, item.FirstParameter)) FormLinkBinaryTranslation.Instance.Write(writer, item.SecondParameterRecord);
        else writer.Write(item.SecondParameter);
    }
}

partial class ConditionBinaryOverlay
{
    private const int ComparisonAt = 0x4, FirstAt = 0xC, SecondAt = 0x10;

    private bool ComparesGlobal => Flags.HasFlag(Condition.Flag.UseGlobal);
    private bool FirstIsRecord => Condition.FirstParameterIsRecord(Function);
    private bool SecondIsRecord => Condition.SecondParameterIsRecord(Function, FirstParameter);

    public partial Single GetComparisonValueCustom(int location) =>
        ComparesGlobal ? 0 : BinaryPrimitives.ReadSingleLittleEndian(_structData.Span.Slice(location, 4));

    public partial Int32 GetFirstParameterCustom(int location) =>
        FirstIsRecord ? 0 : BinaryPrimitives.ReadInt32LittleEndian(_structData.Span.Slice(location, 4));

    public partial Int32 GetSecondParameterCustom(int location) =>
        SecondIsRecord ? 0 : BinaryPrimitives.ReadInt32LittleEndian(_structData.Span.Slice(location, 4));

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
