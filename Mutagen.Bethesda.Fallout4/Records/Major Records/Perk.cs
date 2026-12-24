using System;
using Mutagen.Bethesda.Fallout4.Internals;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Binary.Headers;
using Mutagen.Bethesda.Plugins.Binary.Overlay;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Mutagen.Bethesda.Plugins.Exceptions;
using Mutagen.Bethesda.Strings;
using Mutagen.Bethesda.Translations.Binary;
using Noggog;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Mutagen.Bethesda.Plugins.Internals;

namespace Mutagen.Bethesda.Fallout4;

partial class Perk
{
    [Flags]
    public enum MajorFlag
    {
        NonPlayable = 0x4
    }

    public enum EffectType
    {
        Quest,
        Ability,
        EntryPoint,
    }
}

partial class PerkBinaryCreateTranslation
{
    public record Payload
    {
        public SubrecordFrame? DATA { get; set; }
        public SubrecordFrame? EPF2 { get; set; }
        public SubrecordFrame? EPF3 { get; set; }
        public SubrecordFrame? EPFD { get; set; }
        public SubrecordFrame? EPFT { get; set; }
        public SubrecordFrame? EPFB { get; set; }
        public List<PerkCondition>? Conditions { get; set; }
        internal long DataAt { get; set; } = -1;
        internal long Epf2At { get; set; } = -1;
        internal long Epf3At { get; set; } = -1;
        internal long EpfdAt { get; set; } = -1;
        internal long EpfbAt { get; set; } = -1;
    }

    private static Payload ReadPayload<TStream>(TStream stream)
        where TStream : IMutagenReadStream
    {
        var ret = new Payload();
        while (stream.TryReadSubrecord(out var subFrame))
        {
            var contentAt = ValuePositionRecorder.Here(stream);
            if (contentAt >= 0) contentAt -= subFrame.ContentLength;
            switch (subFrame.RecordTypeInt)
            {
                case RecordTypeInts.DATA:
                    ret.DATA = subFrame;
                    ret.DataAt = contentAt;
                    break;
                case RecordTypeInts.EPF2:
                    ret.EPF2 = subFrame;
                    ret.Epf2At = contentAt;
                    break;
                case RecordTypeInts.EPF3:
                    ret.EPF3 = subFrame;
                    ret.Epf3At = contentAt;
                    break;
                case RecordTypeInts.EPFD:
                    ret.EPFD = subFrame;
                    ret.EpfdAt = contentAt;
                    break;
                case RecordTypeInts.EPFT:
                    ret.EPFT = subFrame;
                    break;
                case RecordTypeInts.EPFB:
                    ret.EPFB = subFrame;
                    ret.EpfbAt = contentAt;
                    break;
                case RecordTypeInts.PRKC:
                case RecordTypeInts.CTDA:
                    stream.Position -= subFrame.TotalLength;
                    if (ValuePositionRecorder.On) ValuePositionRecorder.List(stream, nameof(APerkEffect.Conditions));
                    ret.Conditions = ListBinaryTranslation<PerkCondition>.Instance.Parse(
                        reader: new MutagenFrame(stream),
                        transl: (MutagenFrame r, [MaybeNullWhen(false)] out PerkCondition listSubItem) =>
                        {
                            return LoquiBinaryTranslation<PerkCondition>.Instance.Parse(
                                frame: r,
                                item: out listSubItem!);
                        });
                    if (ValuePositionRecorder.On) ValuePositionRecorder.End(stream);
                    break;
                default:
                    stream.Position -= subFrame.TotalLength;
                    return ret;
            }
        }

        return ret;
    }
    
