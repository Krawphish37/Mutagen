using System.Buffers.Binary;
using System.Text;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Binary.Headers;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Meta;
using Mutagen.Bethesda.Starfield;
using Noggog;
using Shouldly;
using Xunit;
using static Mutagen.Bethesda.UnitTests.Plugins.Records.Starfield.StarfieldTestRecords;

namespace Mutagen.Bethesda.UnitTests.Plugins.Records.Starfield;

// Layouts the game's loaders still read for records of an older form version (or, for SPIT, of another size). No
// plugin in the Data folder has one, so each test builds the bytes as the loader reads them, reads them with both
// readers, and writes them back at the same form version.
public class OldLayoutTests
{
    private static byte[] Floats(params float[] values) => values.SelectMany(BitConverter.GetBytes).ToArray();
    private static byte[] U32(uint value) => BitConverter.GetBytes(value);
    private static byte[] Cat(params byte[][] parts) => parts.SelectMany(x => x).ToArray();
    private static byte[] Zstring(string s) => Encoding.ASCII.GetBytes(s + "\0");

    private static byte[] AtVersion(byte[] record, ushort version)
    {
        BinaryPrimitives.WriteUInt16LittleEndian(record.AsSpan(20), version);
        return record;
    }

    private static byte[] Component(string name, params byte[][] subrecords) =>
        Cat(Subrecord("BFCB", Zstring(name)), Cat(subrecords), Subrecord("BFCE", Array.Empty<byte>()));

    private static byte[] Sub(Action<MutagenWriter> write, string sig) =>
        GameConstants.Starfield.MajorRecord(Write(write)).FindSubrecord(new RecordType(sig)).Content.ToArray();

    // ---- FLCS (+36F570): 24 bytes up to form version 415, the fourth value dropped

    [Theory]
    [InlineData(415)]
    [InlineData(416)]
    public void ContactShadow_FLCS_24BytesUpTo415(ushort version)
    {
        var old = version <= 415;
        var flcs = old ? Cat(Floats(1, 2, 3), U32(0xDEADBEEF), Floats(4, 5)) : Floats(1, 2, 3, 4, 5);
        var written = old ? Cat(Floats(1, 2, 3), U32(0), Floats(4, 5)) : flcs;
        var bytes = AtVersion(Record("STAT", Component("BGSContactShadowComponent_Component", Subrecord("FLCS", flcs))), version);
        foreach (var stat in ReadBoth<IStaticGetter>(bytes, f => Static.CreateFromBinary(f), (s, p) => StaticBinaryOverlay.StaticFactory(s, p)))
        {
            var item = stat.Components.OfType<IContactShadowComponentGetter>().ShouldHaveSingleItem().Items.ShouldHaveSingleItem();
            item.Thickness.ShouldBe(1f);
            item.FadeLength.ShouldBe(2f);
            item.FadeStart.ShouldBe(3f);
            item.MaxDistance.ShouldBe(4f);
            item.ProximityLimit.ShouldBe(5f);
            Sub(w => stat.WriteToBinary(w), "FLCS").ShouldBe(written);
        }
    }

    // ---- ALCH ENIT (+4EF6F0): 20 bytes below form version 296, no consume sound

    [Fact]
    public void Ingestible_ENIT_Below296_Is20Bytes_NoSound()
    {
        var enit = Cat(U32(25), U32(2), U32(0x111), Floats(0.5f), U32(0xDEADBEEF));
        var bytes = AtVersion(Record("ALCH", Subrecord("ENIT", enit)), 295);
        foreach (var item in ReadBoth<IIngestibleGetter>(bytes, f => Ingestible.CreateFromBinary(f), (s, p) => IngestibleBinaryOverlay.IngestibleFactory(s, p)))
        {
            item.Value.ShouldBe(25u);
            ((uint)item.Flags).ShouldBe(2u);
            item.Addiction.FormKey.ID.ShouldBe(0x111u);
            item.AddictionChance.ShouldBe(0.5f);
            item.ConsumeSound.StartEvent.ShouldBe(default(Guid));
            Sub(w => item.WriteToBinary(w), "ENIT").ShouldBe(Cat(U32(25), U32(2), U32(0x111), Floats(0.5f), U32(0)));
        }
    }

