using System.Text;
using Mutagen.Bethesda.Fallout3;
using Mutagen.Bethesda.Fallout4;
using Mutagen.Bethesda.Plugins.Records;
using Mutagen.Bethesda.Testing;
using Noggog;
using Shouldly;
using Xunit;
using Fallout3PackageEvent = Mutagen.Bethesda.Fallout3.PackageEvent;
using Fallout3QuestObjective = Mutagen.Bethesda.Fallout3.QuestObjective;
using Fallout4PackageEvent = Mutagen.Bethesda.Fallout4.PackageEvent;
using Fallout4QuestObjective = Mutagen.Bethesda.Fallout4.QuestObjective;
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
}
