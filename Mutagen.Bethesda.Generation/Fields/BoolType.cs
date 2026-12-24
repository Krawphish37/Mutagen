using System.Xml.Linq;
using Mutagen.Bethesda.Plugins;
using Noggog;

namespace Mutagen.Bethesda.Generation.Fields;

public class BoolType : Loqui.Generation.BoolType
{
    public RecordType? BoolAsMarker;
    /// <summary>
    /// The name of a list of the same object: while it has an entry, the marker is written though the Bool is off
    /// </summary>
    public string? BoolAsMarkerWith;
    public int ByteLength { get; private set; }
    public int? ImportantByteLength { get; private set; }

    public override async Task Load(XElement node, bool requireName = true)
    {
        await base.Load(node, requireName);
        if (node.TryGetAttribute("boolAsMarker", out var boolAsMarker))
        {
            BoolAsMarker = new RecordType(boolAsMarker.Value);
            this.NullableProperty.OnNext((false, true));
        }
        BoolAsMarkerWith = node.GetAttribute("boolAsMarkerWith");
        if (BoolAsMarkerWith != null && BoolAsMarker == null)
        {
            throw new ArgumentException($"{ObjectGen.Name}.{Name}: boolAsMarkerWith is for a Bool with boolAsMarker");
        }
        this.GetFieldData().RecordType = BoolAsMarker;
        ByteLength = node.GetAttribute<int>(Constants.ByteLength, 1);
        ImportantByteLength = node.GetAttribute<int?>(Constants.ImportantByteLength, null);
    }
}