    [Fact]
    public void Ingestible_ENIT_From296_HasTheSound()
    {
        var start = new Guid("00112233-4455-6677-8899-AABBCCDDEEFF");
        var enit = Cat(U32(25), U32(2), U32(0x111), Floats(0.5f), start.ToByteArray(), new byte[16], U32(0), U32(0));
        var bytes = AtVersion(Record("ALCH", Subrecord("ENIT", enit)), 296);
        foreach (var item in ReadBoth<IIngestibleGetter>(bytes, f => Ingestible.CreateFromBinary(f), (s, p) => IngestibleBinaryOverlay.IngestibleFactory(s, p)))
        {
            item.AddictionChance.ShouldBe(0.5f);
            item.ConsumeSound.StartEvent.ShouldBe(start);
            Sub(w => item.WriteToBinary(w), "ENIT").ShouldBe(enit);
        }
    }

    // ---- AOPS ANAM (+85A950): seven lengths by form version

    private static byte[] Anam(ushort version, bool skippedBytesSet)
    {
        var parts = new List<byte[]> { new byte[] { 1 } };
        if (version < 527) parts.Add(skippedBytesSet ? U32(0xDEADBEEF) : new byte[4]);
        parts.Add(Cat(U32(5), Zstring("Node")));
        parts.Add(Floats(0.25f, 0.75f));
        if (version < 527) parts.Add(skippedBytesSet ? new byte[] { 9, 9, 9 } : new byte[3]);
        if (version >= 298) parts.Add(U32(0x111));
        if (version >= 310) parts.Add(Floats(10, 20, 30));
        if (version >= 476) parts.Add(Cat(U32(0x222), U32(0x333), Floats(150)));
        if (version >= 521) parts.Add(new byte[] { 1, 1 });
        if (version >= 543) parts.Add(new byte[] { 1 });
        return Cat(parts.ToArray());
    }

    [Theory]
    [InlineData(297, 25)]
    [InlineData(298, 29)]
    [InlineData(309, 29)]
    [InlineData(310, 41)]
    [InlineData(475, 41)]
    [InlineData(476, 53)]
    [InlineData(520, 53)]
    [InlineData(521, 55)]
    [InlineData(526, 55)]
    [InlineData(527, 48)]
    [InlineData(542, 48)]
    [InlineData(543, 49)]
    public void AimOpticalSight_ANAM_LengthByFormVersion(ushort version, int length)
    {
        var anam = Anam(version, skippedBytesSet: true);
        anam.Length.ShouldBe(length);
        var bytes = AtVersion(Record("AOPS", Subrecord("ANAM", anam)), version);
        foreach (var sight in ReadBoth<IAimOpticalSightMarkerGetter>(bytes, f => AimOpticalSightMarker.CreateFromBinary(f), (s, p) => AimOpticalSightMarkerBinaryOverlay.AimOpticalSightMarkerFactory(s, p)))
        {
            sight.ActivateSightOnSightedMode.ShouldBeTrue();
            sight.OpticalSightAttachNode.ShouldBe("Node");
            sight.DelayBeforeSightActivation.ShouldBe(0.25f);
            sight.DelayBeforeSightDeactivation.ShouldBe(0.75f);
            if (version >= 298) sight.OpticalSightLight.FormKey.ID.ShouldBe(0x111u);
            else sight.OpticalSightLight.IsNull.ShouldBeTrue();
            sight.FocalPointDistance.ShouldBe(version >= 310 ? 10f : 0f);
            sight.FocalPointDistanceDuringAiming.ShouldBe(version >= 310 ? 20f : 0f);
            sight.DelayBetweenShots.ShouldBe(version >= 310 ? 30f : 0f);
            if (version >= 476)
            {
                sight.LaserArtObject.FormKey.ID.ShouldBe(0x222u);
                sight.LaserDotArtObject.FormKey.ID.ShouldBe(0x333u);
            }
            else
            {
                sight.LaserArtObject.IsNull.ShouldBeTrue();
                sight.LaserDotArtObject.IsNull.ShouldBeTrue();
            }
            // 200 is what the game's constructor leaves where the file has no value
            sight.MaxLaserPointerDistance.ShouldBe(version >= 476 ? 150f : 200f);
            sight.SightControlsFiringDirection.ShouldBe(version >= 521);
            sight.ActivateSightOnNonSightedMode.ShouldBe(version >= 521);
            sight.ActivateSightOnScopedMode.ShouldBe(version >= 543);
            Sub(w => sight.WriteToBinary(w), "ANAM").ShouldBe(Anam(version, skippedBytesSet: false));
        }
    }

    // ---- RSGD DNAM (+9EED50): 4, 5, 6 or 7 tiers a group

