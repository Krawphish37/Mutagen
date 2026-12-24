using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Noggog;

namespace Mutagen.Bethesda.Skyrim;

partial class AVirtualMachineAdapterBinaryCreateTranslation
{
    public static IEnumerable<ScriptEntry> ReadEntries(MutagenFrame frame, ushort objectFormat)
    {
        var countAt = ValuePositionRecorder.Here(frame);
        ushort count = frame.ReadUInt16();
        if (countAt >= 0) ValuePositionRecorder.Count(frame, countAt);
        for (int i = 0; i < count; i++)
        {
            if (ValuePositionRecorder.On) ValuePositionRecorder.Item(frame, i);
            var at = ValuePositionRecorder.Here(frame);
            var scriptName = StringBinaryTranslation.Instance.Parse(
                frame, stringBinaryType: StringBinaryType.PrependLengthUShort,
                encoding: frame.MetaData.Encodings.NonTranslated,
                parseWhole: true);
            ValuePositionRecorder.Value(frame, nameof(ScriptEntry.Name), at);
            at = ValuePositionRecorder.Here(frame);
            var scriptFlags = (ScriptEntry.Flag)frame.ReadUInt8();
            ValuePositionRecorder.Value(frame, nameof(ScriptEntry.Flags), at);
            var entry = new ScriptEntry()
            {
                Name = scriptName,
                Flags = scriptFlags,
            };
            FillProperties(frame, objectFormat, entry);
            if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
            yield return entry;
        }
    }

    public static partial void FillBinaryScriptsCustom(MutagenFrame frame, IAVirtualMachineAdapter item)
    {
        if (ValuePositionRecorder.On) ValuePositionRecorder.List(frame, nameof(item.Scripts));
        item.Scripts.AddRange(ReadEntries(frame, item.ObjectFormat));
        if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
    }

    static void FillProperties(MutagenFrame frame, ushort objectFormat, IScriptEntry item)
    {
        if (ValuePositionRecorder.On) ValuePositionRecorder.List(frame, nameof(item.Properties));
        var countAt = ValuePositionRecorder.Here(frame);
        var count = frame.ReadUInt16();
        if (countAt >= 0) ValuePositionRecorder.Count(frame, countAt);
        for (int i = 0; i < count; i++)
        {
            if (ValuePositionRecorder.On) ValuePositionRecorder.Item(frame, i);
            var nameAt = ValuePositionRecorder.Here(frame);
            var name = StringBinaryTranslation.Instance.Parse(
                frame, stringBinaryType: StringBinaryType.PrependLengthUShort, 
                encoding: frame.MetaData.Encodings.NonTranslated,
                parseWhole: true);
            ValuePositionRecorder.Value(frame, nameof(ScriptProperty.Name), nameAt);
            var type = (ScriptProperty.Type)frame.ReadUInt8();
            var flagsAt = ValuePositionRecorder.Here(frame);
            var flags = (ScriptProperty.Flag)frame.ReadUInt8();
            ValuePositionRecorder.Value(frame, nameof(ScriptProperty.Flags), flagsAt);
            ScriptProperty prop = type switch
            {
                ScriptProperty.Type.None => new ScriptProperty(),
                ScriptProperty.Type.Object => new ScriptObjectProperty(),
                ScriptProperty.Type.String => new ScriptStringProperty(),
                ScriptProperty.Type.Int => new ScriptIntProperty(),
                ScriptProperty.Type.Float => new ScriptFloatProperty(),
                ScriptProperty.Type.Bool => new ScriptBoolProperty(),
                ScriptProperty.Type.ArrayOfObject => new ScriptObjectListProperty(),
                ScriptProperty.Type.ArrayOfString => new ScriptStringListProperty(),
                ScriptProperty.Type.ArrayOfInt => new ScriptIntListProperty(),
                ScriptProperty.Type.ArrayOfFloat => new ScriptFloatListProperty(),
                ScriptProperty.Type.ArrayOfBool => new ScriptBoolListProperty(),
                _ => throw new NotImplementedException(),
            };
            prop.Name = name;
            prop.Flags = flags;
            switch (prop)
            {
                case ScriptObjectProperty obj:
                    FillObject(frame, obj, objectFormat);
                    break;
                case ScriptObjectListProperty objList:
                    if (ValuePositionRecorder.On) ValuePositionRecorder.List(frame, nameof(objList.Objects));
                    var objListCountAt = ValuePositionRecorder.Here(frame);
                    var objListCount = frame.ReadUInt32();
                    if (objListCountAt >= 0) ValuePositionRecorder.Count(frame, objListCountAt);
                    for (int j = 0; j < objListCount; j++)
                    {
                        var subObj = new ScriptObjectProperty();
                        if (ValuePositionRecorder.On) ValuePositionRecorder.Item(frame, j);
                        FillObject(frame, subObj, objectFormat);
                        if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
                        objList.Objects.Add(subObj);
                    }
                    if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
                    break;
                default:
                    prop.CopyInFromBinary(frame);
                    break;
            }
            if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
            item.Properties.Add(prop);
        }
        if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
    }

