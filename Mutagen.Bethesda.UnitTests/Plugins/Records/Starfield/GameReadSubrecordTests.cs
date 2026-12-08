using System.Text;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Binary.Headers;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Mutagen.Bethesda.Plugins.Meta;
using Mutagen.Bethesda.Starfield;
using Noggog;
using Shouldly;
using Xunit;
using static Mutagen.Bethesda.UnitTests.Plugins.Records.Starfield.StarfieldTestRecords;

namespace Mutagen.Bethesda.UnitTests.Plugins.Records.Starfield;

// Subrecords the game's loaders read that no plugin in the Data folder has (review roundtrip/overnight/ue). Each is
// written from an object, checked in the bytes as the loader reads it, and read back with both readers.
public class GameReadSubrecordTests
{
    private static FormKey Key(uint id) => new(TestModKey, id);
    private static byte[] Floats(params float[] values) => values.SelectMany(BitConverter.GetBytes).ToArray();
    private static byte[] U32(uint value) => BitConverter.GetBytes(value);
    private static byte[] Cat(params byte[][] parts) => parts.SelectMany(x => x).ToArray();
    private static byte[] Zstring(string s) => Encoding.ASCII.GetBytes(s + "\0");

    private static MajorRecordFrame Written(IBinaryItem item) => GameConstants.Starfield.MajorRecord(Write(w => item.WriteToBinary(w)));
    private static byte[] Sub(MajorRecordFrame record, string sig) => record.FindSubrecord(new RecordType(sig)).Content.ToArray();
    private static byte[][] Subs(MajorRecordFrame record, string sig) =>
        record.EnumerateSubrecords().Where(s => s.RecordType.Type == sig).Select(s => s.Content.ToArray()).ToArray();
    private static byte[] All(MajorRecordFrame record) => record.HeaderAndContentData.ToArray();

    [Fact]
    public void Furniture_NAM0_And_APGD()
    {
        var furniture = new Furniture(Key(0x800), StarfieldRelease.Starfield) { NAM0 = 0x00030000 };
        var value = new AttachParentSlotGroup { Group = 9 };
        value.Keyword.SetTo(Key(0x111));
        furniture.AttachParentSlotGroups = new() { value };
        var written = Written(furniture);
        Sub(written, "NAM0").ShouldBe(U32(0x00030000));
        Sub(written, "APGD").ShouldBe(Cat(U32(0x111), U32(9)));
        foreach (var read in ReadBoth<IFurnitureGetter>(All(written), f => Furniture.CreateFromBinary(f), (s, p) => FurnitureBinaryOverlay.FurnitureFactory(s, p)))
        {
            read.NAM0.ShouldBe(0x00030000u);
            var one = read.AttachParentSlotGroups.ShouldNotBeNull().ShouldHaveSingleItem();
            one.Keyword.FormKey.ID.ShouldBe(0x111u);
            one.Group.ShouldBe(9u);
        }
    }

    [Fact]
    public void Npc_CRET_And_Quest_XNAM()
    {
        var npc = new Npc(Key(0x800), StarfieldRelease.Starfield) { CRET = 0x01020304 };
        var written = Written(npc);
        Sub(written, "CRET").ShouldBe(U32(0x01020304));
        foreach (var read in ReadBoth<INpcGetter>(All(written), f => Npc.CreateFromBinary(f), (s, p) => NpcBinaryOverlay.NpcFactory(s, p)))
        {
            read.CRET.ShouldBe(0x01020304u);
        }

        var quest = new Quest(Key(0x801), StarfieldRelease.Starfield);
        quest.QuestCompletionXp.SetTo(Key(0x222));
        var writtenQuest = Written(quest);
        Sub(writtenQuest, "XNAM").ShouldBe(U32(0x222));
        foreach (var read in ReadBoth<IQuestGetter>(All(writtenQuest), f => Quest.CreateFromBinary(f), (s, p) => QuestBinaryOverlay.QuestFactory(s, p)))
        {
            read.QuestCompletionXp.FormKey.ID.ShouldBe(0x222u);
        }
    }

    // JNAM sits between BDST and BDED: its presence is what the game takes
    [Fact]
    public void Planet_JNAM_InsideTheBodyBlock()
    {
        var planet = new Planet(Key(0x800), StarfieldRelease.Starfield) { DynamicData = 0 };
        var written = Written(planet);
        var sigs = written.EnumerateSubrecords().Select(s => s.RecordType.Type).ToList();
        sigs.IndexOf("JNAM").ShouldBeGreaterThan(sigs.IndexOf("BDST"));
        sigs.IndexOf("JNAM").ShouldBeLessThan(sigs.IndexOf("BDED"));
        Sub(written, "JNAM").ShouldBe(new byte[] { 0 });
        foreach (var read in ReadBoth<IPlanetGetter>(All(written), f => Planet.CreateFromBinary(f), (s, p) => PlanetBinaryOverlay.PlanetFactory(s, p)))
        {
            read.DynamicData.ShouldBe((byte)0);
        }
        var without = Written(new Planet(Key(0x801), StarfieldRelease.Starfield));
        without.EnumerateSubrecords().Any(s => s.RecordType.Type == "JNAM").ShouldBeFalse();
    }

