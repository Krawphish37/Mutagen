using Mutagen.Bethesda.Plugins.Binary.Overlay;
using Noggog;
using Shouldly;
using Xunit;

namespace Mutagen.Bethesda.UnitTests.Plugins.Binary;

// An overlay cuts each top-level group out of the plugin's one stream with PluginBinaryOverlay.LockExtractMemory. A
// parallel write reads the groups in an order that changes from run to run, and Noggog's BinaryReadStream (CSharpExt
// 4.3.0) loses its place in one order: a read larger than its buffer, then a smaller read that starts where it ended
// and buffers the next 4,096 bytes, then a seek to exactly the end of that window. DarkStar_Manufacturing.esm has it
// (PERK of 17 KB, AVIF, then COBJ 4,096 bytes after PERK's end): its exact-copy write failed about once in 20 runs.
public class LockExtractMemoryTests
{
    private const int Buffer = 4096;

    private static byte[] Content(int length) => Enumerable.Range(0, length).Select(i => (byte)(i % 251)).ToArray();

    [Fact]
    public void TheStreamAloneLosesItsPlace()
    {
        // The fault the workaround is for. When a Noggog update fixes it, this fails, and the workaround can go.
        var content = Content(20000);
        using var stream = new BinaryReadStream(new MemoryStream(content), Buffer);
        stream.Read(new byte[9000]).ShouldBe(9000);
        stream.Position = 9000;
        stream.Read(new byte[100]).ShouldBe(100);
        Should.Throw<ArgumentException>(() => stream.Position = 9000 + Buffer);
    }

    [Fact]
    public void ARangeAtTheEndOfTheBufferedWindowAfterALargeReadIsTheFilesBytes()
    {
        var content = Content(20000);
        using var stream = new BinaryReadStream(new MemoryStream(content), Buffer);
        PluginBinaryOverlay.LockExtractMemory(stream, 0, 9000).ToArray().ShouldBe(content[..9000]);
        PluginBinaryOverlay.LockExtractMemory(stream, 9000, 9100).ToArray().ShouldBe(content[9000..9100]);
        PluginBinaryOverlay.LockExtractMemory(stream, 9000 + Buffer, 9000 + Buffer + 500).ToArray()
            .ShouldBe(content[(9000 + Buffer)..(9000 + Buffer + 500)]);
    }

    [Fact]
    public void EveryOrderOfTheRangesGivesTheFilesBytes()
    {
        // Ranges laid out like a plugin's groups: one larger than two buffers, small ones after it, one starting a
        // buffer's length after the large one's end, and one past it; every order of the six
        var content = Content(30000);
        (int Min, int Max)[] ranges = [(0, 9000), (9000, 9100), (9100, 9400), (9400, 9000 + Buffer), (9000 + Buffer, 15000), (15000, 30000)];
        var orders = Permutations(Enumerable.Range(0, ranges.Length).ToArray()).ToList();
        orders.Count.ShouldBe(720);
        foreach (var order in orders)
        {
            using var stream = new BinaryReadStream(new MemoryStream(content), Buffer);
            foreach (var i in order)
            {
                var (min, max) = ranges[i];
                PluginBinaryOverlay.LockExtractMemory(stream, min, max).ToArray()
                    .ShouldBe(content[min..max], $"range {min}-{max} in the order {string.Join(",", order)}");
            }
        }
    }

    private static IEnumerable<int[]> Permutations(int[] items)
    {
        if (items.Length <= 1)
        {
            yield return items;
            yield break;
        }
        for (var i = 0; i < items.Length; i++)
        {
            var rest = items.Where((_, k) => k != i).ToArray();
            foreach (var p in Permutations(rest))
            {
                yield return [items[i], .. p];
            }
        }
    }
}
