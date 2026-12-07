using System.Text;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Binary.Headers;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Mutagen.Bethesda.Plugins.Meta;
using Mutagen.Bethesda.Starfield;
using Noggog;
using Shouldly;
using Xunit;
using static Mutagen.Bethesda.UnitTests.Plugins.Records.Starfield.StarfieldTestRecords;

namespace Mutagen.Bethesda.UnitTests.Plugins.Records.Starfield;

// Four values that had a meaning and no name, each followed through the game and the Creation Kit
// (roundtrip/overnight/un-a to un-d): the second form ID of a static collection part, the blueprint part origin of a
// location's persistent references, an activity's ID, and a navmesh's cell border sides (in NavmeshInfoTests).
public class NamedValueTests
{
    private static FormKey Key(uint id) => new(TestModKey, id);
    private static byte[] U32(uint value) => BitConverter.GetBytes(value);
    private static byte[] Cat(params byte[][] parts) => parts.SelectMany(x => x).ToArray();

    private static MajorRecordFrame Written(IBinaryItem item) => GameConstants.Starfield.MajorRecord(Write(w => item.WriteToBinary(w)));
    private static byte[] Sub(MajorRecordFrame record, string sig) => record.FindSubrecord(new RecordType(sig)).Content.ToArray();
    private static byte[] All(MajorRecordFrame record) => record.HeaderAndContentData.ToArray();

    // ONAM is the part's base and a second form ID, the material swap of Fallout 76, which Starfield keeps and never uses;
    // both go through the form ID translation, so both are links
    [Fact]
    public void StaticPart_SecondFormId()
    {
        var collection = new StaticCollection(Key(0x800), StarfieldRelease.Starfield);
        var part = new StaticPart();
        part.Static.SetTo(Key(0x111));
        part.UnusedMaterialSwap.SetTo(Key(0x222));
        collection.Parts.Add(part);
        var written = Written(collection);
        Sub(written, "ONAM").ShouldBe(Cat(U32(0x111), U32(0x222)));
        foreach (var read in ReadBoth<IStaticCollectionGetter>(All(written), f => StaticCollection.CreateFromBinary(f), (s, p) => StaticCollectionBinaryOverlay.StaticCollectionFactory(s, p)))
        {
            var one = read.Parts.ShouldHaveSingleItem();
            one.Static.FormKey.ID.ShouldBe(0x111u);
            one.UnusedMaterialSwap.FormKey.ID.ShouldBe(0x222u);
            read.EnumerateFormLinks().Select(l => l.FormKey.ID).ShouldContain(0x222u);
        }
    }

    // Both programs take a 4-byte ONAM and leave the second form ID null
    [Fact]
    public void StaticPart_FourByteOnam()
    {
        var collection = new StaticCollection(Key(0x800), StarfieldRelease.Starfield);
        var part = new StaticPart { ONAMDataTypeState = StaticPart.ONAMDataType.Break0 };
        part.Static.SetTo(Key(0x111));
        collection.Parts.Add(part);
        var written = Written(collection);
        Sub(written, "ONAM").ShouldBe(U32(0x111));
        foreach (var read in ReadBoth<IStaticCollectionGetter>(All(written), f => StaticCollection.CreateFromBinary(f), (s, p) => StaticCollectionBinaryOverlay.StaticCollectionFactory(s, p)))
        {
            var one = read.Parts.ShouldHaveSingleItem();
            one.Static.FormKey.ID.ShouldBe(0x111u);
            one.UnusedMaterialSwap.IsNull.ShouldBeTrue();
        }
    }

    // A part of a static collection may be another static collection
    [Fact]
    public void StaticPart_TakesAStaticCollection()
    {
        var part = new StaticPart();
        part.Static.SetTo(new StaticCollection(Key(0x801), StarfieldRelease.Starfield));
        part.Static.FormKey.ID.ShouldBe(0x801u);
    }

    [Fact]
    public void LocationReference_BlueprintPartOrigin()
    {
        new LocationReference().BlueprintPartOrigin.ShouldBe(-1);

        var location = new Location(Key(0x800), StarfieldRelease.Starfield);
        var entry = new LocationReference { BlueprintPartOrigin = 14 };
        entry.Actor.SetTo(Key(0x111));
        entry.Location.SetTo(Key(0x222));
        location.AddedPersistLocationReferences = new() { entry };
        var written = Written(location);
        var acpr = Sub(written, "ACPR");
        acpr.Length.ShouldBe(16);
        acpr.AsSpan(0, 8).ToArray().ShouldBe(Cat(U32(0x111), U32(0x222)));
        acpr.AsSpan(12, 4).ToArray().ShouldBe(BitConverter.GetBytes(14));
        foreach (var read in ReadBoth<ILocationGetter>(All(written), f => Location.CreateFromBinary(f), (s, p) => LocationBinaryOverlay.LocationFactory(s, p)))
        {
            read.AddedPersistLocationReferences.ShouldNotBeNull().ShouldHaveSingleItem().BlueprintPartOrigin.ShouldBe(14);
        }
    }

    // ANAM keeps its text form: the game parses "res:" and three hex numbers, or a path
    [Fact]
    public void Activity_ID()
    {
        const string id = "res:58BA8EE8:0005A849:A791608D";
        var activity = new Activity { ActivityType = "Kill", ID = id };
        var bytes = Write(w => activity.WriteToBinary(w));
        var text = Encoding.ASCII.GetString(bytes);
        var at = text.IndexOf("ANAM", StringComparison.Ordinal);
        at.ShouldBeGreaterThan(0);
        BitConverter.ToUInt16(bytes, at + 4).ShouldBe((ushort)(id.Length + 1));
        Encoding.ASCII.GetString(bytes, at + 6, id.Length).ShouldBe(id);
        var read = Activity.CreateFromBinary(new MutagenFrame(new MutagenMemoryReadStream(bytes, Meta())));
        read.ID.ShouldBe(id);
    }
}
