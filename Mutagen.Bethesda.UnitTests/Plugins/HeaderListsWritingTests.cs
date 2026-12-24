using System.IO.Abstractions.TestingHelpers;
using Shouldly;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Binary.Parameters;
using Mutagen.Bethesda.Plugins.Records;
using Noggog;
using Noggog.Testing.IO;
using Xunit;

namespace Mutagen.Bethesda.UnitTests.Plugins;

// What a write with nothing said about them does to the header's lists of overridden forms (ONAM) and of scenes and named topics (TNAM)
public class HeaderListsWritingTests
{
    private static readonly ModKey Master = ModKey.FromFileName("Master.esm");
    private static readonly BinaryWriteParameters AsHeld = new()
    {
        OverriddenFormsOption = OverriddenFormsOption.NoCheck,
        TransientTypesOption = TransientTypesOption.NoCheck
    };

    private static FormKey InMaster(uint id) => new(Master, id);

    private static TMod Written<TMod>(TMod mod, BinaryWriteParameters? param = null)
        where TMod : IModGetter
    {
        var fileSystem = new MockFileSystem();
        var path = new ModPath(mod.ModKey, $"{PathingUtil.DrivePrefix}{mod.ModKey.FileName}");
        mod.WriteToBinary(path.Path, (param ?? new BinaryWriteParameters()) with { FileSystem = fileSystem });
        return (TMod)ModFactory.ImportSetter(path, mod.GameRelease, new BinaryReadParameters { FileSystem = fileSystem });
    }

    private static Fallout4.Fallout4Mod Fallout4Patch()
    {
        var mod = new Fallout4.Fallout4Mod(ModKey.FromFileName("Patch.esp"), Fallout4.Fallout4Release.Fallout4);
        var quest = new Fallout4.Quest(InMaster(0x900), Fallout4.Fallout4Release.Fallout4);
        mod.Quests.Add(quest);
        quest.Scenes.Add(new Fallout4.Scene(InMaster(0x901), Fallout4.Fallout4Release.Fallout4));
        quest.DialogTopics.Add(new Fallout4.DialogTopic(InMaster(0x902), Fallout4.Fallout4Release.Fallout4));
        quest.DialogTopics.Add(new Fallout4.DialogTopic(InMaster(0x903), Fallout4.Fallout4Release.Fallout4) { EditorID = "Named" });
        return mod;
    }

    [Fact]
    public void OverriddenFormsAreAdded()
    {
        var mod = Fallout4Patch();
        var own = new FormKey(mod.ModKey, 0x800);
        mod.ModHeader.SetOverriddenForms([own, InMaster(0x902), InMaster(0x123456)]);

        Written(mod).ModHeader.OverriddenForms!.Select(x => x.FormKey)
            .ShouldBe([own, InMaster(0x902), InMaster(0x123456), InMaster(0x901), InMaster(0x903)]);
        Written(mod, AsHeld).ModHeader.OverriddenForms!.Select(x => x.FormKey)
            .ShouldBe([own, InMaster(0x902), InMaster(0x123456)]);
        // The mod itself isn't changed
        mod.ModHeader.OverriddenForms!.Count.ShouldBe(3);
    }

    [Fact]
    public void ScenesAndNamedTopicsAreAdded()
    {
        var mod = Fallout4Patch();
        var own = mod.Quests.First().Scenes.AddReturn(new Fallout4.Scene(mod)).FormKey;
        mod.ModHeader.TransientTypes.Add(new Fallout4.TransientType() { FormType = 126, Links = { InMaster(0x901).ToLink<Fallout4.IFallout4MajorRecordGetter>() } });

        string Lists(Fallout4.Fallout4Mod m) => string.Join("; ", m.ModHeader.TransientTypes.Select(x => $"{x.FormType}: {string.Join(", ", x.Links.Select(l => l.FormKey))}"));
        Lists(Written(mod)).ShouldBe($"126: {InMaster(0x901)}, {own}; 78: {InMaster(0x903)}");
        Lists(Written(mod, AsHeld)).ShouldBe($"126: {InMaster(0x901)}");
        Lists(mod).ShouldBe($"126: {InMaster(0x901)}");
    }

    [Fact]
    public void StarfieldNumbersItsTypesAnew()
    {
        var mod = new Starfield.StarfieldMod(ModKey.FromFileName("Patch.esm"), Starfield.StarfieldRelease.Starfield);
        var quest = mod.Quests.AddNew();
        quest.Scenes.Add(new Starfield.Scene(mod));
        quest.DialogTopics.Add(new Starfield.DialogTopic(mod) { EditorID = "Named" });

        Written(mod, new BinaryWriteParameters { LowerRangeDisallowedHandler = ALowerRangeDisallowedHandlerOption.NoCheck })
            .ModHeader.TransientTypes.Select(x => (x.FormType, x.Links.Count)).ShouldBe([(89u, 1), (136u, 1)]);
    }

    // Three of the game's own light plugins override dialogue and don't list it
    [Theory]
    [InlineData(true, new uint[] { 0x910 })]
    [InlineData(false, new uint[0])]
    public void SkyrimAddsWhatStandsInCellsInAMaster(bool isMaster, uint[] listed)
    {
        const Skyrim.SkyrimRelease release = Skyrim.SkyrimRelease.SkyrimSE;
        var mod = new Skyrim.SkyrimMod(ModKey.FromFileName("Patch.esp"), release) { IsMaster = isMaster };
        mod.DialogTopics.Add(new Skyrim.DialogTopic(InMaster(0x902), release));
        mod.Cells.Add(new Skyrim.CellBlock
        {
            SubBlocks =
            {
                new Skyrim.CellSubBlock
                {
                    Cells =
                    {
                        new Skyrim.Cell(InMaster(0x90F), release)
                        {
                            Temporary = { new Skyrim.PlacedObject(InMaster(0x910), release) },
                            Persistent = { new Skyrim.PlacedObject(InMaster(0x911), release) { MajorRecordFlagsRaw = 0x400 } }
                        }
                    }
                }
            }
        });

        (Written(mod).ModHeader.OverriddenForms?.Select(x => x.FormKey.ID) ?? []).ShouldBe(listed);
    }
}
