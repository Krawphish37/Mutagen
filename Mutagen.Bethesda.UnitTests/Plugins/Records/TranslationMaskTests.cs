using Shouldly;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Records;
using Mutagen.Bethesda.Skyrim;
using Mutagen.Bethesda.Testing;
using Noggog;
using Noggog.Testing.Extensions;
using Xunit;
using SF = Mutagen.Bethesda.Starfield;

namespace Mutagen.Bethesda.UnitTests.Plugins.Records;

public class TranslationMaskTests
{
    const string Name = "Test";

    [Fact]
    public void FalseLoquiSpecification()
    {
        ICell cell = new Cell(TestConstants.Form1, SkyrimRelease.SkyrimLE);
        cell.Landscape = new Landscape(TestConstants.Form2, SkyrimRelease.SkyrimLE);
        var copy = (Cell) cell.DeepCopy(new Cell.TranslationMask(true)
        {
            Landscape = false
        });
        copy.Landscape.ShouldBeNull();
    }

    private Npc GetNpc()
    {
        return new Npc(TestConstants.Form1, SkyrimRelease.SkyrimLE)
        {
            Name = Name,
            Destructible = new Destructible()
            {
                Stages = new ExtendedList<DestructionStage>()
                {
                    new()
                }
            },
        };
    }