    [Fact]
    public void SnapTemplate_HNAM_And_GNAM()
    {
        var template = new SnapTemplate(Key(0x800), StarfieldRelease.Starfield) { OriginOverride = new P3Float(1, 2, 3) };
        template.SnapTemplateBehavior.SetTo(Key(0x111));
        var written = Written(template);
        Sub(written, "HNAM").ShouldBe(U32(0x111));
        Sub(written, "GNAM").ShouldBe(Floats(1, 2, 3));
        foreach (var read in ReadBoth<ISnapTemplateGetter>(All(written), f => SnapTemplate.CreateFromBinary(f), (s, p) => SnapTemplateBinaryOverlay.SnapTemplateFactory(s, p)))
        {
            read.SnapTemplateBehavior.FormKey.ID.ShouldBe(0x111u);
            read.OriginOverride.ShouldBe(new P3Float(1, 2, 3));
        }
    }

    // WLEV is a pair: four bytes (north-west cell and size), then one byte a cell
    [Fact]
    public void Worldspace_WCTR_And_TheWLEVPair()
    {
        var world = new Worldspace(Key(0x800), StarfieldRelease.Starfield)
        {
            FixedDimensionsCenterCell = new P2Int16(-3, 4),
            DefaultLevelData = new WorldspaceDefaultLevelData
            {
                NorthWestCellX = -2,
                NorthWestCellY = 5,
                Width = 3,
                Height = 2,
                CellData = new byte[] { 1, 2, 3, 4, 5, 9 },
            },
        };
        var written = Written(world);
        Sub(written, "WCTR").ShouldBe(new byte[] { 0xFD, 0xFF, 0x04, 0x00 });
        var wlev = Subs(written, "WLEV");
        wlev.Length.ShouldBe(2);
        wlev[0].ShouldBe(new byte[] { 0xFE, 0x05, 0x03, 0x02 });
        wlev[1].ShouldBe(new byte[] { 1, 2, 3, 4, 5, 9 });
        var sigs = written.EnumerateSubrecords().Select(s => s.RecordType.Type).ToList();
        (sigs.LastIndexOf("WLEV") - sigs.IndexOf("WLEV")).ShouldBe(1);
        foreach (var read in ReadBoth<IWorldspaceGetter>(All(written), f => Worldspace.CreateFromBinary(f), (s, p) => WorldspaceBinaryOverlay.WorldspaceFactory(s, p)))
        {
            read.FixedDimensionsCenterCell.ShouldBe(new P2Int16(-3, 4));
            var level = read.DefaultLevelData.ShouldNotBeNull();
            level.NorthWestCellX.ShouldBe((sbyte)-2);
            level.NorthWestCellY.ShouldBe((sbyte)5);
            level.Width.ShouldBe((byte)3);
            level.Height.ShouldBe((byte)2);
            level.CellData.ToArray().ShouldBe(new byte[] { 1, 2, 3, 4, 5, 9 });
        }
    }

    [Fact]
    public void IdleAnimation_NNAM_Resource_ENAM_Message_ICON_SNAM()
    {
        var idle = new IdleAnimation(Key(0x800), StarfieldRelease.Starfield) { NameUnlocalized = "Wave" };
        var writtenIdle = Written(idle);
        Sub(writtenIdle, "NNAM").ShouldBe(Zstring("Wave"));
        foreach (var read in ReadBoth<IIdleAnimationGetter>(All(writtenIdle), f => IdleAnimation.CreateFromBinary(f), (s, p) => IdleAnimationBinaryOverlay.IdleAnimationFactory(s, p)))
        {
            read.NameUnlocalized.ShouldBe("Wave");
        }

        var resource = new Resource(Key(0x801), StarfieldRelease.Starfield) { VeinsHaveRoundedEndPoints = true };
        var writtenResource = Written(resource);
        Sub(writtenResource, "ENAM").Length.ShouldBe(0);
        foreach (var read in ReadBoth<IResourceGetter>(All(writtenResource), f => Resource.CreateFromBinary(f), (s, p) => ResourceBinaryOverlay.ResourceFactory(s, p)))
        {
            read.VeinsHaveRoundedEndPoints.ShouldBeTrue();
        }
        Written(new Resource(Key(0x802), StarfieldRelease.Starfield))
            .EnumerateSubrecords().Any(s => s.RecordType.Type == "ENAM").ShouldBeFalse();

        var message = new Message(Key(0x803), StarfieldRelease.Starfield) { Icon = "icons\\a.dds", Swf = "menu.swf" };
        var writtenMessage = Written(message);
        Sub(writtenMessage, "ICON").ShouldBe(Zstring("icons\\a.dds"));
        Sub(writtenMessage, "SNAM").ShouldBe(Zstring("menu.swf"));
        foreach (var read in ReadBoth<IMessageGetter>(All(writtenMessage), f => Message.CreateFromBinary(f), (s, p) => MessageBinaryOverlay.MessageFactory(s, p)))
        {
            read.Icon.ShouldBe("icons\\a.dds");
            read.Swf.ShouldBe("menu.swf");
        }
    }