    [Theory]
    [InlineData(247, 4)]
    [InlineData(248, 5)]
    [InlineData(271, 5)]
    [InlineData(272, 6)]
    [InlineData(274, 6)]
    [InlineData(275, 7)]
    public void ResourceGeneration_DNAM_TiersByFormVersion(ushort version, int tiers)
    {
        // A float says where it is: group * 100 + tier * 10 + index
        var dnam = Floats(Enumerable.Range(0, 2).SelectMany(g => Enumerable.Range(0, tiers)
            .SelectMany(t => Enumerable.Range(0, 10).Select(i => (float)(g * 100 + t * 10 + i)))).ToArray());
        dnam.Length.ShouldBe(tiers * 80);
        var bytes = AtVersion(Record("RSGD", Subrecord("RNAM", U32(0x111)), Subrecord("DNAM", dnam)), version);
        foreach (var rsgd in ReadBoth<IResourceGenerationDataGetter>(bytes, f => ResourceGenerationData.CreateFromBinary(f), (s, p) => ResourceGenerationDataBinaryOverlay.ResourceGenerationDataFactory(s, p)))
        {
            var values = rsgd.Items.ShouldHaveSingleItem().GenerationData;
            values.Biome.Common.VeinNodesMin.ShouldBe(0f);
            values.Biome.Uncommon.VeinNodesMax.ShouldBe(11f);
            values.Biome.Exotic.Blobbiness.ShouldBe(39f);
            values.Cell.Common.VeinNodesMin.ShouldBe(100f);
            values.Cell.Rare.NodeSizeMin.ShouldBe(122f);
            values.Cell.Exotic.Blobbiness.ShouldBe(139f);
            values.Biome.Unique.VeinNodesMin.ShouldBe(tiers > 4 ? 40f : 0f);
            values.Cell.Unique.VeinNodesMax.ShouldBe(tiers > 4 ? 141f : 0f);
            values.Biome.Special.NodeSizeMin.ShouldBe(tiers > 5 ? 52f : 0f);
            values.Cell.Special.NodeSizeMax.ShouldBe(tiers > 5 ? 153f : 0f);
            values.Biome.Everywhere.SegmentLengthMin.ShouldBe(tiers > 6 ? 64f : 0f);
            values.Cell.Everywhere.Blobbiness.ShouldBe(tiers > 6 ? 169f : 0f);
            Sub(w => rsgd.WriteToBinary(w), "DNAM").ShouldBe(dnam);
        }
    }

    // ---- BUO4 (+45B9F0): an item of 32, 36, 72, 76, 160, 76 or 36 bytes

    [Theory]
    [InlineData(181, 32)]
    [InlineData(182, 36)]
    [InlineData(342, 36)]
    [InlineData(343, 72)]
    [InlineData(379, 72)]
    [InlineData(380, 76)]
    [InlineData(450, 76)]
    [InlineData(451, 160)]
    [InlineData(452, 160)]
    [InlineData(453, 76)]
    [InlineData(468, 76)]
    [InlineData(469, 36)]
    public void Blueprint_BUO4_ItemSizeByFormVersion(ushort version, int size)
    {
        BlueprintComponentItem.Length(version).ShouldBe(size);
        byte[] Item(uint n)
        {
            var item = Cat(U32(0x100 + n), U32(0x200 + n), Floats(1, 2, 3, 4, 5, 6));
            if (size >= 36) item = Cat(item, U32(7 + n));
            if (size >= 72) item = Cat(item, Floats(11, 12, 13, 14, 15, 16, 17, 18, 19));
            if (size >= 76) item = Cat(item, U32(5));
            if (size == 160) item = Cat(item, new byte[84]);
            item.Length.ShouldBe(size);
            return item;
        }
        var buo4 = Cat(Item(0), Item(1));
        var bytes = AtVersion(Record("GBFM", Component("Blueprint_Component", Subrecord("BUO4", buo4))), version);
        foreach (var form in ReadBoth<IGenericBaseFormGetter>(bytes, f => GenericBaseForm.CreateFromBinary(f), (s, p) => GenericBaseFormBinaryOverlay.GenericBaseFormFactory(s, p)))
        {
            var items = form.Components.OfType<IBlueprintComponentGetter>().ShouldHaveSingleItem().Items.ShouldNotBeNull();
            items.Count.ShouldBe(2);
            for (int i = 0; i < 2; i++)
            {
                items[i].BaseItem.FormKey.ID.ShouldBe(0x100u + (uint)i);
                items[i].ConstructionObject.FormKey.ID.ShouldBe(0x200u + (uint)i);
                items[i].Position.ShouldBe(new P3Float(1, 2, 3));
                items[i].Rotation.ShouldBe(new P3Float(4, 5, 6));
                items[i].PartID.ShouldBe(size >= 36 ? 7u + (uint)i : 0u);
                items[i].OldValue1.ShouldBe(size >= 72 ? new P3Float(11, 12, 13) : default);
                items[i].OldValue2.ShouldBe(size >= 72 ? new P3Float(14, 15, 16) : default);
                items[i].OldValue3.ShouldBe(size >= 72 ? new P3Float(17, 18, 19) : default);
                items[i].OldValueFlags.ShouldBe(size >= 76 ? 5u : 0u);
            }
            Sub(w => form.WriteToBinary(w), "BUO4").ShouldBe(buo4);
        }
    }

