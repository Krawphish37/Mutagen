using Loqui.Generation;  
using Mutagen.Bethesda.Generation.Modules.Plugin;  
using Mutagen.Bethesda.Plugins.Binary.Overlay;  
using Mutagen.Bethesda.Plugins.Binary.Streams;  
using Mutagen.Bethesda.Plugins.Binary.Translations;  
using Mutagen.Bethesda.Plugins.Meta;  
using Mutagen.Bethesda.Strings; 
using Mutagen.Bethesda.Generation.Fields; 
using Noggog.StructuredStrings; 
using Noggog.StructuredStrings.CSharp; 
using ObjectType = Mutagen.Bethesda.Plugins.Meta.ObjectType;
using StringType = Mutagen.Bethesda.Generation.Fields.StringType;  
  
namespace Mutagen.Bethesda.Generation.Modules.Binary; 
 
public class StringBinaryTranslationGeneration : PrimitiveBinaryTranslationGeneration<string>
{
    public virtual Accessor AccessorTransform(TypeGeneration typeGen, Accessor a) => a;
    
    public override bool NeedsGenerics => false;  
  
    public override bool AllowDirectParse(  
        ObjectGeneration objGen,  
        TypeGeneration typeGen, 
        bool squashedRepeatedList) 
    { 
        var str = typeGen as StringType; 
        if (str.BinaryType != StringBinaryType.NullTerminate) return false; 
        if (str.Translated.HasValue) return false; 
        return !squashedRepeatedList; 
    } 
 
    public override bool AllowDirectWrite(ObjectGeneration objGen, TypeGeneration typeGen) 
    { 
        var str = typeGen as StringType; 
        if (str.BinaryType != StringBinaryType.NullTerminate) return false; 
        if (str.Translated.HasValue) return false; 
        return true; 
    } 
 
