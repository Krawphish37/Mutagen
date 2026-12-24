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
        mod.Perks.AddNew().Effects.Add(effect);
        var entryPoint = (byte)effect.EntryPoint;
        var function = (byte)FO4.APerkEntryPointEffect.FunctionType.MultiplyValue;
        Count(mod, "DATA", entryPoint, function, 3).ShouldBe(1);
        effect.PerkConditionTabCount = 2;
        Count(mod, "DATA", entryPoint, function, 2).ShouldBe(1);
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
