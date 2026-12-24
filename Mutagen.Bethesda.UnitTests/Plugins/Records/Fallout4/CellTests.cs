using Mutagen.Bethesda.Fallout4;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Cache;
using Mutagen.Bethesda.Plugins.Records;
using Mutagen.Bethesda.Plugins.Utility;
using Noggog;
using Noggog.IO;
using Shouldly;
using Xunit;

namespace Mutagen.Bethesda.UnitTests.Plugins.Records.Fallout4;

public class CellTests
{
    private const Fallout4Release Release = Fallout4Release.Fallout4;
    private static readonly ModKey Low = ModKey.FromFileName("Low.esm");
    private static readonly ModKey Mid = ModKey.FromFileName("Mid.esm");
    private static readonly ModKey Patch = ModKey.FromFileName("Patch.esp");

    private static Cell Interior(FormKey formKey) => new(formKey, Release) { Flags = Cell.Flag.IsInteriorCell };

    private static IEnumerable<(FormKey Cell, int Block, int SubBlock)> Places(Fallout4Mod mod)
    {
        return from block in mod.Cells.Records from subBlock in block.SubBlocks from cell in subBlock.Cells select (cell.FormKey, block.BlockNumber, subBlock.BlockNumber);
    }

    private static Fallout4Mod Reread(Fallout4Mod mod)
    {
        using var folder = TempFolder.Factory();
        var path = new ModPath(mod.ModKey, Path.Combine(folder.Dir, mod.ModKey.FileName));
        mod.WriteToBinary(path);
        return Fallout4Mod.CreateFromBinary(path, Release);
    }

    [Fact]
    public void AddInteriorCell_ByTheLastTwoDecimalDigits()
    {
        var mod = new Fallout4Mod(Low, Release);
        mod.Cells.AddInteriorCell(Interior(new FormKey(Low, 0x12345)));
        // 0x12345 = 74565
        Places(mod).ShouldBe([(new FormKey(Low, 0x12345), 5, 6)]);
    }

    [Fact]
    public void Compacted_CellMovesToItsNewBlock_AndLeavesNoneEmpty()
    {
        var mod = new Fallout4Mod(Low, Release);
        mod.Cells.AddInteriorCell(Interior(new FormKey(Low, 0x12345)));
        mod.Cells.AddInteriorCell(Interior(new FormKey(Low, 0x812)));
        ModCompaction.CompactToSmallMaster(mod);
        var places = Places(mod).ToList();
        places.Count.ShouldBe(2);
        places.ShouldAllBe(x => x.Block == x.Cell.ID % 10 && x.SubBlock == x.Cell.ID / 10 % 10);
        mod.Cells.Records.SelectMany(x => x.SubBlocks).Count().ShouldBe(2);
        mod.Cells.Records.ShouldAllBe(x => x.SubBlocks.Count > 0);
    }

    [Fact]
    public void Compacted_CellLeavesItsCombinedMeshes()
    {
        var mod = new Fallout4Mod(Low, Release);
        var stays = Interior(new FormKey(Low, 0x812));
        var goes = Interior(new FormKey(Low, 0x12345));
        foreach (var cell in new[] { stays, goes })
        {
            cell.CombinedMeshes = [1];
            cell.PreCombinedFilesTimestamp = 2;
            cell.PreVisFilesTimestamp = 3;
            cell.InPreVisFileOf.SetTo(goes);
            mod.Cells.AddInteriorCell(cell);
        }
        ModCompaction.CompactToSmallMaster(mod);
        goes.FormKey.ID.ShouldNotBe(0x12345u);
        goes.CombinedMeshes.ShouldBeNull();
        goes.PreCombinedFilesTimestamp.ShouldBeNull();
        goes.PreVisFilesTimestamp.ShouldBeNull();
        goes.InPreVisFileOf.IsNull.ShouldBeTrue();
        // Its own meshes are there, but the visibility file was the other cell's
        stays.CombinedMeshes.ShouldNotBeNull();
        stays.PreCombinedFilesTimestamp.ShouldNotBeNull();
        stays.PreVisFilesTimestamp.ShouldBeNull();
        stays.InPreVisFileOf.IsNull.ShouldBeTrue();
    }

