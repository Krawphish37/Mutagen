using System.Text;
using Mutagen.Bethesda.Fallout3;
using Mutagen.Bethesda.Fallout4;
using Mutagen.Bethesda.Oblivion;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Exceptions;
using Mutagen.Bethesda.Plugins.Records;
using Mutagen.Bethesda.Skyrim;
using Mutagen.Bethesda.Testing;
using Noggog;
using Shouldly;
using Xunit;
using Fallout3AudioData = Mutagen.Bethesda.Fallout3.AudioData;
using Fallout3Cell = Mutagen.Bethesda.Fallout3.Cell;
using Fallout3CellBlock = Mutagen.Bethesda.Fallout3.CellBlock;
using Fallout3CellSubBlock = Mutagen.Bethesda.Fallout3.CellSubBlock;
using Fallout3MapMarker = Mutagen.Bethesda.Fallout3.MapMarker;
using Fallout3QuestLogEntry = Mutagen.Bethesda.Fallout3.QuestLogEntry;
using Fallout3QuestStage = Mutagen.Bethesda.Fallout3.QuestStage;
using Fallout3PlacedObject = Mutagen.Bethesda.Fallout3.PlacedObject;
using Fallout3Portal = Mutagen.Bethesda.Fallout3.Portal;
using Fallout3PackageEvent = Mutagen.Bethesda.Fallout3.PackageEvent;
using Fallout3QuestObjective = Mutagen.Bethesda.Fallout3.QuestObjective;
using Fallout4Cell = Mutagen.Bethesda.Fallout4.Cell;
using Fallout4CellBlock = Mutagen.Bethesda.Fallout4.CellBlock;
using Fallout4CellSubBlock = Mutagen.Bethesda.Fallout4.CellSubBlock;
using Fallout4Condition = Mutagen.Bethesda.Fallout4.Condition;
using Fallout4ConditionFloat = Mutagen.Bethesda.Fallout4.ConditionFloat;
using Fallout4PlacedObject = Mutagen.Bethesda.Fallout4.PlacedObject;
using Fallout4PackageEvent = Mutagen.Bethesda.Fallout4.PackageEvent;
using Fallout4QuestLogEntry = Mutagen.Bethesda.Fallout4.QuestLogEntry;
using Fallout4QuestObjective = Mutagen.Bethesda.Fallout4.QuestObjective;
using Fallout4QuestStage = Mutagen.Bethesda.Fallout4.QuestStage;
using OblivionCell = Mutagen.Bethesda.Oblivion.Cell;
using OblivionCellBlock = Mutagen.Bethesda.Oblivion.CellBlock;
using OblivionCellSubBlock = Mutagen.Bethesda.Oblivion.CellSubBlock;
using OblivionQuestStage = Mutagen.Bethesda.Oblivion.QuestStage;
using SkyrimConditionFloat = Mutagen.Bethesda.Skyrim.ConditionFloat;
using SkyrimQuestLogEntry = Mutagen.Bethesda.Skyrim.QuestLogEntry;
using SkyrimQuestStage = Mutagen.Bethesda.Skyrim.QuestStage;
using StarfieldCell = Mutagen.Bethesda.Starfield.Cell;
using StarfieldCellBlock = Mutagen.Bethesda.Starfield.CellBlock;
using StarfieldCellSubBlock = Mutagen.Bethesda.Starfield.CellSubBlock;
using StarfieldMod = Mutagen.Bethesda.Starfield.StarfieldMod;
using StarfieldQuestLogEntry = Mutagen.Bethesda.Starfield.QuestLogEntry;
using StarfieldQuestStage = Mutagen.Bethesda.Starfield.QuestStage;
using StarfieldRelease = Mutagen.Bethesda.Starfield.StarfieldRelease;

namespace Mutagen.Bethesda.UnitTests.Plugins.Records;

/// <summary>
/// Subrecords that the games read up to, or go by, and that so are written without a value of their own too
/// </summary>
public class AlwaysWrittenSubrecordTests
{
    // How often the subrecord stands in the plugin as it is written, with this content
    private static int Count(IModGetter mod, string subrecord, params byte[] content)
    {
        using var stream = new MemoryStream();
        mod.WriteToBinary(stream);
        ReadOnlySpan<byte> written = stream.ToArray();
        byte[] wanted = [..Encoding.ASCII.GetBytes(subrecord), (byte)content.Length, 0, ..content];
        return written.Count(wanted);
    }

