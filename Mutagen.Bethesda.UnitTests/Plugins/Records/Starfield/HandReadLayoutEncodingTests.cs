using System.Buffers.Binary;
using System.Reflection;
using System.Xml.Linq;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Masters;
using Mutagen.Bethesda.Plugins.Meta;
using Mutagen.Bethesda.Plugins.Records;
using Mutagen.Bethesda.Starfield;
using Noggog;
using Shouldly;
using Xunit;
using TempFile = Noggog.IO.TempFile;

namespace Mutagen.Bethesda.UnitTests.Plugins.Records.Starfield;

// C186 group 5: simple offsets and encodings of hand-read fields, described in attributes the generator ignores:
//   layoutSubrecord   the subrecord holding the bytes, when the field's own xml doesn't say; "header" (C57): the record
//                     header, its offsets from the record's first byte (the signature at 0, the data size at 4)
//   layoutOffset      byte offset in that subrecord (or in the object's bytes), or after:<Field>
//   layoutEncoding    how the stored value maps to the field (uint8*10min, float/100, uint32!=0, ...)
//   layoutDroppedBits bits stored on disk but not kept in the field (another field carries them)
//   layoutPresentWhen when the bytes are there at all (for a field that shares its bytes with another, when it is read
//                     from them; otherwise it is null): subrecord:SIG, field:<F>:null, field:<F>:notnull,
//                     field:<F>:bit=N:clear; C57: field:<F>:is=<enum member> (F holds that value) and value:not=a,b (the
//                     stored value, a signed number of the field's width, is none of these); ";" joins forms that must
//                     all hold (ConditionData.LinkedReferenceKeyword, checked in HandReadLayoutAttributesTests)
// Each test writes records, checks the bytes where the attributes say they are, and reads them back (both readers
// where the object can be reached through a mod).
public class HandReadLayoutEncodingTests
{
    private static readonly XNamespace Loqui = "http://tempuri.org/LoquiSource.xsd";
    private static readonly ModKey TestModKey = ModKey.FromNameAndExtension("HandReadLayout.esp");
    private static readonly string[] GroupFiveAttributes =
        ["layoutSubrecord", "layoutEncoding", "layoutDroppedBits", "layoutPresentWhen", "layoutOffset"];

