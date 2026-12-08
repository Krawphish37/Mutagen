using System.Xml.Linq;
using Loqui.Generation;
using Mutagen.Bethesda.Plugins;
using Noggog;

namespace Mutagen.Bethesda.Generation.Fields;

public class CustomLogic : NothingType
{
    public bool IsRecordType = false;

    /// <summary>
    /// typedWrite="true": the custom writer also gets the TypedWriteParams, so it can write a subrecord under the type
    /// a containing record maps it to (ConvertToCustom), as generated fields do
    /// </summary>
    public bool TypedWrite = false;

    public override string ToString()
    {
        return "Custom";
    }

    public override async Task Load(XElement node, bool requireName = true)
    {
        await base.Load(node, requireName);
        IsRecordType = node.GetAttribute<bool>("isUntypedRecordType", false);
        TypedWrite = node.GetAttribute<bool>("typedWrite", false);
        var data = this.GetFieldData();
        foreach (var item in node.Elements(XName.Get("RecordType", LoquiGenerator.Namespace)))
        {
            data.TriggeringRecordTypes.Add(new RecordType(item.Value));
        }
    }
}