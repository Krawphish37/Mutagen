using System.Text;
using Mutagen.Bethesda.Plugins.Binary.Overlay;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Mutagen.Bethesda.Starfield;
using Shouldly;
using Xunit;
using static Mutagen.Bethesda.UnitTests.Plugins.Records.Starfield.StarfieldTestRecords;

namespace Mutagen.Bethesda.UnitTests.Plugins.Records.Starfield;

// NoteProgram's own (typeless) binary: File, then the link the game reads from SNAM on every type of note (four
// bytes; xEdit has them as unused), when four bytes follow. On a NOTE, Note.cs reads and writes the link as the SNAM
// subrecord (NoteSnamTests); these tests read the object on its own with both readers.
public class NoteProgramGeneratedTests
{
    private static byte[] Bytes(string file, byte[] rest) => Encoding.ASCII.GetBytes(file + "\0").Concat(rest).ToArray();

    private static IEnumerable<INoteProgramGetter> Read(byte[] bytes) => ReadBoth<INoteProgramGetter>(bytes,
        f => NoteProgram.CreateFromBinary(f), (s, p) => NoteProgramBinaryOverlay.NoteProgramFactory(s, p));

    private static byte[] Written(INoteProgramGetter prog) => Write(w => ((IBinaryItem)prog).WriteToBinary(w));

    [Fact]
    public void FileThenForm_BothReaders_WrittenBack()
    {
        var bytes = Bytes("Program.swf", Hex("34120000"));
        foreach (var prog in Read(bytes))
        {
            prog.File.ShouldBe("Program.swf");
            prog.Form.FormKey.ID.ShouldBe(0x1234u);
            Written(prog).ShouldBe(bytes);
            Written(prog.DeepCopy()).ShouldBe(bytes);
        }
    }

    [Fact]
    public void NothingAfterFile_FormIsNull()
    {
        var bytes = Bytes("Program.swf", []);
        foreach (var prog in Read(bytes))
        {
            prog.File.ShouldBe("Program.swf");
            prog.Form.IsNull.ShouldBeTrue();
            prog.Form.FormKeyNullable.ShouldBeNull();
            Written(prog).ShouldBe(bytes);
        }
    }

    // The overlay's factory moves the stream past the whole object
    [Fact]
    public void OverlayFactory_EndsAfterForm()
    {
        var bytes = Bytes("Program.swf", Hex("34120000"));
        var meta = Meta();
        var stream = new OverlayStream(bytes, meta);
        NoteProgramBinaryOverlay.NoteProgramFactory(stream, new BinaryOverlayFactoryPackage(meta));
        stream.Position.ShouldBe(bytes.Length);
    }

    [Fact]
    public void NewProgram_WritesFileThenForm()
    {
        var prog = new NoteProgram { File = "a" };
        prog.Form.SetTo(new Mutagen.Bethesda.Plugins.FormKey(TestModKey, 0x800));
        Written(prog).ShouldBe(Bytes("a", Hex("00080000")));
    }
}