    // FNAM: 15 strings (a 4-byte length that counts the terminator, nothing after a zero length) and 28 4-byte values
    [Fact]
    public void Star_GNAM_CNAM_FNAM_SNAM_HNAM()
    {
        var star = new Star(Key(0x800), StarfieldRelease.Starfield)
        {
            GalaxyData = new GalaxyData { StarId = 1, PrimaryPlanetId = 2, PlanetId = 3 },
            OrbitedData = new StarOrbitedData { GravityWell = 1.5, MassInKg = 2, RadiusInKm = 3, SurfaceGravity = 4 },
            GalaxyTableRow = new StarGalaxyTableRow
            {
                CatalogueId = "HD 1",
                SpectralClass = "G2",
                Magnitude = 4.5f,
                InnerHabitableZone = 1,
                OuterHabitableZone = 2,
                HIP = 71683,
                TemperatureInK = 5790,
                CompanionDistanceAu = 0.5f,
                Constellation = "Cen",
            },
        };
        star.BinaryStar.SetTo(Key(0x111));
        star.TimeOfDayData.SetTo(Key(0x222));
        var written = Written(star);
        Sub(written, "GNAM").ShouldBe(Cat(U32(1), U32(2), U32(3)));
        Sub(written, "CNAM").ShouldBe(Cat(BitConverter.GetBytes(1.5), Floats(2, 3, 4)));
        Sub(written, "SNAM").ShouldBe(U32(0x111));
        Sub(written, "HNAM").ShouldBe(U32(0x222));
        var fnam = Sub(written, "FNAM");
        // 12 empty strings, "Cen", "HD 1" and "G2" with their terminators, then the 28 values
        fnam.Length.ShouldBe(15 * 4 + 4 + 5 + 3 + 28 * 4);
        var strings = Cat(new byte[8], U32(4), Zstring("Cen"), U32(5), Zstring("HD 1"), new byte[16], U32(3), Zstring("G2"), new byte[24]);
        fnam.AsSpan(0, strings.Length).ToArray().ShouldBe(strings);
        var values = fnam.AsSpan(strings.Length).ToArray();
        BitConverter.ToSingle(values, 0).ShouldBe(4.5f);
        BitConverter.ToSingle(values, 4).ShouldBe(0.5f);
        BitConverter.ToSingle(values, 8 * 4).ShouldBe(1f);
        BitConverter.ToSingle(values, 12 * 4).ShouldBe(2f);
        BitConverter.ToUInt32(values, 25 * 4).ShouldBe(71683u);
        BitConverter.ToUInt32(values, 27 * 4).ShouldBe(5790u);
        foreach (var read in ReadBoth<IStarGetter>(All(written), f => Star.CreateFromBinary(f), (s, p) => StarBinaryOverlay.StarFactory(s, p)))
        {
            read.GalaxyData.ShouldNotBeNull().PlanetId.ShouldBe(3u);
            var orbited = read.OrbitedData.ShouldNotBeNull();
            orbited.GravityWell.ShouldBe(1.5);
            orbited.SurfaceGravity.ShouldBe(4f);
            var row = read.GalaxyTableRow.ShouldNotBeNull();
            row.CatalogueId.ShouldBe("HD 1");
            row.SpectralClass.ShouldBe("G2");
            row.Magnitude.ShouldBe(4.5f);
            row.CompanionDistanceAu.ShouldBe(0.5f);
            row.Constellation.ShouldBe("Cen");
            row.InnerHabitableZone.ShouldBe(1f);
            row.OuterHabitableZone.ShouldBe(2f);
            row.HIP.ShouldBe(71683u);
            row.TemperatureInK.ShouldBe(5790u);
            read.BinaryStar.FormKey.ID.ShouldBe(0x111u);
            read.TimeOfDayData.FormKey.ID.ShouldBe(0x222u);
        }
    }