    public static APerkEffect ParseEffect<TStream>(TStream stream, SubrecordFrame prkeFrame)
        where TStream : IMutagenReadStream
    {
        var type = (Perk.EffectType)prkeFrame.Content[0];
        var rank = prkeFrame.Content[1];
        var priority = prkeFrame.Content[2];
        var prkeAt = ValuePositionRecorder.Here(stream);
        if (prkeAt >= 0) prkeAt -= prkeFrame.ContentLength;
        
        var payload = ReadPayload(stream);

        APerkEffect effect;
        if (payload.DATA != null)
        {
            switch (type)
            {
                case Perk.EffectType.Quest:
                    effect = new PerkQuestEffect()
                    {
                        Quest = FormLinkBinaryTranslation.Instance.Factory<IQuestGetter>(stream.MetaData, payload.DATA.Value.Content),
                        Stage = BinaryPrimitives.ReadUInt16LittleEndian(payload.DATA.Value.Content.Slice(4)),
                    };
                    effect.Conditions.SetTo(
                        Plugins.Binary.Translations.ListBinaryTranslation<PerkCondition>.Instance.Parse(
                            reader: new MutagenFrame(stream),
                            transl: (MutagenFrame r, [MaybeNullWhen(false)] out PerkCondition listSubItem) =>
                            {
                                return LoquiBinaryTranslation<PerkCondition>.Instance.Parse(
                                    frame: r,
                                    item: out listSubItem!);
                            }));
                    break;
                case Perk.EffectType.Ability:
                    effect = new PerkAbilityEffect()
                    {
                        Ability = FormLinkBinaryTranslation.Instance.Factory<ISpellGetter>(stream.MetaData, payload.DATA.Value.Content),
                    };
                    effect.Conditions.SetTo(
                        Plugins.Binary.Translations.ListBinaryTranslation<PerkCondition>.Instance.Parse(
                            reader: new MutagenFrame(stream),
                            transl: (MutagenFrame r, [MaybeNullWhen(false)] out PerkCondition listSubItem) =>
                            {
                                return LoquiBinaryTranslation<PerkCondition>.Instance.Parse(
                                    frame: r,
                                    item: out listSubItem!);
                            }));
                    break;
                case Perk.EffectType.EntryPoint:
                    var entryPt = (APerkEntryPointEffect.EntryType)payload.DATA.Value.Content[0];
                    var func = (APerkEntryPointEffect.FunctionType)payload.DATA.Value.Content[1];
                    var tabCount = payload.DATA.Value.Content[2];
                    APerkEntryPointEffect entryPointEffect;
                    switch (func)
                    {
                        case APerkEntryPointEffect.FunctionType.SetValue:
                        case APerkEntryPointEffect.FunctionType.AddValue:
                        case APerkEntryPointEffect.FunctionType.MultiplyValue:
                            if (payload.EPFT == null && payload.EPFD == null)
                            {
                                entryPointEffect = new PerkEntryPointModifyValue()
                                {
                                    Value = null,
                                    Modification = func switch
                                    {
                                        APerkEntryPointEffect.FunctionType.SetValue => PerkEntryPointModifyValue.ModificationType.Set,
                                        APerkEntryPointEffect.FunctionType.MultiplyValue => PerkEntryPointModifyValue.ModificationType.Multiply,
                                        APerkEntryPointEffect.FunctionType.AddValue => PerkEntryPointModifyValue.ModificationType.Add,
                                        _ => throw new MalformedDataException(),
                                    }
                                };
                            }
                            else
                            {
                                if (!payload.EPFT.HasValue) throw new MalformedDataException($"{nameof(PerkEntryPointModifyValue)} did not have expected EPFT record");
                                var epftType = (APerkEntryPointEffect.ParameterType)payload.EPFT.Value.Content[0];
                                // Two values that aren't set are written as an EPFT alone: a new Modify Values, as it comes
                                if (!payload.EPFD.HasValue
                                    && epftType != APerkEntryPointEffect.ParameterType.FloatFloat)
                                {
                                    throw new MalformedDataException($"{nameof(PerkEntryPointModifyValue)} did not have expected EPFD record");
                                }
                                if (epftType != APerkEntryPointEffect.ParameterType.Float
                                    && epftType != APerkEntryPointEffect.ParameterType.FloatFloat)
                                {
                                    throw new MalformedDataException($"{nameof(PerkEntryPointModifyValue)} did not have expected parameter type flag: {(APerkEntryPointEffect.ParameterType)payload.EPFT.Value.Content[0]}");
                                }

                                if (epftType == APerkEntryPointEffect.ParameterType.Float)
                                {
                                    entryPointEffect = new PerkEntryPointModifyValue()
                                    {
                                        Value = payload.EPFD!.Value.Content.Float(),
                                        Modification = func switch
                                        {
                                            APerkEntryPointEffect.FunctionType.SetValue => PerkEntryPointModifyValue.ModificationType.Set,
                                            APerkEntryPointEffect.FunctionType.MultiplyValue => PerkEntryPointModifyValue.ModificationType.Multiply,
                                            APerkEntryPointEffect.FunctionType.AddValue => PerkEntryPointModifyValue.ModificationType.Add,
                                            _ => throw new MalformedDataException(),
                                        }
                                    };
                                }
                                else
                                {
                                    entryPointEffect = new PerkEntryPointModifyValues()
                                    {
                                        Value = payload.EPFD?.Content.Float(),
                                        Value2 = payload.EPFD?.Content.Slice(4).Float(),
                                        Modification = func switch
                                        {
                                            APerkEntryPointEffect.FunctionType.SetValue => PerkEntryPointModifyValue.ModificationType.Set,
                                            APerkEntryPointEffect.FunctionType.MultiplyValue => PerkEntryPointModifyValue.ModificationType.Multiply,
                                            APerkEntryPointEffect.FunctionType.AddValue => PerkEntryPointModifyValue.ModificationType.Add,
                                            _ => throw new MalformedDataException(),
                                        }
                                    };
                                }
                            }
                            break;
                        case APerkEntryPointEffect.FunctionType.AddRangeToValue:
                            if (!payload.EPFT.HasValue) throw new MalformedDataException($"{nameof(PerkEntryPointAddRangeToValue)} did not have expected EPFT record");
                            if (!payload.EPFD.HasValue) throw new MalformedDataException($"{nameof(PerkEntryPointAddRangeToValue)} did not have expected EPFD record");
                            if (payload.EPFT.Value.Content[0] != (byte)APerkEntryPointEffect.ParameterType.FloatFloat)
                            {
                                throw new MalformedDataException($"{nameof(PerkEntryPointAddRangeToValue)} did not have expected parameter type flag: {(APerkEntryPointEffect.ParameterType)payload.EPFT.Value.Content[0]}");
                            }
                            entryPointEffect = new PerkEntryPointAddRangeToValue()
                            {
                                From = payload.EPFD.Value.Content.Float(),
                                To = payload.EPFD.Value.Content.Slice(4).Float(),
                            };
                            break;
                        case APerkEntryPointEffect.FunctionType.SetToActorValueMult:
                        case APerkEntryPointEffect.FunctionType.MultiplyActorValueMult:
                        case APerkEntryPointEffect.FunctionType.MultiplyOnePlusActorValueMult:
                        case APerkEntryPointEffect.FunctionType.AddActorValueMult:
                            if (!payload.EPFT.HasValue) throw new MalformedDataException($"{nameof(PerkEntryPointModifyActorValue)} did not have expected EPFT record");
                            if (!payload.EPFD.HasValue) throw new MalformedDataException($"{nameof(PerkEntryPointModifyActorValue)} did not have expected EPFD record");
                            if (payload.EPFT.Value.Content[0] != (byte)APerkEntryPointEffect.ParameterType.ActorValue)
                            {
                                throw new MalformedDataException($"{nameof(PerkEntryPointModifyActorValue)} did not have expected parameter type flag: {(APerkEntryPointEffect.ParameterType)payload.EPFT.Value.Content[0]}");
                            }
                            entryPointEffect = new PerkEntryPointModifyActorValue()
                            {
                                ActorValue = FormLinkBinaryTranslation.Instance.Factory<IActorValueInformationGetter>(stream.MetaData, payload.EPFD.Value.Content),
                                Value = payload.EPFD.Value.Content.Slice(4).Float(),
                                Modification = func switch
                                {
                                    APerkEntryPointEffect.FunctionType.SetToActorValueMult => PerkEntryPointModifyActorValue.ModificationType.SetToAVMult,
                                    APerkEntryPointEffect.FunctionType.AddActorValueMult => PerkEntryPointModifyActorValue.ModificationType.AddAVMult,
                                    APerkEntryPointEffect.FunctionType.MultiplyActorValueMult => PerkEntryPointModifyActorValue.ModificationType.MultiplyAVMult,
                                    APerkEntryPointEffect.FunctionType.MultiplyOnePlusActorValueMult => PerkEntryPointModifyActorValue.ModificationType.MultiplyOnePlusAVMult,
                                    _ => throw new MalformedDataException(),
                                }
                            };
                            break;
                        case APerkEntryPointEffect.FunctionType.AbsoluteValue:
                        case APerkEntryPointEffect.FunctionType.NegativeAbsoluteValue:
                            if (payload.EPFT.HasValue && payload.EPFT.Value.Content[0] != (byte)APerkEntryPointEffect.ParameterType.None)
                            {
                                throw new MalformedDataException($"{nameof(PerkEntryPointAbsoluteValue)} did not have expected parameter type flag: {(APerkEntryPointEffect.ParameterType)payload.EPFT.Value.Content[0]}");
                            }
                            entryPointEffect = new PerkEntryPointAbsoluteValue()
                            {
                                Negative = func == APerkEntryPointEffect.FunctionType.NegativeAbsoluteValue
                            };
                            break;
                        case APerkEntryPointEffect.FunctionType.AddLeveledList:
                            if (!payload.EPFT.HasValue) throw new MalformedDataException($"{nameof(PerkEntryPointAddLeveledItem)} did not have expected EPFT record");
                            if (payload.EPFT.Value.Content[0] != (byte)APerkEntryPointEffect.ParameterType.LeveledItem)
                            {
                                throw new MalformedDataException($"{nameof(PerkEntryPointAddLeveledItem)} did not have expected parameter type flag: {(APerkEntryPointEffect.ParameterType)payload.EPFT.Value.Content[0]}");
                            }
                            entryPointEffect = new PerkEntryPointAddLeveledItem()
                            {
                                Item = FormLinkBinaryTranslation.Instance.Factory<ILeveledItemGetter>(stream.MetaData, payload.EPFD?.Content)
                            };
                            break;
                        case APerkEntryPointEffect.FunctionType.AddActivateChoice:
                            if (!payload.EPFT.HasValue) throw new MalformedDataException($"{nameof(PerkEntryPointAddActivateChoice)} did not have expected EPFT record");
                            if (payload.EPFT.Value.Content[0] != (byte)APerkEntryPointEffect.ParameterType.SpellWithStrings)
                            {
                                throw new MalformedDataException($"{nameof(PerkEntryPointAddActivateChoice)} did not have expected parameter type flag: {(APerkEntryPointEffect.ParameterType)payload.EPFT.Value.Content[0]}");
                            }
                            entryPointEffect = new PerkEntryPointAddActivateChoice()
                            {
                                // ButtonLabel (EPF2) and Flags (EPF3) are read below for every effect
                                Spell = FormLinkBinaryTranslation.Instance.FactoryNullable<ISpellGetter>(stream.MetaData, payload.EPFD?.Content),
                            };
                            break;
                        case APerkEntryPointEffect.FunctionType.SelectSpell:
                            if (!payload.EPFT.HasValue) throw new MalformedDataException($"{nameof(PerkEntryPointSelectSpell)} did not have expected EPFT record");
                            if (payload.EPFT.Value.Content[0] != (byte)APerkEntryPointEffect.ParameterType.Spell)
                            {
                                throw new MalformedDataException($"{nameof(PerkEntryPointSelectSpell)} did not have expected parameter type flag: {(APerkEntryPointEffect.ParameterType)payload.EPFT.Value.Content[0]}");
                            }
                            entryPointEffect = new PerkEntryPointSelectSpell()
                            {
                                Spell = FormLinkBinaryTranslation.Instance.Factory<ISpellGetter>(stream.MetaData, payload.EPFD?.Content),
                            };
                            break;
                        case APerkEntryPointEffect.FunctionType.SelectText:
                            if (!payload.EPFT.HasValue) throw new MalformedDataException($"{nameof(PerkEntryPointSelectText)} did not have expected EPFT record");
                            if (payload.EPFT.Value.Content[0] != (byte)APerkEntryPointEffect.ParameterType.String)
                            {
                                throw new MalformedDataException($"{nameof(PerkEntryPointSelectText)} did not have expected parameter type flag: {(APerkEntryPointEffect.ParameterType)payload.EPFT.Value.Content[0]}");
                            }
                            entryPointEffect = new PerkEntryPointSelectText()
                            {
                                Text = payload.EPFD.HasValue ? BinaryStringUtility.ProcessWholeToZString(payload.EPFD.Value.Content, stream.MetaData.Encodings.NonTranslated) : string.Empty
                            };
                            break;
                        case APerkEntryPointEffect.FunctionType.SetText:
                            if (!payload.EPFT.HasValue) throw new MalformedDataException($"{nameof(PerkEntryPointSetText)} did not have expected EPFT record");
                            if (payload.EPFT.Value.Content[0] != (byte)APerkEntryPointEffect.ParameterType.LString)
                            {
                                throw new MalformedDataException($"{nameof(PerkEntryPointSetText)} did not have expected parameter type flag: {(APerkEntryPointEffect.ParameterType)payload.EPFT.Value.Content[0]}");
                            }
                            entryPointEffect = new PerkEntryPointSetText()
                            {
                                Text = payload.EPFD.HasValue ? StringBinaryTranslation.Instance.Parse(payload.EPFD.Value.Content, StringsSource.Normal, stream.MetaData, eager: true) : (TranslatedString)string.Empty,
                            };
                            break;
                        default:
                            throw new NotImplementedException();
                    }
                    entryPointEffect.EntryPoint = entryPt;
                    entryPointEffect.PerkConditionTabCount = tabCount;
                    effect = entryPointEffect;
                    break;
                default:
                    throw new NotImplementedException();
            }
        }
        else
        {
            effect = type switch
            {
                Perk.EffectType.Quest => new PerkQuestEffect(),
                Perk.EffectType.Ability => new PerkAbilityEffect(),
                _ => throw new MalformedDataException($"Expected DATA subrecord that did not exist."),
            };
        }
        effect.Rank = rank;
        effect.Priority = priority;
        if (payload.Conditions != null)
        {
            effect.Conditions.SetTo(payload.Conditions);
        }
        if (payload.EPF2 != null)
        {
            effect.ButtonLabel = StringBinaryTranslation.Instance.Parse(payload.EPF2.Value.Content, StringsSource.Normal, stream.MetaData, eager: true);
        }
        if (payload.EPF3 != null)
        {
            effect.Flags = (APerkEffect.Flag)payload.EPF3.Value.AsUInt16();
        }
        if (payload.EPFB != null)
        {
            effect.PerkEntryID = payload.EPFB.Value.AsUInt16();
        }
        
        if (stream.TryReadSubrecord(RecordTypes.EPFT, out var epftFrame)
            && epftFrame.ContentLength != 1
            && epftFrame.Content[0] != (byte)APerkEntryPointEffect.ParameterType.None)
        {
            throw new MalformedDataException($"Encountered an unexpected epft frame.");
        }
        stream.TryReadSubrecord(RecordTypes.PRKF, out var _);
        if (prkeAt >= 0) NoteEffect(effect, prkeAt, payload);
        return effect;
    }

