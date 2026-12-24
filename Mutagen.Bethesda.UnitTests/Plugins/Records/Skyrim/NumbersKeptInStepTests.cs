using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Binary.Parameters;
using Mutagen.Bethesda.Skyrim;
using Mutagen.Bethesda.Strings;
using Mutagen.Bethesda.Strings.DI;
using Noggog;
using Noggog.Testing.IO;
using Shouldly;
using Xunit;

namespace Mutagen.Bethesda.UnitTests.Plugins.Records.Skyrim;

/// <summary>Numbers a plugin holds beside what they count: the header's interior cells and next strings ID, and a quest's next alias ID</summary>
public class NumbersKeptInStepTests
{
    private static readonly ModKey Key = ModKey.FromFileName("InStep.esp");

    private static ISkyrimModGetter Written(SkyrimMod mod)
    {
        var stream = new MemoryStream();
        // The strings files go nowhere: the writer isn't disposed
        mod.WriteToBinary(stream, BinaryWriteParameters.Default with
        {
            StringsWriter = mod.UsingLocalization ? new StringsWriter(mod.GameRelease, Key, $"{PathingUtil.DrivePrefix}Strings", MutagenEncoding.Default) : null
        });
        stream.Position = 0;
        return SkyrimMod.CreateFromBinaryOverlay(stream, SkyrimRelease.SkyrimSE, Key);
    }

    [Theory]
    [InlineData(1, 3, 3)]
    [InlineData(7, 0, 0)]
    [InlineData(null, 3, null)]
    public void InteriorCellCount(int? held, int cells, int? expected)
    {
        var mod = new SkyrimMod(Key, SkyrimRelease.SkyrimSE);
        mod.ModHeader.INCC = held;
        var subBlock = new CellSubBlock();
        for (var i = 0; i < cells; i++) subBlock.Cells.Add(new Cell(mod) { Flags = Cell.Flag.IsInteriorCell });
        mod.Cells.Add(new CellBlock() { SubBlocks = new ExtendedList<CellSubBlock>() { subBlock } });
        Written(mod).ModHeader.INCC.ShouldBe(expected);
        mod.ModHeader.INCC.ShouldBe(held);
    }

    [Theory]
    [InlineData(2, true, 6)]
    [InlineData(400, true, 400)]
    [InlineData(null, true, null)]
    [InlineData(2, false, 2)]
    public void NextStringsId(int? held, bool localized, int? expected)
    {
        var mod = new SkyrimMod(Key, SkyrimRelease.SkyrimSE) { UsingLocalization = localized };
        mod.ModHeader.INTV = held;
        for (var i = 0; i < 5; i++) mod.Keywords.AddNew();
        for (var i = 0; i < 5; i++) mod.Weapons.AddNew().Name = $"Weapon {i}";
        Written(mod).ModHeader.INTV.ShouldBe(expected);
    }

    [Theory]
    [InlineData(1u, 6u)]
    [InlineData(9u, 9u)]
    [InlineData(null, 6u)]
    public void NextAliasId(uint? held, uint expected)
    {
        var mod = new SkyrimMod(Key, SkyrimRelease.SkyrimSE);
        var quest = mod.Quests.AddNew();
        quest.NextAliasID = held;
        quest.Aliases.Add(new QuestAlias() { ID = 5 });
        quest.Aliases.Add(new QuestAlias() { ID = 2 });
        Written(mod).Quests.First().NextAliasID.ShouldBe(expected);
    }
}