    public static void FillObject(MutagenFrame frame, IScriptObjectProperty obj, ushort objectFormat)
    {
        var at = ValuePositionRecorder.Here(frame);
        switch (objectFormat)
        {
            case 2:
                obj.Unused = frame.ReadUInt16();
                if (at >= 0) ValuePositionRecorder.At(nameof(obj.Unused), at, 2);
                obj.Alias = frame.ReadInt16();
                if (at >= 0) ValuePositionRecorder.At(nameof(obj.Alias), at + 2, 2);
                obj.Object.FormKey = FormLinkBinaryTranslation.Instance.Parse(
                    reader: frame,
                    defaultVal: FormKey.Null);
                if (at >= 0) ValuePositionRecorder.At(nameof(obj.Object), at + 4, 4);
                break;
            case 1:
                obj.Object.FormKey = FormLinkBinaryTranslation.Instance.Parse(
                    reader: frame,
                    defaultVal: FormKey.Null);
                if (at >= 0) ValuePositionRecorder.At(nameof(obj.Object), at, 4);
                obj.Alias = frame.ReadInt16();
                if (at >= 0) ValuePositionRecorder.At(nameof(obj.Alias), at + 4, 2);
                obj.Unused = frame.ReadUInt16();
                if (at >= 0) ValuePositionRecorder.At(nameof(obj.Unused), at + 6, 2);
                break;
            default:
                throw new NotImplementedException();
        }
    }
}

partial class AVirtualMachineAdapterBinaryWriteTranslation
{
    public static void WriteScripts(
        MutagenWriter writer,
        ushort objFormat,
        IReadOnlyList<IScriptEntryGetter> scripts)
    {
        writer.Write(checked((ushort)scripts.Count));
        foreach (var entry in scripts)
        {
            writer.Write(entry.Name, StringBinaryType.PrependLengthUShort, encoding: writer.MetaData.Encodings.NonTranslated);
            writer.Write((byte)entry.Flags);
            var properties = entry.Properties;
            writer.Write(checked((ushort)properties.Count));
            foreach (var property in properties)
            {
                writer.Write(property.Name, StringBinaryType.PrependLengthUShort, encoding: writer.MetaData.Encodings.NonTranslated);
                var type = property switch
                {
                    ScriptObjectProperty _ => ScriptProperty.Type.Object,
                    ScriptStringProperty _ => ScriptProperty.Type.String,
                    ScriptIntProperty _ => ScriptProperty.Type.Int,
                    ScriptFloatProperty _ => ScriptProperty.Type.Float,
                    ScriptBoolProperty _ => ScriptProperty.Type.Bool,
                    ScriptObjectListProperty _ => ScriptProperty.Type.ArrayOfObject,
                    ScriptStringListProperty _ => ScriptProperty.Type.ArrayOfString,
                    ScriptIntListProperty _ => ScriptProperty.Type.ArrayOfInt,
                    ScriptFloatListProperty _ => ScriptProperty.Type.ArrayOfFloat,
                    ScriptBoolListProperty _ => ScriptProperty.Type.ArrayOfBool,
                    ScriptProperty _ => ScriptProperty.Type.None,
                    _ => throw new NotImplementedException(),
                };
                writer.Write((byte)type);
                writer.Write((byte)property.Flags);
                switch (property)
                {
                    case ScriptObjectProperty obj:
                        WriteObject(writer, obj, objFormat);
                        break;
                    case ScriptObjectListProperty objList:
                        var objsList = objList.Objects;
                        writer.Write(objsList.Count);
                        foreach (var subObj in objsList)
                        {
                            WriteObject(writer, subObj, objFormat);
                        }
                        break;
                    default:
                        property.WriteToBinary(writer);
                        break;
                }
            }
        }
    }

    public static void WriteObject(MutagenWriter writer, IScriptObjectPropertyGetter obj, ushort objFormat)
    {
        switch (objFormat)
        {
            case 2:
                writer.Write(obj.Unused);
                writer.Write(obj.Alias);
                FormKeyBinaryTranslation.Instance.Write(writer, obj.Object);
                break;
            case 1:
                FormKeyBinaryTranslation.Instance.Write(writer, obj.Object);
                writer.Write(obj.Alias);
                writer.Write(obj.Unused);
                break;
            default:
                throw new NotImplementedException();
        }
    }

    public static partial void WriteBinaryScriptsCustom(MutagenWriter writer, IAVirtualMachineAdapterGetter item)
    {
        WriteScripts(writer, item.ObjectFormat, item.Scripts);
    }
}

partial class AVirtualMachineAdapterBinaryOverlay
{
    public IReadOnlyList<IScriptEntryGetter> Scripts { get; private set; } = null!;

    partial void CustomCtor()
    {
        var frame = new MutagenFrame(new MutagenMemoryReadStream(_structData, _package.MetaData))
        {
            Position = 0x04
        };
        var ret = new ExtendedList<IScriptEntryGetter>();
        ret.AddRange(VirtualMachineAdapterBinaryCreateTranslation.ReadEntries(frame, this.ObjectFormat));
        this.Scripts = ret;
        this.ScriptsEndingPos = checked((int)frame.Position);
    }
}