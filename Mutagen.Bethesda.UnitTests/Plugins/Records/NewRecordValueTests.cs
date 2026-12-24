using System.Text;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Binary.Parameters;
using Mutagen.Bethesda.Plugins.Records;
using Mutagen.Bethesda.Testing;
using Noggog;
using Shouldly;
using Xunit;
using FO3 = Mutagen.Bethesda.Fallout3;
using FO4 = Mutagen.Bethesda.Fallout4;
using SF = Mutagen.Bethesda.Starfield;
using SK = Mutagen.Bethesda.Skyrim;
using TempFile = Noggog.IO.TempFile;

namespace Mutagen.Bethesda.UnitTests.Plugins.Records;

/// <summary>
/// Values that a new record needs to work in the games, and numbers that follow from another field when nobody sets them
/// </summary>
public class NewRecordValueTests
{
    private static readonly ModKey StarfieldKey = ModKey.FromFileName("Test.esm");

    // How often the subrecord stands in the plugin as it is written, with this content
    private static int Count(IModGetter mod, string subrecord, params byte[] content)
    {
        using var stream = new MemoryStream();
        mod.WriteToBinary(stream);
        ReadOnlySpan<byte> written = stream.ToArray();
        byte[] wanted = [..Encoding.ASCII.GetBytes(subrecord), (byte)content.Length, 0, ..content];
        return written.Count(wanted);
    }

    [Fact]
    public void NewPackage_HasNoSchedule()
    {
        var skyrim = new SK.SkyrimMod(TestConstants.PluginModKey, SK.SkyrimRelease.SkyrimSE);
        skyrim.Packages.AddNew().Type.ShouldBe(SK.Package.Types.Package);
        Count(skyrim, "PSDT", 0xFF, 0xFF, 0, 0xFF, 0xFF, 0, 0, 0, 0, 0, 0, 0).ShouldBe(1);

        var fallout4 = new FO4.Fallout4Mod(TestConstants.PluginModKey, FO4.Fallout4Release.Fallout4);
        fallout4.Packages.AddNew().Type.ShouldBe(FO4.Package.Types.Package);
        Count(fallout4, "PSDT", 0, 0xFF, 0, 0xFF, 0xFF, 0, 0, 0, 0, 0, 0, 0).ShouldBe(1);

        var fallout3 = new FO3.Fallout3Mod(TestConstants.PluginModKey, FO3.Fallout3Release.FalloutNV);
        fallout3.Packages.AddNew();
        Count(fallout3, "PSDT", 0xFF, 0xFF, 0, 0xFF, 0, 0, 0, 0).ShouldBe(1);

        var starfield = new SF.StarfieldMod(StarfieldKey, SF.StarfieldRelease.Starfield);
        starfield.Packages.AddNew().Type.ShouldBe(SF.Package.Types.Package);
        Count(starfield, "PSDT", 0, 0xFF, 0, 0xFF, 0xFF, 0, 0, 0, 0, 0, 0, 0).ShouldBe(1);
    }

    [Fact]
    public void Fallout4_NewWeather_HasAWhiteWaterMultiplierAndSunGlare()
    {
        var weather = new FO4.Weather(new FormKey(TestConstants.PluginModKey, 0x800), FO4.Fallout4Release.Fallout4);
        new[] { weather.WaterMultiplierColor.Day, weather.WaterMultiplierColor.LateSunset, weather.SunGlareColor.Day, weather.SunGlareColor.LateSunset }
            .ShouldAllBe(c => c.R == 255 && c.G == 255 && c.B == 255);
        weather.MoonGlareColor.Day.R.ShouldBe((byte)0);
        weather.NAM0DataTypeState = FO4.Weather.NAM0DataType.Break0 | FO4.Weather.NAM0DataType.Break1;
        weather.NAM0DataTypeState.HasFlag(FO4.Weather.NAM0DataType.Break0).ShouldBeTrue();
        weather.WaterMultiplierColor.Day = System.Drawing.Color.Black;
        weather.NAM0DataTypeState.HasFlag(FO4.Weather.NAM0DataType.Break0).ShouldBeFalse();
    }

    [Fact]
    public void Fallout4_SoundDescriptorWithoutData_IsAStandardOne()
    {
        var mod = new FO4.Fallout4Mod(TestConstants.PluginModKey, FO4.Fallout4Release.Fallout4);
        mod.SoundDescriptors.AddNew();
        Count(mod, "BNAM", 0, 0, 128, 0, 0, 0).ShouldBe(1);
    }