    public StringBinaryTranslationGeneration() 
        : base(nullable: true, expectedLen: null)  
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
        var stringType = typeGen as StringType;
        var data = typeGen.CustomData[Constants.DataKey] as MutagenFieldData;
        if (stringType.BinaryType == StringBinaryType.NullPaddedFixedLength)
        {
            if (!data.Length.HasValue)
            {
                throw new ArgumentException($"StringBinaryType.NullPaddedFixedLength requires a byteLength attribute on field {typeGen.Name}.");
            }
            if (!data.RecordType.HasValue)
            {
                using (var args = sb.Call($"{this.NamespacePrefix}StringBinaryTranslation.Instance.WriteNullPaddedFixedLength"))
                {
                    args.Add($"writer: {writerAccessor}");
                    args.Add($"item: {AccessorTransform(typeGen, itemAccessor)}");
                    args.Add($"byteLength: {data.Length.Value}");
                }
                return;
            }
            // Its own subrecord: write the header around the fixed-length content (C125)
            if (typeGen.Nullable)
            {
                sb.AppendLine($"if ({AccessorTransform(typeGen, itemAccessor)} is {{}} {typeGen.Name}FixedItem)");
            }
            using (sb.CurlyBrace(doIt: typeGen.Nullable))
            {
                sb.AppendLine($"using (HeaderExport.Subrecord({writerAccessor}, translationParams.ConvertToCustom({objGen.RecordTypeHeaderName(data.RecordType.Value)})))");
                using (sb.CurlyBrace())
                {
                    using (var args = sb.Call($"{this.NamespacePrefix}StringBinaryTranslation.Instance.WriteNullPaddedFixedLength"))
                    {
                        args.Add($"writer: {writerAccessor}");
                        args.Add($"item: {(typeGen.Nullable ? $"{typeGen.Name}FixedItem" : AccessorTransform(typeGen, itemAccessor))}");
                        args.Add($"byteLength: {data.Length.Value}");
                    }
                }
            }
            return;
        }
        // Written without a text too
        var suffix = data.WriteIfNull
            ? stringType.Translated.HasValue ? "OrBlank" : null
            : typeGen.Nullable ? "Nullable" : null;
        using (var args = sb.Call(
                   $"{this.NamespacePrefix}StringBinaryTranslation.Instance.Write{suffix}"))
        {
            args.Add($"writer: {writerAccessor}");
            args.Add($"item: {AccessorTransform(typeGen, itemAccessor)}{(data.WriteIfNull && !stringType.Translated.HasValue ? " ?? string.Empty" : null)}");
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
            else if (data.Length.HasValue)
            {
                args.Add($"length: {data.Length.Value}");
            }
            args.Add($"binaryType: {nameof(StringBinaryType)}.{stringType.BinaryType}");
            if (stringType.Translated.HasValue)
            {
                args.Add($"source: {nameof(StringsSource)}.{stringType.Translated.Value}");
                if (data.RecordType.HasValue && objGen.GetObjectType() != ObjectType.Record)
                {
                    // The readers look for an overflow subrecord (XXXX) among a record's own subrecords only
                    args.Add("allowOverflow: false");
                }
            }
            else if (data.RecordType.HasValue && data.OverflowRecordType.HasValue)
            {
                // A text over 64 KB is written behind its overflow subrecord (XXXX), as a byte array is
                args.Add($"overflowRecord: {objGen.RecordTypeHeaderName(data.OverflowRecordType.Value)}");
            }
        }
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
        var str = typeGen as StringType;
        var data = typeGen.GetFieldData();
        if (str.BinaryType == StringBinaryType.NullPaddedFixedLength)
        {
            if (!data.Length.HasValue)
            {
                throw new ArgumentException($"StringBinaryType.NullPaddedFixedLength requires a byteLength attribute on field {typeGen.Name}.");
            }
            if (data.HasTrigger)
            {
                // Its own subrecord: skip the header and read the whole content (C125)
                sb.AppendLine($"{frameAccessor}.Position += {frameAccessor}.{nameof(MutagenBinaryReadStream.MetaData)}.{nameof(ParsingMeta.Constants)}.{nameof(GameConstants.SubConstants)}.{nameof(RecordHeaderConstants.HeaderLength)};");
                sb.AppendLine($"{itemAccessor} = {this.NamespacePrefix}StringBinaryTranslation.Instance.ParseNullPaddedFixedLength({frameAccessor}.SpawnWithLength(contentLength), byteLength: contentLength);");
                return;
            }
            sb.AppendLine($"{itemAccessor} = {this.NamespacePrefix}StringBinaryTranslation.Instance.ParseNullPaddedFixedLength({frameAccessor}, byteLength: {data.Length.Value});");
            return;
        }
        if (data.HasTrigger)
        {
            sb.AppendLine($"{frameAccessor}.Position += {frameAccessor}.{nameof(MutagenBinaryReadStream.MetaData)}.{nameof(ParsingMeta.Constants)}.{nameof(GameConstants.SubConstants)}.{nameof(RecordHeaderConstants.HeaderLength)};");
        }

        List<string> extraArgs = new List<string>();
        extraArgs.Add($"reader: {frameAccessor}{(data.HasTrigger ? ".SpawnWithLength(contentLength)" : null)}");
        if (str.Translated.HasValue) 
        { 
            extraArgs.Add($"eager: true");
            extraArgs.Add($"source: {nameof(StringsSource)}.{str.Translated.Value}"); 
        } 
        extraArgs.Add($"stringBinaryType: {nameof(StringBinaryType)}.{str.BinaryType}"); 
        switch (str.BinaryType) 
        {  
            case StringBinaryType.NullTerminate when !data.HasTrigger:  
                extraArgs.Add("parseWhole: false");  
                break;  
            default:  
                extraArgs.Add("parseWhole: true");  
                break;  
        }  
  
