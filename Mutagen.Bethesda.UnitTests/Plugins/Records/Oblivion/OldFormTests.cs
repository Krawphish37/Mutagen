using System.Buffers.Binary;
using System.Text;
using Mutagen.Bethesda.Oblivion;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Binary.Overlay;
using Mutagen.Bethesda.Plugins.Binary.Parameters;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Meta;
using Mutagen.Bethesda.Plugins.Order;
using Mutagen.Bethesda.Plugins.Records;
using Noggog;
using Shouldly;
using Xunit;

namespace Mutagen.Bethesda.UnitTests.Plugins.Records.Oblivion;

/// <summary>
/// Older forms of Oblivion's subrecords, a mod's own skills, and the parts that begin an entry
/// </summary>
public class OldFormTests
{
    private static readonly ModKey Plugin = "OldForms.esp";
    private static readonly ModKey First = "First.esm";
    private static readonly ModKey Second = "Second.esm";

    private static OblivionMod Mod() => new(Plugin, OblivionRelease.Oblivion);

    private static byte[] Write(IModGetter mod, params ModKey[] masters)
    {
        using var stream = new MemoryStream();
        mod.WriteToBinary(stream, masters.Length == 0
            ? BinaryWriteParameters.Default
            : BinaryWriteParameters.Default with
            {
                MastersListContent = MastersListContentOption.NoCheck,
                MastersListOrdering = new MastersListOrderingByLoadOrder(masters.And(Plugin)),
            });
        return stream.ToArray();
    }

    // The content of the nth subrecord of a type in a written plugin
    private static byte[] Sub(byte[] written, string type, int turn = 0)
    {
        var tag = Encoding.ASCII.GetBytes(type);
        var at = -1;
        for (int i = 0; i <= turn; i++) at = written.AsSpan(at + 1).IndexOf(tag) + at + 1;
        return written.AsSpan(at + 6, BinaryPrimitives.ReadUInt16LittleEndian(written.AsSpan(at + 4))).ToArray();
    }

    private static IEnumerable<IOblivionModGetter> BothReaders(byte[] written)
    {
        using var tmp = TestPathing.GetTempFolder(nameof(OldFormTests));
        var path = Path.Combine(tmp.Dir.Path, Plugin.FileName);
        File.WriteAllBytes(path, written);
        yield return OblivionMod.CreateFromBinary(path, OblivionRelease.Oblivion);
        yield return OblivionMod.CreateFromBinaryOverlay(new MemoryStream(written), OblivionRelease.Oblivion, Plugin);
    }

    private static byte[] Bytes(params object[] values) => values.SelectMany(v => v switch
    {
        float f => BitConverter.GetBytes(f),
        int i => BitConverter.GetBytes(i),
        ushort s => BitConverter.GetBytes(s),
        _ => throw new NotImplementedException(),
    }).ToArray();

    [Fact]
    public void WaterOf86Bytes_HoldsRainAndDisplacement()
    {
        var mod = Mod();
        mod.Waters.AddNew().Data = new WaterData
        {
            Versioning = WaterData.VersioningBreaks.Break3,
            RainSimulatorForce = 0.1f,
            RainSimulatorVelocity = 0.6f,
            RainSimulatorFalloff = 0.985f,
            DisplacementSimulatorForce = 0.4f,
            DisplacementSimulatorVelocity = 0.5f,
            DisplacementSimulatorFalloff = 0.9f,
            Damage = 7,
        };
        var written = Write(mod);
        Sub(written, "DATA").Length.ShouldBe(86);
        Sub(written, "DATA")[60..].ShouldBe(Bytes(0.1f, 0.6f, 0.985f, 0.4f, 0.5f, 0.9f, (ushort)7));
        foreach (var read in BothReaders(written))
        {
            var data = read.Waters.First().Data!;
            data.RainSimulatorDampner.ShouldBe(0);
            data.RainSimulatorStartingSize.ShouldBe(0);
            data.DisplacementSimulatorForce.ShouldBe(0.4f);
            data.DisplacementSimulatorVelocity.ShouldBe(0.5f);
            data.DisplacementSimulatorFalloff.ShouldBe(0.9f);
            data.Damage.ShouldBe((ushort)7);
        }
    }

