using System.Text;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Mutagen.Bethesda.Plugins.Masters;
using Mutagen.Bethesda.Plugins.Meta;
using Mutagen.Bethesda.Plugins.Records;
using Mutagen.Bethesda.Skyrim;
using Shouldly;
using Xunit;

namespace Mutagen.Bethesda.UnitTests.Plugins.Records.Skyrim;

// GameConstants.KeepUnchangedRecordBytes (Skyrim): a record read with its bytes kept is written with those bytes where
// it is unchanged, and what is written always reads back as the record (ContentOriginals).
public class UnchangedRecordBytesTests
{
    private static readonly ModKey TestModKey = new("Test", ModType.Plugin);

    private static ParsingMeta Meta(bool keep)
    {
        var masters = SeparatedMasterPackage.NotSeparate(new MasterReferenceCollection(TestModKey));
        return new ParsingMeta(GameConstants.SkyrimSE, TestModKey, masters) { KeepCompressedRecords = keep };
    }

    private static byte[] Sub(string type, params byte[] content) =>
        Encoding.ASCII.GetBytes(type).Concat(BitConverter.GetBytes(checked((ushort)content.Length))).Concat(content).ToArray();

    private static byte[] Record(string type, params byte[][] subrecords)
    {
        var body = subrecords.SelectMany(x => x).ToArray();
        var record = new MemoryStream();
        record.Write(Encoding.ASCII.GetBytes(type));
        record.Write(BitConverter.GetBytes(body.Length));
        record.Write(BitConverter.GetBytes(0));
        record.Write(BitConverter.GetBytes(0x800));
        record.Write(BitConverter.GetBytes(0));
        record.Write(BitConverter.GetBytes((ushort)44));
        record.Write(BitConverter.GetBytes((ushort)0));
        record.Write(body);
        return record.ToArray();
    }

    private static byte[] Write(IMajorRecordGetter record)
    {
        var masters = new MasterReferenceCollection(TestModKey);
        var bundle = new WritingBundle(GameConstants.SkyrimSE)
        {
            MasterReferences = masters,
            SeparatedMasterPackage = SeparatedMasterPackage.NotSeparate(masters),
        };
        var memStream = new MemoryStream();
        using (var writer = new MutagenWriter(memStream, bundle, dispose: false))
        {
            ((IBinaryItem)record).WriteToBinary(writer);
        }
        return memStream.ToArray();
    }

    private static byte[] Subrecord(byte[] bytes, string type, int nth = 0)
    {
        var target = Encoding.ASCII.GetBytes(type);
        for (int i = 24; i + 6 <= bytes.Length;)
        {
            var len = BitConverter.ToUInt16(bytes, i + 4);
            if (bytes.AsSpan(i, 4).SequenceEqual(target) && nth-- == 0) return bytes.AsSpan(i + 6, len).ToArray();
            i += 6 + len;
        }
        throw new ArgumentException($"No {type}");
    }

    // A topic whose subtype number is the old one (0x49 for HELO): Mutagen's fields write 0x4F
    private static readonly byte[] LegacyTopic = Record("DIAL",
        Sub("EDID", Encoding.ASCII.GetBytes("TestTopic\0")),
        Sub("PNAM", BitConverter.GetBytes(50f)),
        Sub("DATA", 0x00, 0x07, 0x49, 0x00),
        Sub("SNAM", Encoding.ASCII.GetBytes("HELO")),
        Sub("TIFC", 0, 0, 0, 0));

    private static DialogTopic ReadTopic(byte[] bytes, bool keep) =>
        DialogTopic.CreateFromBinary(new MutagenFrame(new MutagenMemoryReadStream(bytes, Meta(keep))));

    [Fact]
    public void Unchanged_IsWrittenWithTheBytesRead()
    {
        Write(ReadTopic(LegacyTopic, keep: true)).ShouldBe(LegacyTopic);
        // Without the kept bytes the record is written from its fields
        Subrecord(Write(ReadTopic(LegacyTopic, keep: false)), "DATA").ShouldBe(new byte[] { 0x00, 0x07, 0x4F, 0x00 });
    }

    [Fact]
    public void Changed_TheChangeIsWrittenAndTheOtherSubrecordsKeepTheirBytes()
    {
        var topic = ReadTopic(LegacyTopic, keep: true);
        topic.EditorID = "Renamed";

        var written = Write(topic);

        Subrecord(written, "EDID").ShouldBe(Encoding.ASCII.GetBytes("Renamed\0"));
        Subrecord(written, "DATA").ShouldBe(new byte[] { 0x00, 0x07, 0x49, 0x00 });
        var back = ReadTopic(written, keep: false);
        back.EditorID.ShouldBe("Renamed");
        back.Subtype.ShouldBe(topic.Subtype);
    }

    [Fact]
    public void ChangedSubrecord_IsNeverWrittenWithItsOldContent()
    {
        var topic = ReadTopic(LegacyTopic, keep: true);
        topic.Priority = 75f;

        var written = Write(topic);

        Subrecord(written, "PNAM").ShouldBe(BitConverter.GetBytes(75f));
        ReadTopic(written, keep: false).Priority.ShouldBe(75f);
    }

    // Skyrim.esm NobleBench01 (06B57B): the file has marker 1 before marker 0, Mutagen writes them by number. The kept
    // and the written subrecords then don't match by place, and a change of marker 0 must not land on marker 1.
    private static readonly byte[] BenchMarkersOneThenZero = Record("FURN",
        Sub("EDID", Encoding.ASCII.GetBytes("Bench\0")),
        Sub("OBND", new byte[12]),
        Sub("MNAM", 0x03, 0x00, 0x00, 0x40),
        Sub("WBDT", 0x00, 0xFF),
        Sub("ENAM", 1, 0, 0, 0),
        Sub("NAM0", 1, 0, 2, 0),
        Sub("ENAM", 0, 0, 0, 0),
        Sub("NAM0", 2, 0, 2, 0),
        Sub("FNPR", 1, 0, 3, 0),
        Sub("FNPR", 1, 0, 3, 0));

    private static Furniture ReadFurniture(byte[] bytes, bool keep) =>
        Furniture.CreateFromBinary(new MutagenFrame(new MutagenMemoryReadStream(bytes, Meta(keep))));

    [Fact]
    public void RepeatedSubrecordsInAnotherOrder_UnchangedIsWrittenAsRead()
    {
        Write(ReadFurniture(BenchMarkersOneThenZero, keep: true)).ShouldBe(BenchMarkersOneThenZero);
    }

    [Fact]
    public void RepeatedSubrecordsInAnotherOrder_AChangeLandsOnItsOwnEntry()
    {
        var bench = ReadFurniture(BenchMarkersOneThenZero, keep: true);
        bench.Markers![0].DisabledEntryPoints!.Type.ShouldBe(Furniture.AnimationType.Lay);
        bench.Markers[1].DisabledEntryPoints!.Type.ShouldBe(Furniture.AnimationType.Sit);
        bench.Markers[0].DisabledEntryPoints!.Type = Furniture.AnimationType.Lean;

        var back = ReadFurniture(Write(bench), keep: false);

        back.Markers![0].DisabledEntryPoints!.Type.ShouldBe(Furniture.AnimationType.Lean);
        back.Markers[1].DisabledEntryPoints!.Type.ShouldBe(Furniture.AnimationType.Sit);
        // The same as the record written from its fields alone gives
        var plain = ReadFurniture(Write(ReadFurniture(Write(bench), keep: false)), keep: false);
        back.Equals(plain).ShouldBeTrue();
    }
}