    [Fact]
    public void PersistentIds_PRID_SixteenByteEntries()
    {
        var form = new PersistentIdsForm(Key(0x800), StarfieldRelease.Starfield);
        var item = new PERSOldItem { Dir = 1, File = 2, Ext = 3 };
        item.Record.SetTo(Key(0x111));
        form.OldItems = new() { item };
        var written = Written(form);
        Sub(written, "PRID").ShouldBe(Cat(U32(0x111), U32(1), U32(2), U32(3)));
        foreach (var read in ReadBoth<IPersistentIdsFormGetter>(All(written), f => PersistentIdsForm.CreateFromBinary(f), (s, p) => PersistentIdsFormBinaryOverlay.PersistentIdsFormFactory(s, p)))
        {
            var one = read.OldItems.ShouldNotBeNull().ShouldHaveSingleItem();
            one.Record.FormKey.ID.ShouldBe(0x111u);
            one.Dir.ShouldBe(1u);
            one.File.ShouldBe(2u);
            one.Ext.ShouldBe(3u);
        }
    }

    // Region data follows its RDAT: type 4 (map) with RDMP, type 7 (sound) with RDMO and one RDSN a sound
    [Fact]
    public void Region_MapData_RDMP_SoundData_RDMO_RDSN()
    {
        var region = new Region(Key(0x800), StarfieldRelease.Starfield)
        {
            Map = new RegionMap { Name = "Plains" },
            Sounds = new RegionSounds(),
        };
        region.Sounds.Music.SetTo(Key(0x111));
        var sound = new RegionSound { Unused = 0x3F000000 };
        sound.Sound.SetTo(Key(0x222));
        sound.Keywords.Add(Key(0x333).ToLink<IKeywordGetter>());
        sound.Keywords.Add(Key(0x334).ToLink<IKeywordGetter>());
        region.Sounds.Sounds.Add(sound);
        region.Sounds.Sounds.Add(new RegionSound { Unused = 7 });
        var written = Written(region);
        var rdat = Subs(written, "RDAT");
        rdat.Length.ShouldBe(2);
        BitConverter.ToUInt32(rdat[0], 0).ShouldBe(4u);
        BitConverter.ToUInt32(rdat[1], 0).ShouldBe(7u);
        Sub(written, "RDMP").ShouldBe(Zstring("Plains"));
        Sub(written, "RDMO").ShouldBe(U32(0x111));
        var rdsn = Subs(written, "RDSN");
        rdsn.Length.ShouldBe(2);
        rdsn[0].ShouldBe(Cat(U32(0x222), U32(2), U32(0x333), U32(0x334), U32(0x3F000000)));
        rdsn[1].ShouldBe(Cat(U32(0), U32(0), U32(7)));
        foreach (var read in ReadBoth<IRegionGetter>(All(written), f => Region.CreateFromBinary(f), (s, p) => RegionBinaryOverlay.RegionFactory(s, p)))
        {
            read.Weather.ShouldBeNull();
            read.Map.ShouldNotBeNull().Name!.String.ShouldBe("Plains");
            read.Map!.DataType.ShouldBe(RegionData.RegionDataType.Map);
            var sounds = read.Sounds.ShouldNotBeNull();
            sounds.Music.FormKey.ID.ShouldBe(0x111u);
            sounds.Sounds.Count.ShouldBe(2);
            sounds.Sounds[0].Sound.FormKey.ID.ShouldBe(0x222u);
            sounds.Sounds[0].Keywords.Select(k => k.FormKey.ID).ShouldBe(new uint[] { 0x333, 0x334 });
            sounds.Sounds[0].Unused.ShouldBe(0x3F000000u);
            sounds.Sounds[1].Keywords.Count.ShouldBe(0);
            sounds.Sounds[1].Unused.ShouldBe(7u);
        }
    }