    // ---- BIOM BTPS (+9DF850, +9E1CC0): the first six items reversed below 458, 24-byte items below 385

    [Theory]
    [InlineData(384)]
    [InlineData(385)]
    [InlineData(457)]
    [InlineData(458)]
    public void Biome_BTPS_OrderAndItemSizeByFormVersion(ushort version)
    {
        var small = version < 385;
        // A float says where it is in the file: item * 10 + index
        byte[] Item(int i, bool skippedBytesSet) => small
            ? Cat(Floats(i * 10, i * 10 + 1, i * 10 + 2, i * 10 + 3), skippedBytesSet ? Hex("DEADBEEFDEADBEEF") : new byte[8])
            : Floats(Enumerable.Range(0, 8).Select(f => (float)(i * 10 + f)).ToArray());
        var btps = Cat(Enumerable.Range(0, 7).Select(i => Item(i, true)).ToArray());
        btps.Length.ShouldBe(small ? 168 : 224);
        var bytes = AtVersion(Record("BIOM", Subrecord("BTPS", btps)), version);
        foreach (var biome in ReadBoth<IBiomeGetter>(bytes, f => Biome.CreateFromBinary(f), (s, p) => BiomeBinaryOverlay.BiomeFactory(s, p)))
        {
            var s = biome.TerrainSettings;
            IBiomeBTPSItemGetter[] inFile = version < 458
                ? [s.Solid, s.Talus, s.FlatInner, s.FlatOuter, s.Flow, s.Base, s.Path]
                : [s.Base, s.Flow, s.FlatOuter, s.FlatInner, s.Talus, s.Solid, s.Path];
            for (int i = 0; i < 7; i++)
            {
                inFile[i].NoiseOffsetU.ShouldBe(i * 10f);
                inFile[i].NoiseOffsetV.ShouldBe(i * 10f + 1);
                inFile[i].NoiseScaleU.ShouldBe(i * 10f + 2);
                inFile[i].NoiseScaleV.ShouldBe(i * 10f + 3);
                // The 24-byte item has no more: the game's constructor leaves 0, 1, 0, 1
                inFile[i].NoiseRemapLow.ShouldBe(small ? 0f : i * 10f + 4);
                inFile[i].NoiseRemapHigh.ShouldBe(small ? 1f : i * 10f + 5);
                inFile[i].AlternateDataContributionMin.ShouldBe(small ? 0f : i * 10f + 6);
                inFile[i].AlternateDataContributionMax.ShouldBe(small ? 1f : i * 10f + 7);
            }
            Sub(w => biome.WriteToBinary(w), "BTPS").ShouldBe(Cat(Enumerable.Range(0, 7).Select(i => Item(i, false)).ToArray()));
        }
    }

    // ---- MOLM (+5EF850): swaps from form version 259, with a skipped second list from 279 to 348; below 259 the
    // model's material permutations (238 to 258 counted and named, 206 to 237 one unnamed, below 206 with a path)

    private static byte[] U16(ushort value) => BitConverter.GetBytes(value);
    private static byte[] Str(string s) => Cat(U16((ushort)s.Length), Encoding.ASCII.GetBytes(s));
    private static byte[] MaterialId => Cat(U32(0x11), Encoding.ASCII.GetBytes("mat\0"), U32(0x22));

    private static IEnumerable<IStaticGetter> ReadStatic(byte[] molm, ushort version) =>
        ReadBoth<IStaticGetter>(AtVersion(Record("STAT", Subrecord("MODL", Zstring("a.nif")), Subrecord("MOLM", molm)), version),
            f => Static.CreateFromBinary(f), (s, p) => StaticBinaryOverlay.StaticFactory(s, p));

