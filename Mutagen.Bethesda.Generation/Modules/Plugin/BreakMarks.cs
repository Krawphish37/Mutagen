using Loqui.Generation;
using Mutagen.Bethesda.Generation.Fields;
using Mutagen.Bethesda.Generation.Modules.Binary;
using Mutagen.Bethesda.Plugins.Meta;
using Noggog;
using Noggog.StructuredStrings;
using Noggog.StructuredStrings.CSharp;
using ObjectType = Mutagen.Bethesda.Plugins.Meta.ObjectType;

namespace Mutagen.Bethesda.Generation.Modules.Plugin;

/// <summary>
/// The marks a reader sets where a file's data ended at a break: Versioning on an object, ...DataTypeState for a data
/// subrecord. The writer, the copy, the list of links and their remap all ask that one property.
/// <para>
/// On a class a mark counts only while nothing is set behind its break, or what a program puts there would be dropped
/// without a word (Fallout4.esm, CELL 017A52, an XCLL of 92 bytes with NearHeightMid set; Skyrim.esm, QUST 07EC73, a
/// VMAD that ends after its scripts with an alias added). Links, lists and objects have no setter that could take a
/// mark away, so the property works it out when it is asked. It leaves out the breaks in front of what is set and no
/// others: the data grows as far as it has to.
/// </para>
/// <para>An overlay's data can't change, so its property stays what its reader found.</para>
/// </summary>
public static class BreakMarks
{
    public record FieldBehindBreaks(TypeGeneration Field, int LastBreak, bool HandRead);

    /// <summary>The fields behind the breaks of an object, each with the last break in front of it</summary>
    public static IReadOnlyList<FieldBehindBreaks> FieldsBehindBreaks(ObjectGeneration obj)
    {
        var states = obj.Fields.OfType<DataType>().Select(d => d.StateName).ToHashSet();
        var ret = new List<FieldBehindBreaks>();
        int lastBreak = -1;
        foreach (var field in obj.IterateFields(nonIntegrated: true, expandSets: SetMarkerType.ExpandSets.False))
        {
            if (field is BreakType breakType)
            {
                lastBreak = breakType.Index;
                continue;
            }
            if (lastBreak == -1 || states.Contains(field.Name)) continue;
            // A field with a subrecord of its own isn't part of the data that ends
            if (field.GetFieldData().HasTrigger) continue;
            ret.Add(new(field, lastBreak, HandRead: field is CustomLogic));
        }
        return ret;
    }

    /// <summary>The fields behind the breaks of a data subrecord, each with the last break in front of it</summary>
    public static IReadOnlyList<FieldBehindBreaks> FieldsBehindBreaks(DataType dataType)
    {
        var fields = dataType.IterateFieldsWithMeta().ToArray();
        // An older form may have something else in the place of the last fields in front of a break (Fallout4.esm, LIGH 001002)
        var inFront = fields
            .Where(f => f.Field.GetFieldData().OpensNextBreak)
            .Select(f => new FieldBehindBreaks(
                f.Field,
                fields.First(next => next.FieldIndex > f.FieldIndex && next.BreakIndex != -1).BreakIndex,
                HandRead: false));
        return fields
            .Where(f => f.EncounteredBreaks.Any())
            .Select(f => new FieldBehindBreaks(
                f.Field,
                f.EncounteredBreaks.Max(),
                HandRead: f.Field is CustomLogic))
            // A field of a data subrecord that is read by hand may hold a value although a break in front of it is set:
            // the older forms of Skyrim's EXPL, whose own writer sees to it
            .Where(f => f.HandRead || f.Field.GetFieldData().Binary != BinaryGenerationType.Custom)
            .Concat(inFront)
            .ToArray();
    }