    [Fact]
    public void Components_BLUN_BLUS_LOD_APGD()
    {
        var form = new GenericBaseForm(Key(0x800), StarfieldRelease.Starfield);
        form.Components.Add(new BlueprintComponent
        {
            Name = "Frontier",
            Wires = new()
            {
                new BlueprintComponentBLUSItem { Start = new P3Float(1, 2, 3), End = new P3Float(4, 5, 6) },
                new BlueprintComponentBLUSItem { Start = new P3Float(7, 8, 9), End = new P3Float(10, 11, 12) },
            },
        });
        form.Components.Add(new LodOwnerComponent
        {
            SettingsTemplate = "Impostor",
            SettingsTemplateType = LodOwnerComponent.SettingsTemplateTypeEnum.Remeshing,
            DistantLodLevelCount = 3,
            DistantLodMeshes = new DistantLodMeshes { Level0 = "a.nif", Level3 = "d.nif" },
        });
        var slots = new AttachParentArrayComponent { SlotGroups = new() };
        var value = new AttachParentSlotGroup { Group = 4 };
        value.Keyword.SetTo(Key(0x111));
        slots.SlotGroups.Add(value);
        form.Components.Add(slots);
        var written = Written(form);
        Sub(written, "BLUN").ShouldBe(Zstring("Frontier"));
        Sub(written, "BLUS").ShouldBe(Floats(1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12));
        Sub(written, "LODD").ShouldBe(Zstring("Impostor"));
        Sub(written, "LODP").ShouldBe(U32(2));
        Sub(written, "LODL").ShouldBe(U32(3));
        var mnam = Sub(written, "MNAM");
        mnam.Length.ShouldBe(4 * 260);
        mnam.AsSpan(0, 6).ToArray().ShouldBe(Zstring("a.nif"));
        mnam.AsSpan(260, 260).ToArray().ShouldAllBe(b => b == 0);
        mnam.AsSpan(3 * 260, 6).ToArray().ShouldBe(Zstring("d.nif"));
        Sub(written, "APGD").ShouldBe(Cat(U32(0x111), U32(4)));
        foreach (var read in ReadBoth<IGenericBaseFormGetter>(All(written), f => GenericBaseForm.CreateFromBinary(f), (s, p) => GenericBaseFormBinaryOverlay.GenericBaseFormFactory(s, p)))
        {
            var blueprint = read.Components.OfType<IBlueprintComponentGetter>().ShouldHaveSingleItem();
            blueprint.Name.ShouldBe("Frontier");
            var blus = blueprint.Wires.ShouldNotBeNull();
            blus.Count.ShouldBe(2);
            blus[1].Start.ShouldBe(new P3Float(7, 8, 9));
            blus[1].End.ShouldBe(new P3Float(10, 11, 12));
            var lod = read.Components.OfType<ILodOwnerComponentGetter>().ShouldHaveSingleItem();
            lod.SettingsTemplate.ShouldBe("Impostor");
            lod.SettingsTemplateType.ShouldBe(LodOwnerComponent.SettingsTemplateTypeEnum.Remeshing);
            lod.DistantLodLevelCount.ShouldBe(3u);
            var meshes = lod.DistantLodMeshes.ShouldNotBeNull();
            meshes.Level0.ShouldBe("a.nif");
            meshes.Level1.ShouldBe("");
            meshes.Level3.ShouldBe("d.nif");
            var one = read.Components.OfType<IAttachParentArrayComponentGetter>().ShouldHaveSingleItem().SlotGroups.ShouldNotBeNull().ShouldHaveSingleItem();
            one.Keyword.FormKey.ID.ShouldBe(0x111u);
            one.Group.ShouldBe(4u);
        }
    }

    // CREA is a list of its own beside the template actors (roundtrip/overnight/uk-a), written after TPTA and before
    // CRET, as the Creation Kit writes them (CK +F2F670; roundtrip/overnight/uk-q)
    [Fact]
    public void Npc_CREA_BeforeCRET()
    {
        var npc = new Npc(Key(0x800), StarfieldRelease.Starfield) { CRET = 0x2, TemplateActors = new TemplateActors() };
        npc.CREA = new();
        for (uint i = 0; i < 8; i++) npc.CREA.Add(new FormLink<INpcTemplateTargetGetter>(Key(0x300 + i)));
        var written = Written(npc);
        Sub(written, "CREA").ShouldBe(Enumerable.Range(0, 8).SelectMany(i => U32((uint)(0x300 + i))).ToArray());
        var order = written.EnumerateSubrecords().Select(x => x.RecordType.Type).ToList();
        order.IndexOf("CREA").ShouldBeLessThan(order.IndexOf("CRET"));
        order.IndexOf("TPTA").ShouldBeGreaterThanOrEqualTo(0);
        order.IndexOf("TPTA").ShouldBeLessThan(order.IndexOf("CREA"));
        foreach (var read in ReadBoth<INpcGetter>(All(written), f => Npc.CreateFromBinary(f), (s, p) => NpcBinaryOverlay.NpcFactory(s, p)))
        {
            var list = read.CREA.ShouldNotBeNull();
            list.Count.ShouldBe(8);
            list[7].FormKey.ID.ShouldBe(0x307u);
            read.CRET.ShouldBe(0x2u);
        }
    }