    [Fact]
    public void Fallout4_AttackWithoutEvent_HasAnEmptyOne()
    {
        var mod = new Fallout4Mod(TestConstants.PluginModKey, Fallout4Release.Fallout4);
        var race = mod.Races.AddNew();
        race.Attacks.Add(new Mutagen.Bethesda.Fallout4.Attack { AttackData = new Mutagen.Bethesda.Fallout4.AttackData() });
        race.Attacks.Add(new Mutagen.Bethesda.Fallout4.Attack { AttackData = new Mutagen.Bethesda.Fallout4.AttackData() });
        Count(mod, "ATKE", 0).ShouldBe(2);
    }

    [Fact]
    public void AttackWithoutData_HasBlankData()
    {
        var fallout4 = new Fallout4Mod(TestConstants.PluginModKey, Fallout4Release.Fallout4);
        fallout4.Races.AddNew().Attacks.Add(new Mutagen.Bethesda.Fallout4.Attack());
        Count(fallout4, "ATKD", new byte[44]).ShouldBe(1);
        Count(fallout4, "ATKE", 0).ShouldBe(1);

        var skyrim = new SkyrimMod(TestConstants.PluginModKey, SkyrimRelease.SkyrimSE);
        skyrim.Races.AddNew().Attacks.Add(new Mutagen.Bethesda.Skyrim.Attack());
        Count(skyrim, "ATKD", new byte[44]).ShouldBe(1);
        Count(skyrim, "ATKE", 0).ShouldBe(1);
    }

    [Fact]
    public void Skyrim_OwnSoundWithoutASound_BeginsWithAnEmptyOne()
    {
        var mod = new SkyrimMod(TestConstants.PluginModKey, SkyrimRelease.SkyrimSE);
        mod.Npcs.AddNew().Sound = new Mutagen.Bethesda.Skyrim.NpcSoundTypes
        {
            Types = { new Mutagen.Bethesda.Skyrim.NpcSoundType { Sounds = { new Mutagen.Bethesda.Skyrim.NpcSound() } } },
        };
        Count(mod, "CSDI", new byte[4]).ShouldBe(1);
        Count(mod, "CSDC", 100).ShouldBe(1);
    }

    [Theory]
    [InlineData(Fallout3Release.Fallout3)]
    [InlineData(Fallout3Release.FalloutNV)]
    public void Fallout3_NewCreatureSound_IsPlayed(Fallout3Release release)
    {
        var mod = new Fallout3Mod(TestConstants.PluginModKey, release);
        mod.Creatures.AddNew().SoundTypes.Add(new Mutagen.Bethesda.Fallout3.CreatureSoundType
        {
            Sounds = { new Mutagen.Bethesda.Fallout3.CreatureSoundItem(), new Mutagen.Bethesda.Fallout3.CreatureSoundItem { Chance = 0 } },
        });
        Count(mod, "CSDC", 100).ShouldBe(1);
        Count(mod, "CSDC", 0).ShouldBe(1);
    }

    [Fact]
    public void Fallout4_BodyPart_EndsWithItsThreeParts()
    {
        var mod = new Fallout4Mod(TestConstants.PluginModKey, Fallout4Release.Fallout4);
        mod.BodyParts.AddNew().Parts.Add(new Mutagen.Bethesda.Fallout4.BodyPart());
        Count(mod, "NAM5").ShouldBe(1);
        Count(mod, "ENAM", 0).ShouldBe(1);
        Count(mod, "FNAM", 0).ShouldBe(1);
    }

    [Fact]
    public void Fallout4_TintGroupWithoutCategory_IsClosed()
    {
        var mod = new Fallout4Mod(TestConstants.PluginModKey, Fallout4Release.Fallout4);
        var head = new Mutagen.Bethesda.Fallout4.HeadData();
        head.TintLayers.Add(new Mutagen.Bethesda.Fallout4.TintGroup());
        mod.Races.AddNew().HeadData = new GenderedItem<Mutagen.Bethesda.Fallout4.HeadData?>(head, null);
        Count(mod, "TTGE", new byte[4]).ShouldBe(1);
    }

