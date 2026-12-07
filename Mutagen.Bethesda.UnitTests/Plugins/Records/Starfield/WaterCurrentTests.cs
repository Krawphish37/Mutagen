using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Binary.Headers;
using Mutagen.Bethesda.Plugins.Meta;
using Mutagen.Bethesda.Starfield;
using Shouldly;
using Xunit;
using static Mutagen.Bethesda.UnitTests.Plugins.Records.Starfield.StarfieldTestRecords;

namespace Mutagen.Bethesda.UnitTests.Plugins.Records.Starfield;

// Water currents (CELL and REFR): XWCN counts XWCU's 16-byte rows, and XWCU is a run of entries of three or four rows.
// The last four bytes of an entry's third row are its type, and the game's cell loader steps by it: three rows for
// types 0 and 1, four for 2 and 3. Mutagen had a flat list of 16-byte rows (a vector and four bytes each), which
// split one entry into three or four items and let a writer put down a row count the loader would not step by. Now
// both have WaterCurrents, a list of entries: XWCN is written from the entries' types.
// The water current data on REFR (XCZR/XCZC + XCZA) names XCZR Reference.
// Starfield.esm: XWCN 3 or 4 on all 4 records that have it (2 CELL, 2 REFR), XWCU 48 or 64 bytes.
public class WaterCurrentTests
{
    // XWCN + XWCU of BanditTrail06 (2AD41B:Starfield.esm): one entry of type 3, four rows
    private const string CellCount = "04-00-00-00";
    private const string CellVelocities = "00-00-00-00-00-00-00-00-00-00-00-00-00-00-00-00-00-00-00-00-00-00-00-00-00-00-00-00-00-00-00-00-99-BA-FB-42-05-38-E3-C2-BD-16-75-42-03-00-00-00-00-00-00-00-00-00-80-BF-00-00-00-80-00-00-80-3F";

    // Whole REFR 007064 (Starfield.esm): XLYR, BOLV, XWCN 3, XWCU, XSCL, DATA (its DATA holds a -0.0 that Mutagen writes
    // as 0, so only XWCN and XWCU are compared)
    private const string Ref007064 = "4E414D4504004F080300584C5952040027B12500424F4C56020001005857434E0400030000005857435530000000000000000000000000000000000000000000000000000000000000000000879EC5C183A13FC20000803F010000005853434C04000000C03F444154411800E373FAC1C0D26FC25FE692422852ABA700000080FFFF4137";

    // REFR 3194D8 (Starfield.esm) without its XPRM (a separate issue: the primitive colour floats are stored as bytes):
    // water current data, two references (25CA9B, 007064) and a cell
    // (NewAtlantisSpaceport 0125B6:Starfield.esm), each with XCZA
    private const string Ref3194D8 = "4E414D450400C400000058435A5204009BCA250058435A4104000000000058435A5204006470000058435A4104000000000058435A430400B625010058435A41040000000000444154411800879EC5C183A13FC29089AE42000000000000000000000000";

    [Fact]
    public void Cell_OneEntryOfFourRows()
    {
        var bytes = Record("CELL", Subrecord("XWCN", CellCount), Subrecord("XWCU", CellVelocities));
        foreach (var cell in ReadBoth<ICellGetter>(bytes, f => Cell.CreateFromBinary(f), (s, p) => CellBinaryOverlay.CellFactory(s, p)))
        {
            var current = cell.WaterCurrents.ShouldHaveSingleItem();
            current.Type.ShouldBe(WaterCurrent.ZoneType.Plane);
            current.LinearVelocity.X.ShouldBe(0f);
            current.Shape1.X.ShouldBe(125.86445f, 0.0001f);
            current.Shape1.Y.ShouldBe(-113.60941f, 0.0001f);
            current.Shape2.Y.ShouldBe(-1f);
            current.Shape2W.ShouldBe(1f);
            var written = GameConstants.Starfield.MajorRecord(Write(w => cell.WriteToBinary(w)));
            written.FindSubrecord(new RecordType("XWCN")).Content.ToArray().ShouldBe(Hex(CellCount));
            // -0.0 (the fourth row's Z) is written back as -0.0: everything is written back as read
            written.FindSubrecord(new RecordType("XWCU")).Content.ToArray().ShouldBe(Hex(CellVelocities));
        }
    }

    [Fact]
    public void PlacedObject_OneEntryOfThreeRows()
    {
        foreach (var refr in ReadBoth<IPlacedObjectGetter>(Record("REFR", Hex(Ref007064)), f => PlacedObject.CreateFromBinary(f), (s, p) => PlacedObjectBinaryOverlay.PlacedObjectFactory(s, p)))
        {
            var current = refr.WaterCurrents.ShouldHaveSingleItem();
            current.Type.ShouldBe(WaterCurrent.ZoneType.Circle);
            current.LinearVelocity.X.ShouldBe(0f);
            current.Shape1.X.ShouldBe(-24.702406f, 0.0001f);
            current.Shape1.Y.ShouldBe(-47.907726f, 0.0001f);
            current.Shape1.Z.ShouldBe(1f);
            var written = GameConstants.Starfield.MajorRecord(Write(w => refr.WriteToBinary(w)));
            written.FindSubrecord(new RecordType("XWCN")).Content.ToArray().ShouldBe(Hex("03-00-00-00"));
            written.FindSubrecord(new RecordType("XWCU")).Content.ToArray().ShouldBe(Hex(Ref007064).AsSpan(0x2C, 48).ToArray());
        }
    }

