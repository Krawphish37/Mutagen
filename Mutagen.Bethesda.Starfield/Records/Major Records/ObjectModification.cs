using Mutagen.Bethesda.Starfield.Internals;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Binary.Overlay;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Mutagen.Bethesda.Plugins.Exceptions;
using Noggog;
using System.Buffers.Binary;
using Mutagen.Bethesda.Plugins.Internals;

namespace Mutagen.Bethesda.Starfield;

partial class AObjectModification
{
    [Flags]
    public enum MajorFlag
    {
        LegendaryMod = 0x10,
        ModCollection = 0x80,
        // C55: xEdit bit 8 (101 OMOD in Starfield.esm)
        PropertyCollection = 0x100,
    }

    public enum NoneProperty
    {
    }

    internal const string NoneObjectModificationName = " NONE";

    public static AObjectModification CreateFromBinary(
        MutagenFrame frame,
        TypedParseParams translationParams)
    {
        var majorMeta = frame.GetMajorRecord();
        try
        {
            if (!majorMeta.TryFindSubrecord(RecordTypes.DATA, out var data))
            {
                // No DATA, deleted or not: read as unknown with no target, like the overlay
                var ret = UnknownObjectModification.CreateFromBinary(frame);
                ret.ObjectModificationTargetName = null;
                return ret;
            }

            var strLen = BinaryPrimitives.ReadInt32LittleEndian(data.Content.Slice(10));
            var dataName = StringBinaryTranslation.Instance.Parse(data.Content.Slice(14, strLen), frame.MetaData.Encodings.NonTranslated, parseWhole: true);
            switch (dataName)
            {
                case Weapon.ObjectModificationName:
                    return WeaponModification.CreateFromBinary(frame);
                case Armor.ObjectModificationName:
                    return ArmorModification.CreateFromBinary(frame);
                case Npc.ObjectModificationName:
                    return NpcModification.CreateFromBinary(frame);
                case Flora.ObjectModificationName:
                    return FloraModification.CreateFromBinary(frame);
                case Container.ObjectModificationName:
                    return ContainerModification.CreateFromBinary(frame);
                case SpaceshipModification.ObjectModificationName:
                    return SpaceshipModification.CreateFromBinary(frame);
                case AObjectModification.NoneObjectModificationName:
                    return ObjectModification.CreateFromBinary(frame);
                default:
                {
                    var unknown = UnknownObjectModification.CreateFromBinary(frame);
                    unknown.ObjectModificationTargetName = dataName;
                    return unknown;
                }
            }
        }
        catch (Exception e)
        {
            RecordException.EnrichAndThrow(
                e,
                FormKey.Factory(frame.MetaData.MasterReferences, majorMeta.FormID, reference: false),
                typeof(AObjectModification));
            throw;
        }
    }
}

partial class AObjectModification_Registration : IBinaryFactory<AObjectModification>
{
    AObjectModification IBinaryFactory<AObjectModification>.CreateFromBinary(MutagenFrame frame, TypedParseParams translationParams) => AObjectModification.CreateFromBinary(frame, translationParams);
}

partial class SpaceshipModification
{
    public const string ObjectModificationName = "Spaceship_InstanceData";

    // xEdit wbObjectModPropertiesEnum, the Spaceship entries
    public enum Property
    {
        // The game's name: vaPowerActorValues (was ActorValue) (C217)
        PowerActorValue = RecordTypeInts.SPAV,
        // The game's name: paDamageChanceActorValue (was SystemDamage) (C217)
        DamageChanceActorValue = RecordTypeInts.SDMG,
        Enchantment = RecordTypeInts.SENC,
        Inventory = RecordTypeInts.SINV,
        Keyword = RecordTypeInts.SKEY,
        LayeredMaterialSwap = RecordTypeInts.SMLS,
        ColorRemappingIndex = RecordTypeInts.SCRI,
        // A slot the game keeps with no value, by the game's name (spelled pwDEPECRATED there) (C216)
        Deprecated = RecordTypeInts.SMSW,
    }
}

