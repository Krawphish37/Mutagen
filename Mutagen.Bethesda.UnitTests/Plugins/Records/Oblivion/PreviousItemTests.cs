using Shouldly;
using Mutagen.Bethesda.Oblivion;
using Mutagen.Bethesda.Plugins;
using Noggog;
using Xunit;

namespace Mutagen.Bethesda.UnitTests.Plugins.Records.Oblivion;

public class PreviousItemTests
{
    [Fact]
    public void TheLineInFrontOfTheSameQuestIsNamed()
    {
        var master = new OblivionMod(ModKey.FromFileName("Master.esm"), OblivionRelease.Oblivion);
        var topic = master.DialogTopics.AddNew();
        var first = topic.Items.AddReturn(new DialogItem(master));
        var second = topic.Items.AddReturn(new DialogItem(master));

        var patch = new OblivionMod(ModKey.FromFileName("Patch.esp"), OblivionRelease.Oblivion);
        var patchedTopic = new DialogTopic(topic.FormKey, OblivionRelease.Oblivion);
        patch.DialogTopics.Add(patchedTopic);
        var secondPatched = patchedTopic.Items.AddReturn(new DialogItem(second.FormKey, OblivionRelease.Oblivion));
        var firstPatched = patchedTopic.Items.AddReturn(new DialogItem(first.FormKey, OblivionRelease.Oblivion));

        patch.SetMissingPreviousItems([master]).ShouldBe(2);
        secondPatched.PreviousItem.FormKeyNullable.ShouldBe(first.FormKey);
        firstPatched.PreviousItem.FormKeyNullable.ShouldBe(FormKey.Null);
    }

    [Fact]
    public void ANewLineInFrontOfAnOverriddenOneStaysThere()
    {
        var master = new OblivionMod(ModKey.FromFileName("Master.esm"), OblivionRelease.Oblivion);
        var topic = master.DialogTopics.AddNew();
        topic.Items.Add(new DialogItem(master));
        var second = topic.Items.AddReturn(new DialogItem(master));

        var patch = new OblivionMod(ModKey.FromFileName("Patch.esp"), OblivionRelease.Oblivion);
        var patchedTopic = new DialogTopic(topic.FormKey, OblivionRelease.Oblivion);
        patch.DialogTopics.Add(patchedTopic);
        patchedTopic.Items.Add(new DialogItem(patch));
        var secondPatched = patchedTopic.Items.AddReturn(new DialogItem(second.FormKey, OblivionRelease.Oblivion));

        patch.SetMissingPreviousItems([master]).ShouldBe(0);
        secondPatched.PreviousItem.FormKeyNullable.ShouldBeNull();
    }
}