    [Fact]
    public void Starfield_DefaultOfItsOwn_GetsTheBitThatMakesItCount()
    {
        var mod = new SF.StarfieldMod(StarfieldKey, SF.StarfieldRelease.Starfield);
        var value = mod.ActorValueInformation.AddNew();
        value.DefaultValue = 100;
        Count(mod, "AVFL", 0, 0x20, 0, 0).ShouldBe(0);
        value.DefaultValue = 50;
        Count(mod, "AVFL", 0, 0x20, 0, 0).ShouldBe(1);
        // The game asks this one first
        value.Flags = SF.ActorValueInformation.Flag.DefaultToZero;
        Count(mod, "AVFL", 0, 4, 0, 0).ShouldBe(1);
    }

    [Fact]
    public void Starfield_PlacedLockWithALevel_IsLocked()
    {
        var mod = new SF.StarfieldMod(StarfieldKey, SF.StarfieldRelease.Starfield);
        var placed = new SF.PlacedObject(mod) { Lock = new SF.LockData { Level = SF.LockLevel.Expert } };
        var cell = new SF.Cell(mod) { Flags = SF.Cell.Flag.IsInteriorCell };
        cell.Temporary.Add(placed);
        SF.CellGroupExt.AddInteriorCell(mod.Cells, cell);
        Count(mod, "XLOC", 75, 0, 0, 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0, 0).ShouldBe(1);
        placed.Lock.Level = SF.LockLevel.None;
        Count(mod, "XLOC", new byte[16]).ShouldBe(1);
    }

    [Fact]
    public void Clear_GivesBackWhatTheConstructorSets()
    {
        var curve = new FO3.SoundDataExtended();
        curve.AttenuationCurve[0] = 7;
        ((IClearable)curve).Clear();
        curve.AttenuationCurve.ShouldBe(new short[] { 100, 50, 20, 5, 0 });

        var fallout4 = new FO4.FurnitureMarkerParameters { EntryTypes = default };
        ((IClearable)fallout4).Clear();
        fallout4.Equals(new FO4.FurnitureMarkerParameters()).ShouldBeTrue();

        var starfield = new SF.FurnitureMarkerParameters { ExitTypes = default };
        ((IClearable)starfield).Clear();
        starfield.Equals(new SF.FurnitureMarkerParameters()).ShouldBeTrue();

        var race = new FO4.Race(new FormKey(TestConstants.PluginModKey, 0x800), FO4.Fallout4Release.Fallout4);
        ((IClearable)race).Clear();
        race.Height.Male.ShouldBe(1);
        race.BipedObjects.Count.ShouldBe(32);

        // Another object's start values aren't the same ones
        var other = new FO3.SoundDataExtended();
        ((IClearable)other).Clear();
        curve.AttenuationCurve[1] = 9;
        other.AttenuationCurve[1].ShouldBe((short)50);
    }

    [Fact]
    public void Clear_LeavesTheFormVersion()
    {
        var mod = new SK.SkyrimMod(TestConstants.PluginModKey, SK.SkyrimRelease.SkyrimSE);
        var arrow = mod.Ammunitions.AddNew();
        var formKey = arrow.FormKey;
        ((IClearable)arrow).Clear();
        arrow.FormKey.ShouldBe(formKey);
        // A record below form version 44 has no weight
        arrow.Weight = 1;
        Count(mod, "DATA", 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0x80, 0x3F).ShouldBe(1);
        ((IClearable)mod.ModHeader).Clear();
        mod.ModHeader.FormVersion.ShouldBe((ushort)44);

        var old = new SK.Npc(formKey, SK.SkyrimRelease.SkyrimSE) { FormVersion = 40 };
        ((IClearable)old).Clear();
        old.FormVersion.ShouldBe((ushort)40);
        old.DeepCopyIn(new SK.Npc(formKey, SK.SkyrimRelease.SkyrimSE));
        old.FormVersion.ShouldBe((ushort)44);

        foreach (var record in new IMajorRecord[]
                 {
                     new FO4.Npc(formKey, FO4.Fallout4Release.Fallout4),
                     new SF.Npc(formKey, SF.StarfieldRelease.Starfield),
                     new FO3.Npc(formKey, FO3.Fallout3Release.FalloutNV),
                 })
        {
            var version = record.FormVersion;
            version.ShouldNotBe((ushort)0);
            ((IClearable)record).Clear();
            record.FormVersion.ShouldBe(version);
        }
    }