partial class AObjectModificationBinaryCreateTranslation
{
    public static partial ParseResult FillBinaryDataParseCustom(
        MutagenFrame frame,
        IAObjectModificationInternal item,
        PreviousParse lastParsed)
    {
        frame.ReadSubrecordHeader(RecordTypes.DATA);
        // The two counts come first; the lists they count are read last
        var countsAt = ValuePositionRecorder.Here(frame);
        var includeCount = frame.ReadInt32();
        var propertyCount = frame.ReadInt32();
        var at = ValuePositionRecorder.Here(frame);
        item.Unused = frame.ReadUInt16();
        ValuePositionRecorder.Value(frame, nameof(item.Unused), at);
        var nameAt = ValuePositionRecorder.Here(frame);
        var dataName = StringBinaryTranslation.Instance.Parse(frame, StringBinaryType.PrependLengthWithNullIfContent, parseWhole: true);
        if (item is IUnknownObjectModificationInternal) ValuePositionRecorder.Value(frame, "ObjectModificationTargetName", nameAt);
        at = ValuePositionRecorder.Here(frame);
        item.MaxRank = frame.ReadUInt8();
        ValuePositionRecorder.Value(frame, nameof(item.MaxRank), at);
        at = ValuePositionRecorder.Here(frame);
        item.LevelTierScaledOffset = frame.ReadUInt8();
        ValuePositionRecorder.Value(frame, nameof(item.LevelTierScaledOffset), at);
        at = ValuePositionRecorder.Here(frame);
        item.AttachPoint.SetTo(FormLinkBinaryTranslation.Instance.Parse(reader: frame));
        ValuePositionRecorder.Value(frame, nameof(item.AttachPoint), at);
        if (ValuePositionRecorder.On) ValuePositionRecorder.List(frame, nameof(item.AttachParentSlots));
        at = ValuePositionRecorder.Here(frame);
        var slotCount = frame.ReadInt32();
        if (at >= 0) ValuePositionRecorder.Count(frame, at);
        item.AttachParentSlots.SetTo(
            Mutagen.Bethesda.Plugins.Binary.Translations.ListBinaryTranslation<IFormLinkGetter<IKeywordGetter>>.Instance.Parse(
                reader: frame,
                amount: slotCount,
                transl: FormLinkBinaryTranslation.Instance.Parse));
        if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
        if (ValuePositionRecorder.On) ValuePositionRecorder.List(frame, nameof(item.Items));
        at = ValuePositionRecorder.Here(frame);
        var itemCount = frame.ReadInt32();
        if (at >= 0) ValuePositionRecorder.Count(frame, at);
        item.Items.SetTo(
            Mutagen.Bethesda.Plugins.Binary.Translations.ListBinaryTranslation<ObjectModItem>.Instance.Parse(
                reader: frame,
                amount: itemCount,
                transl: ObjectModItem.TryCreateFromBinary));
        if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
        if (ValuePositionRecorder.On) ValuePositionRecorder.List(frame, nameof(item.Includes));
        if (countsAt >= 0) ValuePositionRecorder.CountAt(countsAt, 4);
        item.Includes.SetTo(
            Mutagen.Bethesda.Plugins.Binary.Translations.ListBinaryTranslation<ObjectModInclude>.Instance.Parse(
                reader: frame,
                amount: includeCount,
                transl: ObjectModInclude.TryCreateFromBinary));
        if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
        if (ValuePositionRecorder.On) ValuePositionRecorder.List(frame, "Properties");
        if (countsAt >= 0) ValuePositionRecorder.CountAt(countsAt + 4, 4);
        switch (item)
        {
            case IArmorModificationInternal armorMod:
                armorMod.Properties.SetTo(
                    ObjectTemplateBinaryCreateTranslation<Armor.Property>.ReadProperties(frame, propertyCount));
                break;
            case INpcModificationInternal npcMod:
                npcMod.Properties.SetTo(
                    ObjectTemplateBinaryCreateTranslation<Npc.Property>.ReadProperties(frame, propertyCount));
                break;
            case IWeaponModificationInternal weaponMod:
                weaponMod.Properties.SetTo(
                    ObjectTemplateBinaryCreateTranslation<Weapon.Property>.ReadProperties(frame, propertyCount));
                break;
            case IFloraModificationInternal floraMod:
                floraMod.Properties.SetTo(
                    ObjectTemplateBinaryCreateTranslation<Flora.Property>.ReadProperties(frame, propertyCount));
                break;
            case IContainerModificationInternal containerMod:
                containerMod.Properties.SetTo(
                    ObjectTemplateBinaryCreateTranslation<Container.Property>.ReadProperties(frame, propertyCount));
                break;
            case ISpaceshipModificationInternal spaceshipMod:
                spaceshipMod.Properties.SetTo(
                    ObjectTemplateBinaryCreateTranslation<SpaceshipModification.Property>.ReadProperties(frame, propertyCount));
                break;
            case IObjectModificationInternal objMod:
                objMod.Properties.SetTo(
                    ObjectTemplateBinaryCreateTranslation<AObjectModification.NoneProperty>.ReadProperties(frame, propertyCount));
                break;
            case IUnknownObjectModificationInternal unknown:
                unknown.Properties.SetTo(
                    ObjectTemplateBinaryCreateTranslation<AObjectModification.NoneProperty>.ReadProperties(frame, propertyCount));
                unknown.ObjectModificationTargetName = dataName;
                break;
            default:
                throw new NotImplementedException();
        }
        if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
        return (int)AObjectModification_FieldIndex.Model;
    }
}