    private static void NoteEffect(APerkEffect effect, long prkeAt, Payload payload)
    {
        ValuePositionRecorder.At(nameof(effect.Rank), prkeAt + 1, 1);
        ValuePositionRecorder.At(nameof(effect.Priority), prkeAt + 2, 1);
        var data = payload.DataAt;
        var epfd = payload.EpfdAt;
        var epfdLength = payload.EPFD?.ContentLength ?? 0;
        if (payload.EPF2 is { } epf2) ValuePositionRecorder.At(nameof(effect.ButtonLabel), payload.Epf2At, epf2.ContentLength);
        if (payload.EPF3 is { } epf3) ValuePositionRecorder.At(nameof(effect.Flags), payload.Epf3At, epf3.ContentLength);
        if (payload.EPFB is { } epfb) ValuePositionRecorder.At(nameof(effect.PerkEntryID), payload.EpfbAt, epfb.ContentLength);
        if (data < 0) return;
        switch (effect)
        {
            case PerkQuestEffect quest:
                ValuePositionRecorder.At(nameof(quest.Quest), data, 4);
                ValuePositionRecorder.At(nameof(quest.Stage), data + 4, 2);
                break;
            case PerkAbilityEffect ability:
                ValuePositionRecorder.At(nameof(ability.Ability), data, 4);
                break;
            case APerkEntryPointEffect entryPoint:
                ValuePositionRecorder.At(nameof(entryPoint.EntryPoint), data, 1);
                ValuePositionRecorder.At(nameof(entryPoint.PerkConditionTabCount), data + 2, 1);
                switch (entryPoint)
                {
                    case PerkEntryPointModifyValue value:
                        ValuePositionRecorder.At(nameof(value.Modification), data + 1, 1, converted: true);
                        if (epfdLength >= 4) ValuePositionRecorder.At(nameof(value.Value), epfd, 4);
                        break;
                    case PerkEntryPointModifyValues values:
                        ValuePositionRecorder.At(nameof(values.Modification), data + 1, 1, converted: true);
                        if (epfdLength < 8) break;
                        ValuePositionRecorder.At(nameof(values.Value), epfd, 4);
                        ValuePositionRecorder.At(nameof(values.Value2), epfd + 4, 4);
                        break;
                    case PerkEntryPointAddRangeToValue range when epfdLength >= 8:
                        ValuePositionRecorder.At(nameof(range.From), epfd, 4);
                        ValuePositionRecorder.At(nameof(range.To), epfd + 4, 4);
                        break;
                    case PerkEntryPointModifyActorValue av:
                        ValuePositionRecorder.At(nameof(av.Modification), data + 1, 1, converted: true);
                        if (epfdLength < 8) break;
                        ValuePositionRecorder.At(nameof(av.ActorValue), epfd, 4);
                        ValuePositionRecorder.At(nameof(av.Value), epfd + 4, 4);
                        break;
                    case PerkEntryPointAbsoluteValue absolute:
                        ValuePositionRecorder.At(nameof(absolute.Negative), data + 1, 1, converted: true);
                        break;
                    case PerkEntryPointAddLeveledItem leveled when epfdLength >= 4:
                        ValuePositionRecorder.At(nameof(leveled.Item), epfd, 4);
                        break;
                    case PerkEntryPointAddActivateChoice choice when epfdLength >= 4:
                        ValuePositionRecorder.At(nameof(choice.Spell), epfd, 4);
                        break;
                    case PerkEntryPointSelectSpell spell when epfdLength >= 4:
                        ValuePositionRecorder.At(nameof(spell.Spell), epfd, 4);
                        break;
                    case PerkEntryPointSelectText selectText when epfdLength > 0:
                        ValuePositionRecorder.At(nameof(selectText.Text), epfd, epfdLength);
                        break;
                    case PerkEntryPointSetText setText when epfdLength > 0:
                        ValuePositionRecorder.At(nameof(setText.Text), epfd, epfdLength);
                        break;
                }
                break;
        }
    }
    
