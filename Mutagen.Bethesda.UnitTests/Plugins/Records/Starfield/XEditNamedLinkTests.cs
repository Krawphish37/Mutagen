using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Records;
using Mutagen.Bethesda.Starfield;
using Shouldly;
using Xunit;
using static Mutagen.Bethesda.UnitTests.Plugins.Records.Starfield.StarfieldTestRecords;

namespace Mutagen.Bethesda.UnitTests.Plugins.Records.Starfield;

// Two FormIDs Mutagen read as Int32 until xEdit 4.1.5's names (wbDefinitionsSF1.pas): a camera timeline's CNAM is a camera
// shot (CAMS), and a destruction stage's DMDS a material swap. As links they are enumerated and remapped like any other.
public class XEditNamedLinkTests
{
    [Fact]
    public void TimelineCameraShot_IsALink()
    {
        var shot = new FormKey(TestModKey, 0x801);
        var action = new TimelineSceneAction { Type = TimelineSceneAction.TimelineType.Camera };
        action.CameraShot.SetTo(shot);
        action.EnumerateFormLinks().Select(x => x.FormKey).ShouldContain(shot);
    }

    [Fact]
    public void TimelineCameraShot_NullWhenUnused()
    {
        new TimelineSceneAction().EnumerateFormLinks().Where(x => !x.IsNull).ShouldBeEmpty();
    }

    [Fact]
    public void DestructionStageMaterialSwap_IsALink()
    {
        var swap = new FormKey(TestModKey, 0x802);
        var stage = new DestructionStage();
        stage.MaterialSwap.SetTo(swap);
        stage.EnumerateFormLinks().Select(x => x.FormKey).ShouldContain(swap);
    }
}