partial class AObjectModificationBinaryWriteTranslation
{
    public static partial void WriteBinaryDataParseCustom(
        MutagenWriter writer,
        IAObjectModificationGetter item)
    {
        // A null target name means the record had no DATA, so write none back
        if (item is IUnknownObjectModificationGetter { ObjectModificationTargetName: null }) return;
        using var header = HeaderExport.Subrecord(writer, RecordTypes.DATA);
        var includes = item.Includes;
        PluginUtilityTranslation.BinaryMasterWriteDelegate<IBinaryItem> export;
        IReadOnlyList<IBinaryItem> properties;
        string? dataName;
        switch (item)
        {
            case IArmorModificationGetter armorMod:
                properties = armorMod.Properties;
                export = (subFrame, item, _) => 
                    ObjectTemplateBinaryWriteTranslation.WriteProperty<Armor.Property>(
                        writer,
                        (IAObjectModPropertyGetter<Armor.Property>)item);
                dataName = Armor.ObjectModificationName;
                break;
            case INpcModificationGetter npcMod:
                properties = npcMod.Properties;
                export = (subFrame, item, _) => 
                    ObjectTemplateBinaryWriteTranslation.WriteProperty<Npc.Property>(
                        writer,
                        (IAObjectModPropertyGetter<Npc.Property>)item);
                dataName = Npc.ObjectModificationName;
                break;
            case IWeaponModificationGetter weaponMod:
                properties = weaponMod.Properties;
                export = (subFrame, item, _) => 
                    ObjectTemplateBinaryWriteTranslation.WriteProperty<Weapon.Property>(
                        writer,
                        (IAObjectModPropertyGetter<Weapon.Property>)item);
                dataName = Weapon.ObjectModificationName;
                break;
            case IFloraModificationGetter floraModification:
                properties = floraModification.Properties;
                export = (subFrame, item, _) => 
                    ObjectTemplateBinaryWriteTranslation.WriteProperty<Flora.Property>(
                        writer,
                        (IAObjectModPropertyGetter<Flora.Property>)item);
                dataName = Flora.ObjectModificationName;
                break;
            case IContainerModificationGetter containerMod:
                properties = containerMod.Properties;
                export = (subFrame, item, _) =>
                    ObjectTemplateBinaryWriteTranslation.WriteProperty<Container.Property>(
                        writer,
                        (IAObjectModPropertyGetter<Container.Property>)item);
                dataName = Container.ObjectModificationName;
                break;
            case ISpaceshipModificationGetter spaceshipMod:
                properties = spaceshipMod.Properties;
                export = (subFrame, item, _) =>
                    ObjectTemplateBinaryWriteTranslation.WriteProperty<SpaceshipModification.Property>(
                        writer,
                        (IAObjectModPropertyGetter<SpaceshipModification.Property>)item);
                dataName = SpaceshipModification.ObjectModificationName;
                break;
            case IObjectModificationGetter objMod:
                properties = objMod.Properties;
                export = (subFrame, item, _) => 
                    ObjectTemplateBinaryWriteTranslation.WriteProperty<AObjectModification.NoneProperty>(
                        writer,
                        (IAObjectModPropertyGetter<AObjectModification.NoneProperty>)item);
                dataName = AObjectModification.NoneObjectModificationName;
                break;
            case IUnknownObjectModificationGetter objMod:
                properties = objMod.Properties;
                export = (subFrame, item, _) => 
                    ObjectTemplateBinaryWriteTranslation.WriteProperty<AObjectModification.NoneProperty>(
                        writer,
                        (IAObjectModPropertyGetter<AObjectModification.NoneProperty>)item);
                dataName = objMod.ObjectModificationTargetName;
                break;
            default:
                throw new NotImplementedException();
        }
        writer.Write(includes.Count);
        writer.Write(properties.Count);
        writer.Write(item.Unused);
        if (dataName == null)
        {
            throw new NotImplementedException();
        }
        StringBinaryTranslation.Instance.Write(writer, dataName, StringBinaryType.PrependLengthWithNullIfContent);
        writer.Write(item.MaxRank);
        writer.Write(item.LevelTierScaledOffset);
        FormLinkBinaryTranslation.Instance.Write(
            writer: writer,
            item: item.AttachPoint);
        Mutagen.Bethesda.Plugins.Binary.Translations.ListBinaryTranslation<IFormLinkGetter<IKeywordGetter>>.Instance.Write(
            writer: writer,
            items: item.AttachParentSlots,
            countLengthLength: 4,
            transl: (MutagenWriter subWriter, IFormLinkGetter<IKeywordGetter> subItem, TypedWriteParams conv) =>
            {
                FormLinkBinaryTranslation.Instance.Write(
                    writer: subWriter,
                    item: subItem);
            });
        Mutagen.Bethesda.Plugins.Binary.Translations.ListBinaryTranslation<IObjectModItemGetter>.Instance.Write(
            writer: writer,
            items: item.Items,
            countLengthLength: 4,
            transl: (MutagenWriter subWriter, IObjectModItemGetter subItem, TypedWriteParams conv) =>
            {
                subItem.WriteToBinary(subWriter);
            });
        Mutagen.Bethesda.Plugins.Binary.Translations.ListBinaryTranslation<IObjectModIncludeGetter>.Instance.Write(
            writer: writer,
            items: includes,
            transl: (MutagenWriter subWriter, IObjectModIncludeGetter subItem, TypedWriteParams conv) =>
            {
                subItem.WriteToBinary(subWriter);
            });
        Mutagen.Bethesda.Plugins.Binary.Translations.ListBinaryTranslation<IBinaryItem>.Instance.Write(
            writer: writer,
            items: properties,
            transl: export);
    }
}