    [Fact]
    public void Clear_OfANewObjectWhosePartIsNull()
    {
        foreach (var item in new IClearable[]
                 {
                     new SK.ConditionFloat(), new SK.ConditionGlobal(), new SK.NavigationMapInfo(), new FO4.NavigationMapInfo(),
                     new SF.ConditionFloat(), new SF.ConditionGlobal(), new SF.TerminalMenuItem(), new SF.VolumesComponentItem(),
                 })
        {
            Should.NotThrow(() => item.Clear());
        }

        // One that is there is cleared
        var condition = new SK.ConditionFloat { ComparisonValue = 2, Data = new SK.GetIsIDConditionData { RunOnType = SK.Condition.RunOnType.Target } };
        ((IClearable)condition).Clear();
        condition.ComparisonValue.ShouldBe(0);
        condition.Data.ShouldBeOfType<SK.GetIsIDConditionData>().RunOnType.ShouldBe(SK.Condition.RunOnType.Subject);
    }

    [Fact]
    public void Starfield_NextDataInputIndex_IsWorkedOutWhenNotSet()
    {
        var mod = new SF.StarfieldMod(StarfieldKey, SF.StarfieldRelease.Starfield);
        var package = mod.Packages.AddNew();
        Count(mod, "XNAM", 0).ShouldBe(1);
        package.Data[130] = new SF.PackageDataBool();
        Count(mod, "XNAM", 131).ShouldBe(1);
        package.NextDataInputIndex = 7;
        Count(mod, "XNAM", 7).ShouldBe(1);
    }