    public static IEnumerable<APerkEffect> ParseEffects(IMutagenReadStream stream)
    {
        int index = 0;
        while (stream.TryReadSubrecord(RecordTypes.PRKE, out var prkeFrame))
        {
            if (ValuePositionRecorder.On) ValuePositionRecorder.ItemFrom(ValuePositionRecorder.Pos(stream) - prkeFrame.TotalLength, index++);
            var effect = ParseEffect(stream, prkeFrame);
            if (ValuePositionRecorder.On) ValuePositionRecorder.End(stream);
            yield return effect;
        }
    }

    public static partial void FillBinaryEffectsCustom(MutagenFrame frame, IPerkInternal item, PreviousParse lastParsed)
    {
        if (ValuePositionRecorder.On) ValuePositionRecorder.List(frame, nameof(item.Effects));
        item.Effects.SetTo(ParseEffects(frame.Reader));
        if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
    }
}

partial class PerkBinaryWriteTranslation
{
    public static partial void WriteBinaryEffectsCustom(MutagenWriter writer, IPerkGetter item)
    {
        foreach (var effect in item.Effects)
        {
            using (HeaderExport.Subrecord(writer, RecordTypes.PRKE))
            {
                writer.Write((byte)(effect switch
                {
                    PerkQuestEffect quest => Perk.EffectType.Quest,
                    PerkAbilityEffect ab => Perk.EffectType.Ability,
                    APerkEntryPointEffect ep => Perk.EffectType.EntryPoint,
                    _ => throw new NotImplementedException()
                }));
                writer.Write(effect.Rank);
                writer.Write(effect.Priority);
            }
            using (HeaderExport.Subrecord(writer, RecordTypes.DATA))
            {
                switch (effect)
                {
                    case PerkQuestEffect quest:
                        FormKeyBinaryTranslation.Instance.Write(writer, quest.Quest);
                        writer.Write(quest.Stage);
                        break;
                    case PerkAbilityEffect ability:
                        FormKeyBinaryTranslation.Instance.Write(writer, ability.Ability);
                        break;
                    case APerkEntryPointEffect entryPt:
                        writer.Write((byte)entryPt.EntryPoint);
                        writer.Write((byte)(entryPt switch
                        {
                            PerkEntryPointModifyValue modVal => modVal.Modification switch
                            {
                                PerkEntryPointModifyValue.ModificationType.Add => APerkEntryPointEffect.FunctionType.AddValue,
                                PerkEntryPointModifyValue.ModificationType.Set => APerkEntryPointEffect.FunctionType.SetValue,
                                PerkEntryPointModifyValue.ModificationType.Multiply => APerkEntryPointEffect.FunctionType.MultiplyValue,
                                _ => throw new NotImplementedException()
                            },
                            PerkEntryPointModifyValues modVals => modVals.Modification switch
                            {
                                PerkEntryPointModifyValue.ModificationType.Add => APerkEntryPointEffect.FunctionType.AddValue,
                                PerkEntryPointModifyValue.ModificationType.Set => APerkEntryPointEffect.FunctionType.SetValue,
                                PerkEntryPointModifyValue.ModificationType.Multiply => APerkEntryPointEffect.FunctionType.MultiplyValue,
                                _ => throw new NotImplementedException()
                            },
                            PerkEntryPointAddRangeToValue addRange => APerkEntryPointEffect.FunctionType.AddRangeToValue,
                            PerkEntryPointModifyActorValue modActorVal => modActorVal.Modification switch
                            {
                                PerkEntryPointModifyActorValue.ModificationType.AddAVMult => APerkEntryPointEffect.FunctionType.AddActorValueMult,
                                PerkEntryPointModifyActorValue.ModificationType.MultiplyAVMult => APerkEntryPointEffect.FunctionType.MultiplyActorValueMult,
                                PerkEntryPointModifyActorValue.ModificationType.MultiplyOnePlusAVMult => APerkEntryPointEffect.FunctionType.MultiplyOnePlusActorValueMult,
                                PerkEntryPointModifyActorValue.ModificationType.SetToAVMult => APerkEntryPointEffect.FunctionType.SetToActorValueMult,
                                _ => throw new NotImplementedException()
                            },
                            PerkEntryPointAbsoluteValue absVal => absVal.Negative ? APerkEntryPointEffect.FunctionType.NegativeAbsoluteValue : APerkEntryPointEffect.FunctionType.AbsoluteValue,
                            PerkEntryPointAddLeveledItem levItem => APerkEntryPointEffect.FunctionType.AddLeveledList,
                            PerkEntryPointAddActivateChoice activeChoice => APerkEntryPointEffect.FunctionType.AddActivateChoice,
                            PerkEntryPointSelectSpell spell => APerkEntryPointEffect.FunctionType.SelectSpell,
                            PerkEntryPointSelectText text => APerkEntryPointEffect.FunctionType.SelectText,
                            PerkEntryPointSetText ltext => APerkEntryPointEffect.FunctionType.SetText,
                            _ => throw new NotImplementedException()
                        }));
                        // 0 is taken for one that nobody set: none of the 2,053 installed effects of Fallout 4 has it
                        writer.Write(entryPt.PerkConditionTabCount != 0 ? entryPt.PerkConditionTabCount : APerkEntryPointEffect.TabCountOf(entryPt.EntryPoint));
                        break;
                    default:
                        throw new NotImplementedException();
                }
            }
            Plugins.Binary.Translations.ListBinaryTranslation<IPerkConditionGetter>.Instance.Write(
                writer,
                effect.Conditions,
                (w, i) => i.WriteToBinary(w));
            if (effect is APerkEntryPointEffect)
            {
                var paramType = effect switch
                {
                    PerkEntryPointModifyValue _ => APerkEntryPointEffect.ParameterType.Float,
                    PerkEntryPointModifyValues _ => APerkEntryPointEffect.ParameterType.FloatFloat,
                    PerkEntryPointAddRangeToValue _ => APerkEntryPointEffect.ParameterType.FloatFloat,
                    PerkEntryPointModifyActorValue _ => APerkEntryPointEffect.ParameterType.ActorValue,
                    PerkEntryPointAbsoluteValue _ => APerkEntryPointEffect.ParameterType.None,
                    PerkEntryPointAddLeveledItem _ => APerkEntryPointEffect.ParameterType.LeveledItem,
                    PerkEntryPointAddActivateChoice _ => APerkEntryPointEffect.ParameterType.SpellWithStrings,
                    PerkEntryPointSelectSpell _ => APerkEntryPointEffect.ParameterType.Spell,
                    PerkEntryPointSelectText _ => APerkEntryPointEffect.ParameterType.String,
                    PerkEntryPointSetText _ => APerkEntryPointEffect.ParameterType.LString,
                    _ => throw new NotImplementedException()
                };
                // Modify Value with no value has none either, unless PerkEntryID, ButtonLabel or Flags follow: by Fallout 4's code
                // one of these without an EPFT in front makes the game give up the rest of the perk. It then gets the 0 that the
                // game starts with, as an EPFT of a Modify Value has its EPFD in every plugin
                var noValue = effect is PerkEntryPointModifyValue { Value: null, PerkEntryID: null, ButtonLabel: null, Flags: null };
                if (!noValue
                    && paramType != APerkEntryPointEffect.ParameterType.None)
                {
                    using (HeaderExport.Subrecord(writer, RecordTypes.EPFT))
                    {
                        writer.Write((byte)paramType);
                    }
                }
                WriteFunctionParameters(writer, effect);
                switch (effect)
                {
                    case PerkEntryPointModifyValue modVal:
                    {
                        if (!noValue)
                        {
                            using (HeaderExport.Subrecord(writer, RecordTypes.EPFD))
                            {
                                writer.Write(modVal.Value ?? 0f);
                            }
                        }
                    }
                        break;
                    case PerkEntryPointModifyValues modVal:
                    {
                        if (modVal.Value is not null || modVal.Value2 is not null)
                        {
                            using (HeaderExport.Subrecord(writer, RecordTypes.EPFD))
                            {
                                writer.Write(modVal.Value ?? 0f);
                                writer.Write(modVal.Value2 ?? 0f);
                            }
                        }
                    }
                        break;
                    case PerkEntryPointAddRangeToValue range:
                        using (HeaderExport.Subrecord(writer, RecordTypes.EPFD))
                        {
                            writer.Write(range.From);
                            writer.Write(range.To);
                        }
                        break;
                    case PerkEntryPointModifyActorValue actorVal:
                        using (HeaderExport.Subrecord(writer, RecordTypes.EPFD))
                        {
                            FormLinkBinaryTranslation.Instance.Write(writer, actorVal.ActorValue);
                            writer.Write(actorVal.Value);
                        }
                        break;
                    case PerkEntryPointAddLeveledItem lev:
                        // No EPFD for no link (M111): no plugin holds an empty one
                        if (!lev.Item.IsNull) FormKeyBinaryTranslation.Instance.Write(writer, lev.Item, RecordTypes.EPFD);
                        break;
                    case PerkEntryPointAddActivateChoice activateChoice:
                        FormKeyBinaryTranslation.Instance.Write(writer, activateChoice.Spell, RecordTypes.EPFD);
                        break;
                    case PerkEntryPointSelectSpell spell:
                        if (!spell.Spell.IsNull) FormKeyBinaryTranslation.Instance.Write(writer, spell.Spell, RecordTypes.EPFD);
                        break;
                    case PerkEntryPointSelectText text:
                        using (HeaderExport.Subrecord(writer, RecordTypes.EPFD))
                        {
                            writer.Write(text.Text, StringBinaryType.NullTerminate, writer.MetaData.Encodings.NonTranslated);
                        }
                        break;
                    case PerkEntryPointSetText ltext:
                        using (HeaderExport.Subrecord(writer, RecordTypes.EPFD))
                        {
                            StringBinaryTranslation.Instance.Write(writer, ltext.Text, StringBinaryType.NullTerminate, StringsSource.Normal);
                        }
                        break;
                    case PerkEntryPointAbsoluteValue abs:
                        break;
                    default:
                        throw new NotImplementedException();
                }
            }
            else
            {
                WriteFunctionParameters(writer, effect);
            }
            using (HeaderExport.Subrecord(writer, RecordTypes.PRKF)) { }
        }
    }