    private void AssertHasDestructible(INpcGetter n)
    {
        n.Destructible.ShouldNotBeNull();
        n.Destructible!.Stages.ShouldHaveCount(1);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void DefaultOnBringsSubobject(bool npcOnOverall)
    {
        var rec = GetNpc();
        var copy = rec.DeepCopy(new Npc.TranslationMask(defaultOn: true, onOverall: npcOnOverall)
        {
            Name = false
        });
        copy.Name.ShouldBeNull();
        AssertHasDestructible(copy);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void DefaultOffExcludesSubobject(bool npcOnOverall)
    {
        var rec = GetNpc();
        var copy = rec.DeepCopy(new Npc.TranslationMask(defaultOn: false, onOverall: npcOnOverall)
        {
            Name = true
        });
        copy.Name!.String.ShouldBe(Name);
        copy.Destructible.ShouldBeNull();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void OnOverallIncludesSubobject(bool npcOnOverall)
    {
        var rec = GetNpc();
        var copy = rec.DeepCopy(new Npc.TranslationMask(defaultOn: false, onOverall: npcOnOverall)
        {
            Name = true,
            Destructible = new Destructible.TranslationMask(defaultOn: true, onOverall: true)
        });
        copy.Name!.String.ShouldBe(Name);
        AssertHasDestructible(copy);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void OffOverallExcludesSubobject(bool npcOnOverall)
    {
        var rec = GetNpc();
        var copy = rec.DeepCopy(new Npc.TranslationMask(defaultOn: false, onOverall: npcOnOverall)
        {
            Name = true,
            Destructible = new Destructible.TranslationMask(defaultOn: true, onOverall: false)
        });
        copy.Name!.String.ShouldBe(Name);
        copy.Destructible.ShouldBeNull();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void OnOverallWithDefaultOffIncludesSubobject(bool npcOnOverall)
    {
        var rec = GetNpc();
        var copy = rec.DeepCopy(new Npc.TranslationMask(defaultOn: false, onOverall: npcOnOverall)
        {
            Name = true,
            Destructible = new Destructible.TranslationMask(defaultOn: false, onOverall: true)
            {
                Stages = true
            }
        });
        copy.Name!.String.ShouldBe(Name);
        AssertHasDestructible(copy);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void OffOverallWithDefaultOnExcludesSubobject(bool npcOnOverall)
    {
        var rec = GetNpc();
        var copy = rec.DeepCopy(new Npc.TranslationMask(defaultOn: true, onOverall: npcOnOverall)
        {
            Name = true,
            Destructible = new Destructible.TranslationMask(defaultOn: true, onOverall: false)
        });
        copy.Name!.String.ShouldBe(Name);
        copy.Destructible.ShouldBeNull();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void OnOverallWithDefaultOfIncludesSubobject(bool npcOnOverall)
    {
        var rec = GetNpc();
        var copy = rec.DeepCopy(new Npc.TranslationMask(defaultOn: true, onOverall: npcOnOverall)
        {
            Name = true,
            Destructible = new Destructible.TranslationMask(defaultOn: false, onOverall: true)
        });
        copy.Name!.String.ShouldBe(Name);
        copy.Destructible.ShouldNotBeNull();
        copy.Destructible!.Stages.ShouldBeEmpty();
    }

    // A copy into a record that has the sub-object already

    private static readonly FormKey Reference = TestConstants.Form2;

    private static Armor GetArmor(int health, byte count)
    {
        return new Armor(TestConstants.Form1, SkyrimRelease.SkyrimSE)
        {
            Destructible = new Destructible()
            {
                Data = new DestructibleData()
                {
                    Health = health,
                    DESTCount = count,
                },
                Stages =
                {
                    new DestructionStage()
                }
            }
        };
    }

    private static Armor.TranslationMask OnlyHealth() => new(defaultOn: false)
    {
        Destructible = new Destructible.TranslationMask(defaultOn: false)
        {
            Data = new DestructibleData.TranslationMask(defaultOn: false)
            {
                Health = true
            }
        }
    };

    [Fact]
    public void CopyInOfAPartLeavesTheRestOfTheSubobject()
    {
        var target = GetArmor(health: 10, count: 1);
        target.DeepCopyIn(GetArmor(health: 20, count: 2), OnlyHealth());
        target.Destructible!.Data!.Health.ShouldBe(20);
        target.Destructible.Data.DESTCount.ShouldBe((byte)1);
        target.Destructible.Stages.ShouldHaveCount(1);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void CopyInOfAPartThatTheSourceLacksEmptiesOnlyThatPart(bool sourceHasDestructible)
    {
        var source = new Armor(TestConstants.Form2, SkyrimRelease.SkyrimSE)
        {
            Destructible = sourceHasDestructible ? new Destructible() : null
        };
        var target = GetArmor(health: 10, count: 1);
        target.DeepCopyIn(source, OnlyHealth());
        target.Destructible!.Data!.Health.ShouldBe(0);
        target.Destructible.Data.DESTCount.ShouldBe((byte)1);
        target.Destructible.Stages.ShouldHaveCount(1);
    }

    [Fact]
    public void CopyInOfAPartMakesTheSubobjectThatTheTargetLacks()
    {
        var target = new Armor(TestConstants.Form1, SkyrimRelease.SkyrimSE);
        target.DeepCopyIn(GetArmor(health: 20, count: 2), OnlyHealth());
        target.Destructible!.Data!.Health.ShouldBe(20);
        target.Destructible.Data.DESTCount.ShouldBe((byte)0);
        target.Destructible.Stages.ShouldBeEmpty();
    }

    [Fact]
    public void CopyInOfTheWholeSubobjectReplacesIt()
    {
        var source = GetArmor(health: 20, count: 2);
        var target = GetArmor(health: 10, count: 1);
        var was = target.Destructible;
        target.DeepCopyIn(source, new Armor.TranslationMask(defaultOn: false) { Destructible = true });
        target.Destructible.ShouldBe(source.Destructible);
        target.Destructible.ShouldNotBeSameAs(source.Destructible);
        target.Destructible.ShouldNotBeSameAs(was);
        target.DeepCopyIn(new Armor(TestConstants.Form2, SkyrimRelease.SkyrimSE), new Armor.TranslationMask(defaultOn: false) { Destructible = true });
        target.Destructible.ShouldBeNull();
    }

    [Fact]
    public void CopyInOfAPartOfOneGenderLeavesTheRest()
    {
        static ArmorAddon Get(string male, string female) => new(TestConstants.Form1, SkyrimRelease.SkyrimSE)
        {
            WorldModel = new GenderedItem<Model?>(
                new Model() { File = male, AlternateTextures = new ExtendedList<AlternateTexture>() },
                new Model() { File = female })
        };
        var target = Get("a.nif", "b.nif");
        var mask = new ArmorAddon.TranslationMask(defaultOn: false)
        {
            WorldModel = new GenderedItem<Model.TranslationMask>(new Model.TranslationMask(defaultOn: false) { File = true }, false)
        };
        target.DeepCopyIn(Get("c.nif", "d.nif"), mask);
        target.WorldModel!.Male!.File.GivenPath.ShouldBe("c.nif");
        target.WorldModel.Male.AlternateTextures.ShouldNotBeNull();
        target.WorldModel.Female!.File.GivenPath.ShouldBe("b.nif");
        target.DeepCopyIn(new ArmorAddon(TestConstants.Form2, SkyrimRelease.SkyrimSE), mask);
        target.WorldModel!.Male!.File.GivenPath.ShouldBeEmpty();
        target.WorldModel.Male.AlternateTextures.ShouldNotBeNull();
        target.WorldModel.Female!.File.GivenPath.ShouldBe("b.nif");
    }

    [Fact]
    public void WhatTheMaskOfABaseClassDoesNotNameGoesByItsDefault()
    {
        var npc = new Npc(TestConstants.Form1, SkyrimRelease.SkyrimSE) { EditorID = "Npc", Height = 3 };
        npc.Race.SetTo(Reference);

        var off = (Npc)npc.DeepCopy(new SkyrimMajorRecord.TranslationMask(defaultOn: false) { EditorID = true });
        off.EditorID.ShouldBe("Npc");
        off.Race.IsNull.ShouldBeTrue();
        off.Height.ShouldBe(new Npc(TestConstants.Form1, SkyrimRelease.SkyrimSE).Height);

        var on = (Npc)npc.DeepCopy(new SkyrimMajorRecord.TranslationMask(defaultOn: true) { EditorID = false });
        on.EditorID.ShouldBeNull();
        on.Race.FormKey.ShouldBe(Reference);
        on.Height.ShouldBe(3);

        var other = new Npc(TestConstants.Form2, SkyrimRelease.SkyrimSE) { EditorID = "Npc" };
        ((ISkyrimMajorRecordGetter)npc).Equals(other, new SkyrimMajorRecord.TranslationMask(defaultOn: false) { EditorID = true }).ShouldBeTrue();
        ((ISkyrimMajorRecordGetter)npc).Equals(other, new SkyrimMajorRecord.TranslationMask(defaultOn: true) { FormKey = false }).ShouldBeFalse();
    }

    [Fact]
    public void TheMaskOfABaseClassReachesEveryField()
    {
        // The masks of base classes are filled up to this number
        typeof(Npc).Assembly.GetTypes().Concat(typeof(SF.Npc).Assembly.GetTypes())
            .Where(t => t.IsEnum && t.Name.EndsWith("_FieldIndex"))
            .SelectMany(t => Enum.GetValues(t).Cast<object>())
            .Max(Convert.ToInt32)
            .ShouldBeLessThan(BaseClassMask.FieldLimit);
    }

    [Fact]
    public void CopyInOfAPartOfAnotherClassKeepsWhatBothClassesHave()
    {
        var target = new ConditionFloat() { Data = new GetIsIDConditionData() { RunOnType = Condition.RunOnType.Target } };
        target.Data.Reference.SetTo(Reference);
        var source = new ConditionFloat() { Data = new GetStageConditionData() { RunOnType = Condition.RunOnType.CombatTarget } };
        target.DeepCopyIn(source, new ConditionFloat.TranslationMask(defaultOn: false)
        {
            Data = new ConditionData.TranslationMask(defaultOn: false) { RunOnType = true }
        });
        target.Data.ShouldBeOfType<GetStageConditionData>();
        target.Data.RunOnType.ShouldBe(Condition.RunOnType.CombatTarget);
        target.Data.Reference.FormKey.ShouldBe(Reference);
    }

    [Fact]
    public void CopyInOfAPartOfFixedPlacesLeavesTheRestOfEach()
    {
        var target = new Weather(TestConstants.Form1, SkyrimRelease.SkyrimSE);
        var source = new Weather(TestConstants.Form2, SkyrimRelease.SkyrimSE);
        target.Clouds[3].XSpeed = 1;
        source.Clouds[3].Enabled = true;
        target.DeepCopyIn(source, new Weather.TranslationMask(defaultOn: false)
        {
            Clouds = new CloudLayer.TranslationMask(defaultOn: false) { Enabled = true }
        });
        target.Clouds[3].Enabled.ShouldBe(true);
        target.Clouds[3].XSpeed.ShouldBe(1);
    }

    // Data of a new condition is null: it isn't known of which class it will be

    [Fact]
    public void CopyInOfAPartIntoANewSkyrimCondition()
    {
        var source = new ConditionFloat()
        {
            Data = new GetIsIDConditionData()
            {
                RunOnType = Condition.RunOnType.Target,
                RunOnTypeIndex = 7,
            }
        };
        var target = new ConditionFloat();
        target.DeepCopyIn(source, new ConditionFloat.TranslationMask(defaultOn: false)
        {
            Data = new ConditionData.TranslationMask(defaultOn: false) { RunOnType = true }
        });
        target.Data.ShouldBeOfType<GetIsIDConditionData>();
        target.Data.RunOnType.ShouldBe(Condition.RunOnType.Target);
        target.Data.RunOnTypeIndex.ShouldBe(new GetIsIDConditionData().RunOnTypeIndex);
    }

    [Fact]
    public void CopyInOfAPartIntoANewStarfieldCondition()
    {
        var source = new SF.ConditionFloat()
        {
            Data = new SF.GetIsIDConditionData()
            {
                RunOnType = SF.Condition.RunOnType.Target,
                UseAliases = true,
            }
        };
        var target = new SF.ConditionFloat();
        SF.ConditionMixIn.DeepCopyIn(target, source, new SF.ConditionFloat.TranslationMask(defaultOn: false)
        {
            Data = new SF.ConditionData.TranslationMask(defaultOn: false) { RunOnType = true }
        });
        target.Data.ShouldBeOfType<SF.GetIsIDConditionData>();
        target.Data.RunOnType.ShouldBe(SF.Condition.RunOnType.Target);
        target.Data.UseAliases.ShouldBeFalse();
    }

    // The entries of a list are taken as they are, so what their mask has off isn't left off

    [Fact]
    public void CopyInWithAMaskForAListsEntriesTakesTheWholeSubobject()
    {
        var target = GetArmor(health: 10, count: 1);
        target.DeepCopyIn(new Armor(TestConstants.Form2, SkyrimRelease.SkyrimSE), new Armor.TranslationMask(defaultOn: false)
        {
            Destructible = new Destructible.TranslationMask(defaultOn: true)
            {
                Stages = new DestructionStage.TranslationMask(defaultOn: true) { Model = false }
            }
        });
        target.Destructible.ShouldBeNull();
    }

    [Fact]
    public void CopyInWithAMaskForAListsEntriesInAScriptLeavesNoEmptyScripts()
    {
        var target = new Armor(TestConstants.Form1, SkyrimRelease.SkyrimSE)
        {
            VirtualMachineAdapter = new VirtualMachineAdapter() { Scripts = { new ScriptEntry() { Name = "Script" } } }
        };
        target.DeepCopyIn(new Armor(TestConstants.Form2, SkyrimRelease.SkyrimSE), new Armor.TranslationMask(defaultOn: false)
        {
            VirtualMachineAdapter = new VirtualMachineAdapter.TranslationMask(defaultOn: true)
            {
                Scripts = new ScriptEntry.TranslationMask(defaultOn: true) { Flags = false }
            }
        });
        target.VirtualMachineAdapter.ShouldBeNull();
    }
}