partial class AObjectModificationBinaryOverlay
{
    private ReadOnlyMemorySlice<byte> _dataBytes;
    // False when the record has no DATA; the DATA fields then read as defaults
    private bool HasData => _dataBytes.Length > 0;

    private int StringLen => BinaryPrimitives.ReadInt32LittleEndian(_dataBytes.Slice(10));
    private int StringEnd => StringLen + 14;
    private int AttachSlotsStart => StringEnd + 6;
    private int AttachSlotsEnd => 4 + AttachSlotsStart + AttachParentSlots.Count * 4;
    public ushort Unused => HasData ? BinaryPrimitives.ReadUInt16LittleEndian(_dataBytes.Slice(0x8, 2)) : default;
    // The two bytes right after the target name (xEdit: Max Rank, Level Tier Scaled Offset).
    public byte MaxRank => HasData ? _dataBytes[StringEnd] : default;
    public byte LevelTierScaledOffset => HasData ? _dataBytes[StringEnd + 1] : default;
    public IFormLinkGetter<IKeywordGetter> AttachPoint => HasData
        ? FormLinkBinaryTranslation.Instance.OverlayFactory<IKeywordGetter>(_package, _dataBytes.Slice(StringEnd + 2, 0x4))
        : FormLink<IKeywordGetter>.Null;

    public IReadOnlyList<IFormLinkGetter<IKeywordGetter>> AttachParentSlots { get; private set; } = Array.Empty<IFormLinkGetter<IKeywordGetter>>();
    public IReadOnlyList<IObjectModItemGetter> Items { get; private set; } = [];

    public IReadOnlyList<IObjectModIncludeGetter> Includes { get; private set; } = [];