    [Theory]
    [InlineData(259)]
    [InlineData(575)]
    public void Model_MOLM_Swaps(ushort version)
    {
        var molm = Cat(U16(1), U32(0x111));
        foreach (var stat in ReadStatic(molm, version))
        {
            stat.Model!.MaterialSwaps!.Single().FormKey.ID.ShouldBe(0x111u);
            stat.Model.MaterialPermutations.ShouldBeNull();
            Sub(w => stat.WriteToBinary(w), "MOLM").ShouldBe(molm);
        }
    }

    [Fact]
    public void Model_MOLM_SecondListSkipped_279To348()
    {
        var molm = Cat(U16(1), U32(0x111), U16(2), U32(0xAAAA), U32(0xBBBB));
        foreach (var stat in ReadStatic(molm, 300))
        {
            stat.Model!.MaterialSwaps!.Single().FormKey.ID.ShouldBe(0x111u);
            Sub(w => stat.WriteToBinary(w), "MOLM").ShouldBe(Cat(U16(1), U32(0x111), U16(0)));
        }
    }

    [Fact]
    public void Model_MOLM_NamedPermutations_238To258()
    {
        var molm = Cat(U16(1), Str("default"), U16(1), Str("mesh:0"), MaterialId);
        foreach (var stat in ReadStatic(molm, 0xEE))
        {
            stat.Model!.MaterialSwaps.ShouldBeNull();
            var permutation = stat.Model.MaterialPermutations!.Single();
            permutation.Name.ShouldBe("default");
            var entry = permutation.Materials.Single();
            entry.MeshPart.ShouldBe("mesh:0");
            entry.FileHash.ShouldBe(0x11u);
            entry.Extension.ShouldBe("mat");
            entry.FolderHash.ShouldBe(0x22u);
            Sub(w => stat.WriteToBinary(w), "MOLM").ShouldBe(molm);
        }
    }

    [Fact]
    public void Model_MOLM_OneUnnamedPermutation_206To237()
    {
        var molm = Cat(U16(1), Str("mesh:0"), MaterialId);
        foreach (var stat in ReadStatic(molm, 0xCE))
        {
            var permutation = stat.Model!.MaterialPermutations!.Single();
            permutation.Name.ShouldBe(string.Empty);
            permutation.Materials.Single().FolderHash.ShouldBe(0x22u);
            Sub(w => stat.WriteToBinary(w), "MOLM").ShouldBe(molm);
        }
    }

    [Fact]
    public void Model_MOLM_MaterialPath_Below206()
    {
        var molm = Cat(U16(1), Str("mesh:0"), Str("materials\\a.mat"));
        foreach (var stat in ReadStatic(molm, 0xCD))
        {
            var entry = stat.Model!.MaterialPermutations!.Single().Materials.Single();
            entry.MeshPart.ShouldBe("mesh:0");
            entry.MaterialPath.ShouldBe("materials\\a.mat");
            Sub(w => stat.WriteToBinary(w), "MOLM").ShouldBe(molm);
        }
    }

    [Theory]
    [InlineData(575)]
    [InlineData(0xEE)]
    public void ArmorAddon_MLM2_KeepsItsType(ushort version)
    {
        var old = version < 259;
        var mlm2 = old ? Cat(U16(1), Str("default"), U16(1), Str("mesh:0"), MaterialId) : Cat(U16(1), U32(0x111));
        var bytes = AtVersion(Record("ARMA", Subrecord("MOD3", Zstring("f.nif")), Subrecord("MLM2", mlm2)), version);
        foreach (var arma in ReadBoth<IArmorAddonGetter>(bytes, f => ArmorAddon.CreateFromBinary(f), (s, p) => ArmorAddonBinaryOverlay.ArmorAddonFactory(s, p)))
        {
            var female = arma.WorldModel!.Female!;
            if (old) female.MaterialPermutations!.Single().Name.ShouldBe("default");
            else female.MaterialSwaps!.Single().FormKey.ID.ShouldBe(0x111u);
            Sub(w => arma.WriteToBinary(w), "MLM2").ShouldBe(mlm2);
        }
    }

    // ---- ENCH ENIT (+4F7EC0, CK +33145B0): at any size but 27 the three enums take four bytes each, the low byte kept

