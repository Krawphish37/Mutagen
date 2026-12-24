using Mutagen.Bethesda.Fallout4;
using Mutagen.Bethesda.Plugins.Binary.Overlay;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Meta;
using Shouldly;
using Xunit;

namespace Mutagen.Bethesda.UnitTests.Plugins.Records.Fallout4;

/// <summary>
/// A field that official has as bytes of any length and that has a type now: a subrecord of another length stays an unread one
/// </summary>
public class OtherLengthTests
{
    [Theory]
    [InlineData(0, false)]
    [InlineData(3, false)]
    [InlineData(4, true)]
    [InlineData(5, false)]
    public void StartScenePhaseIndex(int length, bool read)
    {
        var content = new byte[length];
        if (length > 0) content[0] = 2;
        var bytes = RawRecordBytes.Record(GameConstants.Fallout4, "INFO", ("INTV", content), ("ALFA", RawRecordBytes.U32(7)));
        using var reader = new MutagenBinaryReadStream(new MemoryStream(bytes), RawRecordBytes.Meta(GameConstants.Fallout4));
        foreach (var item in new[]
                 {
                     DialogResponses.CreateFromBinary(new MutagenFrame(reader)),
                     DialogResponsesBinaryOverlay.DialogResponsesFactory(bytes, new BinaryOverlayFactoryPackage(RawRecordBytes.Meta(GameConstants.Fallout4))),
                 })
        {
            item.StartScenePhaseIndex.ShouldBe(read ? 2u : null);
            item.UnknownSubrecords.HasValue.ShouldBe(!read);
            if (!read) item.UnknownSubrecords!.Value.Span[6..].ToArray().ShouldBe(content);
            item.ForcedAlias.ShouldBe(7);
        }
    }
}
