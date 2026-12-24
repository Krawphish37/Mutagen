using Shouldly;
using Mutagen.Bethesda.Fallout3;
using Mutagen.Bethesda.Plugins;
using Noggog;
using Xunit;

namespace Mutagen.Bethesda.UnitTests.Plugins.Records.Fallout3;

public class PreviousInfoTests
{
    private const Fallout3Release Release = Fallout3Release.Fallout3;
    private readonly Fallout3Mod _master = new(ModKey.FromFileName("Master.esm"), Release);
    private readonly Fallout3Mod _dlc = new(ModKey.FromFileName("DLC.esm"), Release);
    private readonly Fallout3Mod _patch = new(ModKey.FromFileName("Patch.esp"), Release);
    private readonly DialogTopic _topic;
    private readonly FormKey _quest;
    private readonly FormKey _otherQuest;

    public PreviousInfoTests()
    {
        _topic = _master.DialogTopics.AddNew();
        _quest = _master.Quests.AddNew().FormKey;
        _otherQuest = _master.Quests.AddNew().FormKey;
    }

    private static DialogTopic Topic(Fallout3Mod mod, DialogTopic of)
    {
        if (mod.DialogTopics.TryGetValue(of.FormKey, out var found)) return found;
        var topic = new DialogTopic(of.FormKey, Release);
        mod.DialogTopics.Add(topic);
        return topic;
    }

    private DialogResponses Line(Fallout3Mod mod, FormKey? overrides = null, FormKey? quest = null, FormKey? previous = null)
    {
        var line = overrides is { } key ? new DialogResponses(key, Release) : new DialogResponses(mod);
        line.Quest.SetTo(quest ?? _quest);
        line.PreviousInfo.SetTo(previous);
        Topic(mod, _topic).Responses.Add(line);
        return line;
    }

    [Fact]
    public void TheLineInFrontOfTheSameQuestIsNamed()
    {
        var first = Line(_master);
        Line(_master, quest: _otherQuest);
        var second = Line(_master);
        var third = Line(_master);
        // Loaded later, and put behind the first
        var added = Line(_dlc, previous: first.FormKey);

        var secondPatched = Line(_patch, second.FormKey);
        var firstPatched = Line(_patch, first.FormKey);
        var thirdPatched = Line(_patch, third.FormKey, previous: first.FormKey);
        var own = Line(_patch);

        _patch.SetMissingPreviousInfos([_master, _dlc, _patch]).ShouldBe(2);
        secondPatched.PreviousInfo.FormKeyNullable.ShouldBe(added.FormKey);
        firstPatched.PreviousInfo.FormKeyNullable.ShouldBe(FormKey.Null);
        thirdPatched.PreviousInfo.FormKeyNullable.ShouldBe(first.FormKey);
        own.PreviousInfo.FormKeyNullable.ShouldBeNull();
    }

    [Fact]
    public void ALineThatIsGoneIsNotNamed()
    {
        var first = Line(_master);
        var second = Line(_master);
        var third = Line(_master);
        Line(_dlc, second.FormKey, previous: first.FormKey).IsDeleted = true;

        var patched = Line(_patch, third.FormKey);
        var unknown = Line(_patch, new FormKey(_master.ModKey, 0xABCDEF));

        _patch.SetMissingPreviousInfos([_master, _dlc]).ShouldBe(1);
        patched.PreviousInfo.FormKeyNullable.ShouldBe(first.FormKey);
        unknown.PreviousInfo.FormKeyNullable.ShouldBeNull();
    }

    /// <summary>As topic 0C6E68:Fallout3.esm in BrokenSteel.esm: each line goes to the end in turn, so the new one is first in the game</summary>
    [Fact]
    public void ANewLineInFrontOfOverriddenOnesStaysThere()
    {
        var first = Line(_master);
        var second = Line(_master);
        var other = Line(_master, quest: _otherQuest);
        var otherSecond = Line(_master, quest: _otherQuest);

        var secondPatched = Line(_patch, second.FormKey);
        Line(_patch);
        var firstPatched = Line(_patch, first.FormKey);
        var otherPatched = Line(_patch, otherSecond.FormKey, quest: _otherQuest);

        _patch.SetMissingPreviousInfos([_master]).ShouldBe(1);
        secondPatched.PreviousInfo.FormKeyNullable.ShouldBeNull();
        firstPatched.PreviousInfo.FormKeyNullable.ShouldBeNull();
        otherPatched.PreviousInfo.FormKeyNullable.ShouldBe(other.FormKey);
    }

    [Fact]
    public void ALineOfThePatchThatWasPutInFrontIsNamed()
    {
        var first = Line(_master);
        var second = Line(_master);

        var own = Line(_patch, previous: first.FormKey);
        var patched = Line(_patch, second.FormKey);

        _patch.SetMissingPreviousInfos([_master]).ShouldBe(1);
        patched.PreviousInfo.FormKeyNullable.ShouldBe(own.FormKey);
    }
}
