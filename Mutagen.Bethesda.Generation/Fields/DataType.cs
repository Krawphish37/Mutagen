using System.Xml.Linq;
using Loqui.Generation;
using Mutagen.Bethesda.Generation.Modules.Plugin;
using Mutagen.Bethesda.Plugins;
using Noggog;
using Noggog.StructuredStrings.CSharp;

namespace Mutagen.Bethesda.Generation.Fields;

public class DataType : SetMarkerType
{
    public const string BREAK = "Break";
    public const string RANGE = "Range";
    public const string MIN = "Min";
    public const string ENDS_FOR = "endsFor";
    public List<int> BreakIndices = new List<int>();
    /// <summary>
    /// The breaks that end the subrecord for one game (xml endsFor="Fallout3"), by the break's index: a plugin written for
    /// it goes on past the break only when a field behind it holds something
    /// </summary>
    public Dictionary<int, GameRelease> BreaksEndingFor = new Dictionary<int, GameRelease>();
    public List<DataTypeRange> RangeIndices = new List<DataTypeRange>();
    public bool HasStateLogic => this.Optional || this.BreakIndices.Count > 0 || this.RangeIndices.Count > 0;
    public string EnumName => $"{this.GetFieldData().RecordType.Value.Type}DataType";
    public string StateName => $"{this.EnumName}State";
    public override bool Nullable => false;
    /// <summary>
    /// The subrecord may be absent (xml optional="true"). The state enum then gets an Absent flag: set when the record
    /// holding it was read without it, and the subrecord is written only while it is off (so a new object writes it).
    /// </summary>
    public bool Optional { get; private set; }

    public class DataTypeRange
    {
        public RangeInt32 Range { get; private set; }
        public int DataSetSizeMin { get; private set; }

        public DataTypeRange(
            RangeInt32 range,
            int dataSetSizeMin)
        {
            this.Range = range;
            this.DataSetSizeMin = dataSetSizeMin;
        }
    }

    public class DataTypeIteration
    {
        public int FieldIndex;
        public TypeGeneration Field;
        public int BreakIndex;
        public IEnumerable<int> EncounteredBreaks;
        public int RangeIndex;
        public DataTypeRange Range;
    }

    public override async Task Load(XElement node, bool requireName = true)
    {
        this.Node = node;
        this.Optional = node.GetAttribute<bool>("optional", defaultVal: false);
        var data = this.CustomData.GetOrAdd(Mutagen.Bethesda.Generation.Constants.DataKey, () => new MutagenFieldData(this)) as MutagenFieldData;
        if (node.TryGetAttribute("recordType", out var recType))
        {
            data.RecordType = new RecordType(recType.Value);
        }
        else
        {
            data.RecordType = new RecordType("DATA");
        }
        var fieldsNode = node.Element(XName.Get(Loqui.Generation.Constants.FIELDS, LoquiGenerator.Namespace));
        if (fieldsNode != null)
        {
            TryGet<TypeGeneration> typeGen;
            foreach (var fieldNode in fieldsNode.Elements())
            {
                if (fieldNode.Name.LocalName.Equals(BREAK))
                {
                    if (fieldNode.TryGetAttribute(ENDS_FOR, out var endsFor))
                    {
                        BreaksEndingFor.Add(BreakIndices.Count, Enum.Parse<GameRelease>(endsFor.Value));
                    }
                    BreakIndices.Add(this.SubFields.Count);
                    continue;
                }
                if (fieldNode.Name.LocalName.Equals(RANGE))
                {
                    var curIndex = this.SubFields.Count;
                    foreach (var subFieldNode in fieldNode.Elements())
                    {
                        typeGen = await this.ObjectGen.LoadField(subFieldNode, true);
                        if (typeGen.Succeeded)
                        {
                            this.SubFields.Add(typeGen.Value);
                        }
                    }
                    this.RangeIndices.Add(
                        new DataTypeRange(
                            new RangeInt32(
                                curIndex,
                                this.SubFields.Count - 1),
                            fieldNode.GetAttribute<int>(MIN, throwException: true)));
                    continue;
                }

                typeGen = await this.ObjectGen.LoadField(fieldNode, true);
                if (typeGen.Succeeded)
                {
                    if (typeGen.Value is LoquiType loqui
                        && loqui.Nullable
                        && !loqui.NullableProperty.Value.HasBeenSet)
                    {
                        loqui.NullableProperty.OnNext((false, true));
                    }
                    this.SubFields.Add(typeGen.Value);
                }
            }

            foreach (var subField in this.IterateFieldsWithMeta())
            {
                if (subField.Field is TypicalTypeGeneration typical)
                {
                    // The setter hook needs a backing field, which Loqui starts at the field's default only when one is
                    // given: a string keeps its string.Empty
                    if (this.Optional && typical is StringType { Translated: null } && !typical.HasDefault)
                    {
                        typical.DefaultValue = "string.Empty";
                    }
                    typical.PreSetEvent += (sb) =>
                    {
                        // A value set on a record read without the subrecord: it is written again
                        if (this.Optional)
                        {
                            sb.AppendLine($"this.{this.StateName} &= ~{this.EnumName}.Absent;");
                        }
                        // A field that the record's form version hasn't is not written, so it opens no break (Fallout4.esm,
                        // MOVT 035B4C: 40 bytes of SPED grew by 28 zeros, and the value set was not among them)
                        var gate = subField.EncounteredBreaks.Any() ? BreakMarks.VersionGate(this.ObjectGen, typical) : null;
                        if (gate != null) sb.AppendLine($"if ({gate})");
                        using (sb.CurlyBrace(doIt: gate != null))
                        {
                            foreach (var b in subField.EncounteredBreaks)
                            {
                                sb.AppendLine($"this.{this.StateName} &= ~{this.EnumName}.Break{b};");
                            }
                        }
                        if (subField.Range != null)
                        {
                            sb.AppendLine($"this.{this.StateName} |= {this.EnumName}.Range{subField.RangeIndex};");
                        }
                    };
                }
            }
        }
    }

    public IEnumerable<DataTypeIteration> IterateFieldsWithMeta()
    {
        HashSet<int> encounteredBreaks = new HashSet<int>();
        for (int i = 0; i < this.SubFields.Count; i++)
        {
            var breakIndex = this.BreakIndices.IndexOf(i);
            if (breakIndex != -1)
            {
                encounteredBreaks.Add(breakIndex);
            }
            DataTypeRange range = null;
            var rangeIndex = this.RangeIndices.FindIndex((r) => r.Range.IsInRange(i));
            if (rangeIndex != -1)
            {
                range = this.RangeIndices[rangeIndex];
            }
            yield return new DataTypeIteration()
            {
                EncounteredBreaks = encounteredBreaks.ToList(),
                Field = this.SubFields[i],
                FieldIndex = i,
                Range = range,
                RangeIndex = rangeIndex,
                BreakIndex = breakIndex
            };
        }
    }

    public List<string> GetEnumTypes()
    {
        var enumTypes = new List<string>();
        int breaks = 0;
        int ranges = 0;
        foreach (var node in Node.Element(XName.Get(Loqui.Generation.Constants.FIELDS, LoquiGenerator.Namespace)).Elements())
        {
            switch (node.Name.LocalName)
            {
                case DataType.BREAK:
                    enumTypes.Add("Break" + breaks++);
                    break;
                case DataType.RANGE:
                    enumTypes.Add("Range" + ranges++);
                    break;
                default:
                    break;
            }
        }

        // Last, so the Break and Range values stay as they were
        if (Optional) enumTypes.Add("Absent");
        return enumTypes;
    }
}