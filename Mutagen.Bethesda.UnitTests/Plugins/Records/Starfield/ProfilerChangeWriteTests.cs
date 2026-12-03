using System.Buffers.Binary;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Records;
using Mutagen.Bethesda.Starfield;
using Noggog;
using Shouldly;
using Xunit;
using TempFile = Noggog.IO.TempFile;

namespace Mutagen.Bethesda.UnitTests.Plugins.Records.Starfield;

// Layouts no plugin in the Data folder exercises (so the round trips of real plugins can't show them): each test writes
// a new record, checks the bytes and reads it back with both readers.
public class ProfilerChangeWriteTests
{
    private static readonly ModKey TestModKey = ModKey.FromNameAndExtension("ProfilerChange.esp");

    private sealed class Written : IDisposable
    {
        private readonly TempFile _tmp;
        public byte[] Bytes { get; }
        public StarfieldMod Full { get; }
        public IStarfieldModDisposableGetter Overlay { get; }

        public Written(StarfieldMod mod)
        {
            _tmp = new TempFile(extraDirectoryPaths: TestPathing.TempFolderPath, suffix: ".esp");
            var path = new ModPath(mod.ModKey, _tmp.File.Path);
            mod.BeginWrite.ToPath(path).WithNoLoadOrder().NoModKeySync().Write();
            Bytes = File.ReadAllBytes(_tmp.File.Path);
            Full = StarfieldMod.CreateFromBinary(path, StarfieldRelease.Starfield);
            Overlay = StarfieldMod.CreateFromBinaryOverlay(path, StarfieldRelease.Starfield);
        }

        public IEnumerable<T> Both<T>(FormKey formKey) where T : IMajorRecordGetter =>
            new IStarfieldModGetter[] { Full, Overlay }
                .Select(m => (T)m.EnumerateMajorRecords().Single(r => r.FormKey == formKey));

        public void Dispose()
        {
            Overlay.Dispose();
            _tmp.Dispose();
        }
    }

    private static StarfieldMod NewMod() => new(TestModKey, StarfieldRelease.Starfield);

