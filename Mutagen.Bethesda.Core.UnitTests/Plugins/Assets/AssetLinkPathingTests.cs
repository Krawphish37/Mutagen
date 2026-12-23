using System.Runtime.InteropServices;
using Shouldly;
using Mutagen.Bethesda.Plugins.Assets;
using Mutagen.Bethesda.Plugins.Exceptions;
using Xunit;
namespace Mutagen.Bethesda.UnitTests.Plugins.Assets; 

public class AssetLinkPathingTests 
{
    static bool isWindows = RuntimeInformation.IsOSPlatform(OSPlatform.Windows);
    static string absPrefix = isWindows ? "C:\\" : "/";
    static readonly string DataPath = Path.Combine("Meshes" ,"Clutter", "MyMesh.nif");

    [Fact]
    public void AbsolutePath()
    {
        var path = @$"{absPrefix}{Path.Combine("Skyrim", "Data", "Meshes", "Clutter", "MyMesh.nif")}";
        var link = new AssetLink<TestAssetType>(path);
        link.DataRelativePath.ShouldBe(DataPath);
        link.GivenPath.ShouldBe(path);
    }

    [Fact]
    public void AbsolutePathWithoutDataDirectory()
    {
        var path = @$"{absPrefix}{Path.Combine("MyMod", "Meshes", "Clutter", "MyMesh.nif")}";
        Assert.Throws<AssetPathMisalignedException>(() =>
        {
            new AssetLink<TestAssetType>(path);
        });
    }

    [Fact]
    public void DataRelativePath()
    {
        var path = Path.Combine("Data", "Meshes", "Clutter", "MyMesh.nif");
        var link = new AssetLink<TestAssetType>(path);
        link.DataRelativePath.ShouldBe(DataPath);
        link.GivenPath.ShouldBe(path);
    }

    [Fact]
    public void BaseFolderRelativePath()
    {
        var path = $"{Path.Combine("Meshes", "Clutter", "MyMesh.nif")}";
        var link = new AssetLink<TestAssetType>(path);
        link.DataRelativePath.ShouldBe(DataPath);
        link.GivenPath.ShouldBe(path);
    }

    [Fact]
    public void PrefixedDataRelativePath()
    {
        var path = $"{Path.DirectorySeparatorChar}{Path.Combine("Data", "Meshes", "Clutter", "MyMesh.nif")}";
        var link = new AssetLink<TestAssetType>(path);
        link.DataRelativePath.ShouldBe(DataPath);
        link.GivenPath.ShouldBe(path);
    }

    // As the model of 844D62 in Immersive Weapons.esp (#759)
    [Theory]
    [InlineData(@"\Clutter\MyMesh.nif")]
    [InlineData(@"\Meshes\Clutter\MyMesh.nif")]
    public void LeadingBackslash(string path)
    {
        var link = new AssetLink<TestAssetType>(path);
        link.DataRelativePath.ShouldBe(DataPath);
        link.GivenPath.ShouldBe(path);
    }

    [Fact]
    public void RefusedPathLeavesLinkAsItWas()
    {
        var link = new AssetLink<TestAssetType>(DataPath);
        Assert.Throws<AssetPathMisalignedException>(() =>
        {
            link.GivenPath = $"{absPrefix}{Path.Combine("MyMod", "MyMesh.nif")}";
        });
        link.GivenPath.ShouldBe(DataPath);
        link.DataRelativePath.ShouldBe(DataPath);
    }

    [Fact]
    public void FirstLevelChildRelativePath()
    {
        // A path that names the Data folder is kept as the file has it, also outside the type's usual folder (f92bce6f:
        // a Fallout 4 music track's "Data\Sound\...wav")
        var path = $"{Path.DirectorySeparatorChar}{Path.Combine("Data",  "Clutter", "MyMesh.nif")}";
        var link = new AssetLink<TestAssetType>(path);
        link.DataRelativePath.Path.ShouldBe(Path.Combine("Clutter", "MyMesh.nif"));
    }

    [Fact]
    public void MissingBaseFolder()
    {
        var path = Path.Combine("Clutter", "MyMesh.nif");
        var link = new AssetLink<TestAssetType>(path);
        link.DataRelativePath.ShouldBe(DataPath);
        link.GivenPath.ShouldBe(path);
    }

    [Fact]
    public void RelativePath()
    {
        var path = $".{Path.DirectorySeparatorChar}{Path.Combine("Data", "Meshes", "Clutter", "MyMesh.nif")}";
        var link = new AssetLink<TestAssetType>(path);
        link.DataRelativePath.ShouldBe(DataPath);
        link.GivenPath.ShouldBe(path);
    }
}