        TranslationGeneration.WrapParseCall(  
            new TranslationWrapParseArgs()  
            {  
                FG = sb,  
                TypeGen = typeGen,  
                TranslatorLine = $"{this.NamespacePrefix}StringBinaryTranslation.Instance",  
                MaskAccessor = errorMaskAccessor,  
                ItemAccessor = AccessorTransform(typeGen, itemAccessor),  
                TranslationMaskAccessor = null,  
                IndexAccessor = typeGen.HasIndex ? typeGen.IndexEnumInt : null,  
                ExtraArgs = extraArgs.ToArray(),  
                SkipErrorMask = !this.DoErrorMasks  
            });  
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
        Accessor translationMaskAccessor,  
        Accessor converterAccessor,  
        bool inline)  
    {  
        if (inline)  
        {  
            sb.AppendLine($"transl: {this.GetTranslatorInstance(typeGen, getter: false)}.Parse");  
            return;  
        }  
        if (asyncMode != AsyncMode.Off) throw new NotImplementedException();  
        var stringType = typeGen as StringType;  
        var data = typeGen.GetFieldData();  
        using (var args = sb.Call(  
                   $"{retAccessor}{this.NamespacePrefix}StringBinaryTranslation.Instance.Parse"))  
        {  
            args.Add(nodeAccessor.Access);  
            if (this.DoErrorMasks)  
            {  
                args.Add($"errorMask: {errorMaskAccessor}");  
            }  
            args.Add($"item: out {outItemAccessor}");  
            args.Add($"parseWhole: {(data.HasTrigger ? "true" : "false")}");  
            if (data.Length.HasValue)  
            {  
                args.Add($"length: {data.Length.Value}");  
            }
            args.Add($"binaryType: {nameof(StringBinaryType)}.{stringType.BinaryType}");  
            if (stringType.Translated.HasValue)  
            {  
                args.Add($"eager: true");
                args.Add($"source: {nameof(StringsSource)}.{stringType.Translated.Value}");  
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
        DataType? dataType = null)  
    {  
        StringType str = typeGen as StringType;  
        var data = str.GetFieldData();  
        if (data.HasTrigger && data.RecordType.HasValue && data.OverflowRecordType.HasValue
            && !str.Translated.HasValue && data.BinaryOverlayFallback == BinaryGenerationType.Normal && dataType == null)
        {
            // A text with an overflow subrecord (XXXX): the content's real length comes from the overflow, not from
            // the subrecord's own header (which says 0)
            sb.AppendLine($"private int? _{typeGen.Name}Location;");
            OverflowGenerationHelper.GenerateWrapperOverflowMember(sb, typeGen);
            var overflowData = $"{nameof(PluginUtilityTranslation)}.{nameof(PluginUtilityTranslation.ReadByteArrayWithOverflow)}({recordDataAccessor}, _package.{nameof(BinaryOverlayFactoryPackage.MetaData)}.{nameof(ParsingMeta.Constants)}, _{typeGen.Name}Location, _{typeGen.Name}LengthOverride)!.Value";
            sb.AppendLine($"public {typeGen.OverrideStr}{typeGen.TypeName(getter: true)}{typeGen.NullChar} {typeGen.Name} => _{typeGen.Name}Location.HasValue ? {GenerateForTypicalWrapper(objGen, typeGen, overflowData, "_package")} : {typeGen.ValueWhenAbsent()};");
            return;
        }
        if (data.HasTrigger)  
        {  
            await base.GenerateWrapperFields(sb, objGen, typeGen, structDataAccessor, recordDataAccessor, currentPosition, passedLengthAccessor, dataType);  
            return;  
        }  
        switch (str.BinaryType)  
        {  
            case StringBinaryType.NullTerminate:  
                sb.AppendLine($"public {typeGen.TypeName(getter: true)}{str.NullChar} {typeGen.Name} {{ get; private set; }} = {(str.Translated.HasValue ? $"{nameof(TranslatedString)}.{nameof(TranslatedString.Empty)}" : "string.Empty")};");  
                break;  
            default:  
                await base.GenerateWrapperFields(sb, objGen, typeGen, structDataAccessor, recordDataAccessor, currentPosition, passedLengthAccessor, dataType);  
                return;  
        }  
  
    }  
  
    public override async Task GenerateWrapperRecordTypeParse(
        StructuredStringBuilder sb,
        ObjectGeneration objGen,
        TypeGeneration typeGen,
        Accessor locationAccessor,
        Accessor packageAccessor,
        Accessor converterAccessor)
    {
        await base.GenerateWrapperRecordTypeParse(sb, objGen, typeGen, locationAccessor, packageAccessor, converterAccessor);
        var data = typeGen.GetFieldData();
        if (data.RecordType.HasValue && !((StringType)typeGen).Translated.HasValue)
        {
            OverflowGenerationHelper.GenerateWrapperOverflowParse(sb, typeGen, data);
        }
    }

    public override string GenerateForTypicalWrapper(  
        ObjectGeneration objGen,   
        TypeGeneration typeGen,   
        Accessor dataAccessor,  
        Accessor packageAccessor)  
    {  
        StringType str = typeGen as StringType;  
        if (str.Translated.HasValue)  
        {  
            return $"StringBinaryTranslation.Instance.Parse({dataAccessor}, {nameof(StringsSource)}.{str.Translated.Value}, parsingBundle: {packageAccessor}.{nameof(BinaryOverlayFactoryPackage.MetaData)}, eager: false)";  
        }  
        else  
        {  
            var data = typeGen.GetFieldData();  
            var gendered = data.Parent as GenderedType;  
            switch (str.BinaryType)  
            {  
                case StringBinaryType.Plain:
                    if (data.HasTrigger  
                        || (gendered?.MaleMarker.HasValue ?? false))  
                    {  
                        return $"{nameof(BinaryStringUtility)}.{nameof(BinaryStringUtility.ToZString)}({dataAccessor}, encoding: {packageAccessor}.{nameof(BinaryOverlayFactoryPackage.MetaData)}.{nameof(ParsingMeta.Encodings)}.{nameof(EncodingBundle.NonTranslated)})";  
                    }  
                    else
                    {
                        throw new NotImplementedException();
                    }
                case StringBinaryType.NullTerminate:
                case StringBinaryType.NullTerminateIfNotEmpty:
                {
                    if (data.HasTrigger  
                        || (gendered?.MaleMarker.HasValue ?? false))  
                    {  
                        return $"{nameof(BinaryStringUtility)}.{nameof(BinaryStringUtility.ProcessWholeToZString)}({dataAccessor}, encoding: {packageAccessor}.{nameof(BinaryOverlayFactoryPackage.MetaData)}.{nameof(ParsingMeta.Encodings)}.{nameof(EncodingBundle.NonTranslated)})";  
                    }  
                    else  
                    {  
                        return $"{nameof(BinaryStringUtility)}.{nameof(BinaryStringUtility.ParseUnknownLengthString)}({dataAccessor}, encoding: {packageAccessor}.{nameof(BinaryOverlayFactoryPackage.MetaData)}.{nameof(ParsingMeta.Encodings)}.{nameof(EncodingBundle.NonTranslated)})";  
                    }  
                }
                case StringBinaryType.PrependLength:
                case StringBinaryType.PrependLengthWithNullIfContent: 
                    return $"{nameof(BinaryStringUtility)}.{nameof(BinaryStringUtility.ParsePrependedString)}({dataAccessor}, lengthLength: 4, encoding: {packageAccessor}.{nameof(BinaryOverlayFactoryPackage.MetaData)}.{nameof(ParsingMeta.Encodings)}.{nameof(EncodingBundle.NonTranslated)})";  
                case StringBinaryType.PrependLengthUShort:  
                    return $"{nameof(BinaryStringUtility)}.{nameof(BinaryStringUtility.ParsePrependedString)}({dataAccessor}, lengthLength: 2, encoding: {packageAccessor}.{nameof(BinaryOverlayFactoryPackage.MetaData)}.{nameof(ParsingMeta.Encodings)}.{nameof(EncodingBundle.NonTranslated)})";  
                case StringBinaryType.PrependLengthUInt8:
                    return $"{nameof(BinaryStringUtility)}.{nameof(BinaryStringUtility.ParsePrependedString)}({dataAccessor}, lengthLength: 1, encoding: {packageAccessor}.{nameof(BinaryOverlayFactoryPackage.MetaData)}.{nameof(ParsingMeta.Encodings)}.{nameof(EncodingBundle.NonTranslated)})";
                case StringBinaryType.NullPaddedFixedLength:
                    return $"{nameof(BinaryStringUtility)}.{nameof(BinaryStringUtility.ProcessWholeToZString)}({dataAccessor}, encoding: {packageAccessor}.{nameof(BinaryOverlayFactoryPackage.MetaData)}.{nameof(ParsingMeta.Encodings)}.{nameof(EncodingBundle.NonTranslated)})";
                default:
                    throw new NotImplementedException();
            }  
        }  
    }  
  
    public override async Task GenerateWrapperUnknownLengthParse(  
        StructuredStringBuilder sb,   
        ObjectGeneration objGen,  
        TypeGeneration typeGen,  
        Accessor dataAccessor, 
        int? passedLength,  
        string? passedLengthAccessor,
        DataType? data = null)  
    {  
        StringType str = typeGen as StringType;  
        switch (str.BinaryType)  
        {  
            case StringBinaryType.PrependLength:
            case StringBinaryType.PrependLengthWithNullIfContent:
                sb.AppendLine($"ret.{typeGen.Name}EndingPos = {(passedLengthAccessor == null ? null : $"{passedLengthAccessor} + ")}BinaryPrimitives.ReadInt32LittleEndian(ret.{dataAccessor}{(passedLengthAccessor == null ? null : $".Slice({passedLengthAccessor})")}) + 4;");  
                break;  
            case StringBinaryType.PrependLengthUShort:  
                sb.AppendLine($"ret.{typeGen.Name}EndingPos = {(passedLengthAccessor == null ? null : $"{passedLengthAccessor} + ")}BinaryPrimitives.ReadUInt16LittleEndian(ret.{dataAccessor}{(passedLengthAccessor == null ? null : $".Slice({passedLengthAccessor})")}) + 2;");  
                break;  
            case StringBinaryType.PrependLengthUInt8:  
                sb.AppendLine($"ret.{typeGen.Name}EndingPos = {(passedLengthAccessor == null ? null : $"{passedLengthAccessor} + ")}ret.{dataAccessor}{(passedLengthAccessor == null ? null : $".Slice({passedLengthAccessor})")}[0] + 1;");  
                break;  
            case StringBinaryType.NullTerminate:  
                sb.AppendLine($"ret.{AccessorTransform(typeGen, typeGen.Name)} = {(str.Translated.HasValue ? $"({nameof(TranslatedString)})" : string.Empty)}{nameof(BinaryStringUtility)}.{nameof(BinaryStringUtility.ParseUnknownLengthString)}(ret.{dataAccessor}{(passedLengthAccessor == null ? null : $".Slice({passedLengthAccessor})")}, package.{nameof(BinaryOverlayFactoryPackage.MetaData)}.{nameof(ParsingMeta.Encodings)}.{nameof(EncodingBundle.NonTranslated)});");  
                sb.AppendLine($"ret.{typeGen.Name}EndingPos = {(passedLengthAccessor == null ? null : $"{passedLengthAccessor} + ")}{(str.Translated == null ? $"ret.{AccessorTransform(typeGen, typeGen.Name)}.Length + 1" : "5")};");  
                break;  
            default:  
                if (typeGen.GetFieldData().Binary == BinaryGenerationType.Custom) return;  
                throw new NotImplementedException();  
        }  
    }  
}