    private static int RecordStart(byte[] file, FormKey formKey)
    {
        for (int i = 0; i + 24 <= file.Length; i++)
        {
            if (BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(i + 12)) != formKey.ID) continue;
            var sig = System.Text.Encoding.ASCII.GetString(file, i, 4);
            if (sig != "GRUP" && sig.All(c => char.IsAsciiLetterUpper(c) || char.IsAsciiDigit(c) || c == '_')) return i;
        }
        throw new KeyNotFoundException(formKey.ToString());
    }

    private static List<(string Sig, byte[] Data)> Subrecords(byte[] file, FormKey formKey)
    {
        var start = RecordStart(file, formKey);
        var content = file.AsSpan(start + 24, BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(start + 4))).ToArray();
        var ret = new List<(string, byte[])>();
        var pos = 0;
        while (pos < content.Length)
        {
            var sig = System.Text.Encoding.ASCII.GetString(content, pos, 4);
            var len = BinaryPrimitives.ReadUInt16LittleEndian(content.AsSpan(pos + 4));
            ret.Add((sig, content.AsSpan(pos + 6, len).ToArray()));
            pos += 6 + len;
        }
        return ret;
    }

    private static byte[] Sub(byte[] file, FormKey formKey, string sig) =>
        Subrecords(file, formKey).Single(s => s.Sig == sig).Data;

    // 1.14: a magic effect's DATA is 136 bytes
    [Fact]
    public void MagicEffectDataIs136Bytes()
    {
        var mod = NewMod();
        var effect = mod.MagicEffects.AddNew();
        effect.TargetType = TargetType.TargetLocation;
        using var written = new Written(mod);
        Sub(written.Bytes, effect.FormKey, "DATA").Length.ShouldBe(136);
        foreach (var read in written.Both<IMagicEffectGetter>(effect.FormKey))
        {
            read.TargetType.ShouldBe(TargetType.TargetLocation);
        }
    }

    // 1.9: a static's DNAM is the two leaf values; the eight bytes before them exist only below form version 273
    [Theory]
    [InlineData((ushort)555, 8)]
    [InlineData((ushort)272, 16)]
    public void StaticDnamHoldsTheEightOldBytesOnlyBelowFormVersion273(ushort formVersion, int length)
    {
        var mod = NewMod();
        var stat = mod.Statics.AddNew();
        stat.FormVersion = formVersion;
        stat.LeafAmplitude = 1.5f;
        stat.LeafFrequency = 2.5f;
        using var written = new Written(mod);
        var dnam = Sub(written.Bytes, stat.FormKey, "DNAM");
        dnam.Length.ShouldBe(length);
        BinaryPrimitives.ReadSingleLittleEndian(dnam.AsSpan(length - 8)).ShouldBe(1.5f);
        BinaryPrimitives.ReadSingleLittleEndian(dnam.AsSpan(length - 4)).ShouldBe(2.5f);
        foreach (var read in written.Both<IStaticGetter>(stat.FormKey))
        {
            read.LeafAmplitude.ShouldBe(1.5f);
            read.LeafFrequency.ShouldBe(2.5f);
        }
    }

    // 1.2: an object modification's second counted list holds items of a form and a number
    [Fact]
    public void ObjectModificationItemsRoundTrip()
    {
        var mod = NewMod();
        var target = new FormKey(TestModKey, 0x900);
        var other = new FormKey(TestModKey, 0x901);
        var omod = new WeaponModification(mod);
        omod.Items.Add(new ObjectModItem { Item = target.ToLink<IStarfieldMajorRecordGetter>(), Value = 7 });
        omod.Items.Add(new ObjectModItem { Item = other.ToLink<IStarfieldMajorRecordGetter>(), Value = 0x01020304 });
        omod.Includes.Add(new ObjectModInclude { Mod = other.ToLink<IAObjectModificationGetter>(), MinimumLevel = 3, Optional = true });
        mod.ObjectModifications.Add(omod);
        using var written = new Written(mod);
        foreach (var read in written.Both<IAObjectModificationGetter>(omod.FormKey))
        {
            read.Items.Select(i => (i.Item.FormKey, i.Value)).ShouldBe([(target, 7u), (other, 0x01020304u)]);
            read.Includes.Select(i => (i.Mod.FormKey, i.MinimumLevel, i.Optional)).ShouldBe([(other, (byte)3, true)]);
        }
    }

    // 1.12: the second linked-door list of a navmesh info; an item of type 0 has no door after it
    [Fact]
    public void NavigationMapInfoDynamicLinkedDoorsRoundTrip()
    {
        var mod = NewMod();
        var door = new FormKey(TestModKey, 0x900);
        var info = new NavigationMapInfo { PathingCell = new NavmeshPathingCell { Crc = 5 } };
        info.DynamicLinkedDoors.Add(new LinkedDoor { Type = 0 });
        info.DynamicLinkedDoors.Add(new LinkedDoor { Door = door.ToLink<IPlacedObjectGetter>() });
        var navi = new NavigationMeshInfoMap(mod);
        navi.MapInfos.Add(info);
        mod.NavigationMeshInfoMaps.Add(navi);
        using var written = new Written(mod);
        foreach (var read in written.Both<INavigationMeshInfoMapGetter>(navi.FormKey))
        {
            var doors = read.MapInfos.Single().DynamicLinkedDoors;
            doors.Count.ShouldBe(2);
            doors[0].Type.ShouldBe(0u);
            doors[0].Door.IsNull.ShouldBeTrue();
            doors[1].Type.ShouldBe(new LinkedDoor().Type);
            doors[1].Door.FormKey.ShouldBe(door);
        }
    }

    // Navmesh geometry: GridSize x GridSize arrays, then the two version numbers
    [Fact]
    public void NavmeshGridArraysAndVersionsRoundTrip()
    {
        var mod = NewMod();
        var geometry = new NavmeshGeometry { GridSize = 2, GenerationVersion = 12, FinalizeVersion = 3 };
        short[][] cells = [[1, 2, 3], [], [4], [5, 6]];
        foreach (var array in cells)
        {
            var grid = new NavmeshGridArray();
            grid.GridCell.AddRange(array);
            geometry.GridArrays.Add(grid);
        }
        var stat = new Static(mod) { NavmeshGeometry = geometry };
        mod.Statics.Add(stat);
        using var written = new Written(mod);
        var nvnm = Sub(written.Bytes, stat.FormKey, "NVNM");
        BinaryPrimitives.ReadUInt16LittleEndian(nvnm.AsSpan(nvnm.Length - 4)).ShouldBe((ushort)12);
        BinaryPrimitives.ReadUInt16LittleEndian(nvnm.AsSpan(nvnm.Length - 2)).ShouldBe((ushort)3);
        foreach (var read in written.Both<IStaticGetter>(stat.FormKey))
        {
            var g = read.NavmeshGeometry.ShouldNotBeNull();
            g.GridSize.ShouldBe(2u);
            g.GridArrays.Select(a => a.GridCell.ToArray()).ShouldBe(cells);
            g.GenerationVersion.ShouldBe((ushort)12);
            g.FinalizeVersion.ShouldBe((ushort)3);
        }
    }

    // 1.1: the first of a planet's nine strings
    [Fact]
    public void PlanetDetailsStartWithAString()
    {
        var mod = NewMod();
        var planet = mod.Planets.AddNew();
        planet.Details = new PlanetDetails { UnusedString = "abc", SpectralClass = "G", CatalogueId = "X-1" };
        using var written = new Written(mod);
        var hnam = Sub(written.Bytes, planet.FormKey, "HNAM");
        // a UInt32 length that counts the terminating zero, then the characters
        BinaryPrimitives.ReadUInt32LittleEndian(hnam).ShouldBe(4u);
        hnam.AsSpan(4, 4).ToArray().ShouldBe(new byte[] { (byte)'a', (byte)'b', (byte)'c', 0 });
        foreach (var read in written.Both<IPlanetGetter>(planet.FormKey))
        {
            var details = read.Details.ShouldNotBeNull();
            details.UnusedString.ShouldBe("abc");
            details.SpectralClass.ShouldBe("G");
            details.CatalogueId.ShouldBe("X-1");
        }
    }

    // An object modification property of value type 3 holds a length-prefixed string, then the step
    [Fact]
    public void ObjectModStringPropertyIsLengthPrefixed()
    {
        var mod = NewMod();
        var omod = new WeaponModification(mod);
        omod.Properties.Add(new ObjectModStringProperty<Weapon.Property> { Property = Weapon.Property.AimAssistTemplate, Value = "hello", Step = 2.5f });
        omod.Properties.Add(new ObjectModIntProperty<Weapon.Property> { Property = Weapon.Property.AimAssistTemplate, Value = 4, Value2 = 5, Step = 1f });
        mod.ObjectModifications.Add(omod);
        using var written = new Written(mod);
        foreach (var read in written.Both<IWeaponModificationGetter>(omod.FormKey))
        {
            read.Properties.Count.ShouldBe(2);
            var text = read.Properties[0].ShouldBeAssignableTo<IObjectModStringPropertyGetter<Weapon.Property>>()!;
            text.Value.ShouldBe("hello");
            text.Step.ShouldBe(2.5f);
            var number = read.Properties[1].ShouldBeAssignableTo<IObjectModIntPropertyGetter<Weapon.Property>>()!;
            (number.Value, number.Value2, number.Step).ShouldBe((4u, 5u, 1f));
        }
    }
}