    [Fact]
    public void Compacted_ObjectWithANewFormIDLeavesTheVisibilityList()
    {
        var mod = new Fallout4Mod(Low, Release);
        var some = Interior(new FormKey(Low, 0x812));
        var all = Interior(new FormKey(Low, 0x813));
        var stays = new PlacedObject(new FormKey(Low, 0x814), Release);
        var goes = new PlacedObject(new FormKey(Low, 0x12345), Release);
        var goesToo = new PlacedObject(new FormKey(Low, 0x12346), Release);
        some.Temporary.Add(stays);
        some.Temporary.Add(goes);
        some.PreVisReferences = [stays.ToLink<IPlacedThingGetter>(), goes.ToLink<IPlacedThingGetter>()];
        all.Temporary.Add(goesToo);
        all.PreVisReferences = [goesToo.ToLink<IPlacedThingGetter>()];
        foreach (var cell in new[] { some, all })
        {
            cell.PreVisFilesTimestamp = 3;
            cell.InPreVisFileOf.SetTo(some);
            mod.Cells.AddInteriorCell(cell);
        }
        ModCompaction.CompactToSmallMaster(mod);
        goes.FormKey.ID.ShouldNotBe(0x12345u);
        // The file names the objects by their FormIDs: it knows the one that kept its own
        some.PreVisReferences!.Select(x => x.FormKey).ShouldBe([stays.FormKey]);
        all.PreVisReferences.ShouldBeNull();
        // The cells keep the file itself
        foreach (var cell in new[] { some, all })
        {
            cell.PreVisFilesTimestamp.ShouldBe((ushort)3);
            cell.InPreVisFileOf.FormKey.ShouldBe(some.FormKey);
        }
    }

    [Fact]
    public void InPreVisFileOf_IsNotedAsWorkedOutFromItsBytes()
    {
        var mod = new Fallout4Mod(Low, Release);
        var cell = Interior(new FormKey(Low, 0x812));
        cell.InPreVisFileOf.SetTo(cell);
        mod.Cells.AddInteriorCell(cell);
        using var folder = TempFolder.Factory();
        var path = new ModPath(Low, Path.Combine(folder.Dir, Low.FileName));
        mod.WriteToBinary(path);
        using var overlay = Fallout4Mod.CreateFromBinaryOverlay(path, Release);
        overlay.EnumerateMajorRecords<ICellGetter>().Single().GetValuePositions()["InPreVisFileOf"].ShouldContain(x => x.Length == 4 && x.Converted);
    }

    [Fact]
    public void HeightMap_StandsColumnByColumn()
    {
        var mod = new Fallout4Mod(Low, Release);
        var cell = Interior(new FormKey(Low, 0x812));
        cell.MaxHeightData = new CellMaxHeightData();
        cell.MaxHeightData.HeightMap[2, 5] = 200;
        mod.Cells.AddInteriorCell(cell);
        using var stream = new MemoryStream();
        mod.WriteToBinary(stream);
        var written = stream.ToArray();
        var at = written.AsSpan().IndexOf("MHDT"u8);
        written[at + 6 + 4 + 2 * 32 + 5].ShouldBe((byte)200);
        Reread(mod).EnumerateMajorRecords<ICellGetter>().Single().MaxHeightData!.HeightMap[2, 5].ShouldBe((byte)200);
    }