    [Theory]
    [InlineData(Fallout3Release.Fallout3)]
    [InlineData(Fallout3Release.FalloutNV)]
    public void Fallout3_RanksWithoutNumber_StayApart(Fallout3Release release)
    {
        var mod = new Fallout3Mod(TestConstants.PluginModKey, release);
        var faction = mod.Factions.AddNew();
        faction.Ranks.Add(new Mutagen.Bethesda.Fallout3.Rank { Insignia = "A" });
        faction.Ranks.Add(new Mutagen.Bethesda.Fallout3.Rank { Insignia = "B" });
        Count(mod, "RNAM", new byte[4]).ShouldBe(2);
    }

    [Fact]
    public void Fallout4_PackageEventWithoutTopic_EndsWithNullTopic()
    {
        var mod = new Fallout4Mod(TestConstants.PluginModKey, Fallout4Release.Fallout4);
        var package = mod.Packages.AddNew();
        package.OnBegin = new Fallout4PackageEvent();
        package.OnEnd = new Fallout4PackageEvent();
        package.OnChange = new Fallout4PackageEvent();
        Count(mod, "PDTO", new byte[8]).ShouldBe(3);
    }

    /// <summary>The game puts a new material on the path of the last BNAM: without its own it changed the pair in front of it</summary>
    [Fact]
    public void Fallout4_MaterialSubstitutionWithoutOriginal_HasAnEmptyOne()
    {
        var mod = new Fallout4Mod(TestConstants.PluginModKey, Fallout4Release.Fallout4);
        var substitutions = mod.MaterialSwaps.AddNew().Substitutions;
        substitutions.Add(new MaterialSubstitution() { OriginalMaterial = "a", ReplacementMaterial = "b" });
        substitutions.Add(new MaterialSubstitution() { ReplacementMaterial = "c" });
        Count(mod, "BNAM", (byte)'a', 0).ShouldBe(1);
        Count(mod, "BNAM", 0).ShouldBe(1);
    }

    [Theory]
    [InlineData(Fallout3Release.Fallout3)]
    [InlineData(Fallout3Release.FalloutNV)]
    public void Fallout3_PackageEventWithoutTopic_EndsWithNullTopic(Fallout3Release release)
    {
        var mod = new Fallout3Mod(TestConstants.PluginModKey, release);
        var package = mod.Packages.AddNew();
        package.OnBegin = new Fallout3PackageEvent();
        package.OnEnd = new Fallout3PackageEvent();
        package.OnChange = new Fallout3PackageEvent();
        Count(mod, "TNAM", new byte[4]).ShouldBe(3);
    }

    [Fact]
    public void QuestObjectiveWithoutText_HasAnEmptyOne()
    {
        var newVegas = new Fallout3Mod(TestConstants.PluginModKey, Fallout3Release.FalloutNV);
        newVegas.Quests.AddNew().Objectives.Add(new Fallout3QuestObjective());
        Count(newVegas, "NNAM", 0).ShouldBe(1);

        var fallout4 = new Fallout4Mod(TestConstants.PluginModKey, Fallout4Release.Fallout4);
        fallout4.Quests.AddNew().Objectives.Add(new Fallout4QuestObjective());
        Count(fallout4, "NNAM", 0).ShouldBe(1);
    }

    [Fact]
    public void EmptyObjectTemplates_AreWrittenAsNone()
    {
        var mod = new Fallout4Mod(TestConstants.PluginModKey, Fallout4Release.Fallout4);
        var weapon = mod.Weapons.AddNew();
        weapon.ObjectTemplates = [];
        Count(mod, "OBTE", new byte[4]).ShouldBe(0);
        Count(mod, "STOP").ShouldBe(0);
        weapon.ObjectTemplates.Add(new());
        Count(mod, "OBTE", 1, 0, 0, 0).ShouldBe(1);
        Count(mod, "STOP").ShouldBe(1);
    }

