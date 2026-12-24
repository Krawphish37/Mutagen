using System.Buffers.Binary;
using System.Text;
using Mutagen.Bethesda.Fallout3;
using Mutagen.Bethesda.Fallout4;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Binary.Parameters;
using Mutagen.Bethesda.Plugins.Records;
using Mutagen.Bethesda.Skyrim;
using Mutagen.Bethesda.Testing;
using Noggog;
using Noggog.IO;
using Shouldly;
using Xunit;

namespace Mutagen.Bethesda.UnitTests.Plugins.Records;

/// <summary>Weathers, image spaces, impacts, sounds and scripts made in code: the parts and numbers the games go by</summary>
public class LookAndSoundTests
{
    private static byte[] Subrecord(IModGetter mod, string record, string type)
    {
        using var folder = TempFolder.Factory();
        var path = Path.Combine(folder.Dir, mod.ModKey.FileName);
        mod.WriteToBinary(path, new BinaryWriteParameters { ModKey = ModKeyOption.NoCheck });
        var bytes = File.ReadAllBytes(path);
        var at = Find(bytes, record, 0);
        // The first is the group's own label
        at = Find(bytes, record, at + 4);
        at = Find(bytes, type, at + 24);
        if (at < 0) return [];
        return bytes.AsSpan(at + 6, BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(at + 4))).ToArray();
    }

    private static int Find(byte[] bytes, string type, int from)
    {
        var at = bytes.AsSpan(from).IndexOf(Encoding.ASCII.GetBytes(type));
        return at < 0 ? -1 : from + at;
    }

    // Writes the plugin, whose only record is of the type named, and takes bytes off the end of one of its subrecords
    private static ModPath Shortened(TempFolder folder, IModGetter mod, string record, string type, int length)
    {
        var path = Path.Combine(folder.Dir, mod.ModKey.FileName);
        mod.WriteToBinary(path, new BinaryWriteParameters { ModKey = ModKeyOption.NoCheck });
        var bytes = File.ReadAllBytes(path);
        var group = Find(bytes, "GRUP", 0);
        var at = Find(bytes, record, group + 24);
        var sub = Find(bytes, type, at + 24);
        var cut = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(sub + 4)) - length;
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(sub + 4), (ushort)length);
        foreach (var size in new[] { group + 4, at + 4 })
        {
            BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(size), BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(size)) - cut);
        }
        File.WriteAllBytes(path, [.. bytes.AsSpan(0, sub + 6 + length), .. bytes.AsSpan(sub + 6 + length + cut)]);
        return new ModPath(mod.ModKey, path);
    }

    [Fact]
    public void VignetteCountsAreThoseOfTheLists()
    {
        var mod = new Fallout4Mod(TestConstants.PluginModKey, Fallout4Release.Fallout4);
        var adapter = mod.ImageSpaceAdapters.AddNew();
        adapter.Unknown = 9;
        adapter.Unknown2 = 9;
        adapter.DepthOfFieldVignetteRadius = new ExtendedList<Mutagen.Bethesda.Fallout4.KeyFrame> { new(), new() };
        var dnam = Subrecord(mod, "IMAD", "DNAM");
        dnam.Length.ShouldBe(252);
        dnam[244].ShouldBe((byte)2);
        // No list: the number stays as it is
        dnam[248].ShouldBe((byte)9);
    }

    [Fact]
    public void NewWeatherSaysHowManyCloudLayersCount()
    {
        var fallout4 = new Fallout4Mod(TestConstants.PluginModKey, Fallout4Release.Fallout4);
        fallout4.Weather.AddNew();
        Subrecord(fallout4, "WTHR", "LNAM").ShouldBe([29, 0, 0, 0]);
        var skyrim = new SkyrimMod(TestConstants.PluginModKey, SkyrimRelease.SkyrimSE);
        skyrim.Weathers.AddNew();
        Subrecord(skyrim, "WTHR", "LNAM").ShouldBe([29, 0, 0, 0]);
        var fallout3 = new Fallout3Mod(TestConstants.PluginModKey, Fallout3Release.Fallout3);
        fallout3.Weather.AddNew();
        Subrecord(fallout3, "WTHR", "LNAM").ShouldBe([4, 0, 0, 0]);
    }

    [Fact]
    public void CloudLayerWithoutAlphasCanBeSeen()
    {
        var mod = new Fallout4Mod(TestConstants.PluginModKey, Fallout4Release.Fallout4);
        mod.Weather.AddNew().Clouds[1].Alphas = new Mutagen.Bethesda.Fallout4.WeatherAlpha { Day = 0.5f };
        var jnam = Subrecord(mod, "WTHR", "JNAM");
        BinaryPrimitives.ReadSingleLittleEndian(jnam.AsSpan(4)).ShouldBe(1f);
        BinaryPrimitives.ReadSingleLittleEndian(jnam.AsSpan(32 + 4)).ShouldBe(0.5f);
    }

    [Fact]
    public void ImpactSaysWhetherItHasADecal()
    {
        var mod = new Fallout4Mod(TestConstants.PluginModKey, Fallout4Release.Fallout4);
        var impact = mod.Impacts.AddNew();
        Subrecord(mod, "IPCT", "DATA")[20].ShouldBe((byte)1);
        impact.NoDecalData = true;
        impact.Decal = new Mutagen.Bethesda.Fallout4.Decal();
        Subrecord(mod, "IPCT", "DATA")[20].ShouldBe((byte)0);
    }

    [Theory]
    [InlineData(20)]
    [InlineData(21)]
    public void ImpactWhoseDataEndsEarlyIsRead(int length)
    {
        // Official reads one that ends in front of the flag
        using var folder = TempFolder.Factory();
        var fallout4 = new Fallout4Mod(TestConstants.PluginModKey, Fallout4Release.Fallout4);
        fallout4.Impacts.AddNew().AngleThreshold = 7;
        var path = Shortened(folder, fallout4, "IPCT", "DATA", length);
        using (var overlay = Fallout4Mod.CreateFromBinaryOverlay(path, Fallout4Release.Fallout4))
        {
            var full = Fallout4Mod.CreateFromBinary(path, Fallout4Release.Fallout4);
            foreach (var impact in new[] { overlay.Impacts.First(), full.Impacts.First() })
            {
                impact.AngleThreshold.ShouldBe(7);
                // Written on without a decal
                impact.NoDecalData.ShouldBe(length > 20);
            }
        }
        var newVegas = new Fallout3Mod(TestConstants.PluginModKey, Fallout3Release.FalloutNV);
        newVegas.Impacts.AddNew().AngleThreshold = 7;
        path = Shortened(folder, newVegas, "IPCT", "DATA", length);
        using (var overlay = Fallout3Mod.CreateFromBinaryOverlay(path, Fallout3Release.FalloutNV))
        {
            var full = Fallout3Mod.CreateFromBinary(path, Fallout3Release.FalloutNV);
            foreach (var impact in new[] { overlay.Impacts.First(), full.Impacts.First() })
            {
                impact.AngleThreshold.ShouldBe(7);
                impact.NoDecalData.ShouldBeFalse();
            }
        }
    }

    [Fact]
    public void AdapterThatEndsBetweenTheVignetteCountsIsRead()
    {
        using var folder = TempFolder.Factory();
        var mod = new Fallout4Mod(TestConstants.PluginModKey, Fallout4Release.Fallout4);
        var adapter = mod.ImageSpaceAdapters.AddNew();
        adapter.Unknown = 7;
        adapter.Unknown2 = 8;
        var path = Shortened(folder, mod, "IMAD", "DNAM", 248);
        using var overlay = Fallout4Mod.CreateFromBinaryOverlay(path, Fallout4Release.Fallout4);
        var full = Fallout4Mod.CreateFromBinary(path, Fallout4Release.Fallout4);
        foreach (var read in new[] { overlay.ImageSpaceAdapters.First(), full.ImageSpaceAdapters.First() })
        {
            read.Unknown.ShouldBe(7u);
            read.Unknown2.ShouldBe(0u);
        }
    }

    [Fact]
    public void NewMusicTracksAreOfAKindThatExists()
    {
        new Mutagen.Bethesda.Starfield.MusicTrack(TestConstants.Form1, Mutagen.Bethesda.Starfield.StarfieldRelease.Starfield).Type
            .ShouldBe(Mutagen.Bethesda.Starfield.MusicTrack.TypeEnum.SingleTrack);
        new Mutagen.Bethesda.Skyrim.MusicTrack(TestConstants.Form1, SkyrimRelease.SkyrimSE).Type
            .ShouldBe(Mutagen.Bethesda.Skyrim.MusicTrack.TypeEnum.SingleTrack);
    }

    [Fact]
    public void SoundWithoutAKindIsAStandardOne()
    {
        var fallout4 = new Fallout4Mod(TestConstants.PluginModKey, Fallout4Release.Fallout4);
        fallout4.SoundDescriptors.AddNew();
        Subrecord(fallout4, "SNDR", "CNAM").ShouldBe([0x0A, 0x54, 0xEF, 0x1E]);
        var skyrim = new SkyrimMod(TestConstants.PluginModKey, SkyrimRelease.SkyrimSE);
        skyrim.SoundDescriptors.AddNew();
        Subrecord(skyrim, "SNDR", "CNAM").ShouldBe([0x0A, 0x54, 0xEF, 0x1E]);
    }

    [Fact]
    public void ScriptsLastVariableNumberIsNotBelowTheHighest()
    {
        var mod = new Fallout3Mod(TestConstants.PluginModKey, Fallout3Release.Fallout3);
        var script = mod.Scripts.AddNew();
        script.Fields.LocalVariables.Add(new LocalVariable { Data = new LocalVariableData { Index = 4 } });
        Subrecord(mod, "SCPT", "SCHR")[12].ShouldBe((byte)4);
        script.Fields.MetadataSummary.LastVariableIndex = 7;
        Subrecord(mod, "SCPT", "SCHR")[12].ShouldBe((byte)7);
    }
}