    [Fact]
    public void OverriddenObject_TakesTheCellThatIsNoPartialFormAlong()
    {
        var low = new Fallout4Mod(Low, Release);
        var cell = Interior(new FormKey(Low, 0x812));
        cell.EditorID = "Whole";
        cell.Temporary.Add(new PlacedObject(new FormKey(Low, 0x813), Release));
        low.Cells.AddInteriorCell(cell);
        var mid = new Fallout4Mod(Mid, Release);
        var partial = new Cell(cell.FormKey, Release) { EditorID = "Partial", MajorFlags = Cell.MajorFlag.PartialForm };
        partial.Temporary.Add(new PlacedObject(new FormKey(Low, 0x813), Release));
        mid.Cells.Add(new CellBlock { SubBlocks = [new CellSubBlock { Cells = [partial] }] });
        var cache = new IFallout4ModGetter[] { low, mid }.ToImmutableLinkCache();
        var patch = new Fallout4Mod(Patch, Release);

        cache.ResolveContext<IPlacedObject, IPlacedObjectGetter>(new FormKey(Low, 0x813)).GetOrAddAsOverride(patch);

        var taken = patch.EnumerateMajorRecords<ICellGetter>().Single();
        taken.EditorID.ShouldBe("Whole");
        taken.IsPartialForm().ShouldBeFalse();
    }

    [Fact]
    public void PartialCell_ChangesNothing()
    {
        var low = new Fallout4Mod(Low, Release);
        var cell = Interior(new FormKey(Low, 0x812));
        cell.WaterHeight = -512;
        low.Cells.AddInteriorCell(cell);
        var mid = new Fallout4Mod(Mid, Release);
        mid.Cells.Add(new CellBlock { SubBlocks = [new CellSubBlock { Cells = [new Cell(cell.FormKey, Release) { WaterHeight = 8, MajorFlags = Cell.MajorFlag.PartialForm }] }] });
        var partial = Reread(mid).EnumerateMajorRecords<ICellGetter>().Single();

        var merged = (ICellGetter)partial.MergeOnto(cell);

        merged.Flags.ShouldBe(Cell.Flag.IsInteriorCell);
        merged.WaterHeight.ShouldBe(-512);
        merged.IsPartialForm().ShouldBeFalse();
    }

    [Fact]
    public void PartialLocation_AddsItsSpecialReferences()
    {
        static LocationRefTypeReference Entry(uint id)
        {
            var ret = new LocationRefTypeReference();
            ret.Ref.SetTo(new FormKey(Low, id));
            return ret;
        }
        var formKey = new FormKey(Low, 0x812);
        var whole = new Location(formKey, Release) { WorldLocationRadius = 3, ActorFadeMult = 4, LocationRefTypeReferencesStatic = [Entry(0x901), Entry(0x902)] };
        var mid = new Fallout4Mod(Mid, Release);
        mid.Locations.Add(new Location(formKey, Release)
        {
            MajorFlags = Location.MajorFlag.PartialForm,
            WorldLocationRadius = 9,
            LocationRefTypeReferencesAdded = [Entry(0x902), Entry(0x903)],
            LocationRefTypeReferencesRemoved = [new FormLink<IPlacedSimpleGetter>(new FormKey(Low, 0x901))],
        });

        var merged = (ILocationGetter)Reread(mid).Locations.Single().MergeOnto(whole);

        merged.WorldLocationRadius.ShouldBe(9);
        merged.ActorFadeMult.ShouldBe(4);
        merged.LocationRefTypeReferencesStatic!.Concat(merged.LocationRefTypeReferencesAdded!).Select(x => x.Ref.FormKey.ID).ShouldBe([0x902u, 0x903u]);
    }

    [Fact]
    public void PersistentCell_IsWrittenWithItsFlag()
    {
        var mod = new Fallout4Mod(Low, Release);
        var worldspace = mod.Worldspaces.AddNew();
        worldspace.TopCell = new Cell(mod.GetNextFormKey(), Release);
        Reread(mod).Worldspaces.Single().TopCell!.MajorFlags.ShouldBe(Cell.MajorFlag.Persistent);
        worldspace.TopCell.MajorRecordFlagsRaw.ShouldBe(0);
    }
}
