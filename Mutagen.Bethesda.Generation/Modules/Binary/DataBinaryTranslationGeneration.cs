using Loqui.Generation;
using Mutagen.Bethesda.Generation.Fields;
using Mutagen.Bethesda.Generation.Modules.Plugin;
using Mutagen.Bethesda.Plugins.Binary.Overlay;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Noggog;
using Noggog.StructuredStrings;
using Noggog.StructuredStrings.CSharp;

namespace Mutagen.Bethesda.Generation.Modules.Binary;

public class DataBinaryTranslationGeneration : BinaryTranslationGeneration
{
    public override bool ShouldGenerateCopyIn(TypeGeneration typeGen) => true;
    public override bool ShouldGenerateWrite(TypeGeneration typeGen) => true;

    public override async Task GenerateCopyIn(
        StructuredStringBuilder sb,
        ObjectGeneration objGen,
        TypeGeneration typeGen,
        Accessor readerAccessor,
        Accessor itemAccessor,
        Accessor errorMaskAccessor,
        Accessor translationMaskAccessor)
    {
    }

    public override async Task GenerateCopyInRet(
        StructuredStringBuilder sb,
        ObjectGeneration objGen,
        TypeGeneration targetGen,
        TypeGeneration typeGen,
        Accessor readerAccessor,
        AsyncMode asyncMode,
        Accessor retAccessor,
        Accessor outItemAccessor,
        Accessor errorMaskAccessor,
        Accessor translationAccessor,
        Accessor converterAccessor,
        bool inline)
    {
    }

    public override async Task GenerateWrite(
        StructuredStringBuilder sb,
        ObjectGeneration objGen,
        TypeGeneration typeGen,
        Accessor writerAccessor,
        Accessor itemAccessor,
        Accessor errorMaskAccessor,
        Accessor translationMaskAccessor,
        Accessor converterAccessor)
    {
    }

    public override string GetTranslatorInstance(TypeGeneration typeGen, bool getter)
    {
        throw new NotImplementedException();
    }

    public override async Task GenerateWrapperFields(
        StructuredStringBuilder sb,
        ObjectGeneration objGen,
        TypeGeneration typeGen,
        Accessor structDataAccessor,  
        Accessor recordDataAccessor, 
        int? passedLength,
        string passedLengthAccesor,
        DataType _)
    {
        DataType dataType = typeGen as DataType;

        sb.AppendLine($"private {nameof(RangeInt32)}? _{dataType.GetFieldData().RecordType}Location;");

        var enumTypes = dataType.GetEnumTypes();
        if (enumTypes.Count > 0)
        {
            // An optional subrecord counts as absent until it is found
            var initial = dataType.Optional ? $" = {objGen.ObjectName}.{dataType.EnumName}.Absent;" : null;
            sb.AppendLine($"public {objGen.ObjectName}.{dataType.EnumName} {dataType.StateName} {{ get; private set; }}{initial}");
        }

        switch (typeGen.GetFieldData().BinaryOverlayFallback)
        {
            case BinaryGenerationType.Custom:
                await this.Module.CustomLogic.GenerateWrapperFields(
                    sb,
                    objGen,
                    typeGen,
                    structDataAccessor,
                    recordDataAccessor,
                    passedLength,
                    passedLengthAccesor);
                break;
            default:
                break;
        }

        var lengths = await this.Module.IteratePassedLengths(
                objGen,
                dataType.SubFields,
                forOverlay: true)
            .ToListAsync();
        TypeGeneration lastVersionedField = null;
        TypeGeneration lastModHeaderVersionedField = null;
        foreach (var field in dataType.IterateFieldsWithMeta())
        {
            if (!field.Field.Enabled) continue;
            if (!this.Module.TryGetTypeGeneration(field.Field.GetType(), out var subTypeGen)) continue;
            using (sb.Region(field.Field.Name, appendExtraLine: false, skipIfOnlyOneLine: true))
            {
                var fieldData = field.Field.GetFieldData();
                var length = lengths.FirstOrDefault(l => l.Field == field.Field);
                if (length.Field == null)
                {
                    throw new ArgumentException();
                }

                var passIn = length.PassedAccessor;
                if (passIn == null)
                {
                    passIn = $"_{dataType.GetFieldData().RecordType}Location!.Value.{nameof(RangeInt32.Min)}";
                }
                else if (passIn == null
                         || length.PassedType == BinaryTranslationModule.PassedType.Direct)
                {
                    passIn = $"_{dataType.GetFieldData().RecordType}Location!.Value.{nameof(RangeInt32.Min)} + {passIn}";
                }

                await subTypeGen.GenerateWrapperFields(
                    sb,
                    objGen,
                    field.Field,
                    structDataAccessor,
                    recordDataAccessor,
                    length.PassedLength,
                    passIn,
                    data: dataType);
                if (fieldData.HasVersioning)
                {
                    VersioningModule.AddVersionOffset(sb, field.Field, length.FieldLength.Value, lastVersionedField, $"_package.FormVersion!.FormVersion!.Value");
                    lastVersionedField = field.Field;
                }
                if (fieldData.HasModHeaderVersioning)
                {
                    VersioningModule.AddModHeaderVersionOffset(sb, field.Field, length.FieldLength.Value, lastModHeaderVersionedField, $"_package.MetaData.ModHeaderVersion!.Value");
                    lastModHeaderVersionedField = field.Field;
                }
                if (length.CurLength == null)
                {
                    // A field of no fixed length ends where its EndingPos says, which already has every versioned
                    // field before it counted in.  The offsets of the versioned fields after it start again from
                    // there, as IteratePassedLengths does.
                    lastVersionedField = null;
                    lastModHeaderVersionedField = null;
                    if (fieldData.BinaryOverlayFallback == BinaryGenerationType.Custom)
                    {
                        sb.AppendLine($"partial void Custom{length.Field.Name}EndPos();");
                    }
                    else
                    {
                        sb.AppendLine($"protected int {length.Field.Name}EndingPos;");
                    }
                }
            }
        }
    }

