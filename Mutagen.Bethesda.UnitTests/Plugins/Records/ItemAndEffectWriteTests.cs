using System.Text;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Records;
using Mutagen.Bethesda.Testing;
using Shouldly;
using Xunit;
using F3 = Mutagen.Bethesda.Fallout3;
using F4 = Mutagen.Bethesda.Fallout4;
using Sf = Mutagen.Bethesda.Starfield;
using Sk = Mutagen.Bethesda.Skyrim;
using TempFile = Noggog.IO.TempFile;

namespace Mutagen.Bethesda.UnitTests.Plugins.Records;

/// <summary>
/// Effects, recipes, naming rules and explosions, as a program makes them and as the games' old records hold them
/// </summary>
public class ItemAndEffectWriteTests
{
    private static byte[] Written(IModGetter mod)
    {
        using var stream = new MemoryStream();
        mod.WriteToBinary(stream);
        return stream.ToArray();
    }

    // How often the subrecord stands in the plugin as it is written, with this content
    private static int Count(IModGetter mod, string subrecord, params byte[] content)
    {
        byte[] wanted = [..Encoding.ASCII.GetBytes(subrecord), (byte)content.Length, 0, ..content];
        return ((ReadOnlySpan<byte>)Written(mod)).Count(wanted);
    }

    private static bool HoldsDataOfLength(ReadOnlySpan<byte> written, byte length)
    {
        byte[] header = [..Encoding.ASCII.GetBytes("DATA"), length, 0];
        return written.IndexOf(header) >= 0;
    }

    [Fact]
    public void EffectWithoutData_HasBlankNumbers()
    {
        var skyrim = new Sk.SkyrimMod(TestConstants.PluginModKey, Sk.SkyrimRelease.SkyrimSE);
        skyrim.Spells.AddNew().Effects.Add(new Sk.Effect { BaseEffect = { FormKey = new FormKey(TestConstants.PluginModKey, 0x900) } });
        Count(skyrim, "EFIT", new byte[12]).ShouldBe(1);

        var fallout4 = new F4.Fallout4Mod(TestConstants.PluginModKey, F4.Fallout4Release.Fallout4);
        fallout4.Spells.AddNew().Effects.Add(new F4.Effect { BaseEffect = { FormKey = new FormKey(TestConstants.PluginModKey, 0x900) } });
        Count(fallout4, "EFIT", new byte[12]).ShouldBe(1);

        var starfield = new Sf.StarfieldMod(TestConstants.PluginModKey, Sf.StarfieldRelease.Starfield);
        starfield.Spells.AddNew().Effects.Add(new Sf.Effect { BaseEffect = { FormKey = new FormKey(TestConstants.PluginModKey, 0x900) } });
        Count(starfield, "EFIT", new byte[12]).ShouldBe(1);
    }

    [Fact]
    public void EffectWithNothingSet_WritesNothing()
    {
        var skyrim = new Sk.SkyrimMod(TestConstants.PluginModKey, Sk.SkyrimRelease.SkyrimSE);
        skyrim.Spells.AddNew().Effects.Add(new Sk.Effect());
        Count(skyrim, "EFIT", new byte[12]).ShouldBe(0);

        var fallout4 = new F4.Fallout4Mod(TestConstants.PluginModKey, F4.Fallout4Release.Fallout4);
        fallout4.Spells.AddNew().Effects.Add(new F4.Effect());
        Count(fallout4, "EFIT", new byte[12]).ShouldBe(0);

        var starfield = new Sf.StarfieldMod(TestConstants.PluginModKey, Sf.StarfieldRelease.Starfield);
        starfield.Spells.AddNew().Effects.Add(new Sf.Effect());
        Count(starfield, "EFIT", new byte[12]).ShouldBe(0);
    }

    [Fact]
    public void NamingRuleWithoutName_BeginsWithABlankOne()
    {
        var mod = new F4.Fallout4Mod(TestConstants.PluginModKey, F4.Fallout4Release.Fallout4);
        mod.InstanceNamingRules.AddNew().RuleSets.Add(new F4.InstanceNamingRuleSet
        {
            Names = [new F4.InstanceNamingRule { Index = 5 }],
        });
        Count(mod, "WNAM", 0).ShouldBe(1);

        var starfield = new Sf.StarfieldMod(TestConstants.PluginModKey, Sf.StarfieldRelease.Starfield);
        var rules = new Sf.ArmorInstanceNamingRules();
        rules.Rules.Add(new Sf.InstanceNamingRuleSet<Sf.ArmorInstanceNamingRules.Target>
        {
            Names = [new Sf.InstanceNamingRule<Sf.ArmorInstanceNamingRules.Target> { Index = 5 }],
        });
        starfield.InstanceNamingRules.AddNew().Rules = rules;
        Count(starfield, "WNAM", 0).ShouldBe(1);
    }