    [Fact]
    public void WaterOf62Bytes_GrowsForTheDisplacement()
    {
        var mod = Mod();
        mod.Waters.AddNew().Data = new WaterData
        {
            Versioning = WaterData.VersioningBreaks.Break2 | WaterData.VersioningBreaks.Break3,
            DisplacementSimulatorFalloff = 0.9f,
        };
        Sub(Write(mod), "DATA").Length.ShouldBe(86);
    }

    [Fact]
    public void WaterOf42Bytes_HoldsNumbersAndAColor()
    {
        var mod = Mod();
        mod.Waters.AddNew().Data = new WaterData
        {
            Versioning = WaterData.VersioningBreaks.Break1 | WaterData.VersioningBreaks.Break2 | WaterData.VersioningBreaks.Break3,
            WindVelocity = 10,
            Unknown2 = 60,
            Unknown3 = 150,
            UnknownColor = System.Drawing.Color.FromArgb(0, 0xFF, 0x66, 0x55),
            Damage = 50,
        };
        var written = Write(mod);
        Sub(written, "DATA")[28..].ShouldBe(Bytes(60, 150, 0x005566FF, (ushort)50));
        foreach (var read in BothReaders(written))
        {
            var data = read.Waters.First().Data!;
            data.Unknown2.ShouldBe(60);
            data.Unknown3.ShouldBe(150);
            data.UnknownColor.ToArgb().ShouldBe(0x00FF6655);
            data.ScrollXSpeed.ShouldBe(0);
            data.FogDistanceNearPlane.ShouldBe(0);
            data.Damage.ShouldBe((ushort)50);
        }
    }

    private static T[] BothRead<T>(string type, string subrecord, byte[] content, Func<MutagenFrame, T> create, Func<ReadOnlyMemorySlice<byte>, BinaryOverlayFactoryPackage, T> overlay)
    {
        var bytes = RawRecordBytes.Record(GameConstants.Oblivion, type, (subrecord, content));
        using var reader = new MutagenBinaryReadStream(new MemoryStream(bytes), RawRecordBytes.Meta(GameConstants.Oblivion));
        return [create(new MutagenFrame(reader)), overlay(bytes, new BinaryOverlayFactoryPackage(RawRecordBytes.Meta(GameConstants.Oblivion)))];
    }