    public override async Task GenerateWrapperRecordTypeParse(
        StructuredStringBuilder sb,
        ObjectGeneration objGen,
        TypeGeneration field,
        Accessor locationAccessor,
        Accessor packageAccessor,
        Accessor converterAccessor)
    {
        DataType dataType = field as DataType;
        switch (field.GetFieldData().BinaryOverlayFallback)
        {
            case BinaryGenerationType.Normal:
                break;
            case BinaryGenerationType.NoGeneration:
                return;
            case BinaryGenerationType.Custom:
                await this.Module.CustomLogic.GenerateWrapperRecordTypeParse(
                    sb,
                    objGen,
                    field,
                    locationAccessor,
                    packageAccessor,
                    converterAccessor);
                return;
            default:
                break;
        }
        sb.AppendLine($"_{dataType.GetFieldData().RecordType}Location = new({locationAccessor} + _package.{nameof(BinaryOverlayFactoryPackage.MetaData)}.{nameof(ParsingMeta.Constants)}.SubConstants.TypeAndLengthLength, finalPos - offset - 1);");
        if (dataType.Optional)
        {
            sb.AppendLine($"this.{dataType.StateName} &= ~{objGen.ObjectName}.{dataType.EnumName}.Absent;");
        }
        if (await NeedsInlineEndingPositions(objGen, dataType))
        {
            await GenerateInlineEndingPositionsAndBreaks(sb, objGen, dataType, locationAccessor);
            return;
        }
        bool generatedStart = false;
        var lengths = await this.Module.IteratePassedLengths(
                objGen,
                dataType.SubFields,
                forOverlay: true)
            .ToListAsync();
        foreach (var item in dataType.IterateFieldsWithMeta())
        {
            if (!this.Module.TryGetTypeGeneration(item.Field.GetType(), out var typeGen)) continue;
            var length = lengths.FirstOrDefault(l => l.Field == item.Field);
            if (length.Field == null)
            {
                throw new ArgumentException();
            }
            if (item.BreakIndex != -1)
            {
                if (!generatedStart)
                {
                    generatedStart = true;
                    sb.AppendLine($"var subLen = _package.{nameof(BinaryOverlayFactoryPackage.MetaData)}.{nameof(ParsingMeta.Constants)}.SubrecordHeader(_recordData.Slice({locationAccessor})).ContentLength;");
                }
                // A break before the first field: nothing has been passed yet, so the limit is 0
                sb.AppendLine($"if (subLen <= {(string.IsNullOrWhiteSpace(length.PassedAccessor) ? "0" : length.PassedAccessor)})");
                using (sb.CurlyBrace())
                {
                    sb.AppendLine($"this.{dataType.StateName} |= {objGen.ObjectName}.{dataType.EnumName}.Break{item.BreakIndex};");
                }
            }
            if (item.RangeIndex != -1)
            {
                if (!generatedStart)
                {
                    generatedStart = true;
                    sb.AppendLine($"var subLen = _package.{nameof(BinaryOverlayFactoryPackage.MetaData)}.{nameof(ParsingMeta.Constants)}.Subrecord(_data.Slice({locationAccessor})).ContentLength;");
                }
            }
        }
        for (int i = 0; i < dataType.RangeIndices.Count; i++)
        {
            var range = dataType.RangeIndices[i];
            sb.AppendLine($"if (subLen > {range.DataSetSizeMin})");
            using (sb.CurlyBrace())
            {
                sb.AppendLine($"this.{dataType.StateName} |= {objGen.ObjectName}.{dataType.EnumName}.Range{i};");
            }
        }
    }

