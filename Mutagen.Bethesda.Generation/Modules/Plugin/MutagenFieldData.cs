using Loqui.Generation;
using Mutagen.Bethesda.Generation.Modules.Binary;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Internals;

namespace Mutagen.Bethesda.Generation.Modules.Plugin;

public class MutagenFieldData
{
    public readonly TypeGeneration SourceTypeGeneration;
    public TypeGeneration Parent;
    public RecordType? MarkerType { get; set; }
    public RecordType? EndMarkerType { get; set; }
    public RecordType? RecordType { get; set; }
    public RecordType? OverflowRecordType { get; set; }
    /// <summary>
    /// A nullable field that is written with a blank value when it is null: the entries of a counted list need one, as an entry
    /// that writes nothing is counted but not there to read
    /// </summary>
    public bool WriteIfNull { get; set; }
    /// <summary>
    /// The name of a Bool of the same object: while it is on, the field is written as with <see cref="WriteIfNull"/>
    /// </summary>
    public string? WriteIfNullWith { get; set; }
    /// <summary>
    /// The value that <see cref="WriteIfNull"/> writes where it isn't zero: the one the game starts with
    /// </summary>
    public string? WriteIfNullValue { get; set; }
    /// <summary>
    /// The name of a method in the object's write translation class, written by hand: it takes the item and gives what is written
    /// for this field, where the rest of the object has a say in it
    /// </summary>
    public string? WriteAs { get; set; }
    public RecordCollection TriggeringRecordTypes { get; } = new();
    public HashSet<string> TriggeringRecordAccessors = new();
    public string TriggeringRecordSetAccessor { get; set; }
    public string? TriggeringRecordAccessor { get; set; }
    public bool HasTrigger => this.TriggeringRecordAccessors.Count > 0 || SubLoquiTypes.Count > 0;
    public bool HandleTrigger = true;
    public int? Length;
    public BinaryGenerationType Binary;
    public BinaryGenerationType? BinaryOverlay;
    public BinaryGenerationType BinaryOverlayFallback => this.BinaryOverlay ?? this.Binary;
    public bool CustomFolder;
    public Dictionary<RecordType, List<ObjectGeneration>> SubLoquiTypes = new();
    public IEnumerable<KeyValuePair<IEnumerable<RecordType>, TypeGeneration>> GenerationTypes => GetGenerationTypes();
    public bool IsTriggerForObject;
    public RecordTypeConverter RecordTypeConverter;
    public List<(ushort Version, RecordType Type)> RecordTypeVersioning;
    public ushort? CustomVersion;
    public List<(ushort Version, VersionAction Action)> Versioning = new();
    public bool HasVersioning => Versioning.Count > 0;
    public List<(float Version, VersionAction Action)> ModHeaderVersioning = new();
    public bool HasModHeaderVersioning => ModHeaderVersioning.Count > 0;
    public bool IsAfterBreak;
    /// <summary>
    /// Whether a value of this field, which stands behind a break, opens it (see <see cref="BreakMarks"/>). Off in xml
    /// (opensBreak="false") for a field that is written whatever the breaks say. Its setter takes the marks away all the
    /// same, and the class can count it in ...PassedByHand
    /// </summary>
    public bool OpensBreak = true;
    /// <summary>
    /// For a hand-read field of a data subrecord that stands in front of a break, and whose place the older form that ends
    /// there gives to something else: a value set in it opens that break. In xml opensNextBreak="true"
    /// </summary>
    public bool OpensNextBreak;
    /// <summary>
    /// The value the game has for a field of a data subrecord that ends in front of it, where that isn't what a new object
    /// starts with (its default). Set in xml, valueWhenCutOff
    /// </summary>
    public string? ValueWhenCutOff;
    /// <summary>
    /// For bytes in a data subrecord: whether the data may end in front of them or inside them, as for every other kind of field. The
    /// readers check no length for bytes otherwise. In xml checkLength="true"
    /// </summary>
    public bool ChecksLength;
    /// <summary>
    /// For a field with a subrecord of its own that official has as bytes of any length: one of another length than the field's is kept
    /// as an unread subrecord. In xml keepOtherLengths="true"
    /// </summary>
    public bool KeepsOtherLengths;
    /// <summary>
    /// The member of the class that gives the value a new object starts with, where its constructor sets it by hand and there is
    /// no default for it: what the overlay has for a field that the record doesn't hold. Set in xml, startValue
    /// </summary>
    public string? StartValue;
    /// <summary>
    /// For an object that is part of a longer one: when it is written whole, past its own breaks (see <see cref="BreakMarks"/>).
    /// Null: it goes by its own
    /// </summary>
    public string? WriteWhole;
    public bool Circular;
    public bool NotDuplicate;
    public bool ShortCircuit;
    /// <summary>
    /// Files hold this field of a part (an entry of a list) in front of the ones that follow it here, but some behind them too:
    /// there it belongs to the same part, as long as that part has none. Written in its own place
    /// </summary>
    public bool AlsoBehindLater;

    public MutagenFieldData(TypeGeneration source)
    {
        this.SourceTypeGeneration = source;
    }

    private IEnumerable<KeyValuePair<IEnumerable<RecordType>, TypeGeneration>> GetGenerationTypes()
    {
        if (this.TriggeringRecordTypes.Count > 0)
        {
            yield return new KeyValuePair<IEnumerable<RecordType>, TypeGeneration>(
                this.TriggeringRecordTypes,
                this.SourceTypeGeneration);
        }
        if (this.SourceTypeGeneration is not LoquiType loqui) yield break;
        foreach (var subType in this.SubLoquiTypes
                     .SelectMany(x => x.Value.Select(l => new KeyValuePair<RecordType, ObjectGeneration>(x.Key, l)))
                     .GroupBy((g) => g.Value))
        {
            yield return new KeyValuePair<IEnumerable<RecordType>, TypeGeneration>(
                subType.Select((s) => s.Key),
                loqui.Spawn(subType.Key));
        }
    }
}