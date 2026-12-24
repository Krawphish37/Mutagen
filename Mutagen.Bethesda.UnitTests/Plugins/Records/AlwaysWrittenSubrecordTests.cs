using System.Text;
using Mutagen.Bethesda.Fallout3;
using Mutagen.Bethesda.Fallout4;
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
using Fallout4QuestObjective = Mutagen.Bethesda.Fallout4.QuestObjective;
using SkyrimConditionFloat = Mutagen.Bethesda.Skyrim.ConditionFloat;
using StarfieldMod = Mutagen.Bethesda.Starfield.StarfieldMod;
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
    public void Fallout4_PackageEventWithoutTopic_EndsWithNullTopic()
    {
        var mod = new Fallout4Mod(TestConstants.PluginModKey, Fallout4Release.Fallout4);
        var package = mod.Packages.AddNew();
        package.OnBegin = new Fallout4PackageEvent();
        package.OnEnd = new Fallout4PackageEvent();
        package.OnChange = new Fallout4PackageEvent();
        Count(mod, "PDTO", new byte[8]).ShouldBe(3);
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
}