    public override async Task<int?> GetPassedAmount(ObjectGeneration objGen, TypeGeneration typeGen) => 0;

    public override async Task<int?> ExpectedLength(ObjectGeneration objGen, TypeGeneration typeGen) => null;

    /// <param name="expectedLength">
    /// Bytes the field needs.  When given, the field only counts as set if the data subrecord is long enough
    /// to contain it, mirroring the short circuiting of the normal parse.  Data subrecords can be shorter than
    /// the full struct, as older form versions often are, and reading past them would pick up the next subrecord
    /// </param>
    public static void GenerateWrapperExtraMembers(StructuredStringBuilder sb, DataType dataType, ObjectGeneration objGen, TypeGeneration typeGen, string posAccessor, int? expectedLength = null)
    {
        var fieldData = typeGen.GetFieldData();
        var dataMeta = dataType.IterateFieldsWithMeta().First(item => item.Field == typeGen);
        List<string> extraChecks = new List<string>();
        if (dataMeta.EncounteredBreaks.Any())
        {
            var breakIndex = dataMeta.EncounteredBreaks.Last();
            extraChecks.Add($"!{dataType.StateName}.HasFlag({objGen.Name}.{dataType.EnumName}.Break{breakIndex})");
        }
        if (dataMeta.RangeIndex != -1)
        {
            extraChecks.Add($"{dataType.StateName}.HasFlag({objGen.Name}.{dataType.EnumName}.Range{dataMeta.RangeIndex})");
        }
        if (fieldData.HasVersioning)
        {
            extraChecks.Add(VersioningModule.GetVersionIfCheck(fieldData, "_package.FormVersion!.FormVersion!.Value"));
        }
        if (fieldData.HasModHeaderVersioning)
        {
            extraChecks.Add(VersioningModule.GetModHeaderVersionIfCheck(fieldData, "_package.MetaData.ModHeaderVersion!.Value"));
        }
        if (expectedLength.HasValue)
        {
            extraChecks.Add($"_{dataType.GetFieldData().RecordType}Location!.Value.Max - _{typeGen.Name}Location + 1 >= {expectedLength.Value}");
        }
        sb.AppendLine($"private int _{typeGen.Name}Location => {posAccessor};");
        switch (typeGen.GetFieldData().BinaryOverlayFallback)
        {
            case BinaryGenerationType.Normal:
                sb.AppendLine($"private bool _{typeGen.Name}_IsSet => _{dataType.GetFieldData().RecordType}Location.HasValue{(extraChecks.Count > 0 ? $" && {string.Join(" && ", extraChecks)}" : null)};");
                break;
            case BinaryGenerationType.Custom:
                break;
            default:
                throw new NotImplementedException();
        }
    }