    [Fact]
    public void ObjectEffect_ENIT_36Bytes_EnumsTakeFourBytes_WrittenAs27()
    {
        var enit = Cat(U32(11), U32(4), U32(0xAABBCC01), U32(7), U32(0x11223302), U32(0x44556606), Floats(1.5f), U32(0x111), U32(0x222));
        enit.Length.ShouldBe(36);
        var bytes = Record("ENCH", Subrecord("ENIT", enit));
        foreach (var ench in ReadBoth<IObjectEffectGetter>(bytes, f => ObjectEffect.CreateFromBinary(f), (s, p) => ObjectEffectBinaryOverlay.ObjectEffectFactory(s, p)))
        {
            ench.EnchantmentCost.ShouldBe(11);
            ench.Flags.ShouldBe(ObjectEffect.Flag.ExtendDurationOnRecast);
            ((int)ench.CastType).ShouldBe(1);
            ench.EnchantmentAmount.ShouldBe(7);
            ((int)ench.TargetType).ShouldBe(2);
            ench.EnchantType.ShouldBe(ObjectEffect.EnchantTypeEnum.Enchantment);
            ench.ChargeTime.ShouldBe(1.5f);
            ench.BaseEnchantment.FormKey.ID.ShouldBe(0x111u);
            ench.WornRestrictions.FormKey.ID.ShouldBe(0x222u);
            var written = Sub(w => ench.WriteToBinary(w), "ENIT");
            written.Length.ShouldBe(ObjectEffect.DataLength);
            written.ShouldBe(Cat(U32(11), U32(4), new byte[] { 1 }, U32(7), new byte[] { 2, 6 }, Floats(1.5f), U32(0x111), U32(0x222)));
        }
    }

    // ---- SPEL SPIT (+4FCFF0): at any size but 27 the three enums take four bytes each, the low byte kept

    [Fact]
    public void Spell_SPIT_36Bytes_EnumsTakeFourBytes_WrittenAs27()
    {
        var spit = Cat(U32(50), U32(1), U32(0xAABBCC02), Floats(1.5f), U32(0x11223301), U32(0x44556602), Floats(2.5f, 3.5f), U32(0x111));
        spit.Length.ShouldBe(36);
        var bytes = Record("SPEL", Subrecord("SPIT", spit));
        foreach (var spell in ReadBoth<ISpellGetter>(bytes, f => Spell.CreateFromBinary(f), (s, p) => SpellBinaryOverlay.SpellFactory(s, p)))
        {
            spell.BaseCost.ShouldBe(50u);
            spell.Flags.ShouldBe(Spell.Flag.ManualCostCalc);
            spell.Type.ShouldBe(Spell.SpellType.Power);
            spell.ChargeTime.ShouldBe(1.5f);
            ((int)spell.CastType).ShouldBe(1);
            ((int)spell.TargetType).ShouldBe(2);
            spell.CastDuration.ShouldBe(2.5f);
            spell.Range.ShouldBe(3.5f);
            spell.CastingPerk.FormKey.ID.ShouldBe(0x111u);
            var written = Sub(w => spell.WriteToBinary(w), "SPIT");
            written.Length.ShouldBe(Spell.DataLength);
            written.ShouldBe(Cat(U32(50), U32(1), new byte[] { 2 }, Floats(1.5f), new byte[] { 1, 2 }, Floats(2.5f, 3.5f), U32(0x111)));
        }
    }

    [Fact]
    public void Spell_SPIT_27Bytes_AsStored()
    {
        var spit = Cat(U32(50), U32(1), new byte[] { 2 }, Floats(1.5f), new byte[] { 1, 2 }, Floats(2.5f, 3.5f), U32(0x111));
        spit.Length.ShouldBe(27);
        var bytes = Record("SPEL", Subrecord("SPIT", spit));
        foreach (var spell in ReadBoth<ISpellGetter>(bytes, f => Spell.CreateFromBinary(f), (s, p) => SpellBinaryOverlay.SpellFactory(s, p)))
        {
            spell.Type.ShouldBe(Spell.SpellType.Power);
            spell.ChargeTime.ShouldBe(1.5f);
            ((int)spell.CastType).ShouldBe(1);
            ((int)spell.TargetType).ShouldBe(2);
            spell.CastDuration.ShouldBe(2.5f);
            spell.Range.ShouldBe(3.5f);
            spell.CastingPerk.FormKey.ID.ShouldBe(0x111u);
            Sub(w => spell.WriteToBinary(w), "SPIT").ShouldBe(spit);
        }
    }
}
