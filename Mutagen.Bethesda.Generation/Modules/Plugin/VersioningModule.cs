using Loqui.Generation;
using Mutagen.Bethesda.Generation.Modules.Binary;
using Noggog;
using System.Xml.Linq;
using Mutagen.Bethesda.Generation.Fields;
using Noggog.StructuredStrings;
using Noggog.StructuredStrings.CSharp;

namespace Mutagen.Bethesda.Generation.Modules.Plugin;

public class VersioningModule : GenerationModule
{
    public const string VersioningEnumName = "VersioningBreaks";
    public const string VersioningFieldName = "Versioning";

    /// <summary>
    /// The flags a reader sets when an object's data ends at break <paramref name="index"/>: that break and every
    /// later one, since data that ends at a break reaches none of the later ones either. The overlay reader holds a
    /// short object so (each of its length checks sets its own break); the import reader set only the break it stopped
    /// at, so one record read both ways was not equal to itself (Fallout4.esm, CELL 017A52: a 92-byte XCLL gave
    /// Break0, Break1, Break2 as an overlay and Break0 imported).
    /// </summary>
    public static string BreaksFrom(ObjectGeneration obj, string objName, int index)
    {
        int count = obj.Fields.Count(f => f is BreakType);
        return string.Join(" | ", Enumerable.Range(index, Math.Max(1, count - index)).Select(i => $"{objName}.{VersioningEnumName}.Break{i}"));
    }

    /// <summary>The breaks set on an object made in code, null where it goes on to the end</summary>
    public static string? NewEndsAt(ObjectGeneration obj)
    {
        var index = obj.Fields.OfType<BreakType>().ToList().FindIndex(b => b.NewEndsHere);
        return index == -1 ? null : BreaksFrom(obj, obj.ObjectName, index);
    }

    public override async Task LoadWrapup(ObjectGeneration obj)
    {
        await base.LoadWrapup(obj);
        if (obj.Fields.Any(f => f is BreakType))
        {
            XElement elem = new XElement("Enum");
            elem.Add(new XAttribute(Loqui.Generation.Constants.NAME, VersioningFieldName));
            elem.Add(new XAttribute(Loqui.Generation.Constants.ENUM_NAME, $"{obj.ObjectName}.{VersioningEnumName}"));
            elem.Add(new XAttribute("binary", nameof(BinaryGenerationType.NoGeneration)));
            elem.Add(new XAttribute(Loqui.Generation.Constants.NULLABLE, "false"));
            // The property itself is written by BreakMarks
            elem.Add(new XAttribute("generateClassMembers", "false"));
            // Clear gives what a new object has
            if (NewEndsAt(obj) is { } start)
            {
                elem.Add(new XAttribute("default", start));
            }
            var gen = await obj.LoadField(elem, requireName: true, add: false);
            if (gen.Failed) throw new ArgumentException();
            gen.Value.SetObjectGeneration(obj, setDefaults: true);
            gen.Value.GetFieldData().Binary = BinaryGenerationType.NoGeneration;
            gen.Value.GetFieldData().BinaryOverlay = BinaryGenerationType.NoGeneration;
            obj.Fields.Insert(0, gen.Value);
        }
    }

    public override async Task GenerateInClass(ObjectGeneration obj, StructuredStringBuilder sb)
    {
        var enumTypes = new List<string>();
        var breaks = 0;
        foreach (var field in obj.Fields)
        {
            if (field is BreakType breakType)
            {
                enumTypes.Add("Break" + breaks++);
            }
        }

        if (enumTypes.Count <= 0) return;
        sb.AppendLine("[Flags]");
        sb.AppendLine($"public enum {VersioningEnumName}");
        using (sb.CurlyBrace())
        {
            using (var comma = sb.CommaCollection())
            {
                var term = 1;
                for (int i = 0; i < enumTypes.Count; i++)
                {
                    comma.Add($"{enumTypes[i]} = {term}");
                    term *= 2;
                }
            }
        }
        BreakMarks.GenerateProperty(
            sb,
            enumType: $"{obj.ObjectName}.{VersioningEnumName}",
            propertyName: VersioningFieldName,
            fields: BreakMarks.FieldsBehindBreaks(obj),
            initial: NewEndsAt(obj));
    }