    [Theory]
    [InlineData(0, false, 0)]
    [InlineData(0, true, 1)]
    [InlineData(1, false, 1)]
    [InlineData(1, true, 1)]
    [InlineData(2, false, 1)]
    public void StarfieldNpc_ObjectTemplatesEndWithOneStop(int templates, bool marker, int stops)
    {
        var mod = new StarfieldMod(TestConstants.PluginModKey, StarfieldRelease.Starfield);
        var npc = mod.Npcs.AddNew();
        npc.STOPMarker = marker;
        npc.ObjectTemplates = [];
        for (int i = 0; i < templates; i++)
        {
            npc.ObjectTemplates.Add(new());
        }
        Count(mod, "STOP").ShouldBe(stops);
    }

    [Fact]
    public void EmptyOwnSounds_AreWrittenAsNone()
    {
        var fallout4 = new Fallout4Mod(TestConstants.PluginModKey, Fallout4Release.Fallout4);
        var npc = fallout4.Npcs.AddNew();
        npc.Sounds = [];
        Count(fallout4, "CS2H", new byte[4]).ShouldBe(0);
        npc.Sounds.Add(new());
        Count(fallout4, "CS2H", 1, 0, 0, 0).ShouldBe(1);
        Count(fallout4, "CS2E").ShouldBe(1);

        var starfield = new StarfieldMod(TestConstants.PluginModKey, StarfieldRelease.Starfield);
        starfield.Npcs.AddNew().Sounds = [];
        Count(starfield, "CS3H", new byte[4]).ShouldBe(0);
    }

    [Theory]
    [InlineData(447, 1, 0)]
    [InlineData(675, 1, 0)]
    [InlineData(659, 1, 0)]
    [InlineData(629, 0, 1)]
    [InlineData(660, 1, 1)]
    [InlineData(46, 0, 0)]
    public void Fallout4_ConditionWithoutItsText_HasAnEmptyOne(int function, int first, int second)
    {
        var mod = new Fallout4Mod(TestConstants.PluginModKey, Fallout4Release.Fallout4);
        mod.ConstructibleObjects.AddNew().Conditions.Add(new Fallout4ConditionFloat
        {
            Data = new FunctionConditionData { Function = (Fallout4Condition.Function)function },
        });
        Count(mod, "CIS1", 0).ShouldBe(first);
        Count(mod, "CIS2", 0).ShouldBe(second);
    }

    [Fact]
    public void Skyrim_ConditionWithoutItsText_HasAnEmptyOne()
    {
        var mod = new SkyrimMod(TestConstants.PluginModKey, SkyrimRelease.SkyrimSE);
        var conditions = mod.ConstructibleObjects.AddNew().Conditions;
        // The older function has none in Skyrim.esm either
        conditions.Add(new SkyrimConditionFloat { Data = new GetQuestVariableConditionData() });
        Count(mod, "CIS2", 0).ShouldBe(0);
        conditions.Add(new SkyrimConditionFloat { Data = new GetVMQuestVariableConditionData() });
        Count(mod, "CIS2", 0).ShouldBe(1);
    }

    private static Fallout3Mod NewVegasWith(Action<Fallout3PlacedObject> set)
    {
        var mod = new Fallout3Mod(TestConstants.PluginModKey, Fallout3Release.FalloutNV);
        var placed = new Fallout3PlacedObject(mod);
        set(placed);
        var cell = new Fallout3Cell(mod) { Flags = Fallout3Cell.Flag.IsInteriorCell };
        cell.Persistent.Add(placed);
        mod.Cells.Add(new Fallout3CellBlock { SubBlocks = { new Fallout3CellSubBlock { Cells = { cell } } } });
        return mod;
    }

    [Fact]
    public void NewVegas_MapMarkerWithoutNameAndType_HasBoth()
    {
        var mod = NewVegasWith(p => p.MapMarker = new Fallout3MapMarker());
        Count(mod, "FULL", 0).ShouldBe(1);
        Count(mod, "TNAM", 0, 0).ShouldBe(1);
    }