    public partial ParseResult DataParseCustomParse(
        OverlayStream stream,
        int offset,
        PreviousParse lastParsed)
    {
        _dataBytes = HeaderTranslation.ExtractSubrecordMemory(_recordData, stream.Position - offset, _package.MetaData.Constants);
        var includeCount = BinaryPrimitives.ReadUInt32LittleEndian(_dataBytes);
        var propertyCount = BinaryPrimitives.ReadUInt32LittleEndian(_dataBytes.Slice(4));
        var attachSlotsStart = StringEnd + 6;
        var attachParentSlotsCount = BinaryPrimitives.ReadUInt32LittleEndian(_dataBytes.Slice(attachSlotsStart));
        AttachParentSlots = BinaryOverlayList.FactoryByCount<IFormLinkGetter<IKeywordGetter>>(
            _dataBytes.Slice(4 + attachSlotsStart, checked((int)(attachParentSlotsCount * 4))),
            _package,
            itemLength: 4,
            count: attachParentSlotsCount,
            (s, p) => FormLinkBinaryTranslation.Instance.OverlayFactory<IKeywordGetter>(p, s));
        var itemCount = BinaryPrimitives.ReadUInt32LittleEndian(_dataBytes.Slice(AttachSlotsEnd));
        Items = BinaryOverlayList.FactoryByCount<IObjectModItemGetter>(
            _dataBytes.Slice(4 + AttachSlotsEnd, checked((int)(8 * itemCount))),
            _package,
            itemLength: 8,
            count: itemCount,
            (s, p) => ObjectModItemBinaryOverlay.ObjectModItemFactory(s, p));
        var includesStart = 4 + AttachSlotsEnd + Items.Count * 8;
        Includes = BinaryOverlayList.FactoryByCount<IObjectModIncludeGetter>(
            _dataBytes.Slice(includesStart, checked((int)(7 * includeCount))), 
            _package, 
            itemLength: 7,
            count: includeCount, 
            (s, p) => ObjectModIncludeBinaryOverlay.ObjectModIncludeFactory(s, p));
        var includesEndingPos = includesStart + Includes.Count * 7;
    
        switch (this)
        {
            case ArmorModificationBinaryOverlay armo:
                armo.Properties = ObjectTemplateBinaryCreateTranslation<Armor.Property>.OverlayProperties(
                    _dataBytes.Slice(includesEndingPos), _package, checked((int)propertyCount));
                break;
            case NpcModificationBinaryOverlay npc:
                npc.Properties = ObjectTemplateBinaryCreateTranslation<Npc.Property>.OverlayProperties(
                    _dataBytes.Slice(includesEndingPos), _package, checked((int)propertyCount));
                break;
            case WeaponModificationBinaryOverlay weap:
                weap.Properties = ObjectTemplateBinaryCreateTranslation<Weapon.Property>.OverlayProperties(
                    _dataBytes.Slice(includesEndingPos), _package, checked((int)propertyCount));
                break;
            case FloraModificationBinaryOverlay flora:
                flora.Properties = ObjectTemplateBinaryCreateTranslation<Flora.Property>.OverlayProperties(
                    _dataBytes.Slice(includesEndingPos), _package, checked((int)propertyCount));
                break;
            case ContainerModificationBinaryOverlay container:
                container.Properties = ObjectTemplateBinaryCreateTranslation<Container.Property>.OverlayProperties(
                    _dataBytes.Slice(includesEndingPos), _package, checked((int)propertyCount));
                break;
            case SpaceshipModificationBinaryOverlay spaceship:
                spaceship.Properties = ObjectTemplateBinaryCreateTranslation<SpaceshipModification.Property>.OverlayProperties(
                    _dataBytes.Slice(includesEndingPos), _package, checked((int)propertyCount));
                break;
            case ObjectModificationBinaryOverlay obj:
                obj.Properties = ObjectTemplateBinaryCreateTranslation<AObjectModification.NoneProperty>.OverlayProperties(
                    _dataBytes.Slice(includesEndingPos), _package, checked((int)propertyCount));
                break;
            case UnknownObjectModificationBinaryOverlay obj:
                obj.Properties = ObjectTemplateBinaryCreateTranslation<AObjectModification.NoneProperty>.OverlayProperties(
                    _dataBytes.Slice(includesEndingPos), _package, checked((int)propertyCount));
                break;
            default:
                throw new NotImplementedException();
        }
    
        return (int)AObjectModification_FieldIndex.Includes;
    }

