using AutoFixture.Xunit2;
using Shouldly;
using Mutagen.Bethesda.Archives.DI;
using Mutagen.Bethesda.Testing.AutoData;
using Mutagen.Bethesda.Testing.Fakes;
using Noggog;
using Noggog.Testing.Extensions;
using NSubstitute;
using Xunit;

namespace Mutagen.Bethesda.UnitTests.Archives;

public class ArchiveListingDetailsProviderTests
{
    [Theory, MutagenContainerAutoData]
    public void Typical(
        [Frozen] ManualLoadOrderProvider loadOrderListingsProvider,
        [Frozen] ManualArchiveIniListings getArchiveIniListings,
        Lazy<CachedArchiveListingDetailsProvider> lazySut)
    {
        Substitute.For<ArchiveListingDetailsProviderTests>();
        loadOrderListingsProvider.SetTo("ModC.esm", "ModD.esp");
        getArchiveIniListings.SetTo("ArchiveA.bsa", "ArchiveA - Textures.bsa", "ArchiveB.bsa");
        var sut = lazySut.Value;
        sut.Contains("ArchiveA - Textures.bsa").ShouldBeTrue();
        sut.Contains("ArchiveB.bsa").ShouldBeTrue();
        sut.Contains("ModC.bsa").ShouldBeTrue();
        sut.Contains("ModD.bsa").ShouldBeTrue();
        var list = new FileName[]
        {
            "ArchiveA.bsa",
            "ArchiveA - Textures.bsa",
            "ArchiveB.bsa",
            "ModC.bsa",
            "ModD.bsa",
        };
        list.Order(sut.GetComparerFor(null));
        list.ShouldEqualEnumerable(
            "ArchiveA.bsa",
            "ArchiveA - Textures.bsa",
            "ArchiveB.bsa",
            "ModC.bsa",
            "ModD.bsa");
    }
    private static CachedArchiveListingDetailsProvider SkyrimProvider(System.IO.Abstractions.TestingHelpers.MockFileSystem fs)
    {
        var release = new Mutagen.Bethesda.Environments.DI.GameReleaseInjection(GameRelease.SkyrimSE);
        return new CachedArchiveListingDetailsProvider(
            new ManualLoadOrderProvider(),
            new GetArchiveIniListings(fs, new Mutagen.Bethesda.Inis.DI.IniPathInjection(@"C:\Documents\My Games\Skyrim Special Edition\Skyrim.ini")),
            new ArchiveNameFromModKeyProvider(release),
            fs,
            release,
            new Mutagen.Bethesda.Environments.DI.DataDirectoryInjection(@"C:\Game\Data"));
    }

    /// <summary>
    /// A PC the game hasn't been started on has no user ini: the archives the game's own default ini lists (beside the
    /// Data folder) are the game's then, as they will be once the game writes the user ini from it.
    /// </summary>
    [Fact]
    public void NoUserIni_TheGamesDefaultIniListsTheArchives()
    {
        var fs = new System.IO.Abstractions.TestingHelpers.MockFileSystem();
        fs.AddFile(@"C:\Game\Skyrim_Default.ini", new System.IO.Abstractions.TestingHelpers.MockFileData(
            "[Archive]\nsResourceArchiveList=Skyrim - Misc.bsa, Skyrim - Interface.bsa\nsResourceArchiveList2=Skyrim - Textures0.bsa\n"));
        fs.AddDirectory(@"C:\Game\Data");
        var sut = SkyrimProvider(fs);
        sut.IsIni("Skyrim - Interface.bsa").ShouldBeTrue();
        sut.IsIni("Skyrim - Textures0.bsa").ShouldBeTrue();
        sut.IsIni("Dawnguard.bsa").ShouldBeFalse();
    }

    [Fact]
    public void UserIniWithArchives_TheDefaultIniIsNotRead()
    {
        var fs = new System.IO.Abstractions.TestingHelpers.MockFileSystem();
        fs.AddFile(@"C:\Game\Skyrim_Default.ini", new System.IO.Abstractions.TestingHelpers.MockFileData(
            "[Archive]\nsResourceArchiveList=Skyrim - Misc.bsa, Skyrim - Interface.bsa\n"));
        fs.AddFile(@"C:\Documents\My Games\Skyrim Special Edition\Skyrim.ini", new System.IO.Abstractions.TestingHelpers.MockFileData(
            "[Archive]\nsResourceArchiveList=Mine.bsa\n"));
        fs.AddDirectory(@"C:\Game\Data");
        var sut = SkyrimProvider(fs);
        sut.IsIni("Mine.bsa").ShouldBeTrue();
        sut.IsIni("Skyrim - Interface.bsa").ShouldBeFalse();
    }

    [Fact]
    public void NoUserIniAndNoDefaultIni_NoArchiveIsTheGames()
    {
        var fs = new System.IO.Abstractions.TestingHelpers.MockFileSystem();
        fs.AddDirectory(@"C:\Game\Data");
        SkyrimProvider(fs).IsIni("Skyrim - Interface.bsa").ShouldBeFalse();
    }
}