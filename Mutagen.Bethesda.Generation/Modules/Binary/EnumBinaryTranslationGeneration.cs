using Loqui.Generation;
using Noggog;
using Mutagen.Bethesda.Generation.Fields;
using Mutagen.Bethesda.Generation.Modules.Plugin;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Overlay;
using Mutagen.Bethesda.Plugins.Meta;
using Noggog.StructuredStrings;
using Noggog.StructuredStrings.CSharp;
using EnumType = Mutagen.Bethesda.Generation.Fields.EnumType;

namespace Mutagen.Bethesda.Generation.Modules.Binary;

public class EnumBinaryTranslationGeneration : BinaryTranslationGeneration
{
    public override bool NeedsNamespacePrefix => false;

    public override string GetTranslatorInstance(TypeGeneration typeGen, bool getter)
    {
        var eType = typeGen as EnumType;
        return $"EnumBinaryTranslation<{eType.NoNullTypeName}, {Module.ReaderClass}, {Module.WriterClass}>.Instance";
    }

    public override bool AllowDirectWrite(
        ObjectGeneration objGen,
        TypeGeneration typeGen) => false;
    public override bool AllowDirectParse(
        ObjectGeneration objGen,
        TypeGeneration typeGen,
        bool squashedRepeatedList) => false;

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
        var eType = typeGen as EnumType;
        var data = typeGen.CustomData[Constants.DataKey] as MutagenFieldData;
        // A record itself can also be a partial form or deleted, and then null says that it doesn't hold the field
        var ofRecord = data.WriteIfNull && await objGen.IsMajorRecord();
        var nullable = typeGen.Nullable && eType.NullableFallbackInt == null && (!data.WriteIfNull || ofRecord);
        using (var args = sb.Call(
                   $"{NamespacePrefix}{GetTranslatorInstance(typeGen, getter: true)}.Write{(nullable ? "Nullable" : null)}"))
        {
            args.Add(writerAccessor.Access);
            if (eType.NullableFallbackInt == null)
            {
                var ifNull = data.WriteIfNullValue is { } value
                    ? ofRecord ? $" ?? PresentFields.ValueOrNone(item, {value})" : $" ?? {value}"
                    : ofRecord ? $" ?? PresentFields.ZeroOrNone<{eType.NoNullTypeName}>(item)" : data.WriteIfNull ? " ?? default" : null;
                args.Add($"{itemAccessor}{ifNull}");
            }
            else
            {
                args.Add($"((int?){itemAccessor}) ?? {eType.NullableFallbackInt}");
            }
            args.Add($"length: {eType.ByteLength}");
            if (this.DoErrorMasks)
            {
                if (typeGen.HasIndex)
                {
                    args.Add($"fieldIndex: (int){typeGen.IndexEnumName}");
                }
                args.Add($"errorMask: {errorMaskAccessor}");
            }
            if (data.RecordType.HasValue)
            {
                args.Add($"header: translationParams.ConvertToCustom({objGen.RecordTypeHeaderName(data.RecordType.Value)})");
            }
        }
    }

    /// <summary>
    /// The fallback as the reader sees it: a field narrower than four bytes is read unsigned, so -1 comes back as 255 (or 65535)
    /// </summary>
    private static int StoredFallback(EnumType eType)
    {
        int v = eType.NullableFallbackInt!.Value;
        return v < 0 && eType.ByteLength < 4 ? v & ((1 << (8 * eType.ByteLength)) - 1) : v;
    }

    /// <summary>
    /// The test for the stored "none": all ones in a narrow field reads as -1 where the enum names -1, else as 255 (or 65535)
    /// </summary>
    private static string FallbackTest(EnumType eType, string expr)
    {
        var stored = StoredFallback(eType);
        var v = eType.NullableFallbackInt!.Value;
        return stored == v ? $"{expr} == {v}" : $"({expr} == {stored} || {expr} == {v})";
    }

    public override async Task GenerateCopyIn(
        StructuredStringBuilder sb,
        ObjectGeneration objGen,
        TypeGeneration typeGen,
        Accessor frameAccessor,
        Accessor itemAccessor,
        Accessor errorMaskAccessor,
        Accessor translationMaskAccessor)
    {
        var data = typeGen.CustomData[Constants.DataKey] as MutagenFieldData;
        var eType = typeGen as EnumType;
        if (data.HasTrigger)
        {
            sb.AppendLine($"{frameAccessor}.Position += {frameAccessor}.{nameof(MutagenBinaryReadStream.MetaData)}.{nameof(ParsingMeta.Constants)}.{nameof(GameConstants.SubConstants)}.{nameof(RecordHeaderConstants.HeaderLength)};");
        }

        TranslationGeneration.WrapParseCall(
            new TranslationWrapParseArgs()
            {
                FG = sb,
                TypeGen = typeGen,
                TranslatorLine = GetTranslatorInstance(typeGen, getter: true),
                MaskAccessor = errorMaskAccessor,
                ItemAccessor = itemAccessor,
                TranslationMaskAccessor = null,
                IndexAccessor = typeGen.IndexEnumInt,
                ExtraArgs = $"reader: {frameAccessor}".AsEnumerable()
                    .And($"length: {(data.HasTrigger ? "contentLength" : eType.ByteLength.ToString())}"),
                SkipErrorMask = !this.DoErrorMasks
            });
        if (eType.NullableFallbackInt != null)
        {
            // The stored "none" value (a -1 in a one-byte field is read as 255) means no value, as in the overlay
            sb.AppendLine($"if ({itemAccessor} is {{}} {typeGen.Name}Stored && {FallbackTest(eType, $"((int){typeGen.Name}Stored)")}) {itemAccessor} = null;");
        }
    }

    public override async Task GenerateCopyInRet(
        StructuredStringBuilder sb,
        ObjectGeneration objGen,
        TypeGeneration targetGen,
        TypeGeneration typeGen,
        Accessor nodeAccessor,
        AsyncMode asyncMode,
        Accessor retAccessor,
        Accessor outItemAccessor,
        Accessor errorMaskAccessor,
        Accessor translationAccessor,
        Accessor converterAccessor,
        bool inline)
    {
        var eType = typeGen as EnumType;
        if (inline)
        {
            throw new NotImplementedException();
        }
        else
        {
            using (var args = sb.Call(
                       $"{retAccessor}{this.NamespacePrefix}{GetTranslatorInstance(typeGen, getter: true)}.Parse"))
            {
                args.Add($"reader: {nodeAccessor}.SpawnWithLength({eType.ByteLength})");
                if (asyncMode == AsyncMode.Off)
                {
                    args.Add($"item: out {outItemAccessor}");
                }
                if (this.DoErrorMasks)
                {
                    args.Add($"errorMask: {errorMaskAccessor}");
                }
            }
        }
    }

    public override async Task GenerateWrapperFields(
        StructuredStringBuilder sb,
        ObjectGeneration objGen,
        TypeGeneration typeGen,
        Accessor structDataAccessor,
        Accessor recordDataAccessor,
        int? currentPosition,
        string passedLengthAccessor,
        DataType dataType)
    {
        var eType = typeGen as EnumType;
        var data = typeGen.GetFieldData();
        var nullable = typeGen.Nullable && eType.NullableFallbackInt == null;
        switch (data.BinaryOverlayFallback)
        {
            case BinaryGenerationType.Normal:
                break;
            case BinaryGenerationType.NoGeneration:
                return;
            case BinaryGenerationType.Custom:
                await this.Module.CustomLogic.GenerateForCustomFlagWrapperFields(
                    sb,
                    objGen,
                    typeGen,
                    currentPosition,
                    passedLengthAccessor,
                    dataType);
                return;
            default:
                throw new NotImplementedException();
        }

        if (dataType == null && (data.HasVersioning || data.HasModHeaderVersioning) && !typeGen.Nullable)
        {
            var checks = new List<string>();
            if (data.HasVersioning)
            {
                checks.Add(VersioningModule.GetVersionIfCheck(data, "_package.FormVersion!.FormVersion!.Value"));
            }
            if (data.HasModHeaderVersioning)
            {
                checks.Add(VersioningModule.GetModHeaderVersionIfCheck(data, "_package.MetaData.ModHeaderVersion!.Value"));
            }
            sb.AppendLine($"private bool _{typeGen.Name}_IsSet => {string.Join(" && ", checks)};");
        }
        if (data.HasTrigger)
        {
            sb.AppendLine($"private int? _{typeGen.Name}Location;");
        }
        var posStr = dataType == null ? passedLengthAccessor : $"_{typeGen.Name}Location";
        posStr ??= "0x0";
        string slice;
        if (data.RecordType.HasValue)
        {
            slice = $"{nameof(HeaderTranslation)}.{nameof(HeaderTranslation.ExtractSubrecordMemory)}({recordDataAccessor}, _{typeGen.Name}Location!.Value, _package.{nameof(BinaryOverlayFactoryPackage.MetaData)}.{nameof(ParsingMeta.Constants)})";
        }
        else
        {
            slice = $"{(dataType == null ? structDataAccessor : recordDataAccessor)}.Span.Slice({posStr}, 0x{eType.ByteLength:X})";
        }
        var getType = GenerateForTypicalWrapper(objGen, typeGen, slice, "_package");

        if (dataType != null)
        {
            DataBinaryTranslationGeneration.GenerateWrapperExtraMembers(sb, dataType, objGen, typeGen, passedLengthAccessor, expectedLength: eType.ByteLength);
        }

        bool isSetCheck = dataType != null || data.HasVersioning || data.HasModHeaderVersioning;

        if (eType.NullableFallbackInt != null)
        {
            sb.AppendLine($"public {eType.TypeName(getter: true)}? {eType.Name}");
            using (sb.CurlyBrace())
            {
                sb.AppendLine("get");
                using (sb.CurlyBrace())
                {
                    if (dataType != null)
                    {
                        // Location can only be computed if the data subrecord was present
                        sb.AppendLine($"if (!_{typeGen.Name}_IsSet) return null;");
                    }
                    sb.AppendLine($"var val = {getType};");
                    sb.AppendLine($"if ({FallbackTest(eType, "((int)val)")}) return null;");
                    sb.AppendLine("return val;");
                }
            }
        }
        else if (data.HasTrigger)
        {
            if (data.RecordType.HasValue && eType is { HasDefault: true, Nullable: false })
            {
                // Without the subrecord the value a new object starts with, as in the full read
                sb.AppendLine($"public {eType.TypeName(getter: true)} {eType.Name} => _{typeGen.Name}Location.HasValue ? {getType} : {typeGen.ValueWhenAbsent()};");
            }
            else if (typeGen.CanBeNullable(getter: true))
            {
                var parse = $"{NamespacePrefix}{GetTranslatorInstance(typeGen, getter: true)}.Parse{(data.RecordType.HasValue ? "Record" : null)}{(nullable ? "Nullable" : null)}(_{typeGen.Name}Location, _recordData, _package, {eType.ByteLength})";
                // As the full read, which starts from a new object: a missing subrecord gives the start value, where the field has one
                if (!nullable && eType.HasDefault) parse = $"_{typeGen.Name}Location.HasValue ? {parse} : {typeGen.ValueWhenAbsent()}";
                sb.AppendLine($"public {eType.TypeName(getter: true)}{(nullable ? "?" : null)} {eType.Name} => {parse};");
            }
            else
            {
                sb.AppendLine($"public {eType.TypeName(getter: true)} {eType.Name} => {getType};");
            }
        }
        else
        {
            if (!isSetCheck)
            {
                if (data.IsAfterBreak)
                {
                    sb.AppendLine($"public {eType.TypeName(getter: true)} {eType.Name} => {structDataAccessor}.Span.Length <= {posStr} ? {typeGen.ValueWhenAbsent()} : {getType};");
                }
                else
                {
                    sb.AppendLine($"public {eType.TypeName(getter: true)} {eType.Name} => {getType};");
                }
            }
            else
            {
                sb.AppendLine($"public {eType.TypeName(getter: true)} {eType.Name} => _{typeGen.Name}_IsSet ? {getType} : {typeGen.ValueWhenAbsent(dataType)};");
            }
        }

    }

    public override async Task<int?> GetPassedAmount(ObjectGeneration objGen, TypeGeneration typeGen)
    {
        var data = typeGen.GetFieldData();
        if (!data.RecordType.HasValue)
        {
            return await this.ExpectedLength(objGen, typeGen) ?? null;
        }
        return 0;
    }

    public override async Task<int?> ExpectedLength(ObjectGeneration objGen, TypeGeneration typeGen)
    {
        var eType = typeGen as EnumType;
        return eType.ByteLength;
    }

    public override string GenerateForTypicalWrapper(ObjectGeneration objGen, TypeGeneration typeGen, Accessor dataAccessor, Accessor packageAccessor)
    {
        var eType = typeGen as EnumType;
        string retrieval;
        switch (eType.ByteLength)
        {
            case 1:
                retrieval = $"{dataAccessor}[0]";
                break;
            case 2:
                retrieval = $"BinaryPrimitives.ReadUInt16LittleEndian({dataAccessor})";
                break;
            case 4:
                retrieval = $"BinaryPrimitives.ReadInt32LittleEndian({dataAccessor})";
                break;
            case 8:
                retrieval = $"BinaryPrimitives.ReadInt64LittleEndian({dataAccessor})";
                break;
            default:
                throw new NotImplementedException();
        }
        if (eType.ByteLength is 1 or 2)
        {
            // all ones in a narrow field is -1 where the enum names -1 and not 255 (or 65535), as in the full read
            return $"{NamespacePrefix}EnumBinaryTranslation<{eType.NoNullTypeName}, {Module.ReaderClass}, {Module.WriterClass}>.ConvertNarrow({retrieval}, {eType.ByteLength})";
        }
        if (eType.IsGeneric)
        {
            return $"Enums<{eType.TypeName(getter: true)}>.Convert({retrieval})";
        }
        else
        {
            return $"({eType.TypeName(getter: true)}){retrieval}";
        }
    }
}