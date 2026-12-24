using Shouldly;
using Mutagen.Bethesda.Fallout4;
using Mutagen.Bethesda.Plugins;
using Xunit;

namespace Mutagen.Bethesda.UnitTests.Plugins.Records.Fallout4;

public class CombinedMeshExtTests
{
    [Fact]
    public void OnlyTheDateIsTakenOff()
    {
        var key = new FormKey(ModKey.FromFileName("Fallout4.esm"), 0x123456);
        IPlaced placed = new PlacedObject(key, Fallout4Release.Fallout4) { VersionControl = 0x0102_1F24 };
        placed.InvalidateCombinedMeshes();
        placed.VersionControl.ShouldBe(0x0102_0000u);

        ILandscape landscape = new Landscape(key, Fallout4Release.Fallout4) { VersionControl = 0x0102_1F24 };
        landscape.InvalidateCombinedMeshes();
        landscape.VersionControl.ShouldBe(0x0102_0000u);
    }
}
