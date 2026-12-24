using Shouldly;
using Mutagen.Bethesda.Skyrim;
using Mutagen.Bethesda.Testing;
using Noggog;
using Xunit;
using Fallout4Cell = Mutagen.Bethesda.Fallout4.Cell;
using Fallout4Mod = Mutagen.Bethesda.Fallout4.Fallout4Mod;
using Fallout4PlacedObject = Mutagen.Bethesda.Fallout4.PlacedObject;
using Fallout4Release = Mutagen.Bethesda.Fallout4.Fallout4Release;
using Fallout4WorldspaceBlock = Mutagen.Bethesda.Fallout4.WorldspaceBlock;
using Fallout4WorldspaceSubBlock = Mutagen.Bethesda.Fallout4.WorldspaceSubBlock;

namespace Mutagen.Bethesda.UnitTests.Plugins.Records;

public class DuplicateInAsNewRecordTests
{
    [Fact]
    public void Typical()
    {
        const string Name = "TEST";

        var npc = new Npc(TestConstants.Form1, SkyrimRelease.SkyrimSE)
        {
            Name = Name
        };
        var mod = new SkyrimMod(TestConstants.PluginModKey4, SkyrimRelease.SkyrimSE);
        var npc2 = mod.Npcs.DuplicateInAsNewRecord(npc);
        npc2.FormKey.ModKey.ShouldBe(mod.ModKey);
        npc2.Name!.String.ShouldBe(Name);
    }

    [Fact]
    public void Abstract()
    {
        const int Data = 15;

        Global glob = new GlobalInt(TestConstants.Form1, SkyrimRelease.SkyrimSE)
        {
            Data = Data
        };
        var mod = new SkyrimMod(TestConstants.PluginModKey4, SkyrimRelease.SkyrimSE);
        var glob2 = (GlobalInt)mod.Globals.DuplicateInAsNewRecord(glob);
        glob2.FormKey.ModKey.ShouldBe(mod.ModKey);
        glob2.Data.ShouldBe(Data);
    }

    [Fact]
    public void AbstractPassDecendant()
    {
        const int Data = 15;

        var glob = new GlobalInt(TestConstants.Form1, SkyrimRelease.SkyrimSE)
        {
            Data = Data
        };
        var mod = new SkyrimMod(TestConstants.PluginModKey4, SkyrimRelease.SkyrimSE);
        var glob2 = (GlobalInt)mod.Globals.DuplicateInAsNewRecord<Global, IGlobalIntGetter, IGlobalGetter>(glob);
        glob2.FormKey.ModKey.ShouldBe(mod.ModKey);
        glob2.Data.ShouldBe(Data);
    }

    [Fact]
    public void NestedRecordsGetNewFormKeysAndTheirLinksFollow()
    {
        var mod = new SkyrimMod(TestConstants.PluginModKey4, SkyrimRelease.SkyrimSE);
        var topic = mod.DialogTopics.AddNew();
        var first = new DialogResponses(mod);
        var second = new DialogResponses(mod);
        second.PreviousDialog.SetTo(first);
        topic.Responses.Add(first);
        topic.Responses.Add(second);

        var copy = mod.DialogTopics.DuplicateInAsNewRecord(topic);

        var formKeys = mod.EnumerateMajorRecords().Select(x => x.FormKey).ToArray();
        formKeys.Length.ShouldBe(6);
        formKeys.Distinct().Count().ShouldBe(6);
        copy.Responses[1].PreviousDialog.FormKey.ShouldBe(copy.Responses[0].FormKey);
        second.PreviousDialog.FormKey.ShouldBe(first.FormKey);
    }

    // The files of combined meshes and visibility carry the FormID of the cell they are for
    [Fact]
    public void CellsOfAFallout4Worldspace_LeaveTheirPreCombinedFiles()
    {
        var source = new Fallout4Mod(TestConstants.PluginModKey, Fallout4Release.Fallout4);
        Fallout4Cell CellWithFiles(short x)
        {
            var cell = new Fallout4Cell(source) { Grid = new() { Point = new P2Int(x, 0) } };
            var placed = new Fallout4PlacedObject(source);
            cell.Temporary.Add(placed);
            cell.CombinedMeshes = [1u];
            cell.CombinedMeshReferences = [new() { Reference = placed.ToLink<Mutagen.Bethesda.Fallout4.IPlacedThingGetter>() }];
            cell.PreCombinedFilesTimestamp = 5;
            cell.PreVisFilesTimestamp = 5;
            cell.InPreVisFileOf.SetTo(cell);
            cell.PreVisReferences = [placed.ToLink<Mutagen.Bethesda.Fallout4.IPlacedThingGetter>()];
            return cell;
        }
        var worldspace = source.Worldspaces.AddNew();
        worldspace.TopCell = CellWithFiles(0);
        worldspace.SubCells.Add(new Fallout4WorldspaceBlock { Items = { new Fallout4WorldspaceSubBlock { Items = { CellWithFiles(1) } } } });

        var mod = new Fallout4Mod(TestConstants.PluginModKey4, Fallout4Release.Fallout4);
        var copy = mod.Worldspaces.DuplicateInAsNewRecord(worldspace);

        foreach (var cell in new[] { copy.TopCell!, copy.SubCells[0].Items[0].Items[0] })
        {
            cell.FormKey.ModKey.ShouldBe(mod.ModKey);
            cell.Temporary.Count.ShouldBe(1);
            cell.CombinedMeshes.ShouldBeNull();
            cell.CombinedMeshReferences.ShouldBeNull();
            cell.PreCombinedFilesTimestamp.ShouldBeNull();
            cell.PreVisFilesTimestamp.ShouldBeNull();
            cell.InPreVisFileOf.IsNull.ShouldBeTrue();
            cell.PreVisReferences.ShouldBeNull();
        }
        worldspace.TopCell.CombinedMeshReferences!.Count.ShouldBe(1);
    }
}
