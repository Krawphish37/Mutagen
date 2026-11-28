using System.Text;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Binary.Headers;
using Mutagen.Bethesda.Plugins.Meta;
using Mutagen.Bethesda.Plugins.Records;
using Mutagen.Bethesda.Starfield;
using Shouldly;
using Xunit;
using static Mutagen.Bethesda.UnitTests.Plugins.Records.Starfield.StarfieldTestRecords;

namespace Mutagen.Bethesda.UnitTests.Plugins.Records.Starfield;

// A perk activity's ATAV is its reflection object as JSON text; the root "Stream" array holds the FormIDs its pointers
// name, as decimal text (xEdit 4.1.5 reads them as FormIDs). Starfield.esm's Skill_BoostAssaultTraining (08C3EE) tracks
// the magic effect 3E3406 this way: "Stream" : [ "4076550" ].
public class ActivityConfigurationLinkTests
{
    private static string Json(string stream) =>
        "{\r\n\t\"Data\" : \r\n\t{\r\n\t\t\"Repetitions\" : \"20\",\r\n\t\t\"TrackedEffects\" : \r\n\t\t{\r\n\t\t\t\"Data\" : \r\n\t\t\t[\r\n\t\t\t\tnull\r\n\t\t\t],\r\n"
        + "\t\t\t\"ElementType\" : \"pointer\",\r\n\t\t\t\"Type\" : \"<collection>\"\r\n\t\t}\r\n\t},\r\n\t\"Stream\" : \r\n\t[\r\n\t\t"
        + stream + "\r\n\t],\r\n\t\"Type\" : \"BGSApplyMagicEffectActivity\"\r\n}";

    private static Perk PerkWith(string configuration, params uint[] links)
    {
        var activity = new Activity
        {
            ActivityType = "Apply Magic Effect",
            ANAM = "res:03C7E4D0:0005FB31:A19607F5",
            Configuration = configuration,
        };
        foreach (var id in links)
        {
            activity.ConfigurationLinks.Add(new FormLink<IStarfieldMajorRecordGetter>(new FormKey(TestModKey, id)));
        }
        var rank = new PerkRank { Activities = new() { activity } };
        var perk = new Perk(new FormKey(TestModKey, 0x800), StarfieldRelease.Starfield);
        perk.Ranks.Add(rank);
        return perk;
    }

    private static string Atav(byte[] bytes) =>
        Encoding.UTF8.GetString(GameConstants.Starfield.MajorRecord(bytes).FindSubrecord(new RecordType("ATAV")).Content);

    private static IEnumerable<IActivityGetter> ReadActivities(byte[] bytes) =>
        ReadBoth<IPerkGetter>(bytes, f => Perk.CreateFromBinary(f), (s, p) => PerkBinaryOverlay.PerkFactory(s, p))
            .Select(p => p.Ranks.Single().Activities.Single());

    [Fact]
    public void StreamEntries_AreLinks_AndTheTextIsWrittenAsRead()
    {
        var text = Json("\"2049\",\r\n\t\t\"2050\"");
        var bytes = Write(w => PerkWith(text, 0x801, 0x802).WriteToBinary(w));
        Atav(bytes).ShouldBe(text);
        foreach (var activity in ReadActivities(bytes))
        {
            activity.Configuration.ShouldBe(text);
            activity.ConfigurationLinks.Select(x => x.FormKey)
                .ShouldBe(new[] { new FormKey(TestModKey, 0x801), new FormKey(TestModKey, 0x802) });
            activity.EnumerateFormLinks().Select(x => x.FormKey).ShouldContain(new FormKey(TestModKey, 0x801));
        }
    }

    [Fact]
    public void ChangedLink_RewritesOnlyItsDigits()
    {
        var text = Json("\"2049\"");
        var perk = PerkWith(text, 0x801);
        var activity = perk.Ranks.Single().Activities.Single();
        activity.ConfigurationLinks[0] = new FormLink<IStarfieldMajorRecordGetter>(new FormKey(TestModKey, 0x1234));
        var bytes = Write(w => perk.WriteToBinary(w));
        Atav(bytes).ShouldBe(text.Replace("\"2049\"", "\"4660\""));
    }

    [Fact]
    public void NoLinks_WritesTheTextUnchanged()
    {
        var text = Json("\"2049\"");
        var bytes = Write(w => PerkWith(text).WriteToBinary(w));
        Atav(bytes).ShouldBe(text);
    }

    [Theory]
    [InlineData("{ \"Data\" : { \"Repetitions\" : \"3\" }, \"Type\" : \"BGSActorValueActivity\" }")]
    [InlineData("{ \"Stream\" : [ \"x\" ] }")]
    [InlineData("not json")]
    public void TextWithoutFormIdStream_HasNoLinks(string text)
    {
        var bytes = Write(w => PerkWith(text).WriteToBinary(w));
        foreach (var activity in ReadActivities(bytes))
        {
            activity.Configuration.ShouldBe(text);
            activity.ConfigurationLinks.ShouldBeEmpty();
        }
    }

    [Fact]
    public void LinkCountThatDoesNotMatchTheText_IsRefused()
    {
        var perk = PerkWith(Json("\"2049\""), 0x801, 0x802);
        Should.Throw<Exception>(() => Write(w => perk.WriteToBinary(w)));
    }
}