    private static string RecordsDir()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            var candidate = Path.Combine(dir.FullName, "Mutagen.Bethesda.Starfield", "Records");
            if (Directory.Exists(candidate)) return candidate;
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("Mutagen.Bethesda.Starfield/Records not found above the test output");
    }

    // Object.Field -> field element, for every field with a group 5 attribute (the CTDA files belong to group 1)
    private static readonly Lazy<Dictionary<string, XElement>> AnnotatedFields = new(() =>
    {
        var ret = new Dictionary<string, XElement>();
        foreach (var file in Directory.EnumerateFiles(RecordsDir(), "*.xml", SearchOption.AllDirectories))
        {
            var name = Path.GetFileName(file);
            if (name is "Condition.xml" or "ConditionDatas.xml") continue;
            foreach (var obj in XDocument.Load(file).Root!.Elements(Loqui + "Object"))
            {
                foreach (var field in obj.Descendants())
                {
                    if (field.Attribute("name") is not { } fieldName) continue;
                    if (!GroupFiveAttributes.Any(a => field.Attribute(a) != null)) continue;
                    // group 4 (HandReadGroupLayoutTests): group structure and the traversal fluff bytes
                    if (field.Attribute("layoutGroup") != null
                        || (string?)field.Attribute("layoutEncoding") == "trailingZeroCount") continue;
                    ret.Add($"{obj.Attribute("name")!.Value}.{fieldName.Value}", field);
                }
            }
        }
        return ret;
    });

    private static string? Attr(string key, string attr) =>
        AnnotatedFields.Value.TryGetValue(key, out var e) ? (string?)e.Attribute(attr) : throw new KeyNotFoundException(key);

    private static int Offset(string key) => int.Parse(Attr(key, "layoutOffset")!);

    private static readonly string[] Checked =
    [
        "Climate.SunriseBegin", "Climate.SunriseEnd", "Climate.SunsetBegin", "Climate.SunsetEnd",
        "MagicEffect.Archetype", "MagicEffectArchetype.Type",
        "MagicEffect.TargetType", "MagicEffect.DualCastingScale", "MagicEffect.Flags", "MagicEffect.MinimumSkillLevel",
        "MagicEffect.UnusedCounterEffectCount", "MagicEffect.SecondActorValueWeight", "MagicEffect.SkillUsageMultiplier",
        "MagicEffect.TaperCurve", "MagicEffect.TaperDuration", "MagicEffect.TaperWeight",
        "MagicEffectSound.TypeParse", "MagicEffectSound.Type", "MagicEffectSound.Sound",
        "AttackData.HitCone", "AttackData.ActionPointsMult", "AttackData.StrikeAngle", "EffectData.Area",
        "PlacedObject.Position", "PlacedObject.Rotation", "PlacedObject.HasPlacementData",
        "PlacedNpc.Position", "PlacedNpc.Rotation", "PlacedNpc.HasPlacementData",
        "PlacedPrimitive.Bounds", "Worldspace.ObjectBoundsMin", "Worldspace.ObjectBoundsMax",
        "RegionData.Flags", "RegionData.Priority", "GameSettingBool.Data",
        "LeveledBaseForm.ChanceNone", "LeveledItem.ChanceNone", "LeveledNpc.ChanceNone", "LeveledPackIn.ChanceNone", "LeveledSpaceCell.ChanceNone",
        "FindMatchingRefNearAlias.AliasID", "Subgraph.Role", "Subgraph.Perspective",
        "ASceneAction.StartPhase", "ASceneAction.EndPhase",
        "Spell.Type", "Spell.ChargeTime", "Spell.CastType", "Spell.TargetType", "Spell.CastDuration", "Spell.Range", "Spell.CastingPerk",
        "ObjectEffect.CastType", "ObjectEffect.EnchantmentAmount", "ObjectEffect.TargetType", "ObjectEffect.EnchantType",
        "ObjectEffect.ChargeTime", "ObjectEffect.BaseEnchantment", "ObjectEffect.WornRestrictions",
        "Package.PackageTemplate", "Package.DataInputVersion", "ColorRecord.Flags",
        "Npc.Flags", "Npc.Level", "PcLevelMult.LevelMult",
        "TraversalReference.Flags", "TraversalReference.Traversal",
        "TraversalReference.StartHeading", "TraversalReference.EndHeading", "TraversalReference.StartSpaceRadius", "TraversalReference.EndSpaceRadius",
        "NavmeshPathingCell.ParentCell", "NavmeshPathingCell.Grid",
        "PerkEntryPointModifyValue.Modification", "PerkEntryPointModifyValues.Modification",
        "PerkEntryPointModifyActorValue.Modification",
        // C57: the record header (layoutSubrecord="header"), checked in RecordHeaderLayoutTests
        "StarfieldMajorRecord.FormVersion", "StarfieldMajorRecord.Version2", "StarfieldMajorRecord.StarfieldMajorRecordFlags",
        "StarfieldModHeader.Flags", "StarfieldModHeader.FormID", "StarfieldModHeader.Version", "StarfieldModHeader.FormVersion",
        "StarfieldModHeader.Version2",
    ];

    private static IEnumerable<string> AssociationKeys() =>
        AnnotatedFields.Value.Keys.Where(k => k.EndsWith(".Association"));

    [Fact]
    public void EveryAnnotatedFieldHasACheck()
    {
        AnnotatedFields.Value.Keys.Except(AssociationKeys()).Order().ShouldBe(Checked.Order());
        AssociationKeys().Count().ShouldBe(14);
        AnnotatedFields.Value.Count.ShouldBe(Checked.Length + 14);
    }

    // ---- writing and finding bytes ----

    private sealed class Written : IDisposable
    {
        private readonly TempFile _tmp;
        public byte[] Bytes { get; }
        public StarfieldMod Full { get; }
        public IStarfieldModDisposableGetter Overlay { get; }

        public Written(StarfieldMod mod)
        {
            _tmp = new TempFile(extraDirectoryPaths: TestPathing.TempFolderPath, suffix: ".esp");
            var path = new ModPath(mod.ModKey, _tmp.File.Path);
            mod.BeginWrite.ToPath(path).WithNoLoadOrder().NoModKeySync().Write();
            Bytes = File.ReadAllBytes(_tmp.File.Path);
            Full = StarfieldMod.CreateFromBinary(path, StarfieldRelease.Starfield);
            Overlay = StarfieldMod.CreateFromBinaryOverlay(path, StarfieldRelease.Starfield);
        }

        public IEnumerable<T> Both<T>(FormKey formKey) where T : IMajorRecordGetter =>
            new IStarfieldModGetter[] { Full, Overlay }
                .Select(m => (T)m.EnumerateMajorRecords().Single(r => r.FormKey == formKey));

        public void Dispose()
        {
            Overlay.Dispose();
            _tmp.Dispose();
        }
    }

    private static StarfieldMod NewMod() => new(TestModKey, StarfieldRelease.Starfield);

    // The content of the record with this FormID (own records carry mod index 0: the test mod has no masters)
    private static byte[] RecordContent(byte[] file, FormKey formKey)
    {
        var pos = RecordStart(file, formKey);
        return file.AsSpan(pos + 24, BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(pos + 4))).ToArray();
    }

    private static List<(string Sig, byte[] Data)> Subrecords(byte[] content)
    {
        var ret = new List<(string, byte[])>();
        var pos = 0;
        while (pos < content.Length)
        {
            var sig = System.Text.Encoding.ASCII.GetString(content, pos, 4);
            var len = BinaryPrimitives.ReadUInt16LittleEndian(content.AsSpan(pos + 4));
            ret.Add((sig, content.AsSpan(pos + 6, len).ToArray()));
            pos += 6 + len;
        }
        return ret;
    }

    private static byte[] Sub(byte[] file, FormKey formKey, string sig) =>
        Subrecords(RecordContent(file, formKey)).Single(s => s.Sig == sig).Data;

    private static bool HasSub(byte[] file, FormKey formKey, string sig) =>
        Subrecords(RecordContent(file, formKey)).Any(s => s.Sig == sig);

    private static float F(byte[] data, int offset) => BinaryPrimitives.ReadSingleLittleEndian(data.AsSpan(offset));
    private static int I32(byte[] data, int offset) => BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(offset));
    private static uint U32(byte[] data, int offset) => BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(offset));
    private static ushort U16(byte[] data, int offset) => BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(offset));
    private static short I16(byte[] data, int offset) => BinaryPrimitives.ReadInt16LittleEndian(data.AsSpan(offset));

    // Standalone objects (no major record to reach them through a mod): written and read with the class reader
    private static byte[] WriteObject(Action<MutagenWriter> write)
    {
        var masters = new MasterReferenceCollection(TestModKey);
        var bundle = new WritingBundle(GameConstants.Starfield)
        {
            MasterReferences = masters,
            SeparatedMasterPackage = SeparatedMasterPackage.NotSeparate(masters),
        };
        var mem = new MemoryStream();
        using (var writer = new MutagenWriter(mem, bundle, dispose: false))
        {
            write(writer);
        }
        return mem.ToArray();
    }

    private static MutagenFrame Frame(byte[] bytes) =>
        new(new MutagenMemoryReadStream(bytes,
            new ParsingMeta(GameConstants.Starfield, TestModKey,
                SeparatedMasterPackage.NotSeparate(new MasterReferenceCollection(TestModKey)))));

    private static int IndexOf(byte[] haystack, uint value)
    {
        var needle = BitConverter.GetBytes(value);
        for (int i = 0; i + 4 <= haystack.Length; i++)
        {
            if (haystack.AsSpan(i, 4).SequenceEqual(needle)) return i;
        }
        throw new KeyNotFoundException(value.ToString("X8"));
    }

    // ---- the checks ----

    [Fact]
    public void ClimateTimesAreTenMinuteSteps()
    {
        string[] fields = ["SunriseBegin", "SunriseEnd", "SunsetBegin", "SunsetEnd"];
        TimeOnly[] times = [new(5, 30), new(6, 0), new(18, 10), new(23, 50)];
        var mod = NewMod();
        var climate = new Climate(mod)
        {
            SunriseBegin = times[0], SunriseEnd = times[1], SunsetBegin = times[2], SunsetEnd = times[3],
            Volatility = 7,
        };
        mod.Climates.Add(climate);
        using var written = new Written(mod);
        var tnam = Sub(written.Bytes, climate.FormKey, "TNAM");
        for (int i = 0; i < fields.Length; i++)
        {
            Attr($"Climate.{fields[i]}", "layoutEncoding").ShouldBe("uint8*10min");
            tnam[Offset($"Climate.{fields[i]}")].ShouldBe((byte)((times[i].Hour * 60 + times[i].Minute) / 10));
        }
        foreach (var read in written.Both<IClimateGetter>(climate.FormKey))
        {
            for (int i = 0; i < fields.Length; i++)
            {
                typeof(IClimateGetter).GetProperty(fields[i])!.GetValue(read).ShouldBe(times[i]);
            }
        }
    }

    [Fact]
    public void MagicEffectAssociationIsDataOffsetZeroAndArchetypeTypeIsOffsetEighty()
    {
        Offset("MagicEffect.Archetype").ShouldBe(80);
        Attr("MagicEffectArchetype.Type", "layoutSubrecord").ShouldBe("DATA");
        Offset("MagicEffectArchetype.Type").ShouldBe(80);

        var mod = NewMod();
        var target = mod.GetNextFormKey();
        var cases = new List<(string Name, MagicEffect Effect, MagicEffectArchetype.TypeEnum Type, bool Selected)>();
        foreach (var key in AssociationKeys())
        {
            var name = key.Split('.')[0];
            Attr(key, "layoutSubrecord").ShouldBe("DATA");
            Offset(key).ShouldBe(0);
            var type = typeof(MagicEffect).Assembly.GetType($"Mutagen.Bethesda.Starfield.{name}")!;
            var archetype = name == nameof(MagicEffectArchetype)
                ? new MagicEffectArchetype(MagicEffectArchetype.TypeEnum.Calm)
                : (AMagicEffectArchetype)System.Activator.CreateInstance(type, nonPublic: true)!;
            var link = type.GetProperty("Association")!.GetValue(archetype)!;
            link.GetType().GetMethod("SetTo", [typeof(FormKey?)])!.Invoke(link, [target]);
            var typeValue = (MagicEffectArchetype.TypeEnum)type.GetProperty("Type", BindingFlags.Public | BindingFlags.Instance)!
                .GetValue(archetype)!;
            var effect = new MagicEffect(mod) { Archetype = archetype };
            mod.MagicEffects.Add(effect);
            var selected = AnnotatedFields.Value[key].Parent!.Parent!.Attribute("selectorValue") != null;
            cases.Add((name, effect, typeValue, selected));
        }
        using var written = new Written(mod);
        foreach (var (name, effect, typeValue, selected) in cases)
        {
            var data = Sub(written.Bytes, effect.FormKey, "DATA");
            U32(data, 0).ShouldBe(target.ID, name);
            I32(data, 80).ShouldBe((int)typeValue, name);
            foreach (var read in written.Both<IMagicEffectGetter>(effect.FormKey))
            {
                read.Archetype.AssociationKey.FormKey.ShouldBe(target, name);
                if (selected)
                {
                    read.Archetype.GetType().Name.Replace("BinaryOverlay", "").ShouldBe(name);
                }
            }
        }
    }

    // A spell's data (SPIT) after BaseCost and Flags is read by the TailParse step, which takes the 27-byte form every
    // file has and the 36-byte form the game also reads (three enums of four bytes each). The 27-byte form is the one
    // written, so the XML declares its places.
    [Fact]
    public void SpellDataTailIsWhereTheXmlPlacesIt()
    {
        var mod = NewMod();
        var spell = new Spell(mod)
        {
            BaseCost = 50,
            Type = Spell.SpellType.Power,
            ChargeTime = 1.5f,
            CastType = (CastType)1,
            TargetType = (TargetType)2,
            CastDuration = 2.5f,
            Range = 3.5f,
        };
        spell.CastingPerk.SetTo(new FormKey(TestModKey, 0x111));
        mod.Spells.Add(spell);
        using var written = new Written(mod);
        var spit = Sub(written.Bytes, spell.FormKey, "SPIT");
        spit.Length.ShouldBe(Spell.DataLength);
        Attr("Spell.Type", "layoutEncoding").ShouldBe("uint8");
        Attr("Spell.CastType", "layoutEncoding").ShouldBe("uint8");
        Attr("Spell.TargetType", "layoutEncoding").ShouldBe("uint8");
        Attr("Spell.ChargeTime", "layoutEncoding").ShouldBe("float");
        Attr("Spell.CastDuration", "layoutEncoding").ShouldBe("float");
        Attr("Spell.Range", "layoutEncoding").ShouldBe("float");
        spit[Offset("Spell.Type")].ShouldBe((byte)2);
        F(spit, Offset("Spell.ChargeTime")).ShouldBe(1.5f);
        spit[Offset("Spell.CastType")].ShouldBe((byte)1);
        spit[Offset("Spell.TargetType")].ShouldBe((byte)2);
        F(spit, Offset("Spell.CastDuration")).ShouldBe(2.5f);
        F(spit, Offset("Spell.Range")).ShouldBe(3.5f);
        U32(spit, Offset("Spell.CastingPerk")).ShouldBe(0x111u);
        foreach (var read in written.Both<ISpellGetter>(spell.FormKey))
        {
            read.Type.ShouldBe(Spell.SpellType.Power);
            read.ChargeTime.ShouldBe(1.5f);
            ((int)read.CastType).ShouldBe(1);
            ((int)read.TargetType).ShouldBe(2);
            read.CastDuration.ShouldBe(2.5f);
            read.Range.ShouldBe(3.5f);
            read.CastingPerk.FormKey.ID.ShouldBe(0x111u);
        }
    }

    // An enchantment's data (ENIT) after EnchantmentCost and Flags is read by the TailParse step, like SPIT
    [Fact]
    public void EnchantmentDataTailIsWhereTheXmlPlacesIt()
    {
        var mod = NewMod();
        var ench = new ObjectEffect(mod)
        {
            EnchantmentCost = 11,
            CastType = (CastType)1,
            EnchantmentAmount = 7,
            TargetType = (TargetType)2,
            EnchantType = ObjectEffect.EnchantTypeEnum.Enchantment,
            ChargeTime = 1.5f,
        };
        ench.BaseEnchantment.SetTo(new FormKey(TestModKey, 0x111));
        ench.WornRestrictions.SetTo(new FormKey(TestModKey, 0x222));
        mod.ObjectEffects.Add(ench);
        using var written = new Written(mod);
        var enit = Sub(written.Bytes, ench.FormKey, "ENIT");
        enit.Length.ShouldBe(ObjectEffect.DataLength);
        Attr("ObjectEffect.CastType", "layoutEncoding").ShouldBe("uint8");
        Attr("ObjectEffect.TargetType", "layoutEncoding").ShouldBe("uint8");
        Attr("ObjectEffect.EnchantType", "layoutEncoding").ShouldBe("uint8");
        Attr("ObjectEffect.EnchantmentAmount", "layoutEncoding").ShouldBe("int32");
        Attr("ObjectEffect.ChargeTime", "layoutEncoding").ShouldBe("float");
        enit[Offset("ObjectEffect.CastType")].ShouldBe((byte)1);
        U32(enit, Offset("ObjectEffect.EnchantmentAmount")).ShouldBe(7u);
        enit[Offset("ObjectEffect.TargetType")].ShouldBe((byte)2);
        enit[Offset("ObjectEffect.EnchantType")].ShouldBe((byte)6);
        F(enit, Offset("ObjectEffect.ChargeTime")).ShouldBe(1.5f);
        U32(enit, Offset("ObjectEffect.BaseEnchantment")).ShouldBe(0x111u);
        U32(enit, Offset("ObjectEffect.WornRestrictions")).ShouldBe(0x222u);
        foreach (var read in written.Both<IObjectEffectGetter>(ench.FormKey))
        {
            ((int)read.CastType).ShouldBe(1);
            read.EnchantmentAmount.ShouldBe(7);
            ((int)read.TargetType).ShouldBe(2);
            read.EnchantType.ShouldBe(ObjectEffect.EnchantTypeEnum.Enchantment);
            read.ChargeTime.ShouldBe(1.5f);
            read.BaseEnchantment.FormKey.ID.ShouldBe(0x111u);
            read.WornRestrictions.FormKey.ID.ShouldBe(0x222u);
        }
    }

    // A magic effect's sound (ESSH) after its TypeParse step: the type is one byte and the sound follows it in the
    // 41-byte form, the one every file has and the one written (at any other size the type takes four bytes), so the
    // XML declares the two places
    [Fact]
    public void MagicEffectSoundIsWhereTheXmlPlacesIt()
    {
        var mod = NewMod();
        var effect = new MagicEffect(mod);
        var start = new Guid("00112233-4455-6677-8899-AABBCCDDEEFF");
        effect.Sounds.Add(new MagicEffectSound
        {
            Type = MagicEffectSound.SoundType.OnHit,
            Sound = new SoundReference { StartEvent = start },
        });
        mod.MagicEffects.Add(effect);
        using var written = new Written(mod);
        var essh = Sub(written.Bytes, effect.FormKey, "ESSH");
        essh.Length.ShouldBe(MagicEffectSound.Length);
        Offset("MagicEffectSound.TypeParse").ShouldBe(0);
        Attr("MagicEffectSound.TypeParse", "layoutEncoding").ShouldBe("uint8");
        Offset("MagicEffectSound.Type").ShouldBe(0);
        Offset("MagicEffectSound.Sound").ShouldBe(1);
        essh[Offset("MagicEffectSound.Type")].ShouldBe((byte)MagicEffectSound.SoundType.OnHit);
        new Guid(essh.AsSpan(Offset("MagicEffectSound.Sound"), 16)).ShouldBe(start);
        foreach (var read in written.Both<IMagicEffectGetter>(effect.FormKey))
        {
            var sound = read.Sounds.ShouldHaveSingleItem();
            sound.Type.ShouldBe(MagicEffectSound.SoundType.OnHit);
            sound.Sound.StartEvent.ShouldBe(start);
        }
    }

    // The hand-read fields of an attack's data and an effect's data stand at fixed places (their readers change the
    // value below a form version, not the place); the XML says where, and how the older forms store them. Written at
    // the current form version, each is the float itself.
    [Fact]
    public void AttackDataAndEffectAreaAreWhereTheXmlPlacesThem()
    {
        var mod = NewMod();
        var npc = new Npc(mod);
        npc.Attacks.Add(new Attack
        {
            AttackData = new AttackData { AttackAngle = 15f, HitCone = 35f, ActionPointsMult = 1.5f, StrikeAngle = 50f },
            AttackEvent = "attackStart",
        });
        mod.Npcs.Add(npc);
        var ench = new ObjectEffect(mod);
        ench.Effects.Add(new Effect { Data = new EffectData { Magnitude = 1f, Area = 12.5f, Duration = 3 } });
        mod.ObjectEffects.Add(ench);
        using var written = new Written(mod);
        var atkd = Sub(written.Bytes, npc.FormKey, "ATKD");
        atkd.Length.ShouldBe(48);
        F(atkd, Offset("AttackData.HitCone")).ShouldBe(35f);
        F(atkd, Offset("AttackData.ActionPointsMult")).ShouldBe(1.5f);
        F(atkd, Offset("AttackData.StrikeAngle")).ShouldBe(50f);
        Attr("AttackData.HitCone", "layoutEncoding").ShouldBe($"formVersion<{AttackData.StrikeAngleVersion}:float*2;float");
        Attr("AttackData.ActionPointsMult", "layoutEncoding").ShouldBe($"formVersion<{AttackData.WholeActionPointsVersion}:float*2;float");
        Attr("AttackData.StrikeAngle", "layoutEncoding").ShouldBe($"formVersion<{AttackData.StrikeAngleVersion}:absent;float");
        var efit = Sub(written.Bytes, ench.FormKey, "EFIT");
        F(efit, Offset("EffectData.Area")).ShouldBe(12.5f);
        Attr("EffectData.Area", "layoutEncoding").ShouldBe($"formVersion<{EffectData.LastWholeAreaVersion + 1}:int32;float");
    }

    // The fields after the TargetTypeParse step: the generated reader gives them no fixed place (the step has no fixed
    // length: DATA's alternate form holds Cast Type and Target Type in four bytes each), so the XML declares their
    // places in the 136-byte form, the one every file has and the one written
    [Fact]
    public void MagicEffectFieldsAfterTargetTypeAreWhereTheXmlPlacesThem()
    {
        var mod = NewMod();
        var effect = new MagicEffect(mod)
        {
            CastType = CastType.Concentration,
            TargetType = TargetType.TargetLocation,
            DualCastingScale = 1.25f,
            Flags = (MagicEffect.Flag)0x01020304,
            MinimumSkillLevel = 0x11223344,
            UnusedCounterEffectCount = 0x5566,
            SecondActorValueWeight = 2.5f,
            SkillUsageMultiplier = 3.5f,
            TaperCurve = 4.5f,
            TaperDuration = 5.5f,
            TaperWeight = 6.5f,
        };
        mod.MagicEffects.Add(effect);
        using var written = new Written(mod);
        var data = Sub(written.Bytes, effect.FormKey, "DATA");
        data.Length.ShouldBe(136);
        data[Offset("MagicEffect.TargetType")].ShouldBe((byte)TargetType.TargetLocation);
        BinaryPrimitives.ReadSingleLittleEndian(data.AsSpan(Offset("MagicEffect.DualCastingScale"))).ShouldBe(1.25f);
        BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(Offset("MagicEffect.Flags"))).ShouldBe(0x01020304u);
        BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(Offset("MagicEffect.MinimumSkillLevel"))).ShouldBe(0x11223344u);
        BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(Offset("MagicEffect.UnusedCounterEffectCount"))).ShouldBe((ushort)0x5566);
        BinaryPrimitives.ReadSingleLittleEndian(data.AsSpan(Offset("MagicEffect.SecondActorValueWeight"))).ShouldBe(2.5f);
        BinaryPrimitives.ReadSingleLittleEndian(data.AsSpan(Offset("MagicEffect.SkillUsageMultiplier"))).ShouldBe(3.5f);
        BinaryPrimitives.ReadSingleLittleEndian(data.AsSpan(Offset("MagicEffect.TaperCurve"))).ShouldBe(4.5f);
        BinaryPrimitives.ReadSingleLittleEndian(data.AsSpan(Offset("MagicEffect.TaperDuration"))).ShouldBe(5.5f);
        BinaryPrimitives.ReadSingleLittleEndian(data.AsSpan(Offset("MagicEffect.TaperWeight"))).ShouldBe(6.5f);
        Offset("MagicEffect.TaperWeight").ShouldBe(132);
        foreach (var read in written.Both<IMagicEffectGetter>(effect.FormKey))
        {
            read.TargetType.ShouldBe(TargetType.TargetLocation);
            read.DualCastingScale.ShouldBe(1.25f);
            ((uint)read.Flags).ShouldBe(0x01020304u);
            read.MinimumSkillLevel.ShouldBe(0x11223344u);
            read.UnusedCounterEffectCount.ShouldBe((ushort)0x5566);
            read.SecondActorValueWeight.ShouldBe(2.5f);
            read.SkillUsageMultiplier.ShouldBe(3.5f);
            read.TaperCurve.ShouldBe(4.5f);
            read.TaperDuration.ShouldBe(5.5f);
            read.TaperWeight.ShouldBe(6.5f);
        }
    }

    [Fact]
    public void PlacementDataIsPositionThenRotationAndItsPresenceIsTheFlag()
    {
        foreach (var obj in new[] { "PlacedObject", "PlacedNpc" })
        {
            Attr($"{obj}.Position", "layoutSubrecord").ShouldBe("DATA");
            Attr($"{obj}.Rotation", "layoutSubrecord").ShouldBe("DATA");
            Attr($"{obj}.HasPlacementData", "layoutPresentWhen").ShouldBe("subrecord:DATA");
        }
        Attr("PlacedPrimitive.Bounds", "layoutEncoding").ShouldBe("float*2");

        var mod = NewMod();
        var placed = new PlacedObject(mod)
        {
            Position = new P3Float(1, 2, 3),
            Rotation = new P3Float(4, 5, 6),
            Primitive = new PlacedPrimitive { Bounds = new P3Float(2, 4, 6) },
        };
        // DATA is left out only for a deleted reference without placement
        var bare = new PlacedObject(mod) { EditorID = "Bare", IsDeleted = true };
        var npc = new PlacedNpc(mod) { Position = new P3Float(7, 8, 9), Rotation = new P3Float(10, 11, 12) };
        var cell = new Cell(mod) { EditorID = "TestCell" };
        cell.Temporary.Add(placed);
        cell.Temporary.Add(bare);
        cell.Temporary.Add(npc);
        mod.Cells.Add(new CellBlock
        {
            BlockNumber = 0,
            GroupType = GroupTypeEnum.InteriorCellBlock,
            SubBlocks = { new CellSubBlock { BlockNumber = 0, GroupType = GroupTypeEnum.InteriorCellSubBlock, Cells = { cell } } },
        });
        using var written = new Written(mod);

        foreach (var (obj, record, first) in new (string, IMajorRecordGetter, float)[] { ("PlacedObject", placed, 1f), ("PlacedNpc", npc, 7f) })
        {
            var data = Sub(written.Bytes, record.FormKey, "DATA");
            var pos = Offset($"{obj}.Position");
            var rot = Offset($"{obj}.Rotation");
            new P3Float(F(data, pos), F(data, pos + 4), F(data, pos + 8)).ShouldBe(new P3Float(first, first + 1, first + 2));
            new P3Float(F(data, rot), F(data, rot + 4), F(data, rot + 8)).ShouldBe(new P3Float(first + 3, first + 4, first + 5));
        }
        HasSub(written.Bytes, bare.FormKey, "DATA").ShouldBeFalse();
        var xprm = Sub(written.Bytes, placed.FormKey, "XPRM");
        new P3Float(F(xprm, 0), F(xprm, 4), F(xprm, 8)).ShouldBe(new P3Float(1, 2, 3));

        foreach (var read in written.Both<IPlacedObjectGetter>(placed.FormKey))
        {
            read.HasPlacementData.ShouldBeTrue();
            read.Position.ShouldBe(placed.Position);
            read.Rotation.ShouldBe(placed.Rotation);
            read.Primitive!.Bounds.ShouldBe(new P3Float(2, 4, 6));
        }
        foreach (var read in written.Both<IPlacedObjectGetter>(bare.FormKey))
        {
            read.HasPlacementData.ShouldBeFalse();
        }
        foreach (var read in written.Both<IPlacedNpcGetter>(npc.FormKey))
        {
            read.HasPlacementData.ShouldBeTrue();
            read.Position.ShouldBe(npc.Position);
            read.Rotation.ShouldBe(npc.Rotation);
        }
    }

    [Fact]
    public void WorldspaceBoundsAreStoredTimesOneHundred()
    {
        Attr("Worldspace.ObjectBoundsMin", "layoutEncoding").ShouldBe("float/100");
        Attr("Worldspace.ObjectBoundsMax", "layoutEncoding").ShouldBe("float/100");
        var mod = NewMod();
        var world = new Worldspace(mod)
        {
            ObjectBoundsMin = new P2Float(1.5f, -2f),
            ObjectBoundsMax = new P2Float(3f, 4.25f),
        };
        mod.Worldspaces.Add(world);
        using var written = new Written(mod);
        var nam0 = Sub(written.Bytes, world.FormKey, "NAM0");
        var nam9 = Sub(written.Bytes, world.FormKey, "NAM9");
        (F(nam0, 0), F(nam0, 4)).ShouldBe((150f, -200f));
        (F(nam9, 0), F(nam9, 4)).ShouldBe((300f, 425f));
        foreach (var read in written.Both<IWorldspaceGetter>(world.FormKey))
        {
            read.ObjectBoundsMin.ShouldBe(world.ObjectBoundsMin);
            read.ObjectBoundsMax.ShouldBe(world.ObjectBoundsMax);
        }
    }

    [Fact]
    public void RegionDataHeaderHoldsFlagsAndPriority()
    {
        Attr("RegionData.Flags", "layoutSubrecord").ShouldBe("RDAT");
        Attr("RegionData.Priority", "layoutSubrecord").ShouldBe("RDAT");
        var mod = NewMod();
        var region = new Region(mod)
        {
            Weather = new RegionWeather { Flags = RegionData.RegionDataFlag.Override, Priority = 7 },
        };
        mod.Regions.Add(region);
        using var written = new Written(mod);
        var rdat = Sub(written.Bytes, region.FormKey, "RDAT");
        I32(rdat, 0).ShouldBe((int)RegionData.RegionDataType.Weather);
        rdat[Offset("RegionData.Flags")].ShouldBe((byte)RegionData.RegionDataFlag.Override);
        rdat[Offset("RegionData.Priority")].ShouldBe((byte)7);
        foreach (var read in written.Both<IRegionGetter>(region.FormKey))
        {
            read.Weather!.Flags.ShouldBe(RegionData.RegionDataFlag.Override);
            read.Weather.Priority.ShouldBe((byte)7);
        }
    }

    [Fact]
    public void GameSettingBoolIsAUInt32ReadAsNotZero()
    {
        Attr("GameSettingBool.Data", "layoutEncoding").ShouldBe("uint32!=0");
        var mod = NewMod();
        var gmst = new GameSettingBool(mod) { EditorID = "bHandReadLayout", Data = true };
        mod.GameSettings.Add(gmst);
        using var written = new Written(mod);
        var data = Sub(written.Bytes, gmst.FormKey, "DATA");
        data.Length.ShouldBe(4);
        U32(data, 0).ShouldBe(1u);

        // a stored 2 also reads as true
        var bytes = written.Bytes.ToArray();
        var start = RecordStart(bytes, gmst.FormKey);
        var record = bytes.AsSpan(start, 24 + BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(start + 4))).ToArray();
        var dataAt = 24 + IndexOfSequence(record.AsSpan(24).ToArray(), "DATA"u8.ToArray()) + 6;
        record[dataAt] = 2;
        GameSettingBool.CreateFromBinary(Frame(record)).Data.ShouldBe(true);
    }

    private static int RecordStart(byte[] file, FormKey formKey)
    {
        var pos = 0;
        while (pos < file.Length)
        {
            var sig = System.Text.Encoding.ASCII.GetString(file, pos, 4);
            var size = BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(pos + 4));
            if (sig == "GRUP")
            {
                pos += 24;
                continue;
            }
            if (BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(pos + 12)) == formKey.ID) return pos;
            pos += 24 + size;
        }
        throw new KeyNotFoundException(formKey.ToString());
    }

    private static int IndexOfSequence(byte[] haystack, byte[] needle)
    {
        for (int i = 0; i + needle.Length <= haystack.Length; i++)
        {
            if (haystack.AsSpan(i, needle.Length).SequenceEqual(needle)) return i;
        }
        throw new KeyNotFoundException();
    }

    [Fact]
    public void LeveledChanceNoneIsAByteBeforeFormVersion510AndAFloatAfter()
    {
        string[] objects = ["LeveledItem", "LeveledNpc", "LeveledPackIn", "LeveledSpaceCell"];
        foreach (var obj in objects)
        {
            Attr($"{obj}.ChanceNone", "layoutEncoding").ShouldBe("formVersion<510:uint8;float");
        }
        var mod = NewMod();
        var records = new List<IStarfieldMajorRecord>();
        foreach (ushort version in new ushort[] { 509, 510 })
        {
            var item = new LeveledItem(mod) { ChanceNone = 50f, FormVersion = version };
            var npc = new LeveledNpc(mod) { ChanceNone = 50f, FormVersion = version };
            var packIn = new LeveledPackIn(mod) { ChanceNone = 50f, FormVersion = version };
            var spaceCell = new LeveledSpaceCell(mod) { ChanceNone = 50f, FormVersion = version };
            mod.LeveledItems.Add(item);
            mod.LeveledNpcs.Add(npc);
            mod.LeveledPackIns.Add(packIn);
            mod.LeveledSpaceCells.Add(spaceCell);
            records.AddRange([item, npc, packIn, spaceCell]);
        }
        using var written = new Written(mod);
        foreach (var record in records)
        {
            var lvld = Sub(written.Bytes, record.FormKey, "LVLD");
            var old = record.FormVersion < 510;
            if (old)
            {
                // the byte is the percentage itself, as the game reads it
                lvld.ShouldBe(new byte[] { 50 });
            }
            else
            {
                lvld.Length.ShouldBe(4);
                F(lvld, 0).ShouldBe(50f);
            }
            foreach (var read in written.Both<IMajorRecordGetter>(record.FormKey))
            {
                var chance = (float)read.GetType().GetProperty("ChanceNone")!.GetValue(read)!;
                chance.ShouldBe(50f);
            }
        }
    }

    [Fact]
    public void FindMatchingRefNearAliasIdIsAnInt32()
    {
        Attr("FindMatchingRefNearAlias.AliasID", "layoutEncoding").ShouldBe("int32");
        var alias = new FindMatchingRefNearAlias { AliasID = -3 };
        var bytes = WriteObject(w => alias.WriteToBinary(w));
        var alna = Subrecords(bytes).Single(s => s.Sig == "ALNA").Data;
        alna.Length.ShouldBe(4);
        I32(alna, 0).ShouldBe(-3);
        FindMatchingRefNearAlias.CreateFromBinary(Frame(bytes)).AliasID.ShouldBe((short)-3);
    }

    // A scene action's phases are 16-bit values in four bytes: the game keeps the low 16 (+CBD600)
    [Fact]
    public void SceneActionPhasesAreUInt32sInTheFile()
    {
        Attr("ASceneAction.StartPhase", "layoutEncoding").ShouldBe("uint32");
        Attr("ASceneAction.EndPhase", "layoutEncoding").ShouldBe("uint32");
        var action = new PackageSceneAction { Name = "a", StartPhase = 3, EndPhase = 80 };
        var bytes = WriteObject(w => action.WriteToBinary(w));
        var snam = Subrecords(bytes).Single(s => s.Sig == "SNAM").Data;
        var enam = Subrecords(bytes).Single(s => s.Sig == "ENAM").Data;
        snam.Length.ShouldBe(4);
        enam.Length.ShouldBe(4);
        I32(snam, 0).ShouldBe(3);
        I32(enam, 0).ShouldBe(80);
        var read = PackageSceneAction.CreateFromBinary(Frame(bytes));
        read.StartPhase.ShouldBe((ushort)3);
        read.EndPhase.ShouldBe((ushort)80);
        // The upper 16 bits are dropped, as the game drops them
        bytes[bytes.AsSpan().IndexOf("SNAM"u8) + 6 + 2] = 0x7F;
        var cut = Subrecords(bytes).Single(s => s.Sig == "SNAM").Data;
        I32(cut, 0).ShouldBe(0x7F0003);
        PackageSceneAction.CreateFromBinary(Frame(bytes)).StartPhase.ShouldBe((ushort)3);
    }

    [Fact]
    public void SubgraphRoleAndPerspectiveAreUInt16s()
    {
        Attr("Subgraph.Role", "layoutEncoding").ShouldBe("uint16");
        Attr("Subgraph.Perspective", "layoutSubrecord").ShouldBe("SRAF");
        var subgraph = new Subgraph { Role = Subgraph.SubgraphRole.Furniture, Perspective = Perspective.First };
        var bytes = WriteObject(w => subgraph.WriteToBinary(w));
        var sraf = Subrecords(bytes).Single(s => s.Sig == "SRAF").Data;
        sraf.Length.ShouldBe(4);
        U16(sraf, Offset("Subgraph.Role")).ShouldBe((ushort)Subgraph.SubgraphRole.Furniture);
        U16(sraf, Offset("Subgraph.Perspective")).ShouldBe((ushort)Perspective.First);
        var read = Subgraph.CreateFromBinary(Frame(bytes));
        read.Role.ShouldBe(Subgraph.SubgraphRole.Furniture);
        read.Perspective.ShouldBe(Perspective.First);
    }

    [Fact]
    public void PackageTemplateAndDataInputVersionShareThePkcu()
    {
        Attr("Package.DataInputVersion", "layoutSubrecord").ShouldBe("PKCU");
        var mod = NewMod();
        var template = mod.GetNextFormKey();
        var package = new Package(mod) { DataInputVersion = 3 };
        package.PackageTemplate.SetTo(template);
        mod.Packages.Add(package);
        using var written = new Written(mod);
        var pkcu = Sub(written.Bytes, package.FormKey, "PKCU");
        pkcu.Length.ShouldBe(12);
        U32(pkcu, 0).ShouldBe(0u); // the Data count
        U32(pkcu, Offset("Package.PackageTemplate")).ShouldBe(template.ID);
        I32(pkcu, Offset("Package.DataInputVersion")).ShouldBe(3);
        foreach (var read in written.Both<IPackageGetter>(package.FormKey))
        {
            read.PackageTemplate.FormKey.ShouldBe(template);
            read.DataInputVersion.ShouldBe(3);
        }
    }

    [Fact]
    public void DroppedFlagBitsAreStoredButNotKept()
    {
        Attr("ColorRecord.Flags", "layoutDroppedBits").ShouldBe("1");
        Attr("Npc.Flags", "layoutDroppedBits").ShouldBe("7");
        Attr("PcLevelMult.LevelMult", "layoutEncoding").ShouldBe("uint16/1000");
        Offset("Npc.Level").ShouldBe(6);

        var mod = NewMod();
        var color = new ColorRecord(mod)
        {
            Data = new ColorRemappingIndex(),
            Flags = ColorRecord.Flag.Playable | ColorRecord.Flag.ExtendedLut,
        };
        var npc = new Npc(mod) { Flags = Npc.Flag.Female, Level = new PcLevelMult { LevelMult = 1.5f } };
        mod.Colors.Add(color);
        mod.Npcs.Add(npc);
        using var written = new Written(mod);

        U32(Sub(written.Bytes, color.FormKey, "FNAM"), 0).ShouldBe(0x1u | 0x2u | 0x4u);
        var acbs = Sub(written.Bytes, npc.FormKey, "ACBS");
        U32(acbs, 0).ShouldBe((uint)Npc.Flag.Female | (1u << 7));
        U16(acbs, Offset("Npc.Level")).ShouldBe((ushort)1500);

        foreach (var read in written.Both<IColorRecordGetter>(color.FormKey))
        {
            read.Flags.ShouldBe(ColorRecord.Flag.Playable | ColorRecord.Flag.ExtendedLut);
            read.Data.ShouldBeAssignableTo<IColorRemappingIndexGetter>();
        }
        foreach (var read in written.Both<INpcGetter>(npc.FormKey))
        {
            read.Flags.ShouldBe(Npc.Flag.Female);
            read.Level.ShouldBeAssignableTo<IPcLevelMultGetter>()!.LevelMult.ShouldBe(1.5f);
        }
    }

    [Fact]
    public void TraversalFormIdIsThereOnlyWhenFlagBitTwoIsClear()
    {
        Offset("TraversalReference.Flags").ShouldBe(40);
        Attr("TraversalReference.Flags", "layoutDroppedBits").ShouldBe("2");
        Offset("TraversalReference.Traversal").ShouldBe(44);
        Attr("TraversalReference.Traversal", "layoutPresentWhen").ShouldBe("field:Flags:bit=2:clear");
        Attr("TraversalReference.StartHeading", "layoutOffset").ShouldBe("after:Traversal"); // C221: the 8 bytes are 4 halves
        Attr("TraversalReference.EndSpaceRadius", "layoutOffset").ShouldBe("after:StartSpaceRadius");

        var target = new FormKey(TestModKey, 0x900);
        byte[] unknown = [1, 2, 3, 4, 5, 6, 7, 8];
        foreach (var hasTraversal in new[] { true, false })
        {
            var item = new TraversalReference
            {
                Index = 1,
                Flags = TraversalReference.Flag.ActivatorMustBeOpened,
                StartHeading = BitConverter.UInt16BitsToHalf(0x0201),
                EndHeading = BitConverter.UInt16BitsToHalf(0x0403),
                StartSpaceRadius = BitConverter.UInt16BitsToHalf(0x0605),
                EndSpaceRadius = BitConverter.UInt16BitsToHalf(0x0807),
            };
            if (hasTraversal) item.Traversal.SetTo(target);
            else item.Traversal.SetToNull();
            var bytes = WriteObject(w => item.WriteToBinary(w));
            bytes.Length.ShouldBe(hasTraversal ? 56 : 52);
            U32(bytes, 40).ShouldBe(hasTraversal ? 1u : 1u | 4u);
            if (hasTraversal) U32(bytes, 44).ShouldBe(target.ID);
            bytes.AsSpan(hasTraversal ? 48 : 44, 8).ToArray().ShouldBe(unknown);
            var read = TraversalReference.CreateFromBinary(Frame(bytes));
            read.Flags.ShouldBe(TraversalReference.Flag.ActivatorMustBeOpened);
            read.Traversal.FormKeyNullable.ShouldBe(hasTraversal ? target : null);
            new[] { read.StartHeading, read.EndHeading, read.StartSpaceRadius, read.EndSpaceRadius }.Select(BitConverter.HalfToUInt16Bits)
                .ShouldBe(new ushort[] { 0x0201, 0x0403, 0x0605, 0x0807 });
        }
    }

    [Fact]
    public void PathingCellIsTheParentCellOrTheGridStoredYThenX()
    {
        Attr("NavmeshPathingCell.ParentCell", "layoutPresentWhen").ShouldBe("field:ParentWorld:null");
        Attr("NavmeshPathingCell.Grid", "layoutPresentWhen").ShouldBe("field:ParentWorld:notnull");
        Attr("NavmeshPathingCell.Grid", "layoutEncoding").ShouldBe("int16:Y,X");
        Offset("NavmeshPathingCell.ParentCell").ShouldBe(8);
        Offset("NavmeshPathingCell.Grid").ShouldBe(8);

        const uint crc = 0xDEADBEEF;
        var world = new FormKey(TestModKey, 0x901);
        var parentCell = new FormKey(TestModKey, 0x902);
        foreach (var inWorld in new[] { false, true })
        {
            var cell = new NavmeshPathingCell { Crc = crc };
            if (inWorld)
            {
                cell.ParentWorld.SetTo(world);
                cell.Grid = new P2Int16(3, -4);
            }
            else
            {
                cell.ParentCell.SetTo(parentCell);
            }
            var info = new NavigationMapInfo { PathingCell = cell };
            var bytes = WriteObject(w => info.WriteToBinary(w));
            var at = IndexOf(bytes, crc);
            if (inWorld)
            {
                U32(bytes, at + 4).ShouldBe(world.ID);
                I16(bytes, at + Offset("NavmeshPathingCell.Grid")).ShouldBe((short)-4);
                I16(bytes, at + Offset("NavmeshPathingCell.Grid") + 2).ShouldBe((short)3);
            }
            else
            {
                U32(bytes, at + 4).ShouldBe(0u);
                U32(bytes, at + Offset("NavmeshPathingCell.ParentCell")).ShouldBe(parentCell.ID);
            }
            var read = NavigationMapInfo.CreateFromBinary(Frame(bytes)).PathingCell;
            read.Crc.ShouldBe(crc);
            if (inWorld)
            {
                read.ParentWorld.FormKey.ShouldBe(world);
                read.Grid.ShouldBe(new P2Int16(3, -4));
            }
            else
            {
                read.ParentWorld.IsNull.ShouldBeTrue();
                read.ParentCell.FormKey.ShouldBe(parentCell);
            }
        }
    }

    // C196: Modification isn't stored as such; the entry point function in the effect's DATA (byte 1) gives it
    [Fact]
    public void PerkModificationIsTheEntryPointFunctionByTheXmlMap()
    {
        var mod = NewMod();
        var effects = new List<APerkEntryPointEffect>();
        foreach (var m in Enum.GetValues<PerkEntryPointModifyValue.ModificationType>())
        {
            effects.Add(new PerkEntryPointModifyValue { Modification = m, Value = 2 });
            effects.Add(new PerkEntryPointModifyValues { Modification = m, Value = 2, Value2 = 3 });
        }
        foreach (var m in Enum.GetValues<PerkEntryPointModifyActorValue.ModificationType>())
        {
            effects.Add(new PerkEntryPointModifyActorValue { Modification = m, Value = 2 });
        }
        var rank = new PerkRank();
        rank.Effects.AddRange(effects);
        var perk = new Perk(mod) { EditorID = "LayoutModificationPerk" };
        perk.Ranks.Add(rank);
        mod.Perks.Add(perk);
        using var written = new Written(mod);

        // each effect's DATA follows its PRKE
        var subs = Subrecords(RecordContent(written.Bytes, perk.FormKey));
        var datas = new List<byte[]>();
        for (int i = 0; i < subs.Count; i++)
        {
            if (subs[i].Sig != "PRKE") continue;
            datas.Add(subs.Skip(i + 1).First(x => x.Sig == "DATA").Data);
        }
        datas.Count.ShouldBe(effects.Count);
        for (int i = 0; i < effects.Count; i++)
        {
            var key = $"{effects[i].GetType().Name}.Modification";
            Attr(key, "layoutSubrecord").ShouldBe("DATA");
            var stored = datas[i][Offset(key)];
            var map = Attr(key, "layoutMap")!.Split(',').Select(x => x.Split(':')).ToDictionary(x => byte.Parse(x[0]), x => x[1]);
            var modification = effects[i].GetType().GetProperty("Modification")!.GetValue(effects[i])!.ToString();
            map[stored].ShouldBe(modification, key);
        }
        foreach (var read in written.Both<IPerkGetter>(perk.FormKey))
        {
            var readEffects = read.Ranks.Single().Effects;
            readEffects.Count.ShouldBe(effects.Count);
            for (int i = 0; i < effects.Count; i++)
            {
                readEffects[i].GetType().Name.Replace("BinaryOverlay", "").ShouldBe(effects[i].GetType().Name);
                readEffects[i].GetType().GetProperty("Modification")!.GetValue(readEffects[i])!.ToString()
                    .ShouldBe(effects[i].GetType().GetProperty("Modification")!.GetValue(effects[i])!.ToString());
            }
        }
    }

    // ---- layoutSize (C186): a step that reads its subrecord in two forms gives the size of the form its places describe ----

    private static int PlacedWidth(XElement field)
    {
        var enc = (string?)field.Attribute("layoutEncoding");
        if (enc is "uint8" or "int8") return 1;
        if (enc is "uint16" or "int16") return 2;
        if (enc is "uint32" or "int32" or "float") return 4;
        if (field.Attribute("byteLength") is { } len) return int.Parse(len.Value);
        return field.Name.LocalName switch
        {
            "Float" or "Int32" or "UInt32" or "FormLink" => 4,
            "UInt16" or "Int16" => 2,
            "UInt8" or "Int8" or "Bool" => 1,
            var k => throw new InvalidDataException($"a placed {k} this test can't size"),
        };
    }

    [Fact]
    public void EverySizedStepsPlacesFillItsSize()
    {
        var found = new List<string>();
        foreach (var file in Directory.EnumerateFiles(RecordsDir(), "*.xml", SearchOption.AllDirectories))
        {
            foreach (var obj in XDocument.Load(file).Root!.Elements(Loqui + "Object"))
            {
                foreach (var step in obj.Descendants(Loqui + "CustomLogic"))
                {
                    if (step.Attribute("layoutSize") is not { } sizeAttr) continue;
                    var size = int.Parse(sizeAttr.Value);
                    var fills = ((string?)step.Attribute("fills") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries).ToHashSet();
                    // the fields after the step in its subrecord, which the step's fills are among: each at its place
                    var after = step.ElementsAfterSelf().ToList();
                    after.ShouldNotBeEmpty();
                    fills.ShouldBeSubsetOf(after.Select(f => (string)f.Attribute("name")!));
                    var places = after.Select(f => (Name: (string)f.Attribute("name")!, At: int.Parse((string)f.Attribute("layoutOffset")!), Width: PlacedWidth(f))).ToList();
                    for (var i = 1; i < places.Count; i++)
                        places[i].At.ShouldBe(places[i - 1].At + places[i - 1].Width, $"{obj.Attribute("name")!.Value}.{places[i].Name}");
                    (places[^1].At + places[^1].Width).ShouldBe(size, $"{obj.Attribute("name")!.Value}.{step.Attribute("name")!.Value}");
                    found.Add($"{obj.Attribute("name")!.Value}.{step.Attribute("name")!.Value} {size}");
                }
            }
        }
        found.Order().ShouldBe(["MagicEffect.TargetTypeParse 136", "ObjectEffect.TailParse 27", "Spell.TailParse 27"]);
        MagicEffect.DataLength.ShouldBe(136);
        Spell.DataLength.ShouldBe(27);
        ObjectEffect.DataLength.ShouldBe(27);
    }

    [Fact]
    public void SizedStepsWriteTheFormTheirPlacesDescribe()
    {
        var mod = NewMod();
        var effect = new MagicEffect(mod) { TargetType = TargetType.Aimed, TaperWeight = 2.5f, MinimumSkillLevel = 7 };
        mod.MagicEffects.Add(effect);
        var spell = new Spell(mod) { TargetType = TargetType.Touch, Range = 3.5f };
        mod.Spells.Add(spell);
        var enchantment = new ObjectEffect(mod) { TargetType = TargetType.Aimed, ChargeTime = 1.5f };
        mod.ObjectEffects.Add(enchantment);
        using var written = new Written(mod);

        var data = Sub(written.Bytes, effect.FormKey, "DATA");
        data.Length.ShouldBe(136);
        data[Offset("MagicEffect.TargetType")].ShouldBe((byte)TargetType.Aimed);
        U32(data, Offset("MagicEffect.MinimumSkillLevel")).ShouldBe(7u);
        F(data, Offset("MagicEffect.TaperWeight")).ShouldBe(2.5f);

        var spit = Sub(written.Bytes, spell.FormKey, "SPIT");
        spit.Length.ShouldBe(27);
        spit[Offset("Spell.TargetType")].ShouldBe((byte)TargetType.Touch);
        F(spit, Offset("Spell.Range")).ShouldBe(3.5f);

        var enit = Sub(written.Bytes, enchantment.FormKey, "ENIT");
        enit.Length.ShouldBe(27);
        enit[Offset("ObjectEffect.TargetType")].ShouldBe((byte)TargetType.Aimed);
        F(enit, Offset("ObjectEffect.ChargeTime")).ShouldBe(1.5f);
    }
}