    [Fact]
    public void PerkConditionTabCount_FollowsTheEntryPointWhenNotSet()
    {
        var mod = new FO4.Fallout4Mod(TestConstants.PluginModKey, FO4.Fallout4Release.Fallout4);
        var effect = new FO4.PerkEntryPointModifyValue
        {
            EntryPoint = FO4.APerkEntryPointEffect.EntryType.ModWeaponAttackDamage,
            Modification = FO4.PerkEntryPointModifyValue.ModificationType.Multiply,
            Value = 2,
        };
        effect.PerkConditionTabCount.ShouldBe((byte)3);
        mod.Perks.AddNew().Effects.Add(effect);
        var entryPoint = (byte)effect.EntryPoint;
        var function = (byte)FO4.APerkEntryPointEffect.FunctionType.MultiplyValue;
        Count(mod, "DATA", entryPoint, function, 3).ShouldBe(1);
        effect.PerkConditionTabCount = 2;
        Count(mod, "DATA", entryPoint, function, 2).ShouldBe(1);
        FO4.APerkEffectMixIn.Clear(effect);
        effect.EntryPoint = FO4.APerkEntryPointEffect.EntryType.ModWeaponAttackDamage;
        effect.PerkConditionTabCount.ShouldBe((byte)3);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void PerkConditionTabCount_ThatIsSetStays(bool entryPointFirst)
    {
        // An installed plugin has effects with 0 (27BAFD in StarWarsGenesisOverridePatch.esm: entry point 1)
        const SF.APerkEntryPointEffect.EntryType EntryPoint = SF.APerkEntryPointEffect.EntryType.ModMyCriticalHitChance;
        new SF.PerkEntryPointModifyValue { EntryPoint = EntryPoint }.PerkConditionTabCount.ShouldBe((byte)3);
        var effect = entryPointFirst
            ? new SF.PerkEntryPointModifyValue { EntryPoint = EntryPoint, PerkConditionTabCount = 0, Value = 2 }
            : new SF.PerkEntryPointModifyValue { PerkConditionTabCount = 0, EntryPoint = EntryPoint, Value = 2 };
        effect.PerkConditionTabCount.ShouldBe((byte)0);

        var mod = new SF.StarfieldMod(StarfieldKey, SF.StarfieldRelease.Starfield);
        var rank = new SF.PerkRank();
        rank.Effects.Add(effect);
        mod.Perks.AddNew().Ranks.Add(rank);
        var function = (byte)SF.APerkEntryPointEffect.FunctionType.SetValue;
        Count(mod, "DATA", 1, function, 0).ShouldBe(1);

        using var stream = new MemoryStream();
        ((IModGetter)mod).WriteToBinary(stream);
        using var read = SF.StarfieldMod.CreateFromBinaryOverlay(new MemoryStream(stream.ToArray()), SF.StarfieldRelease.Starfield, StarfieldKey);
        var stored = (SF.IPerkEntryPointModifyValueGetter)read.Perks.Single().Ranks[0].Effects[0];
        stored.PerkConditionTabCount.ShouldBe((byte)0);
        SF.PerkEntryPointModifyValueMixIn.DeepCopy(stored).PerkConditionTabCount.ShouldBe((byte)0);
        var other = new SF.PerkEntryPointModifyValue { EntryPoint = SF.APerkEntryPointEffect.EntryType.ModMagazineSize };
        SF.APerkEffectMixIn.DeepCopyIn(other, stored);
        other.PerkConditionTabCount.ShouldBe((byte)0);
        stored.Equals(effect).ShouldBeTrue();
    }

    [Fact]
    public void PerkConditionTabCount_OfAPatternsCopyFollowsItsOwnEntryPoint()
    {
        const FO4.APerkEntryPointEffect.EntryType Other = FO4.APerkEntryPointEffect.EntryType.ModWeaponAttackDamage;
        var pattern = new FO4.PerkEntryPointModifyValue { EntryPoint = FO4.APerkEntryPointEffect.EntryType.ModBuyPrices };
        pattern.PerkConditionTabCount.ShouldBe((byte)2);

        var copy = FO4.PerkEntryPointModifyValueMixIn.DeepCopy(pattern);
        copy.PerkConditionTabCount.ShouldBe((byte)2);
        copy.EntryPoint = Other;
        copy.PerkConditionTabCount.ShouldBe((byte)3);
        pattern.PerkConditionTabCount.ShouldBe((byte)2);

        var into = new FO4.PerkEntryPointModifyValue { PerkConditionTabCount = 7 };
        FO4.APerkEffectMixIn.DeepCopyIn(into, pattern, new FO4.APerkEntryPointEffect.TranslationMask(true) { PerkConditionTabCount = false });
        into.PerkConditionTabCount.ShouldBe((byte)7);
        FO4.APerkEffectMixIn.DeepCopyIn(into, pattern);
        into.EntryPoint = Other;
        into.PerkConditionTabCount.ShouldBe((byte)3);

        var mod = new FO4.Fallout4Mod(TestConstants.PluginModKey, FO4.Fallout4Release.Fallout4);
        var perk = mod.Perks.AddNew();
        perk.Effects.Add(pattern);
        var duplicate = (FO4.PerkEntryPointModifyValue)mod.Perks.DuplicateInAsNewRecord(perk).Effects[0];
        duplicate.EntryPoint = Other;
        duplicate.PerkConditionTabCount.ShouldBe((byte)3);

        // One that was set goes over, also when it is the entry point's own
        pattern.PerkConditionTabCount = 2;
        copy = FO4.PerkEntryPointModifyValueMixIn.DeepCopy(pattern);
        copy.EntryPoint = Other;
        copy.PerkConditionTabCount.ShouldBe((byte)2);
    }

    [Fact]
    public void Skyrim_FurnitureKinds_GoWithTheMarkersAsTheyAreWritten()
    {
        var mod = new SK.SkyrimMod(TestConstants.PluginModKey, SK.SkyrimRelease.SkyrimSE);
        // Without entry points and in front of one that has them it is written as a sitting marker
        mod.Furniture.AddNew().Markers = new ExtendedList<SK.FurnitureMarker>
        {
            new() { Enabled = true },
            new() { Enabled = true, EntryPoints = new SK.EntryPoints { Type = SK.Furniture.AnimationType.Lay, Points = SK.Furniture.Entry.Front } },
        };
        Count(mod, "FNPR", 1, 0, 0, 0).ShouldBe(1);
        Count(mod, "FNPR", 2, 0, 1, 0).ShouldBe(1);
        Count(mod, "MNAM", 3, 0, 0, 0xC0).ShouldBe(1);
    }

    [Fact]
    public void Fallout4_ActorValueOfAnOldRecord_IsWrittenAsItsNumberAndReadAsALink()
    {
        // RightHand (013F42:Fallout4.esm) holds B3; 0002BC + B3 is RightAttackCondition
        var rightAttackCondition = FormKey.Factory("00036F:Fallout4.esm");
        var mod = new FO4.Fallout4Mod(TestConstants.PluginModKey, FO4.Fallout4Release.Fallout4);
        var slot = mod.EquipTypes.AddNew();
        slot.ConditionActorValue.SetTo(rightAttackCondition);
        Count(mod, "ANAM", 0x6F, 3, 0, 0).ShouldBe(1);
        slot.FormVersion = 76;
        Count(mod, "ANAM", 0xB3, 0, 0, 0).ShouldBe(1);

        using var tmp = new TempFile(extraDirectoryPaths: TestPathing.TempFolderPath, suffix: ".esp");
        var path = new ModPath(TestConstants.PluginModKey, tmp.File.Path);
        ((IModGetter)mod).WriteToBinary(path, new BinaryWriteParameters { ModKey = ModKeyOption.NoCheck });
        FO4.Fallout4Mod.CreateFromBinary(path, FO4.Fallout4Release.Fallout4).EquipTypes.First().ConditionActorValue.FormKey.ShouldBe(rightAttackCondition);
    }
}