    public override async Task PostLoad(ObjectGeneration obj)
    {
        await base.PostLoad(obj);
        int breaks = 0;
        foreach (var field in obj.Fields)
        {
            if (field is BreakType breakType)
            {
                breakType.Index = breaks++;
            }
        }
    }

    public override async Task PostFieldLoad(ObjectGeneration obj, TypeGeneration field, XElement node)
    {
        await base.PostFieldLoad(obj, field, node);
        if (field is BreakType breakType)
        {
            breakType.NewEndsHere = node.GetAttribute("newEndsHere", false);
        }
        var data = field.GetFieldData();
        var customVersion = node.Elements(XName.Get("CustomVersion", LoquiGenerator.Namespace)).FirstOrDefault();
        if (customVersion != null)
        {
            data.CustomVersion = ushort.Parse(customVersion.Value);
        }
        data.OpensBreak = node.GetAttribute("opensBreak", defaultVal: true);
        data.OpensNextBreak = node.GetAttribute("opensNextBreak", defaultVal: false);
        data.ValueWhenCutOff = node.GetAttribute("valueWhenCutOff");
        data.StartValue = node.GetAttribute("startValue");
        data.ChecksLength = node.GetAttribute("checkLength", defaultVal: false);
        data.KeepsOtherLengths = node.GetAttribute("keepOtherLengths", defaultVal: false);
        data.Versioning.AddRange(node.Elements(XName.Get("Versioning", LoquiGenerator.Namespace))
            .Select(versioning =>
                (Version: versioning.GetAttribute<ushort>("formVersion", throwException: true),
                    Action: versioning.GetAttribute("action", VersionAction.Add)))
            .OrderBy(versioning => versioning.Version));
        if (data.Versioning.Count > 2)
        {
            throw new NotImplementedException();
        }
        else if (data.Versioning.Count == 2)
        {
            if (data.Versioning[0].Action == data.Versioning[1].Action)
            {
                throw new ArgumentException("Versioning has non-sensical instructions.");
            }
        }
        
        foreach (var vers in node.Elements(XName.Get("RecordTypeVersioning", LoquiGenerator.Namespace)))
        {
            data.RecordTypeVersioning ??= new();
            data.RecordTypeVersioning.Add((
                vers.GetAttribute<ushort>("formVersion", throwException: true),
                vers.GetAttribute("recordType", throwException: true)!));
        }
        data.ModHeaderVersioning.AddRange(node.Elements(XName.Get("ModHeaderVersioning", LoquiGenerator.Namespace))
            .Select(v => (Version: v.GetAttribute<float>("version", throwException: true),
                Action: v.GetAttribute("action", VersionAction.Add)))
            .OrderBy(v => v.Version));
        if (data.ModHeaderVersioning.Count > 2)
        {
            throw new NotImplementedException();
        }
        else if (data.ModHeaderVersioning.Count == 2)
        {
            if (data.ModHeaderVersioning[0].Action == data.ModHeaderVersioning[1].Action)
            {
                throw new ArgumentException("ModHeaderVersioning has non-sensical instructions.");
            }
        }
    }

    public static string GetVersionIfCheck(MutagenFieldData data, Accessor versionAccessor)
    {
        if (!data.HasVersioning)
        {
            throw new ArgumentException();
        }
        if (data.Versioning.Count <= 2)
        {
            return string.Join(" && ", data.Versioning.Select(v => $"{versionAccessor} {(v.Action == VersionAction.Add ? ">=" : "<")} {v.Version}"));
        }
        else
        {
            throw new NotImplementedException();
        }
    }