    [Fact]
    public void NewVegas_AudioMarker_HasAllFiveParts()
    {
        var mod = NewVegasWith(p => p.AudioData = new Fallout3AudioData());
        Count(mod, "FULL", 0).ShouldBe(1);
        Count(mod, "CNAM", new byte[4]).ShouldBe(1);
        Count(mod, "BNAM", new byte[4]).ShouldBe(1);
        // What the game starts with: 0.33 and 0.67
        Count(mod, "MNAM", 0xC3, 0xF5, 0xA8, 0x3E).ShouldBe(1);
        Count(mod, "NNAM", 0x1F, 0x85, 0x2B, 0x3F).ShouldBe(1);
    }

    [Fact]
    public void MorePortalsThanTheGameHasRoomFor_AreRefused()
    {
        Count(NewVegasWith(p => p.Portals = [new Fallout3Portal()]), "XPOD", new byte[8]).ShouldBe(1);
        var ex = Should.Throw<Exception>(() => Count(NewVegasWith(p =>
        {
            p.EditorID = "MyPortal";
            p.Portals = [new Fallout3Portal(), new Fallout3Portal()];
        }), "XPOD"));
        var record = ex as RecordException ?? ((AggregateException)ex).Flatten().InnerExceptions.OfType<RecordException>().First();
        record.EditorID.ShouldBe("MyPortal");
        record.Message.ShouldContain("Portals has 2 entries, and the game has room for 1");
    }

    [Fact]
    public void Fallout4_WaterCurrentMarker_HasXczaBehindItsCell()
    {
        var mod = new Fallout4Mod(TestConstants.PluginModKey, Fallout4Release.Fallout4);
        var placed = new Fallout4PlacedObject(mod) { XCZA = new byte[4] };
        placed.CurrentZoneCell.SetTo(new FormKey(mod.ModKey, 0x900));
        var cell = new Fallout4Cell(mod) { Flags = Fallout4Cell.Flag.IsInteriorCell };
        cell.Persistent.Add(placed);
        mod.Cells.Add(new Fallout4CellBlock { SubBlocks = { new Fallout4CellSubBlock { Cells = { cell } } } });
        using var stream = new MemoryStream();
        mod.WriteToBinary(stream);
        var written = Encoding.ASCII.GetString(stream.ToArray());
        written.IndexOf("XCZA", StringComparison.Ordinal).ShouldBe(written.IndexOf("XCZC", StringComparison.Ordinal) + 10);
    }

    private static Fallout4Mod Fallout4WithCell(Action<Fallout4Cell> set)
    {
        var mod = new Fallout4Mod(TestConstants.PluginModKey, Fallout4Release.Fallout4);
        var cell = new Fallout4Cell(mod);
        set(cell);
        mod.Cells.Add(new Fallout4CellBlock { SubBlocks = { new Fallout4CellSubBlock { Cells = { cell } } } });
        return mod;
    }

    [Theory]
    [InlineData(0, 1)]
    // A partial form holds only what it changes, and a deleted cell without a value of its own is its header alone
    [InlineData(0x4000, 0)]
    [InlineData(0x20, 0)]
    public void Fallout4_NewCell_HasFlagsAndLightingTemplate(int recordFlags, int times)
    {
        var mod = Fallout4WithCell(c => c.MajorRecordFlagsRaw = recordFlags);
        // An indoor cell: with the flag that says so
        Count(mod, "DATA", 1, 0).ShouldBe(times);
        Count(mod, "LTMP", new byte[4]).ShouldBe(times);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(0x4000, 0)]
    [InlineData(0x20, 0)]
    public void Fallout4_NewWorldspace_HasItsFourParts(int recordFlags, int times)
    {
        var mod = new Fallout4Mod(TestConstants.PluginModKey, Fallout4Release.Fallout4);
        mod.Worldspaces.AddNew().MajorRecordFlagsRaw = recordFlags;
        Count(mod, "ONAM", new byte[16]).ShouldBe(times);
        Count(mod, "DATA", new byte[1]).ShouldBe(times);
        Count(mod, "NAM0", new byte[8]).ShouldBe(times);
        Count(mod, "NAM9", new byte[8]).ShouldBe(times);
    }