    private static void WriteFunctionParameters(MutagenWriter writer, IAPerkEffectGetter effect)
    {
        if (effect.PerkEntryID is { } id)
        {
            using (HeaderExport.Subrecord(writer, RecordTypes.EPFB))
            {
                writer.Write(id);
            }
        }
        if (effect.ButtonLabel != null)
        {
            using (HeaderExport.Subrecord(writer, RecordTypes.EPF2))
            {
                StringBinaryTranslation.Instance.Write(writer, effect.ButtonLabel, StringBinaryType.NullTerminate, StringsSource.Normal);
            }
        }
        if (effect.Flags is { } flags)
        {
            using (HeaderExport.Subrecord(writer, RecordTypes.EPF3))
            {
                EnumBinaryTranslation<APerkEffect.Flag, MutagenFrame, MutagenWriter>.Instance.Write(
                    writer,
                    flags,
                    2);
            }
        }
    }
}

partial class PerkBinaryOverlay
{
    public IReadOnlyList<IAPerkEffectGetter> Effects { get; private set; } = [];

    private static RecordTriggerSpecs _effectSpecs = new(
        new RecordCollection()
        {
            RecordTypes.PRKE,
            RecordTypes.DATA,
            RecordTypes.EPFT,
            RecordTypes.EPFD,
            RecordTypes.EPF2,
            RecordTypes.EPF3,
            RecordTypes.EPFB,
            RecordTypes.PRKC,
            RecordTypes.CTDA,
            RecordTypes.CIS1,
            RecordTypes.CIS2,
            RecordTypes.PRKC,
            RecordTypes.PRKF
        },
        triggeringRecordTypes: new RecordCollection()
        {
            RecordTypes.PRKE
        });

    partial void EffectsCustomParse(
        OverlayStream stream,
        int finalPos,
        int offset,
        RecordType type,
        PreviousParse lastParsed)
    {
        Effects = BinaryOverlayList.FactoryByArray(
            stream.RemainingMemory,
            _package,
            getter: (s, p) =>
            {
                var stream = new OverlayStream(s, p.MetaData);
                var prke = stream.ReadSubrecord(RecordTypes.PRKE);
                return PerkBinaryCreateTranslation.ParseEffect(stream, prke);
            },
            locs: ParseRecordLocations(
                stream: stream,
                constants: _package.MetaData.Constants.SubConstants,
                trigger: _effectSpecs,
                skipHeader: false));
    }
}

