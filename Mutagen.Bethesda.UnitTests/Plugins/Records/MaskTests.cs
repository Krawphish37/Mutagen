using Mutagen.Bethesda.Fallout4;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Records;
using Mutagen.Bethesda.Skyrim;
using Mutagen.Bethesda.Testing;
using Shouldly;
using Xunit;
using static Loqui.EqualsMaskHelper;
using ContainerEntry = Mutagen.Bethesda.Skyrim.ContainerEntry;
using Landscape = Mutagen.Bethesda.Skyrim.Landscape;
using Npc = Mutagen.Bethesda.Skyrim.Npc;
using NpcLevel = Mutagen.Bethesda.Skyrim.NpcLevel;
using Quest = Mutagen.Bethesda.Fallout4.Quest;
using QuestLocationAlias = Mutagen.Bethesda.Fallout4.QuestLocationAlias;
using QuestReferenceAlias = Mutagen.Bethesda.Fallout4.QuestReferenceAlias;

namespace Mutagen.Bethesda.UnitTests.Plugins.Records;

public class MaskTests
{
    private static Npc WithLevel(short level)
    {
        var npc = new Npc(TestConstants.Form1, SkyrimRelease.SkyrimSE);
        npc.Configuration.Level = new NpcLevel { Level = level };
        return npc;
    }

    private static Quest WithAliases(params AQuestAlias[] aliases)
    {
        var quest = new Quest(TestConstants.Form1, Fallout4Release.Fallout4) { Aliases = new() };
        quest.Aliases.AddRange(aliases);
        return quest;
    }

    [Fact]
    public void EqualsMaskLooksAtTheFieldsOfTheOwnClass()
    {
        WithLevel(3).GetEqualsMask(WithLevel(4)).All(b => b).ShouldBeFalse();
        WithLevel(3).GetEqualsMask(WithLevel(3)).All(b => b).ShouldBeTrue();

        IMajorRecordGetter lhs = WithLevel(3);
        lhs.GetEqualsMask(WithLevel(4)).All(b => b).ShouldBeFalse();
        lhs.GetEqualsMask(WithLevel(4)).ShouldBeOfType<Npc.Mask<bool>>();
    }

    [Fact]
    public void EqualsMaskOfTwoClassesIsNeverEqual()
    {
        var asReference = WithAliases(new QuestReferenceAlias { ID = 1, Name = "a" });
        var asLocation = WithAliases(new QuestLocationAlias { ID = 1, Name = "a" });
        asReference.GetEqualsMask(asLocation).Aliases!.Overall.ShouldBeFalse();
        asReference.GetEqualsMask(asLocation, Include.OnlyFailures).Aliases!.Specific!.Count().ShouldBe(1);
        asReference.GetEqualsMask(WithAliases(new QuestReferenceAlias { ID = 1, Name = "a" })).Aliases!.Overall.ShouldBeTrue();
    }

    [Fact]
    public void AnyLooksBehindAListWhoseEntriesDontFit()
    {
        var npc1 = WithLevel(1);
        npc1.Items = new() { new ContainerEntry() };
        var npc2 = npc1.DeepCopy();
        npc2.Weight = 5;
        npc1.GetEqualsMask(npc2).Any(b => !b).ShouldBeTrue();
        npc1.GetEqualsMask(npc1.DeepCopy()).Any(b => !b).ShouldBeFalse();
    }

    [Fact]
    public void EqualTwoDimensionalArraysAreNoFailure()
    {
        Landscape Land(sbyte height)
        {
            var land = new Landscape(TestConstants.Form1, SkyrimRelease.SkyrimSE) { VertexHeightMap = new() };
            land.VertexHeightMap.HeightMap[3, 3] = height;
            return land;
        }

        Land(1).GetEqualsMask(Land(1), Include.OnlyFailures).VertexHeightMap.ShouldBeNull();
        var different = Land(1).GetEqualsMask(Land(2), Include.OnlyFailures).VertexHeightMap!.Specific!.HeightMap!;
        different.Overall.ShouldBeFalse();
        different.Specific!.Count().ShouldBe(1);
    }

    [Fact]
    public void CopyMaskSwitchesListsWithoutFieldsOfTheirOwn()
    {
        var source = WithAliases(new QuestReferenceAlias { ID = 1 });

        var on = WithAliases();
        on.DeepCopyIn(source, new Quest.TranslationMask(false) { Aliases = true });
        on.Aliases!.Count.ShouldBe(1);

        var off = WithAliases();
        off.DeepCopyIn(source, new Quest.TranslationMask(true) { Aliases = false });
        off.Aliases!.Count.ShouldBe(0);
    }

    [Fact]
    public void CopyMaskSwitchesDictionariesOff()
    {
        var source = new Mutagen.Bethesda.Skyrim.Package(TestConstants.Form1, SkyrimRelease.SkyrimSE);
        source.Data.Add(3, new Mutagen.Bethesda.Skyrim.PackageDataBool { Data = 1 });

        int Copied(Mutagen.Bethesda.Skyrim.Package.TranslationMask mask)
        {
            var target = new Mutagen.Bethesda.Skyrim.Package(TestConstants.Form2, SkyrimRelease.SkyrimSE);
            target.DeepCopyIn(source, mask);
            return target.Data.Count;
        }

        Copied(new(true) { Data = false }).ShouldBe(0);
        Copied(new(false) { Data = true }).ShouldBe(1);
        Copied(new(true)).ShouldBe(1);
        Copied(new(false)).ShouldBe(0);
    }

    [Fact]
    public void CopyOntoItselfKeepsTheLists()
    {
        var quest = WithAliases(new QuestReferenceAlias { ID = 1 }, new QuestReferenceAlias { ID = 2 });
        quest.DeepCopyIn(quest);
        quest.Aliases!.Count.ShouldBe(2);
    }
}