    public override async Task GenerateWrapperUnknownLengthParse(
        StructuredStringBuilder sb, 
        ObjectGeneration objGen,
        TypeGeneration typeGen,
        Accessor dataAccessor, 
        int? passedLength,
        string passedLengthAccessor,
        DataType? data = null)
    {
        var dataType = typeGen as DataType;
        // A data block whose breaks depend on end positions computes them in its record type parse instead
        // (GenerateInlineEndingPositionsAndBreaks), where the break checks need them.
        if (dataType != null && await NeedsInlineEndingPositions(objGen, dataType)) return;
        var lengths = await this.Module.IteratePassedLengths(
                objGen,
                dataType.SubFields,
                passedLenPrefix: "ret.",
                forOverlay: true)
            .ToListAsync();
        // Ending positions can only be computed if the data subrecord was present.
        // If it was missing, the fields fall back to their defaults via their _IsSet checks
        var dataSb = new StructuredStringBuilder();
        await GenerateWrapperUnknownLengthParseFields(dataSb, objGen, dataType, dataAccessor, lengths);
        if (dataSb.Count == 0) return;
        sb.AppendLine($"if (ret._{dataType.GetFieldData().RecordType}Location.HasValue)");
        using (sb.CurlyBrace())
        {
            sb.AppendLines(dataSb);
        }
    }

    private async Task GenerateWrapperUnknownLengthParseFields(
        StructuredStringBuilder sb,
        ObjectGeneration objGen,
        DataType dataType,
        Accessor dataAccessor,
        List<BinaryTranslationModule.PassedLengths> lengths)
    {
        foreach (var field in dataType.IterateFieldsWithMeta())
        {
            await GenerateFieldEndingPosition(sb, objGen, dataType, field.Field, lengths, dataAccessor);
        }
    }

    private async Task GenerateFieldEndingPosition(
        StructuredStringBuilder sb,
        ObjectGeneration objGen,
        DataType dataType,
        TypeGeneration field,
        List<BinaryTranslationModule.PassedLengths> lengths,
        Accessor dataAccessor)
    {
        if (!this.Module.TryGetTypeGeneration(field.GetType(), out var subTypeGen)) return;
        var fieldData = field.GetFieldData();
        switch (fieldData.BinaryOverlayFallback)
        {
            case BinaryGenerationType.Normal:
            case BinaryGenerationType.Custom:
                break;
            default:
                return;
        }
        if (fieldData.HasTrigger) return;
        var amount = await subTypeGen.GetPassedAmount(objGen, field);
        if (amount != null) return;
        if (field is CustomLogic) return;
        switch (fieldData.BinaryOverlayFallback)
        {
            case BinaryGenerationType.Custom:
                sb.AppendLine($"ret.Custom{field.Name}EndPos();");
                break;
            case BinaryGenerationType.NoGeneration:
                break;
            case BinaryGenerationType.Normal:
                var length = lengths.FirstOrDefault(l => l.Field == field);
                if (length.Field == null)
                {
                    throw new ArgumentException();
                }

                var passedLenForField = length.PassedAccessor;
                if (length.PassedType == BinaryTranslationModule.PassedType.Direct)
                {
                    passedLenForField =
                        $"ret._{dataType.GetFieldData().RecordType}Location!.Value.{nameof(RangeInt32.Min)}{(passedLenForField.IsNullOrWhitespace() ? null : $" + {passedLenForField}")}";
                }

                await subTypeGen.GenerateWrapperUnknownLengthParse(
                    sb,
                    objGen,
                    field,
                    dataAccessor,
                    length.PassedLength,
                    passedLenForField,
                    data: dataType);
                break;
        }
    }