    [Fact]
    public void RecipeEntryWithoutItem_BeginsWithANullOne()
    {
        var mod = new F3.Fallout3Mod(TestConstants.PluginModKey, F3.Fallout3Release.FalloutNV);
        var recipe = mod.Recipes.AddNew();
        recipe.Ingredients.Add(new F3.RecipeIngredient { Quantity = 2 });
        recipe.Outputs.Add(new F3.RecipeOutput { Quantity = 3 });
        Count(mod, "RCIL", new byte[4]).ShouldBe(1);
        Count(mod, "RCOD", new byte[4]).ShouldBe(1);
    }

    [Fact]
    public void ComponentWithoutDisplayNumber_IsWrittenWithZero()
    {
        var mod = new F4.Fallout4Mod(TestConstants.PluginModKey, F4.Fallout4Release.Fallout4);
        var item = mod.MiscItems.AddNew();
        item.Components = [new F4.MiscItemComponent(), new F4.MiscItemComponent(), new F4.MiscItemComponent()];
        Count(mod, "CDIX", 3, 1, 0).ShouldBe(0);
        item.ComponentDisplayIndices = [3, 1];
        Count(mod, "CDIX", 3, 1, 0).ShouldBe(1);
        item.ComponentDisplayIndices = [3, 1, 3, 2];
        Count(mod, "CDIX", 3, 1, 3, 2).ShouldBe(1);
    }

    [Fact]
    public void NewAudioEffect_IsEnabled()
    {
        new F4.OverdriveAudioEffect().Enabled.ShouldBeTrue();
        new F4.StateVariableFilterAudioEffect().Enabled.ShouldBeTrue();
        new F4.DelayAudioEffect().Enabled.ShouldBeTrue();
    }

    [Theory]
    [InlineData(F3.Fallout3Release.Fallout3)]
    [InlineData(F3.Fallout3Release.FalloutNV)]
    public void NewFallout3Explosion_IsMeasuredInGameUnits(F3.Fallout3Release release)
    {
        var mod = new F3.Fallout3Mod(TestConstants.PluginModKey, release);
        ((int)mod.Explosions.AddNew().Flags).ShouldBe(1);
    }

    // The DATA of Skyrim's explosions up to form version 28 ends with the sound level (40 bytes) and one value more (44)
    [Theory]
    [InlineData(0, 40)]
    [InlineData(4, 44)]
    public void OldSkyrimExplosion_KeepsItsFormAndSoundLevel(int unknown, byte length)
    {
        var mod = new Sk.SkyrimMod(TestConstants.PluginModKey, Sk.SkyrimRelease.SkyrimSE);
        var explosion = mod.Explosions.AddNew();
        explosion.FormVersion = 28;
        explosion.Force = 4;
        explosion.SoundLevel = Sk.SoundLevel.Silent;
        // Without the bytes behind the sound level it isn't one of the old form
        HoldsDataOfLength(Written(mod), 52).ShouldBeTrue();
        explosion.Unknown = new byte[unknown];
        var written = Written(mod);
        HoldsDataOfLength(written, length).ShouldBeTrue();

        using var file = new TempFile(extraDirectoryPaths: TestPathing.TempFolderPath, suffix: ".esp");
        File.WriteAllBytes(file.File.Path, written);
        var path = new ModPath(mod.ModKey, file.File.Path);
        using var overlay = Sk.SkyrimMod.CreateFromBinaryOverlay(path, Sk.SkyrimRelease.SkyrimSE);
        var full = Sk.SkyrimMod.CreateFromBinary(path, Sk.SkyrimRelease.SkyrimSE);
        foreach (var read in new Sk.IExplosionGetter[] { overlay.Explosions.First(), full.Explosions.First() })
        {
            read.Force.ShouldBe(4);
            read.SoundLevel.ShouldBe(Sk.SoundLevel.Silent);
            (read.Unknown?.Length).ShouldBe(unknown);
        }

        Written(full).ShouldBe(written);
        Written(overlay).ShouldBe(written);

        // Each value's place is where the old form holds it
        var positions = overlay.Explosions.First().GetValuePositions();
        positions[nameof(Sk.IExplosionGetter.SoundLevel)].Single().Offset.ShouldBe(36);
        positions[nameof(Sk.IExplosionGetter.Unknown)].Sum(x => x.Length).ShouldBe(unknown);
        positions[nameof(Sk.IExplosionGetter.VerticalOffsetMult)].ShouldBeEmpty();

        // The old form has no place for a vertical offset
        full.Explosions.First().VerticalOffsetMult = 2;
        HoldsDataOfLength(Written(full), 52).ShouldBeTrue();
    }

    [Fact]
    public void Fallout4ObjectModPriority_IsSigned()
    {
        var mod = new F4.Fallout4Mod(TestConstants.PluginModKey, F4.Fallout4Release.Fallout4);
        var objectMod = new F4.WeaponModification(mod) { Priority = -100 };
        mod.ObjectModifications.Add(objectMod);
        Count(mod, "NAM1", 0x9C).ShouldBe(1);
    }
}