    // The grouped pack-in's KNAM is a link to a leveled pack-in, between JNAM and LNAM (roundtrip/overnight/uk-b)
    [Fact]
    public void GroupedPackIn_JNAM_KNAM_LNAM()
    {
        var refr = new PlacedObject(Key(0x800), StarfieldRelease.Starfield) { GroupedPackIn = new GroupedPackIn { UniqueId = 7 } };
        refr.GroupedPackIn.ChildPackIn.SetTo(Key(0x401));
        refr.GroupedPackIn.LeveledPackIn.SetTo(Key(0x402));
        var written = Written(refr);
        Sub(written, "JNAM").ShouldBe(U32(0x401));
        Sub(written, "KNAM").ShouldBe(U32(0x402));
        Sub(written, "LNAM").ShouldBe(U32(7));
        var order = written.EnumerateSubrecords().Select(x => x.RecordType.Type).ToList();
        order.IndexOf("KNAM").ShouldBe(order.IndexOf("JNAM") + 1);
        order.IndexOf("LNAM").ShouldBe(order.IndexOf("KNAM") + 1);
        foreach (var read in ReadBoth<IPlacedObjectGetter>(All(written), f => PlacedObject.CreateFromBinary(f), (s, p) => PlacedObjectBinaryOverlay.PlacedObjectFactory(s, p)))
        {
            var group = read.GroupedPackIn.ShouldNotBeNull();
            group.ChildPackIn.FormKey.ID.ShouldBe(0x401u);
            group.LeveledPackIn.FormKey.ID.ShouldBe(0x402u);
            group.UniqueId.ShouldBe(7u);
        }
    }

    // NNAM is the keyword's display name in the older plain-string form; a snap behaviour's ANAM follows its PNAM, as
    // the Creation Kit writes it; a weather sound's last four bytes are its type (roundtrip/overnight/uk-b, uk-f)
    [Fact]
    public void Keyword_NNAM_SnapBehavior_ANAM_WeatherSound_Type()
    {
        var keyword = new Keyword(Key(0x800), StarfieldRelease.Starfield) { DisplayName = "Shown" };
        var writtenKeyword = Written(keyword);
        Sub(writtenKeyword, "NNAM").ShouldBe(Zstring("Shown"));
        foreach (var read in ReadBoth<IKeywordGetter>(All(writtenKeyword), f => Keyword.CreateFromBinary(f), (s, p) => KeywordBinaryOverlay.KeywordFactory(s, p)))
        {
            read.DisplayName.ShouldBe("Shown");
        }

        var behavior = new SnapTemplateBehavior(Key(0x801), StarfieldRelease.Starfield);
        behavior.Items.Add(new SnapTemplateBehaviorItem { PayloadEvent = "Evt" });
        var writtenBehavior = Written(behavior);
        Sub(writtenBehavior, "ANAM").ShouldBe(Zstring("Evt"));
        var order = writtenBehavior.EnumerateSubrecords().Select(x => x.RecordType.Type).ToList();
        order.IndexOf("ANAM").ShouldBe(order.IndexOf("PNAM") + 1);
        foreach (var read in ReadBoth<ISnapTemplateBehaviorGetter>(All(writtenBehavior), f => SnapTemplateBehavior.CreateFromBinary(f), (s, p) => SnapTemplateBehaviorBinaryOverlay.SnapTemplateBehaviorFactory(s, p)))
        {
            read.Items.ShouldHaveSingleItem().PayloadEvent.ShouldBe("Evt");
        }

        var weather = new Weather(Key(0x802), StarfieldRelease.Starfield);
        weather.Sounds = new() { new WeatherSound { Type = WeatherSound.SoundType.Thunder } };
        var writtenWeather = Written(weather);
        var wsld = Sub(writtenWeather, "WSLD");
        wsld.AsSpan(wsld.Length - 4).ToArray().ShouldBe(U32(3));
        foreach (var read in ReadBoth<IWeatherGetter>(All(writtenWeather), f => Weather.CreateFromBinary(f), (s, p) => WeatherBinaryOverlay.WeatherFactory(s, p)))
        {
            read.Sounds.ShouldNotBeNull().ShouldHaveSingleItem().Type.ShouldBe(WeatherSound.SoundType.Thunder);
        }
    }