    /// <summary>
    /// True when a break in the data block comes after a field of unknown length.  Its break check then needs the end
    /// positions of the fields before it, which the factory only computes after the record types are parsed, so this
    /// data block computes them itself, where the checks are.
    /// </summary>
    public async Task<bool> NeedsInlineEndingPositions(ObjectGeneration objGen, DataType dataType)
    {
        if (!dataType.IterateFieldsWithMeta().Any(f => f.BreakIndex != -1)) return false;
        var lengths = await this.Module.IteratePassedLengths(
                objGen,
                dataType.SubFields,
                forOverlay: true)
            .ToListAsync();
        foreach (var item in dataType.IterateFieldsWithMeta())
        {
            if (item.BreakIndex == -1) continue;
            var length = lengths.FirstOrDefault(l => l.Field == item.Field);
            if (length.Field != null && length.PassedType == BinaryTranslationModule.PassedType.Relative) return true;
        }
        return false;
    }

    /// <summary>
    /// Record type parse for a data block that needs inline end positions: computes the end positions in field order,
    /// checks each break against the position inside the subrecord, and skips the end positions after a break that
    /// fired, so nothing reads past a short subrecord
    /// </summary>
    private async Task GenerateInlineEndingPositionsAndBreaks(
        StructuredStringBuilder sb,
        ObjectGeneration objGen,
        DataType dataType,
        Accessor locationAccessor)
    {
        var locationName = $"_{dataType.GetFieldData().RecordType}Location";
        sb.AppendLine($"var subLen = _package.{nameof(BinaryOverlayFactoryPackage.MetaData)}.{nameof(ParsingMeta.Constants)}.SubrecordHeader(_recordData.Slice({locationAccessor})).ContentLength;");
        // The end position code is shared with the factory, which writes it against "ret" and "package"
        sb.AppendLine("var ret = this;");
        sb.AppendLine("var package = _package;");
        var lengths = await this.Module.IteratePassedLengths(
                objGen,
                dataType.SubFields,
                passedLenPrefix: "ret.",
                forOverlay: true)
            .ToListAsync();
        var openGuards = new Stack<IDisposable>();
        var pendingBreaks = new List<int>();
        foreach (var item in dataType.IterateFieldsWithMeta())
        {
            if (!this.Module.TryGetTypeGeneration(item.Field.GetType(), out _)) continue;
            var length = lengths.FirstOrDefault(l => l.Field == item.Field);
            if (length.Field == null)
            {
                throw new ArgumentException();
            }
            if (item.BreakIndex != -1)
            {
                // A relative length is a position in the record data; the subrecord length counts from its start
                var limit = length.PassedType == BinaryTranslationModule.PassedType.Relative
                    ? $"{length.PassedAccessor} - {locationName}!.Value.{nameof(RangeInt32.Min)}"
                    : length.PassedAccessor;
                if (string.IsNullOrWhiteSpace(limit)) limit = "0"; // a break before the first field
                sb.AppendLine($"if (subLen <= {limit})");
                using (sb.CurlyBrace())
                {
                    sb.AppendLine($"this.{dataType.StateName} |= {objGen.ObjectName}.{dataType.EnumName}.Break{item.BreakIndex};");
                }
                pendingBreaks.Add(item.BreakIndex);
            }
            var fieldSb = new StructuredStringBuilder();
            await GenerateFieldEndingPosition(fieldSb, objGen, dataType, item.Field, lengths, new Accessor("_recordData"));
            if (fieldSb.Count == 0) continue;
            foreach (var breakIndex in pendingBreaks)
            {
                sb.AppendLine($"if (!this.{dataType.StateName}.HasFlag({objGen.ObjectName}.{dataType.EnumName}.Break{breakIndex}))");
                openGuards.Push(sb.CurlyBrace());
            }
            pendingBreaks.Clear();
            sb.AppendLines(fieldSb);
        }
        while (openGuards.Count > 0)
        {
            openGuards.Pop().Dispose();
        }
        for (int i = 0; i < dataType.RangeIndices.Count; i++)
        {
            var range = dataType.RangeIndices[i];
            sb.AppendLine($"if (subLen > {range.DataSetSizeMin})");
            using (sb.CurlyBrace())
            {
                sb.AppendLine($"this.{dataType.StateName} |= {objGen.ObjectName}.{dataType.EnumName}.Range{i};");
            }
        }
    }
}