    public static void GenerateProperty(
        StructuredStringBuilder sb,
        string enumType,
        string propertyName,
        IReadOnlyList<FieldBehindBreaks> fields,
        string? initial = null)
    {
        // What a hand-written step reads can't be seen from here, nor when a field that doesn't count by itself does: the
        // class can say so in a partial method
        var byHand = fields.Any(f => f.HandRead || !f.Field.GetFieldData().OpensBreak);
        using var region = sb.Region(propertyName, appendExtraLine: false);
        sb.AppendLine("[DebuggerBrowsable(DebuggerBrowsableState.Never)]");
        if (initial != null)
        {
            sb.AppendLine($"private {enumType} _{propertyName} = {propertyName}Default;");
            sb.AppendLine("/// <summary>What an object made in code has: the records of the game end there</summary>");
            sb.AppendLine($"public static readonly {enumType} {propertyName}Default = {initial};");
        }
        else
        {
            sb.AppendLine($"private {enumType} _{propertyName};");
        }
        sb.AppendLine("/// <summary>");
        sb.AppendLine("/// Where the data this was read from ended: a break it didn't reach is set, and nothing behind it is written.<br/>");
        sb.AppendLine("/// A break that something has been set behind is never among them.");
        sb.AppendLine("/// </summary>");
        sb.AppendLine($"public {enumType} {propertyName}");
        using (sb.CurlyBrace())
        {
            sb.AppendLine($"get => this._{propertyName} == default ? default : this._{propertyName} & ~this.{propertyName}Passed();");
            sb.AppendLine($"set => this._{propertyName} = value;");
        }
        sb.AppendLine($"private {enumType} {propertyName}Passed()");
        using (sb.CurlyBrace())
        {
            sb.AppendLine($"var passed = default({enumType});");
            var first = true;
            foreach (var group in fields.Where(f => !f.HandRead).GroupBy(f => f.LastBreak).OrderByDescending(g => g.Key))
            {
                var checks = group
                    .Select(f => HoldsSomething(f.Field))
                    .WhereNotNull()
                    .ToArray();
                if (checks.Length == 0) continue;
                if (checks.Length > 1) checks = checks.Select(c => c.Contains("&&") ? $"({c})" : c).ToArray();
                sb.AppendLine($"{(first ? null : "else ")}if ({checks[0]}{(checks.Length == 1 ? ")" : null)}");
                first = false;
                using (sb.IncreaseDepth())
                {
                    for (int i = 1; i < checks.Length; i++)
                    {
                        sb.AppendLine($"|| {checks[i]}{(i == checks.Length - 1 ? ")" : null)}");
                    }
                }
                using (sb.CurlyBrace())
                {
                    sb.AppendLine($"passed = {string.Join(" | ", Enumerable.Range(0, group.Key + 1).Select(b => $"{enumType}.Break{b}"))};");
                }
            }
            if (byHand) sb.AppendLine($"this.{propertyName}PassedByHand(ref passed);");
            sb.AppendLine("return passed;");
        }
        if (byHand) sb.AppendLine($"partial void {propertyName}PassedByHand(ref {enumType} passed);");
    }

    /// <summary>
    /// The checks of whether any field behind a break of a data subrecord holds something, for a writer: they ask the
    /// getter, so an overlay too, and don't stop at the marks
    /// </summary>
    public static IReadOnlyList<string> HoldsSomethingBehind(DataType dataType, int breakIndex, string item)
    {
        var ret = new List<string>();
        foreach (var field in dataType.IterateFieldsWithMeta().Where(f => f.EncounteredBreaks.Contains(breakIndex)).Select(f => f.Field))
        {
            var data = field.GetFieldData();
            if (field is not TypicalTypeGeneration || data.HasVersioning || data.Binary != BinaryGenerationType.Normal)
            {
                throw new NotImplementedException(
                    $"{field.ObjectGen.Name}.{field.Name} stands behind a break with {DataType.ENDS_FOR}, and only plain values without form version checks are asked there");
            }
            var check = HoldsSomething(field, item);
            if (check != null) ret.Add(check);
        }
        return ret;
    }

    /// <summary>
    /// The form version check of a field, where the class can make it: a record knows its form version, while an object
    /// in one doesn't, and neither knows the version of a plugin's header
    /// </summary>
    public static string? VersionGate(ObjectGeneration obj, TypeGeneration field)
    {
        var data = field.GetFieldData();
        if (!data.HasVersioning || obj.GetObjectType() != ObjectType.Record) return null;
        return VersioningModule.GetVersionIfCheck(data, "this.FormVersion");
    }

    /// <summary>
    /// The check that a field holds something: not what it holds in a new object, which is also what both readers give a
    /// field behind the end of the data. Null for a field that doesn't count. A decimal counts however small it is, so
    /// it isn't asked with the Equals of the generated classes and points, which allow a billionth
    /// </summary>
    private static string? HoldsSomething(TypeGeneration field, string item = "this")
    {
        if (!field.Enabled || !field.IntegrateField || field.Derivative || !field.GetFieldData().OpensBreak) return null;
        var accessor = $"{item}.{field.Name}";
        var check = field switch
        {
            LoquiType { Nullable: true } => $"{accessor} != null",
            LoquiType loqui => $"!{accessor}.Equals({(loqui as MutagenLoquiType)?.DefaultObject ?? BlankObject(loqui, accessor)}{EqualsMask(loqui)})",
            FormLinkType { FormIDType: FormLinkType.FormIDTypeEnum.EDIDChars } => $"{accessor}.EDID != RecordType.Null",
            FormLinkType => $"!{accessor}.IsNull",
            Loqui.Generation.ArrayType or Array2dType => null,
            ListType { Nullable: true } => $"{accessor} is {{ Count: > 0 }}",
            ListType => $"{accessor}.Count > 0",
            { Nullable: true } => $"{accessor} != null",
            Fields.StringType { Translated: null } => $"!string.IsNullOrEmpty({accessor})",
            ByteArrayType { Length: not null } => $"{accessor}.Span.ContainsAnyExcept((byte)0)",
            ByteArrayType => $"{accessor}.Length > 0",
            ColorType { HasDefault: true } color => $"{accessor}.ToArgb() != {DefaultMember(color, item)}.ToArgb()",
            ColorType => $"{accessor}.ToArgb() != 0",
            Loqui.Generation.PercentType { HasDefault: false } => $"{accessor}.Value != 0",
            P2FloatType or P3FloatType when field.HasDefault => null,
            P2FloatType => $"{accessor}.X != 0 || {accessor}.Y != 0",
            P3FloatType => $"{accessor}.X != 0 || {accessor}.Y != 0 || {accessor}.Z != 0",
            Loqui.Generation.BoolType { HasDefault: false } => accessor,
            TypicalTypeGeneration typical => $"{accessor} != {(typical.HasDefault ? DefaultMember(typical, item) : "default")}",
            _ => null,
        };
        if (check == null)
        {
            throw new NotImplementedException(
                $"{field.ObjectGen.Name}.{field.Name} stands behind a break, and {nameof(BreakMarks)} doesn't know how to tell whether a {field.GetType().Name} holds something");
        }
        var cutOff = field.GetFieldData().ValueWhenCutOff;
        if (cutOff != null)
        {
            // A new object with the mark set holds its default there, and one that was read what the game has: neither was set.
            // A plain value of a data subrecord takes the mark away in its setter, so either can be written, too
            if (check.Contains("||") || field is not TypicalTypeGeneration || !field.ObjectGen.Fields.OfType<DataType>().Any(d => d.SubFields.Contains(field)))
            {
                throw new NotImplementedException($"{field.ObjectGen.Name}.{field.Name}: valueWhenCutOff is for a plain value of a data subrecord");
            }
            check = $"{check} && {accessor} != {cutOff}";
        }
        var gate = VersionGate(field.ObjectGen, field);
        return gate == null ? check : $"{gate} && {(check.Contains("||") ? $"({check})" : check)}";
    }

    private static string DefaultMember(TypicalTypeGeneration field, string item) =>
        $"{(item == "this" ? null : $"{field.ObjectGen.Name}.")}{field.DefaultValueMemberName}";

    /// <summary>A new object, with the mark of the one it is compared with: a mark alone is nothing that was set</summary>
    private static string BlankObject(LoquiType loqui, string accessor)
    {
        var target = loqui.TargetObjectGeneration;
        return HasBreaks(target)
            ? $"new {loqui.TypeName(getter: false)} {{ {VersioningModule.VersioningFieldName} = {accessor}.{VersioningModule.VersioningFieldName} }}"
            : $"new {loqui.TypeName(getter: false)}()";
    }

    /// <summary>
    /// Leaves the fields that the form version hasn't out of the comparison with a new object. The object doesn't know the
    /// version, but the record that holds it does: a weather below 110 has four times of day in a color, not eight, and
    /// EarlySunrise set on FogNearHigh of 00015E:Fallout4.esm put 32 bytes of zeros behind its NAM0. The marks of an object
    /// with a start value of its own (default=) are left out too, as that value can't be given them the way
    /// <see cref="BlankObject"/> does it
    /// </summary>
    private static string? EqualsMask(LoquiType loqui)
    {
        var parts = FormVersionParts(loqui).ToList();
        if (loqui is MutagenLoquiType { DefaultObject: not null } && HasBreaks(loqui.TargetObjectGeneration))
        {
            parts.Insert(0, $"{VersioningModule.VersioningFieldName} = false");
        }
        return parts.Count == 0
            ? null
            : $", equalsMask: new {loqui.TargetObjectGeneration.Name}.TranslationMask(true) {{ {string.Join(", ", parts)} }}";
    }

    private static string[] FormVersionParts(LoquiType loqui)
    {
        if (loqui.ObjectGen.GetObjectType() != ObjectType.Record) return [];
        var fields = loqui.TargetObjectGeneration.IterateFields(includeBaseClass: true).ToArray();
        if (fields.OfType<LoquiType>().Any(f => HasVersionedFields(f.TargetObjectGeneration)))
        {
            throw new NotImplementedException(
                $"{loqui.ObjectGen.Name}.{loqui.Name} stands behind a break and holds an object with form version checks, which {nameof(BreakMarks)} doesn't ask");
        }
        return fields
            .Where(f => f.GetFieldData().HasVersioning)
            .Select(f => $"{f.Name} = {VersioningModule.GetVersionIfCheck(f.GetFieldData(), "this.FormVersion")}")
            .ToArray();
    }

    private static bool HasVersionedFields(ObjectGeneration? obj) =>
        obj != null && obj.IterateFields(includeBaseClass: true).Any(f => f.GetFieldData().HasVersioning || f is LoquiType loqui && HasVersionedFields(loqui.TargetObjectGeneration));

    public static bool HasBreaks(ObjectGeneration? obj) => obj != null && obj.Fields.Any(f => f is BreakType);

    public const string WholeParameter = "whole";

    /// <summary>
    /// An object with breaks and without a subrecord of its own: it can stand in the middle of a longer one, where the
    /// part behind its break can't be left out
    /// </summary>
    public static bool CanBePart(ObjectGeneration? obj)
    {
        return HasBreaks(obj)
               && obj!.IsTypelessStruct()
               && obj.HasEmbeddedFields()
               && !obj.HasRecordTypeFields();
    }

    /// <summary>
    /// Notes for each part of an object that has breaks of its own when it is written whole: always when a field follows it,
    /// and when a break follows it that is open. Skyrim.esm's LGTM 07BA87 has a DATA of 64 bytes, which ends inside
    /// AmbientColors: a FogMax that was set stood 8 bytes too early, in the colors
    /// </summary>
    public static void FindPartsToWriteWhole(ObjectGeneration obj)
    {
        var fields = obj.IterateFields(nonIntegrated: true, expandSets: SetMarkerType.ExpandSets.False)
            .Where(f => f is BreakType || IsWritten(f) && !f.GetFieldData().HasTrigger)
            .ToArray();
        for (int i = 0; i < fields.Length; i++)
        {
            Note(
                fields[i],
                followed: i + 1 < fields.Length,
                breakIndex: i + 1 < fields.Length && fields[i + 1] is BreakType next ? next.Index : null,
                mark: $"item.{VersioningModule.VersioningFieldName}",
                enumType: $"{obj.Name}.{VersioningModule.VersioningEnumName}");
        }

        foreach (var dataType in obj.Fields.OfType<DataType>())
        {
            var subFields = dataType.IterateFieldsWithMeta().ToArray();
            for (int i = 0; i < subFields.Length; i++)
            {
                Note(
                    subFields[i].Field,
                    followed: i + 1 < subFields.Length,
                    breakIndex: i + 1 < subFields.Length && subFields[i + 1].BreakIndex != -1 ? subFields[i + 1].BreakIndex : null,
                    mark: $"item.{dataType.StateName}",
                    enumType: $"{obj.Name}.{dataType.EnumName}");
            }
        }

        void Note(TypeGeneration field, bool followed, int? breakIndex, string mark, string enumType)
        {
            if (field is not LoquiType loqui || !IsWritten(field) || !CanBePart(loqui.TargetObjectGeneration)) return;
            if (CanBePart(obj))
            {
                throw new NotImplementedException($"{obj.Name}.{field.Name}: a part with breaks in a part with breaks");
            }
            if (!followed) return;
            field.GetFieldData().WriteWhole = breakIndex == null ? "true" : $"!{mark}.HasFlag({enumType}.Break{breakIndex})";
        }

        static bool IsWritten(TypeGeneration field) =>
            field.Enabled && field.GetFieldData().Binary != BinaryGenerationType.NoGeneration;
    }
}