    // A location ref type is loaded and saved as a keyword, so it takes the keyword's subrecords in the keyword's
    // order; the keyword writes DATA before ENAM, as the Creation Kit does (roundtrip/overnight/uk-h)
    [Fact]
    public void LocationReferenceType_KeywordSubrecords_InTheEditorsOrder()
    {
        var lcrt = new LocationReferenceType(Key(0x800), StarfieldRelease.Starfield)
        {
            Notes = "n", DisplayName = "d", FlashLinkageName = "f", Name = "x",
        };
        lcrt.AttractionRule.SetTo(Key(0x501));
        var written = Written(lcrt);
        Sub(written, "DNAM").ShouldBe(Zstring("n"));
        Sub(written, "NNAM").ShouldBe(Zstring("d"));
        Sub(written, "DATA").ShouldBe(U32(0x501));
        Sub(written, "ENAM").ShouldBe(Zstring("f"));
        var order = written.EnumerateSubrecords().Select(x => x.RecordType.Type).Where(t => t is "DNAM" or "NNAM" or "DATA" or "ENAM" or "FULL").ToList();
        order.ShouldBe(new[] { "DNAM", "NNAM", "DATA", "ENAM", "FULL" });
        foreach (var read in ReadBoth<ILocationReferenceTypeGetter>(All(written), f => LocationReferenceType.CreateFromBinary(f), (s, p) => LocationReferenceTypeBinaryOverlay.LocationReferenceTypeFactory(s, p)))
        {
            read.Notes.ShouldBe("n");
            read.DisplayName.ShouldBe("d");
            read.AttractionRule.FormKey.ID.ShouldBe(0x501u);
            read.FlashLinkageName.ShouldBe("f");
            read.Name!.String.ShouldBe("x");
        }

        var keyword = new Keyword(Key(0x801), StarfieldRelease.Starfield) { FlashLinkageName = "f" };
        keyword.AttractionRule.SetTo(Key(0x502));
        var kOrder = Written(keyword).EnumerateSubrecords().Select(x => x.RecordType.Type).ToList();
        kOrder.IndexOf("DATA").ShouldBeLessThan(kOrder.IndexOf("ENAM"));
    }

    // CELL LNAM: the old standalone inherit flags, written after XCLL so that a set value wins as in the game
    // (roundtrip/overnight/uk-h)
    [Fact]
    public void Cell_LNAM_AfterXCLL()
    {
        var cell = new Cell(Key(0x800), StarfieldRelease.Starfield)
        {
            Flags = Cell.Flag.IsInteriorCell,
            Lighting = new CellLighting(),
            LightInheritFlags = CellLighting.InheritFlag.AmbientColor | CellLighting.InheritFlag.FogColor,
        };
        var written = Written(cell);
        Sub(written, "LNAM").ShouldBe(U32(0x5));
        var order = written.EnumerateSubrecords().Select(x => x.RecordType.Type).ToList();
        order.IndexOf("LNAM").ShouldBeGreaterThan(order.IndexOf("XCLL"));
        foreach (var read in ReadBoth<ICellGetter>(All(written), f => Cell.CreateFromBinary(f), (s, p) => CellBinaryOverlay.CellFactory(s, p)))
        {
            read.LightInheritFlags.ShouldBe(CellLighting.InheritFlag.AmbientColor | CellLighting.InheritFlag.FogColor);
        }
    }

    // REGN WNAM and LNAM after RCLR, RLDM after the region data (the Creation Kit's saver, CK +337CD10;
    // the game's loader +900D10 reads all three; roundtrip/overnight/uk-p)
    [Fact]
    public void Region_WNAM_LNAM_RLDM()
    {
        var region = new Region(Key(0x800), StarfieldRelease.Starfield)
        {
            Map = new RegionMap { Name = "Map" },
            LodDisplayDistanceMultiplier = 0.5f,
        };
        region.Worldspace.SetTo(Key(0x801));
        region.Location.SetTo(Key(0x802));
        var written = Written(region);
        Sub(written, "WNAM").ShouldBe(U32(0x801));
        Sub(written, "LNAM").ShouldBe(U32(0x802));
        var order = written.EnumerateSubrecords().Select(x => x.RecordType.Type).ToList();
        order.IndexOf("WNAM").ShouldBeGreaterThan(order.IndexOf("RCLR"));
        order.IndexOf("LNAM").ShouldBeGreaterThan(order.IndexOf("WNAM"));
        order.IndexOf("RDAT").ShouldBeGreaterThan(order.IndexOf("LNAM"));
        order.Last().ShouldBe("RLDM");
        foreach (var read in ReadBoth<IRegionGetter>(All(written), f => Region.CreateFromBinary(f), (s, p) => RegionBinaryOverlay.RegionFactory(s, p)))
        {
            read.Worldspace.FormKey.ID.ShouldBe(0x801u);
            read.Location.FormKey.ID.ShouldBe(0x802u);
            read.Map.ShouldNotBeNull();
            read.LodDisplayDistanceMultiplier.ShouldBe(0.5f);
        }
    }