    public static IAObjectModificationGetter AObjectModificationFactory(
        OverlayStream stream,
        BinaryOverlayFactoryPackage package,
        TypedParseParams translationParams)
    {
        var majorRec = stream.GetMajorRecord();
        if (!majorRec.TryFindSubrecord(RecordTypes.DATA, out var data))
        {
            var unknown = (UnknownObjectModificationBinaryOverlay)UnknownObjectModificationBinaryOverlay.UnknownObjectModificationFactory(stream, package);
            unknown.ObjectModificationTargetName = null;
            return unknown;
        }
        
        var strLen = BinaryPrimitives.ReadInt32LittleEndian(data.Content.Slice(10));
        var dataName = StringBinaryTranslation.Instance.Parse(data.Content.Slice(14, strLen), stream.MetaData.Encodings.NonTranslated, parseWhole: true);
        switch (dataName)
        {
            case Weapon.ObjectModificationName:
                return WeaponModificationBinaryOverlay.WeaponModificationFactory(stream, package);
            case Armor.ObjectModificationName:
                return ArmorModificationBinaryOverlay.ArmorModificationFactory(stream, package);
            case Npc.ObjectModificationName:
                return NpcModificationBinaryOverlay.NpcModificationFactory(stream, package);
            case Flora.ObjectModificationName:
                return FloraModificationBinaryOverlay.FloraModificationFactory(stream, package);
            case Container.ObjectModificationName:
                return ContainerModificationBinaryOverlay.ContainerModificationFactory(stream, package);
            case SpaceshipModification.ObjectModificationName:
                return SpaceshipModificationBinaryOverlay.SpaceshipModificationFactory(stream, package);
            case AObjectModification.NoneObjectModificationName:
                return ObjectModificationBinaryOverlay.ObjectModificationFactory(stream, package);
            default:
            {
                var unknown = (UnknownObjectModificationBinaryOverlay)UnknownObjectModificationBinaryOverlay.UnknownObjectModificationFactory(stream, package);
                unknown.ObjectModificationTargetName = dataName;
                return unknown;
            }
        }
    }
}

partial class AObjectModification_Registration : IBinaryOverlayFactory<IAObjectModificationGetter>
{
    IAObjectModificationGetter IBinaryOverlayFactory<IAObjectModificationGetter>.CreateBinaryOverlay(OverlayStream stream, BinaryOverlayFactoryPackage package, TypedParseParams translationParams) => AObjectModificationBinaryOverlay.AObjectModificationFactory(stream, package, translationParams);
}

partial class ArmorModificationBinaryOverlay
{
    public IReadOnlyList<IAObjectModPropertyGetter<Armor.Property>> Properties { get; internal set; } = Array.Empty<IAObjectModPropertyGetter<Armor.Property>>();
}

partial class WeaponModificationBinaryOverlay
{
    public IReadOnlyList<IAObjectModPropertyGetter<Weapon.Property>> Properties { get; internal set; } = Array.Empty<IAObjectModPropertyGetter<Weapon.Property>>();
}

partial class NpcModificationBinaryOverlay
{
    public IReadOnlyList<IAObjectModPropertyGetter<Npc.Property>> Properties { get; internal set; } = Array.Empty<IAObjectModPropertyGetter<Npc.Property>>();
}

partial class FloraModificationBinaryOverlay
{
    public IReadOnlyList<IAObjectModPropertyGetter<Flora.Property>> Properties { get; internal set; } = Array.Empty<IAObjectModPropertyGetter<Flora.Property>>();
}

partial class ContainerModificationBinaryOverlay
{
    public IReadOnlyList<IAObjectModPropertyGetter<Container.Property>> Properties { get; internal set; } = Array.Empty<IAObjectModPropertyGetter<Container.Property>>();
}

partial class SpaceshipModificationBinaryOverlay
{
    public IReadOnlyList<IAObjectModPropertyGetter<SpaceshipModification.Property>> Properties { get; internal set; } = Array.Empty<IAObjectModPropertyGetter<SpaceshipModification.Property>>();
}

partial class ObjectModificationBinaryOverlay
{
    public IReadOnlyList<IAObjectModPropertyGetter<AObjectModification.NoneProperty>> Properties { get; internal set; } = Array.Empty<IAObjectModPropertyGetter<AObjectModification.NoneProperty>>();
}

partial class UnknownObjectModificationBinaryOverlay
{
    public IReadOnlyList<IAObjectModPropertyGetter<AObjectModification.NoneProperty>> Properties { get; internal set; } = Array.Empty<IAObjectModPropertyGetter<AObjectModification.NoneProperty>>();
    
    public string? ObjectModificationTargetName { get; set; }
}