    // There a zero is a value like another one, and no value means that the record doesn't hold the field
    [Theory]
    [InlineData(0x4000)]
    [InlineData(0x20)]
    public void Fallout4_PartialOrDeletedCell_KeepsZerosAndGetsNone(int recordFlags)
    {
        var zeros = Fallout4WithCell(c =>
        {
            c.MajorRecordFlagsRaw = recordFlags;
            c.Flags = 0;
            c.LightingTemplate.SetTo(FormKey.Null);
        });
        Count(zeros, "DATA", new byte[2]).ShouldBe(1);
        Count(zeros, "LTMP", new byte[4]).ShouldBe(1);

        var copied = Fallout4WithCell(_ => { });
        var cells = copied.Cells.Records[0].SubBlocks[0].Cells;
        cells[0] = cells[0].DeepCopy();
        cells[0].DeepCopyIn(zeros.Cells.Records[0].SubBlocks[0].Cells[0], new Fallout4Cell.TranslationMask(true) { Temporary = false });
        Count(copied, "DATA", new byte[2]).ShouldBe(1);

        var named = Fallout4WithCell(c =>
        {
            c.MajorRecordFlagsRaw = recordFlags;
            c.EditorID = "A";
        });
        Count(named, "EDID", (byte)'A', 0).ShouldBe(1);
        Count(named, "DATA", new byte[2]).ShouldBe(0);
        Count(named, "LTMP", new byte[4]).ShouldBe(0);
    }

    [Fact]
    public void StarfieldAndOblivion_NewCell_HasFlags()
    {
        var starfield = new StarfieldMod(TestConstants.PluginModKey, StarfieldRelease.Starfield);
        starfield.Cells.Add(new StarfieldCellBlock
        {
            SubBlocks = { new StarfieldCellSubBlock { Cells = { new StarfieldCell(starfield) } } }
        });
        Count(starfield, "DATA", 1, 0, 0, 0).ShouldBe(1);

        var oblivion = new OblivionMod(TestConstants.PluginModKey, OblivionRelease.Oblivion);
        oblivion.Cells.Add(new OblivionCellBlock
        {
            SubBlocks = { new OblivionCellSubBlock { Cells = { new OblivionCell(oblivion) } } }
        });
        Count(oblivion, "DATA", 1).ShouldBe(1);
    }

    [Fact]
    public void QuestLogEntryWithoutFlags_HasItsStart()
    {
        var oblivion = new OblivionMod(TestConstants.PluginModKey, OblivionRelease.Oblivion);
        oblivion.Quests.AddNew().Stages.Add(new OblivionQuestStage { LogEntries = { new LogEntry { Entry = "A" } } });
        Count(oblivion, "QSDT", 0).ShouldBe(1);

        foreach (var release in new[] { Fallout3Release.Fallout3, Fallout3Release.FalloutNV })
        {
            var fallout3 = new Fallout3Mod(TestConstants.PluginModKey, release);
            fallout3.Quests.AddNew().Stages.Add(new Fallout3QuestStage { LogEntries = { new Fallout3QuestLogEntry { Entry = "A" } } });
            Count(fallout3, "QSDT", 0).ShouldBe(1);
        }

        var skyrim = new SkyrimMod(TestConstants.PluginModKey, SkyrimRelease.SkyrimSE);
        skyrim.Quests.AddNew().Stages.Add(new SkyrimQuestStage { LogEntries = { new SkyrimQuestLogEntry { Entry = "A" } } });
        Count(skyrim, "QSDT", 0).ShouldBe(1);

        var fallout4 = new Fallout4Mod(TestConstants.PluginModKey, Fallout4Release.Fallout4);
        fallout4.Quests.AddNew().Stages.Add(new Fallout4QuestStage { LogEntries = { new Fallout4QuestLogEntry { Entry = "A" } } });
        Count(fallout4, "QSDT", 0).ShouldBe(1);

        var starfield = new StarfieldMod(TestConstants.PluginModKey, StarfieldRelease.Starfield);
        starfield.Quests.AddNew().Stages.Add(new StarfieldQuestStage { LogEntries = { new StarfieldQuestLogEntry { Entry = "A" } } });
        Count(starfield, "QSDT", 0).ShouldBe(1);
    }
}
