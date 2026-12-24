using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Exceptions;
using Mutagen.Bethesda.Plugins.Records;
using Mutagen.Bethesda.Testing;
using Noggog;
using Noggog.IO;
using Shouldly;
using Xunit;
using F3 = Mutagen.Bethesda.Fallout3;
using F4 = Mutagen.Bethesda.Fallout4;
using Sk = Mutagen.Bethesda.Skyrim;

namespace Mutagen.Bethesda.UnitTests.Plugins.Records;

/// <summary>LAND VNML: three signed bytes for each point in the file, a P3Int16 in the code</summary>
public class GroundNormalTests
{
    // The first normal of 009F37:Skyrim.esm (56 B7 38) at the first point, the limits at the second and at the last
    private static Array2d<P3Int16> Normals() => new(33, 33, new P3Int16(0, 0, 127))
    {
        [0, 0] = new P3Int16(86, -73, 56),
        [1, 0] = new P3Int16(-128, 127, 0),
        [32, 32] = new P3Int16(-1, -127, 127),
    };

    private static IModGetter Made(string game, IArray2d<P3Int16> normals)
    {
        switch (game)
        {
            case "Skyrim":
            {
                var mod = new Sk.SkyrimMod(TestConstants.PluginModKey, Sk.SkyrimRelease.SkyrimSE);
                var cell = new Sk.Cell(mod) { Grid = new(), Landscape = new Sk.Landscape(mod) { EditorID = "Ground", VertexNormals = normals } };
                mod.Worldspaces.AddNew().SubCells.Add(new() { Items = { new Sk.WorldspaceSubBlock { Items = { cell } } } });
                return mod;
            }
            case "Fallout4":
            {
                var mod = new F4.Fallout4Mod(TestConstants.PluginModKey, F4.Fallout4Release.Fallout4);
                var cell = new F4.Cell(mod) { Grid = new(), Landscape = new F4.Landscape(mod) { EditorID = "Ground", VertexNormals = normals } };
                mod.Worldspaces.AddNew().SubCells.Add(new() { Items = { new F4.WorldspaceSubBlock { Items = { cell } } } });
                return mod;
            }
            default:
            {
                var mod = new F3.Fallout3Mod(TestConstants.PluginModKey, Enum.Parse<F3.Fallout3Release>(game));
                var cell = new F3.Cell(mod) { Grid = new(), Landscape = new F3.Landscape(mod) { EditorID = "Ground", VertexNormals = normals } };
                mod.Worldspaces.AddNew().SubCells.Add(new() { Items = { new F3.WorldspaceSubBlock { Items = { cell } } } });
                return mod;
            }
        }
    }

    private static IReadOnlyArray2d<P3Int16>? NormalsOf(IModGetter mod) => mod.EnumerateMajorRecords().Select(r => r switch
    {
        Sk.ILandscapeGetter l => l.VertexNormals,
        F4.ILandscapeGetter l => l.VertexNormals,
        F3.ILandscapeGetter l => l.VertexNormals,
        _ => null,
    }).SingleOrDefault(n => n != null);

    [Theory]
    [InlineData("Skyrim")]
    [InlineData("Fallout4")]
    [InlineData("Fallout3")]
    [InlineData("FalloutNV")]
    public void Normals_AreThreeSignedBytesInTheFile(string game)
    {
        var stream = new MemoryStream();
        Made(game, Normals()).WriteToBinary(stream);
        var bytes = stream.ToArray();
        // VNML, its length, then the points row by row
        var at = bytes.AsSpan().IndexOf("VNML"u8);
        BitConverter.ToUInt16(bytes, at + 4).ShouldBe((ushort)(33 * 33 * 3));
        bytes[(at + 6)..(at + 15)].ShouldBe([0x56, 0xB7, 0x38, 0x80, 0x7F, 0x00, 0x00, 0x00, 0x7F]);
        bytes[(at + 6 + 32 * 34 * 3)..(at + 6 + 33 * 33 * 3)].ShouldBe([0xFF, 0x81, 0x7F]);

        using var folder = TempFolder.Factory();
        var path = new ModPath(TestConstants.PluginModKey, Path.Combine(folder.Dir, "Ground.esp"));
        File.WriteAllBytes(path, bytes);
        IModGetter full = game switch
        {
            "Skyrim" => Sk.SkyrimMod.CreateFromBinary(path, Sk.SkyrimRelease.SkyrimSE),
            "Fallout4" => F4.Fallout4Mod.CreateFromBinary(path, F4.Fallout4Release.Fallout4),
            _ => F3.Fallout3Mod.CreateFromBinary(path, Enum.Parse<F3.Fallout3Release>(game)),
        };
        using IModDisposeGetter overlay = game switch
        {
            "Skyrim" => Sk.SkyrimMod.CreateFromBinaryOverlay(path, Sk.SkyrimRelease.SkyrimSE),
            "Fallout4" => F4.Fallout4Mod.CreateFromBinaryOverlay(path, F4.Fallout4Release.Fallout4),
            _ => F3.Fallout3Mod.CreateFromBinaryOverlay(path, Enum.Parse<F3.Fallout3Release>(game)),
        };
        var wanted = Normals();
        foreach (var mod in new[] { full, overlay })
        {
            // By their place: the two kinds of array go through their points in different orders
            var normals = NormalsOf(mod).ShouldNotBeNull();
            normals.Count().ShouldBe(33 * 33);
            normals.Where(n => !wanted[n.Key].Equals(n.Value)).ShouldBeEmpty();
        }

        var land = overlay.EnumerateMajorRecords().Single(r => r.EditorID == "Ground");
        var places = land.GetValuePositions().Positions.Where(p => p.Path.StartsWith("VertexNormals[")).ToArray();
        places.Length.ShouldBe(33 * 33);
        places.ShouldAllBe(p => p.Length == 3);
    }

    [Theory]
    [InlineData("Skyrim")]
    [InlineData("Fallout4")]
    [InlineData("Fallout3")]
    [InlineData("FalloutNV")]
    public void NormalThatNoSignedByteHolds_IsRefusedWithTheRecordsName(string game)
    {
        var normals = Normals();
        normals[5, 6] = new P3Int16(0, 183, 56);
        var mod = Made(game, normals);
        var land = mod.EnumerateMajorRecords().Single(r => r.EditorID == "Ground");
        var ex = Should.Throw<Exception>(() => mod.WriteToBinary(new MemoryStream()));
        // Groups are written beside each other
        var thrown = ex as RecordException ?? ((AggregateException)ex).Flatten().InnerExceptions.OfType<RecordException>().First();
        thrown.FormKey.ShouldBe(land.FormKey);
        thrown.EditorID.ShouldBe("Ground");
        thrown.ToString().ShouldContain("0, 183, 56");
    }
}
