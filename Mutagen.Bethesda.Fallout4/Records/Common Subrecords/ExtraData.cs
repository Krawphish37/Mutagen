using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Mutagen.Bethesda.Plugins.Exceptions;
using Mutagen.Bethesda.Plugins.Utility;
using System.Buffers.Binary;
using System.Diagnostics;
using Mutagen.Bethesda.Plugins.Masters;

namespace Mutagen.Bethesda.Fallout4;

public partial class ExtraData
{
    public OwnerTarget Owner { get; set; } = new UntypedOwner();
    [DebuggerBrowsable(DebuggerBrowsableState.Never)]
    IOwnerTargetGetter IExtraDataGetter.Owner => Owner;
}

partial class ExtraDataBinaryCreateTranslation
{
    public static OwnerTarget GetBinaryOwner(ReadOnlySpan<byte> span, RecordTypeInfoCacheReader? cache, IReadOnlySeparatedMasterPackage masters)
    {
        FormID form = new FormID(BinaryPrimitives.ReadUInt32LittleEndian(span));
        FormKey formKey = FormKey.Factory(masters, form, reference: true);
        try
        {
            if (cache?.IsOfRecordType<INpcGetter>(formKey) ?? false)
            {
                return new NpcOwner()
                {
                    Npc = new FormLink<INpcGetter>(FormKeyBinaryTranslation.Instance.Parse(span, masters)),
                    Global = new FormLink<IGlobalGetter>(FormKeyBinaryTranslation.Instance.Parse(span.Slice(4), masters))
                };
            }
            else if (cache?.IsOfRecordType<IFactionGetter>(formKey) ?? false)
            {
                return new FactionOwner()
                {
                    Faction = new FormLink<IFactionGetter>(FormKeyBinaryTranslation.Instance.Parse(span, masters)),
                    RequiredRank = BinaryPrimitives.ReadInt32LittleEndian(span.Slice(4))
                };
            }
        }
        catch (Exception ex)
            when (ex is LinkCacheMissingException or MissingRecordException)
        {
            // The owner is in another plugin, and there is none to ask, or the ones given don't hold it
        }

        // The owner's kind isn't known: its record isn't in this file, or there is no look-up (an overlay made from a
        // stream). FFFFFFFF in the second place is no FormID (no plugin has a master FF): it is a faction's required
        // rank -1, "any rank". Read as a link it became FFFFFF of the plugin itself, and was written back as another
        // value (F4NVServiceRifleRedux.esp NPC_ 007EE1, owner ChildrenOfAtomFaction 02FB84:Fallout4.esm; the same as
        // Fallout 3's).
        if (BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(4)) == uint.MaxValue)
        {
            return new FactionOwner()
            {
                Faction = new FormLink<IFactionGetter>(FormKeyBinaryTranslation.Instance.Parse(span, masters)),
                RequiredRank = -1
            };
        }

        return new UntypedOwner()
        {
            OwnerData = new FormLink<IFallout4MajorRecordGetter>(FormKeyBinaryTranslation.Instance.Parse(span, masters)),
            VariableData = new FormLink<IFallout4MajorRecordGetter>(FormKeyBinaryTranslation.Instance.Parse(span.Slice(4), masters))
        };
    }

    public static partial void FillBinaryOwnerCustom(MutagenFrame frame, IExtraData item)
    {
        var at = ValuePositionRecorder.Here(frame);
        item.Owner = GetBinaryOwner(frame.ReadSpan(8), frame.MetaData.RecordInfoCache, frame.MetaData.MasterReferences);
        if (at >= 0)
        {
            switch (item.Owner)
            {
                case NpcOwner:
                    ValuePositionRecorder.At("Owner.Npc", at, 4);
                    ValuePositionRecorder.At("Owner.Global", at + 4, 4);
                    break;
                case FactionOwner:
                    ValuePositionRecorder.At("Owner.Faction", at, 4);
                    ValuePositionRecorder.At("Owner.RequiredRank", at + 4, 4);
                    break;
                case UntypedOwner:
                    ValuePositionRecorder.At("Owner.OwnerData", at, 4);
                    ValuePositionRecorder.At("Owner.VariableData", at + 4, 4);
                    break;
            }
        }
    }
}

partial class ExtraDataBinaryWriteTranslation
{
    public static partial void WriteBinaryOwnerCustom(MutagenWriter writer, IExtraDataGetter item)
    {
        switch (item.Owner)
        {
            case UntypedOwner untypedOwner:
                FormKeyBinaryTranslation.Instance.Write(writer, untypedOwner.OwnerData);
                FormKeyBinaryTranslation.Instance.Write(writer, untypedOwner.VariableData);
                break;
            case NpcOwner npcOwner:
                FormKeyBinaryTranslation.Instance.Write(writer, npcOwner.Npc);
                FormKeyBinaryTranslation.Instance.Write(writer, npcOwner.Global);
                break;
            case FactionOwner factionOwner:
                FormKeyBinaryTranslation.Instance.Write(writer, factionOwner.Faction);
                writer.Write(factionOwner.RequiredRank);
                break;
            default:
                throw new NotImplementedException();
        }
    }
}

partial class ExtraDataBinaryOverlay
{
    #region Owner
    public partial IOwnerTargetGetter GetOwnerCustom(int location);
    public IOwnerTargetGetter Owner => GetOwnerCustom(location: 0x0);
    #endregion
    
    public partial IOwnerTargetGetter GetOwnerCustom(int location) => ExtraDataBinaryCreateTranslation.GetBinaryOwner(_structData.Slice(location), _package.MetaData.RecordInfoCache, _package.MetaData.MasterReferences);
}