    // Two entries in one XWCU: three rows (type 1), then four (type 3). No plugin has more than one entry.
    [Fact]
    public void TwoEntries_SplitByTheirTypes()
    {
        var entries = Hex(Ref007064).AsSpan(0x2C, 48).ToArray().Concat(Hex(CellVelocities)).ToArray();
        var bytes = Record("CELL", Subrecord("XWCN", "07-00-00-00"), Subrecord("XWCU", entries));
        foreach (var cell in ReadBoth<ICellGetter>(bytes, f => Cell.CreateFromBinary(f), (s, p) => CellBinaryOverlay.CellFactory(s, p)))
        {
            cell.WaterCurrents.Count.ShouldBe(2);
            cell.WaterCurrents[0].Type.ShouldBe(WaterCurrent.ZoneType.Circle);
            cell.WaterCurrents[0].Shape1.Z.ShouldBe(1f);
            cell.WaterCurrents[1].Type.ShouldBe(WaterCurrent.ZoneType.Plane);
            cell.WaterCurrents[1].Shape2.Y.ShouldBe(-1f);
            var written = GameConstants.Starfield.MajorRecord(Write(w => cell.WriteToBinary(w)));
            written.FindSubrecord(new RecordType("XWCN")).Content.ToArray().ShouldBe(Hex("07-00-00-00"));
            written.FindSubrecord(new RecordType("XWCU")).Content.ToArray().ShouldBe(entries);
        }
    }

    [Fact]
    public void PlacedObject_WaterCurrentData()
    {
        foreach (var refr in ReadBoth<IPlacedObjectGetter>(Record("REFR", Hex(Ref3194D8)), f => PlacedObject.CreateFromBinary(f), (s, p) => PlacedObjectBinaryOverlay.PlacedObjectFactory(s, p)))
        {
            refr.WaterCurrentReferences.Select(x => x.Reference.FormKey.ID).ShouldBe(new uint[] { 0x25CA9B, 0x007064 });
            refr.CurrentZoneCell!.CurrentZoneCell.FormKey.ID.ShouldBe(0x0125B6u);
            var written = GameConstants.Starfield.MajorRecord(Write(w => refr.WriteToBinary(w)));
            written.Content.ToArray().ShouldBe(Hex(Ref3194D8));
        }
    }

    [Fact]
    public void RowCount_IsWrittenFromTheTypes()
    {
        // XWCN is the number of rows: three for a type 0 or 1 entry, four for a type 2 or 3, whatever the entry holds
        var refr = new PlacedObject(new FormKey(TestModKey, 0x800), StarfieldRelease.Starfield);
        refr.WaterCurrents.Add(new WaterCurrent { Type = WaterCurrent.ZoneType.Circle });
        refr.WaterCurrents.Add(new WaterCurrent { Type = WaterCurrent.ZoneType.Plane });
        refr.WaterCurrents.Add(new WaterCurrent());
        var written = GameConstants.Starfield.MajorRecord(Write(w => ((IPlacedObjectGetter)refr).WriteToBinary(w)));
        written.FindSubrecord(new RecordType("XWCN")).Content.ToArray().ShouldBe(Hex("0A-00-00-00"));
        written.FindSubrecord(new RecordType("XWCU")).ContentLength.ShouldBe(160);
    }

    [Fact]
    public void NoEntries_WritesNeitherSubrecord()
    {
        var refr = new PlacedObject(new FormKey(TestModKey, 0x800), StarfieldRelease.Starfield);
        var written = GameConstants.Starfield.MajorRecord(Write(w => ((IPlacedObjectGetter)refr).WriteToBinary(w)));
        written.EnumerateSubrecords().Select(s => s.RecordType.Type).ShouldNotContain("XWCN");
        written.EnumerateSubrecords().Select(s => s.RecordType.Type).ShouldNotContain("XWCU");
    }

    // The game's loader has sizes for types 0 to 3 only
    [Fact]
    public void TypeAboveThree_IsRefusedOnWrite()
    {
        var refr = new PlacedObject(new FormKey(TestModKey, 0x800), StarfieldRelease.Starfield);
        refr.WaterCurrents.Add(new WaterCurrent { Type = (WaterCurrent.ZoneType)4 });
        Should.Throw<Exception>(() => Write(w => ((IPlacedObjectGetter)refr).WriteToBinary(w)));
    }
}