    // No installed record is as short as these. Official reads them
    [Theory]
    [InlineData(40)]
    [InlineData(84)]
    public void WaterWithoutItsDamage(int length)
    {
        var content = new byte[length];
        BitConverter.GetBytes(3f).CopyTo(content, 0);
        content[^12] = 1;
        foreach (var water in BothRead<IWaterGetter>("WATR", "DATA", content, f => Water.CreateFromBinary(f), (b, p) => WaterBinaryOverlay.WaterFactory(b, p)))
        {
            water.Data!.WindVelocity.ShouldBe(3);
            water.Data.Damage.ShouldBe((ushort)0);
            if (length == 40) water.Data.Unknown2.ShouldBe(1);
            else water.Data.DisplacementSimulatorForce.ShouldNotBe(0);
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void SkillNumberOfFewerBytes(int length)
    {
        foreach (var skill in BothRead<ISkillRecordGetter>("SKIL", "INDX", [14, .. new byte[length - 1]], f => SkillRecord.CreateFromBinary(f), (b, p) => SkillRecordBinaryOverlay.SkillRecordFactory(b, p)))
        {
            skill.Skill.ShouldBe((ActorValue)14);
            skill.ActorValueItem.IsNull.ShouldBeTrue();
        }
    }

    [Theory]
    [InlineData(4u, 1)]
    [InlineData(255u, 1)]
    [InlineData(984707u, 4)]
    public void SpeedTreeSeed_IsAPlaceOrAWholeSeed(uint seed, int length)
    {
        var mod = Mod();
        var cell = new Cell(mod) { Flags = Cell.Flag.IsInteriorCell };
        cell.Temporary.Add(new PlacedObject(mod) { SpeedTreeSeed = seed });
        mod.Cells.Add(new CellBlock { SubBlocks = { new CellSubBlock { Cells = { cell } } } });
        var written = Write(mod);
        Sub(written, "XSED").Length.ShouldBe(length);
        foreach (var read in BothReaders(written))
        {
            read.EnumerateMajorRecords<IPlacedObjectGetter>().Single().SpeedTreeSeed.ShouldBe(seed);
        }
    }

    [Fact]
    public void CellGroups_StandInTheGamesOrder()
    {
        var mod = Mod();
        var cell = new Cell(mod) { Flags = Cell.Flag.IsInteriorCell };
        cell.Persistent.Add(new PlacedObject(mod) { Count = 1 });
        cell.Temporary.Add(new PlacedObject(mod) { Count = 2 });
        cell.VisibleWhenDistant.Add(new PlacedObject(mod) { Count = 3 });
        mod.Cells.Add(new CellBlock { SubBlocks = { new CellSubBlock { Cells = { cell } } } });
        var written = Write(mod);
        Enumerable.Range(0, 3).Select(i => (int)Sub(written, "XCNT", i)[0]).ShouldBe([1, 3, 2]);
        foreach (var read in BothReaders(written))
        {
            var back = read.EnumerateMajorRecords<ICellGetter>().Single();
            back.Temporary.Cast<IPlacedObjectGetter>().Single().Count.ShouldBe(2);
            back.VisibleWhenDistant.Cast<IPlacedObjectGetter>().Single().Count.ShouldBe(3);
        }
    }

    [Fact]
    public void ModsOwnSkill_FollowsItsItem()
    {
        var mod = Mod();
        var item = new Miscellaneous(mod) { Data = new MiscellaneousData { Weight = 2 } };
        item.OblivionMajorRecordFlags = OblivionMajorRecord.OblivionMajorRecordFlag.BorderRegion_ActorValue
            | OblivionMajorRecord.OblivionMajorRecordFlag.TurnOffFire_ActorValue;
        item.Data.ActorValueItem.SetTo(item);
        mod.Miscellaneous.Add(item);
        var skill = mod.Skills.AddNew();
        skill.ActorValueItem.SetTo(item);
        skill.Data = new SkillData();
        skill.Data.ActorValueItem.SetTo(item);
        foreach (var masters in new ModKey[][] { [First], [First, Second] })
        {
            mod.ModHeader.MasterReferences.SetTo(masters.Select(m => new MasterReference { Master = m }));
            var written = Write(mod, masters);
            var number = BitConverter.GetBytes(((uint)masters.Length << 24) | item.FormKey.ID);
            Sub(written, "INDX").ShouldBe(number);
            foreach (var read in BothReaders(written))
            {
                read.Miscellaneous.Single().Data!.ActorValueItem.FormKey.ShouldBe(item.FormKey);
                read.Miscellaneous.Single().Data!.Value.ShouldBe(0);
                read.Skills.Single().Skill.ShouldBe(ActorValue.None);
                read.Skills.Single().ActorValueItem.FormKey.ShouldBe(item.FormKey);
                read.Skills.Single().Data!.ActorValueItem.FormKey.ShouldBe(item.FormKey);
                Write(read, masters).ShouldBe(written);
            }
        }
        skill.Skill = ActorValue.Blade;
        skill.ActorValueItem.IsNull.ShouldBeTrue();
        Sub(Write(mod, First, Second), "INDX").ShouldBe(BitConverter.GetBytes((int)ActorValue.Blade));
    }

    private static IOblivionModGetter Overlay(IModGetter mod) =>
        OblivionMod.CreateFromBinaryOverlay(new MemoryStream(Write(mod)), OblivionRelease.Oblivion, Plugin);

    // Where a value stands in its subrecord, asked for by the path of its field; empty if it has no place
    private static string Place(IMajorRecordGetter record, string path) => string.Join(", ", record.GetValuePositions()[path]
        .Where(p => p.Kind == ValuePositionKind.Value)
        .Select(p => $"{p.Offset}+{p.Length}"));

    [Theory]
    [InlineData(WaterData.VersioningBreaks.Break3, "DisplacementSimulatorForce", "72+4")]
    [InlineData(WaterData.VersioningBreaks.Break3, "Damage", "84+2")]
    [InlineData(WaterData.VersioningBreaks.Break1 | WaterData.VersioningBreaks.Break2 | WaterData.VersioningBreaks.Break3, "Unknown2", "28+4")]
    [InlineData(WaterData.VersioningBreaks.Break0, "Damage", "0+2")]
    [InlineData(default(WaterData.VersioningBreaks), "DisplacementSimulatorForce", "80+4")]
    public void WaterValues_HaveTheirPlacesUnderData(WaterData.VersioningBreaks form, string field, string place)
    {
        var mod = Mod();
        mod.Waters.AddNew().Data = new WaterData { Versioning = form };
        Place(Overlay(mod).Waters.Single(), $"Data.{field}").ShouldBe(place);
    }

    [Theory]
    [InlineData(4u, "0+1")]
    [InlineData(984707u, "0+4")]
    public void SpeedTreeSeed_HasAPlace(uint seed, string place)
    {
        var mod = Mod();
        var cell = new Cell(mod) { Flags = Cell.Flag.IsInteriorCell };
        cell.Temporary.Add(new PlacedObject(mod) { SpeedTreeSeed = seed });
        mod.Cells.Add(new CellBlock { SubBlocks = { new CellSubBlock { Cells = { cell } } } });
        Place(Overlay(mod).EnumerateMajorRecords<IPlacedObjectGetter>().Single(), "SpeedTreeSeed").ShouldBe(place);
    }

    [Fact]
    public void NumberOfAnItemThatStandsForASkill_IsNotedAsTheLink()
    {
        var mod = Mod();
        var item = new Miscellaneous(mod) { Data = new MiscellaneousData { Weight = 2 } };
        item.OblivionMajorRecordFlags = OblivionMajorRecord.OblivionMajorRecordFlag.BorderRegion_ActorValue
            | OblivionMajorRecord.OblivionMajorRecordFlag.TurnOffFire_ActorValue;
        item.Data.ActorValueItem.SetTo(item);
        mod.Miscellaneous.Add(item);
        var read = Overlay(mod).Miscellaneous.Single();
        Place(read, "Data.ActorValueItem").ShouldBe("0+4");
        Place(read, "Data.Value").ShouldBeEmpty();

        // The same flags on an item that has a price
        item.Data.Value = 500;
        read = Overlay(mod).Miscellaneous.Single();
        read.Data!.Value.ShouldBe(500);
        read.Data!.ActorValueItem.IsNull.ShouldBeTrue();
        read.DeepCopy().Data!.Value.ShouldBe(500);
        Place(read, "Data.ActorValueItem").ShouldBeEmpty();
        Place(read, "Data.Value").ShouldBe("0+4");
    }

    [Fact]
    public void PartsThatBeginAnEntry_AreAlwaysWritten()
    {
        var mod = Mod();
        var faction = mod.Factions.AddNew();
        faction.Ranks.Add(new Rank { Insignia = "A" });
        faction.Ranks.Add(new Rank { Insignia = "B" });
        mod.Regions.AddNew().Areas.Add(new RegionArea { RegionPoints = [new P2Float(1, 2)] });
        var line = new DialogItem(mod);
        line.Responses.Add(new DialogResponse { ResponseText = "A" });
        mod.DialogTopics.AddNew().Items.Add(line);
        mod.Creatures.AddNew().Sounds.Add(new CreatureSound());
        var cell = new Cell(mod);
        cell.Persistent.Add(new PlacedObject(mod) { MapMarker = new MapMarker() });
        mod.Cells.Add(new CellBlock { SubBlocks = { new CellSubBlock { Cells = { cell } } } });
        var written = Write(mod);
        Sub(written, "RNAM").ShouldBe(BitConverter.GetBytes(0));
        Sub(written, "RNAM", 1).ShouldBe(BitConverter.GetBytes(1));
        Sub(written, "RPLI").ShouldBe(new byte[4]);
        Sub(written, "TRDT").ShouldBe(new byte[16]);
        Sub(written, "CSDT").ShouldBe(new byte[4]);
        Sub(written, "TNAM").ShouldBe(new byte[2]);
    }

    [Fact]
    public void LastVariableIndex_IsNeverBelowTheVariables()
    {
        var mod = Mod();
        var script = mod.Scripts.AddNew();
        script.Fields.LocalVariables.Add(new LocalVariable { Name = "A", Data = new LocalVariableData { Index = 4 } });
        Sub(Write(mod), "SCHR")[12].ShouldBe((byte)4);
        script.Fields.MetadataSummary.LastVariableIndex = 9;
        Sub(Write(mod), "SCHR")[12].ShouldBe((byte)9);
    }
}
