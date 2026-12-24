using System.Text;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Records;
using Mutagen.Bethesda.Testing;
using Noggog;
using Shouldly;
using Xunit;
using F3 = Mutagen.Bethesda.Fallout3;
using F4 = Mutagen.Bethesda.Fallout4;
using SF = Mutagen.Bethesda.Starfield;
using SK = Mutagen.Bethesda.Skyrim;

namespace Mutagen.Bethesda.UnitTests.Plugins.Records;

/// <summary>
/// Topics, lines, scenes, buttons and ranks: what the games go by, and a program that makes one doesn't always set
/// </summary>
public class StoryRecordWritingTests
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
        ReadOnlySpan<byte> written = Written(mod);
        byte[] wanted = [..Encoding.ASCII.GetBytes(subrecord), (byte)content.Length, 0, ..content];
        return written.Count(wanted);
    }

    private static F4.Fallout4Mod Fallout4Topic(Action<F4.DialogTopic> set)
    {
        var mod = new F4.Fallout4Mod(TestConstants.PluginModKey, F4.Fallout4Release.Fallout4);
        var topic = new F4.DialogTopic(mod);
        set(topic);
        mod.Quests.AddNew().DialogTopics.Add(topic);
        return mod;
    }

    [Theory]
    [InlineData(88, "HELO")]
    [InlineData(17, "SCEN")]
    [InlineData(0, "CUST")]
    // No installed topic holds it, so its letters aren't known
    [InlineData(90, "\0\0\0\0")]
    public void Fallout4_TopicWithoutLetters_GetsThoseOfItsSubtype(int subtype, string letters)
    {
        Count(Fallout4Topic(t => t.Subtype = (F4.DialogTopic.SubtypeEnum)subtype), "SNAM", Encoding.ASCII.GetBytes(letters)).ShouldBe(1);
    }

    [Fact]
    public void Fallout4_TopicWithLetters_KeepsThemBesideAnOldNumber()
    {
        var mod = Fallout4Topic(t =>
        {
            t.Subtype = F4.DialogTopic.SubtypeEnum.RechargeExit;
            t.SubtypeName = new RecordType("HELO");
        });
        Count(mod, "SNAM", "HELO"u8.ToArray()).ShouldBe(1);
        Count(mod, "DATA", 0, 0, 82, 0).ShouldBe(1);
    }

    [Fact]
    public void Starfield_TopicWithoutLetters_GetsThoseOfItsSubtype()
    {
        var mod = new SF.StarfieldMod(TestConstants.PluginModKey, SF.StarfieldRelease.Starfield);
        mod.Quests.AddNew().DialogTopics.Add(new SF.DialogTopic(mod) { Subtype = SF.DialogTopic.SubtypeEnum.CustomScene });
        Count(mod, "SNAM", "SCEN"u8.ToArray()).ShouldBe(1);
    }

    [Theory]
    [InlineData(F3.Fallout3Release.Fallout3, true, 0, 0x2000)]
    [InlineData(F3.Fallout3Release.FalloutNV, true, 0, 0x2000)]
    [InlineData(F3.Fallout3Release.FalloutNV, false, 0, 0)]
    // Never taken off
    [InlineData(F3.Fallout3Release.FalloutNV, false, 0x2000, 0x2000)]
    public void Fallout3_LineWithAScript_SaysSoInItsHeader(F3.Fallout3Release release, bool script, int flags, int written)
    {
        var mod = new F3.Fallout3Mod(TestConstants.PluginModKey, release);
        var line = new F3.DialogResponses(mod) { MajorRecordFlagsRaw = flags };
        if (script) line.EndScript = new F3.ScriptFields { CompiledScript = new byte[] { 0x1D, 0, 0, 0 } };
        mod.DialogTopics.AddNew().Responses.Add(line);
        var bytes = Written(mod);
        var at = bytes.AsSpan().LastIndexOf("INFO"u8);
        BitConverter.ToInt32(bytes, at + 8).ShouldBe(written);
        line.MajorRecordFlagsRaw.ShouldBe(flags);
    }

    [Fact]
    public void LineWithAnOutputModel_HasTheFlagForIt()
    {
        var model = new FormKey(TestConstants.PluginModKey, 0x900);

        var skyrim = new SK.SkyrimMod(TestConstants.PluginModKey, SK.SkyrimRelease.SkyrimSE);
        var skyrimLine = new SK.DialogResponses(skyrim) { Flags = new SK.DialogResponseFlags { Flags = SK.DialogResponses.Flag.Goodbye } };
        skyrim.DialogTopics.AddNew().Responses.Add(skyrimLine);
        Count(skyrim, "ENAM", 1, 0, 0, 0).ShouldBe(1);
        skyrimLine.AudioOutputOverride.SetTo(model);
        Count(skyrim, "ENAM", 1, 0x20, 0, 0).ShouldBe(1);

        var fallout4Line = new F4.DialogResponses(model, F4.Fallout4Release.Fallout4);
        fallout4Line.AudioOutputOverride.SetTo(model);
        Count(Fallout4Topic(t => t.Responses.Add(fallout4Line)), "ENAM", 0, 0x20, 0, 0).ShouldBe(1);
    }

    [Theory]
    // The older versions lack the subrecords on every actor
    [InlineData(44, 1, 1)]
    [InlineData(30, 0, 1)]
    [InlineData(20, 0, 0)]
    public void Skyrim_SceneActorWithoutFlags_HasBothFromTheVersionOn(ushort formVersion, int flags, int behaviorFlags)
    {
        var mod = new SK.SkyrimMod(TestConstants.PluginModKey, SK.SkyrimRelease.SkyrimSE);
        var scene = mod.Scenes.AddNew();
        scene.FormVersion = formVersion;
        scene.Actors.Add(new SK.SceneActor());
        Count(mod, "LNAM", new byte[4]).ShouldBe(flags);
        Count(mod, "DNAM", new byte[4]).ShouldBe(behaviorFlags);
    }

    [Fact]
    public void Starfield_TwoCollectionsInOneAlias_AreTwoAliases()
    {
        var mod = new SF.StarfieldMod(TestConstants.PluginModKey, SF.StarfieldRelease.Starfield);
        mod.Quests.AddNew().Aliases =
        [
            new SF.QuestCollectionAlias { Collection = { new SF.CollectionAlias { ID = 1 }, new SF.CollectionAlias { ID = 2 } } },
        ];
        Count(mod, "ALED").ShouldBe(2);
    }

    [Fact]
    public void Fallout4_CollectionWithoutALargestNumber_HasItsNumberToo()
    {
        var mod = new F4.Fallout4Mod(TestConstants.PluginModKey, F4.Fallout4Release.Fallout4);
        mod.Quests.AddNew().Aliases =
        [
            new F4.QuestCollectionAlias { Collection = { new F4.CollectionAlias { AliasID = 1 } } },
            new F4.QuestReferenceAlias { ID = 1 },
        ];
        Count(mod, "ALMI", 0).ShouldBe(1);
    }

    [Fact]
    public void ButtonActionAndRank_BeginOrEndWithoutAValueToo()
    {
        var fallout3 = new F3.Fallout3Mod(TestConstants.PluginModKey, F3.Fallout3Release.FalloutNV);
        fallout3.Messages.AddNew().MenuButtons.Add(new F3.MessageButton());
        fallout3.Factions.AddNew().Ranks.Add(new F3.Rank());
        Count(fallout3, "ITXT", 0).ShouldBe(1);
        Count(fallout3, "RNAM", new byte[4]).ShouldBe(1);

        var skyrim = new SK.SkyrimMod(TestConstants.PluginModKey, SK.SkyrimRelease.SkyrimSE);
        skyrim.Messages.AddNew().MenuButtons.Add(new SK.MessageButton());
        skyrim.Factions.AddNew().Ranks.Add(new SK.Rank());
        skyrim.Scenes.AddNew().Actions.Add(new SK.SceneAction());
        Count(skyrim, "ITXT", 0).ShouldBe(1);
        Count(skyrim, "RNAM", new byte[4]).ShouldBe(1);
        Count(skyrim, "ENAM", new byte[4]).ShouldBe(1);
    }
}