    // ARMA: per sex, BSMP, then the bone scale modifiers (BSMB, then BSMS), then the bone modifiers (BNAM), as the
    // Creation Kit writes them (CK +26EDB60); the game keeps the pairs per sex and reads them (+A77370, +CE5540;
    // roundtrip/overnight/uk-q). A BSMS without a BSMB is a pair without a name.
    [Fact]
    public void ArmorAddon_BoneScaleModifiers()
    {
        var arma = new ArmorAddon(Key(0x800), StarfieldRelease.Starfield);
        arma.BoneScaleModifiers.Male.Add(new ArmorAddonBoneScaleModifier { BoneName = "RLeg_Calf_skin", ScaleDelta = new P3Float(0, 0.2f, 0.3f) });
        arma.BoneScaleModifiers.Female.Add(new ArmorAddonBoneScaleModifier { BoneName = "LLeg_Calf_skin", ScaleDelta = new P3Float(0, 0.1f, 0) });
        arma.BoneScaleModifiers.Female.Add(new ArmorAddonBoneScaleModifier { ScaleDelta = new P3Float(0, 0, 0.5f) });
        arma.BoneDataModifiers.Male.Add(new FormLink<IBoneModifierGetter>(Key(0x801)));
        arma.BoneDataModifiers.Female.Add(new FormLink<IBoneModifierGetter>(Key(0x802)));
        var written = Written(arma);
        var order = written.EnumerateSubrecords().Select(x => x.RecordType.Type)
            .Where(t => t is "BSMP" or "BSMB" or "BSMS" or "BNAM").ToList();
        order.ShouldBe(["BSMP", "BSMB", "BSMS", "BNAM", "BSMP", "BSMB", "BSMS", "BSMS", "BNAM"]);
        Subs(written, "BSMP").Select(x => BitConverter.ToInt32(x)).ShouldBe([0, 1]);
        Subs(written, "BSMB")[0].ShouldBe(Zstring("RLeg_Calf_skin"));
        Subs(written, "BSMS")[0].ShouldBe(Floats(0, 0.2f, 0.3f));
        foreach (var read in ReadBoth<IArmorAddonGetter>(All(written), f => ArmorAddon.CreateFromBinary(f), (s, p) => ArmorAddonBinaryOverlay.ArmorAddonFactory(s, p)))
        {
            var male = read.BoneScaleModifiers.Male.ShouldHaveSingleItem();
            male.BoneName.ShouldBe("RLeg_Calf_skin");
            male.ScaleDelta.ShouldBe(new P3Float(0, 0.2f, 0.3f));
            read.BoneScaleModifiers.Female.Count.ShouldBe(2);
            read.BoneScaleModifiers.Female[0].BoneName.ShouldBe("LLeg_Calf_skin");
            read.BoneScaleModifiers.Female[1].BoneName.ShouldBeNull();
            read.BoneScaleModifiers.Female[1].ScaleDelta.ShouldBe(new P3Float(0, 0, 0.5f));
            read.BoneDataModifiers.Male.ShouldHaveSingleItem().FormKey.ID.ShouldBe(0x801u);
            read.BoneDataModifiers.Female.ShouldHaveSingleItem().FormKey.ID.ShouldBe(0x802u);
            Write(w => read.WriteToBinary(w)).ShouldBe(All(written));
        }
        // A pair and a BNAM before any BSMP are the male half's, as the game's sex starts male; after another
        // subrecord, a BNAM is still the last BSMP's sex
        var bsmp1 = Cat(Encoding.ASCII.GetBytes("BSMP"), BitConverter.GetBytes((ushort)4), U32(1));
        var bnam = (uint id) => Cat(Encoding.ASCII.GetBytes("BNAM"), BitConverter.GetBytes((ushort)4), U32(id));
        var bsms = Cat(Encoding.ASCII.GetBytes("BSMS"), BitConverter.GetBytes((ushort)12), Floats(0, 1, 2));
        var mnam = Cat(Encoding.ASCII.GetBytes("MNAM"), BitConverter.GetBytes((ushort)4), U32(0));
        var record = Record("ARMA", Cat(bsms, bnam(0x803), bsmp1, bnam(0x804), mnam, bnam(0x805)));
        foreach (var read in ReadBoth<IArmorAddonGetter>(record, f => ArmorAddon.CreateFromBinary(f), (s, p) => ArmorAddonBinaryOverlay.ArmorAddonFactory(s, p)))
        {
            read.BoneScaleModifiers.Male.ShouldHaveSingleItem().ScaleDelta.ShouldBe(new P3Float(0, 1, 2));
            read.BoneDataModifiers.Male.Select(l => l.FormKey.ID).ShouldBe([0x803u]);
            read.BoneDataModifiers.Female.Select(l => l.FormKey.ID).ShouldBe([0x804u, 0x805u]);
        }
    }
}