    public static void AddVersionOffset(StructuredStringBuilder sb, TypeGeneration field, int expectedLen, TypeGeneration lastVersionedField, Accessor versionAccessor)
    {
        var data = field.GetFieldData();
        string offsetStr;
        if (data.Versioning.Count == 1)
        {
            if (data.Versioning[0].Action == VersionAction.Add)
            {
                offsetStr = $"{versionAccessor} < {data.Versioning[0].Version} ? -{expectedLen} : 0";
            }
            else
            {
                offsetStr = $"{versionAccessor} >= {data.Versioning[0].Version} ? -{expectedLen} : 0";
            }
        }
        else if (data.Versioning.Count == 2)
        {
            if (data.Versioning[0].Action == VersionAction.Add)
            {
                // Add first
                offsetStr = $"{versionAccessor} < {data.Versioning[0].Version} || {versionAccessor} >= {data.Versioning[1].Version} ? -{expectedLen} : 0";
            }
            else
            {
                // Remove first
                offsetStr = $"{versionAccessor} >= {data.Versioning[0].Version} || {versionAccessor} < {data.Versioning[1].Version} ? -{expectedLen} : 0";
            }
        }
        else
        {
            throw new NotImplementedException();
        }
        sb.AppendLine($"int {field.Name}VersioningOffset => {(lastVersionedField == null ? null : $"{lastVersionedField.Name}VersioningOffset + (")}{offsetStr}{(lastVersionedField == null ? null : ")")};");
    }

    private static string FloatStr(float val) => $"{val}f";

    public static string GetModHeaderVersionIfCheck(MutagenFieldData data, Accessor versionAccessor)
    {
        if (!data.HasModHeaderVersioning)
        {
            throw new ArgumentException();
        }
        if (data.ModHeaderVersioning.Count <= 2)
        {
            return string.Join(" && ", data.ModHeaderVersioning.Select(v => $"{versionAccessor} {(v.Action == VersionAction.Add ? ">=" : "<")} {FloatStr(v.Version)}"));
        }
        else
        {
            throw new NotImplementedException();
        }
    }

    public static void AddModHeaderVersionOffset(StructuredStringBuilder sb, TypeGeneration field, int expectedLen, TypeGeneration lastVersionedField, Accessor versionAccessor)
    {
        var data = field.GetFieldData();
        string offsetStr;
        if (data.ModHeaderVersioning.Count == 1)
        {
            if (data.ModHeaderVersioning[0].Action == VersionAction.Add)
            {
                offsetStr = $"{versionAccessor} < {FloatStr(data.ModHeaderVersioning[0].Version)} ? -{expectedLen} : 0";
            }
            else
            {
                offsetStr = $"{versionAccessor} >= {FloatStr(data.ModHeaderVersioning[0].Version)} ? -{expectedLen} : 0";
            }
        }
        else if (data.ModHeaderVersioning.Count == 2)
        {
            if (data.ModHeaderVersioning[0].Action == VersionAction.Add)
            {
                offsetStr = $"{versionAccessor} < {FloatStr(data.ModHeaderVersioning[0].Version)} || {versionAccessor} >= {FloatStr(data.ModHeaderVersioning[1].Version)} ? -{expectedLen} : 0";
            }
            else
            {
                offsetStr = $"{versionAccessor} >= {FloatStr(data.ModHeaderVersioning[0].Version)} || {versionAccessor} < {FloatStr(data.ModHeaderVersioning[1].Version)} ? -{expectedLen} : 0";
            }
        }
        else
        {
            throw new NotImplementedException();
        }
        sb.AppendLine($"int {field.Name}ModHeaderVersioningOffset => {(lastVersionedField == null ? null : $"{lastVersionedField.Name}ModHeaderVersioningOffset + (")}{offsetStr}{(lastVersionedField == null ? null : ")")};");
    }
}