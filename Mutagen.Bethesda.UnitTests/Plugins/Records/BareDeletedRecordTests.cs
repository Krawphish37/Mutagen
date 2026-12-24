using Mutagen.Bethesda.Fallout3;
using Mutagen.Bethesda.Fallout4;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Records;
using Shouldly;
using Xunit;
using Fallout3Class = Mutagen.Bethesda.Fallout3.Class;
using Fallout3Npc = Mutagen.Bethesda.Fallout3.Npc;
using Fallout4Race = Mutagen.Bethesda.Fallout4.Race;

namespace Mutagen.Bethesda.UnitTests.Plugins.Records;

/// <summary>
/// A deleted record that is its header alone: both readers give it what a new object starts with, also where the constructor sets that by
/// hand, and it is written as its header alone again
/// </summary>
public class BareDeletedRecordTests
{
    private static readonly ModKey Plugin = new("Bare", ModType.Plugin);

    private static byte[] Write(IModGetter mod)
    {
        using var stream = new MemoryStream();
        mod.WriteToBinary(stream);
        return stream.ToArray();
    }

    [Theory]
    [InlineData(Fallout3Release.Fallout3)]
    [InlineData(Fallout3Release.FalloutNV)]
    public void ClassAndNpcOfFallout3(Fallout3Release release)
    {
        var mod = new Fallout3Mod(Plugin, release);
        mod.Classes.AddNew().IsDeleted = true;
        mod.Npcs.AddNew().IsDeleted = true;
        var bytes = Write(mod);
        using var overlay = Fallout3Mod.CreateFromBinaryOverlay(new MemoryStream(bytes), release, Plugin);
        overlay.Classes.Single().TagSkills.ToArray().ShouldBe(new Fallout3Class(mod).TagSkills);
        overlay.Npcs.Single().HairColor.ToArgb().ShouldBe(new Fallout3Npc(mod).HairColor.ToArgb());
        Write(overlay).ShouldBe(bytes);
    }

    [Fact]
    public void RaceOfFallout4()
    {
        var mod = new Fallout4Mod(Plugin, Fallout4Release.Fallout4);
        mod.Races.AddNew().IsDeleted = true;
        var bytes = Write(mod);
        using var overlay = Fallout4Mod.CreateFromBinaryOverlay(new MemoryStream(bytes), Fallout4Release.Fallout4, Plugin);
        var race = overlay.Races.Single();
        var made = new Fallout4Race(mod);
        race.Height.Male.ShouldBe(made.Height.Male);
        race.Height.Female.ShouldBe(made.Height.Female);
        race.DefaultWeight.Male.Thin.ShouldBe(made.DefaultWeight.Male.Thin);
        race.DefaultWeight.Female.Fat.ShouldBe(made.DefaultWeight.Female.Fat);
        race.Unknown.ToArray().ShouldBe(made.Unknown.ToArray());
        Write(overlay).ShouldBe(bytes);
    }
}
