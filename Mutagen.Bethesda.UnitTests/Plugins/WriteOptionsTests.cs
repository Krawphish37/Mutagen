using System.IO.Abstractions;
using System.IO.Abstractions.TestingHelpers;
using Shouldly;
using Mutagen.Bethesda.Oblivion;
using Mutagen.Bethesda.Oblivion.Internals;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Binary.Parameters;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Exceptions;
using Mutagen.Bethesda.Plugins.Order;
using Mutagen.Bethesda.Plugins.Records;
using Mutagen.Bethesda.Skyrim;
using Mutagen.Bethesda.Starfield;
using Mutagen.Bethesda.Testing;
using Mutagen.Bethesda.Testing.AutoData;
using Noggog;
using Noggog.Testing.Extensions;
using Xunit;

namespace Mutagen.Bethesda.UnitTests.Plugins;

public class WriteOptionsTests
{
    [Theory, MutagenModAutoData(GameRelease.Oblivion)]
    public async Task NextFormID(
        OblivionMod mod,
        IFileSystem fileSystem,
        ModPath existingModPath)
    {
        var nextId = mod.ModHeader.Stats.NextFormID;
        var npc = mod.Npcs.AddNew();
        npc.FormKey.ID.ShouldBe(nextId);
        await mod.BeginWrite
            .ToPath(existingModPath)
            .WithNoLoadOrder()
            .NoModKeySync()
            .WithFileSystem(fileSystem)
            .WriteAsync();
        using var reimport = OblivionMod.Create(OblivionRelease.Oblivion)
            .FromPath(existingModPath)
            .WithFileSystem(fileSystem)
            .Construct();
        reimport.ModHeader.Stats.NextFormID.ShouldBe(nextId + 1);
    }

    private static ISkyrimMod WriteAndRead(
        SkyrimMod mod,
        IFileSystem fileSystem,
        ModPath path)
    {
        mod.BeginWrite
            .ToPath(path)
            .WithNoLoadOrder()
            .NoModKeySync()
            .WithFileSystem(fileSystem)
            .Write();
        return SkyrimMod.Create(SkyrimRelease.SkyrimSE)
            .FromPath(path)
            .WithFileSystem(fileSystem)
            .Mutable()
            .Construct();
    }

    [Theory, MutagenModAutoData(GameRelease.SkyrimSE)]
    public void NextFormIDIsNotLowered(
        IFileSystem fileSystem,
        ModPath existingModPath)
    {
        var mod = new SkyrimMod(existingModPath.ModKey, SkyrimRelease.SkyrimSE);
        mod.Npcs.AddNew();
        mod.Npcs.Remove(mod.Npcs.AddNew().FormKey);
        WriteAndRead(mod, fileSystem, existingModPath)
            .ModHeader.Stats.NextFormID.ShouldEqual(0x802);
    }

    [Theory, MutagenModAutoData(GameRelease.SkyrimSE)]
    public void NextFormIDWithoutOwnRecords(
        IFileSystem fileSystem,
        ModPath existingModPath,
        ModKey master)
    {
        var mod = new SkyrimMod(existingModPath.ModKey, SkyrimRelease.SkyrimSE);
        mod.Npcs.AddNew(new FormKey(master, 0x800));
        mod.ModHeader.Stats.NextFormID = 0;
        WriteAndRead(mod, fileSystem, existingModPath)
            .ModHeader.Stats.NextFormID.ShouldEqual(0x800);
    }

    /// <summary>
    /// A FormID below 0x800 with index 0 is one of the game's own forms, so the game's own master has to be the first one
    /// when another plugin's are used
    /// </summary>
    [Theory, MutagenModAutoData(GameRelease.SkyrimSE)]
    public void GameMasterFirstForLowerRangeOfOtherMaster(
        IFileSystem fileSystem,
        ModPath existingModPath,
        ModKey master)
    {
        var mod = new SkyrimMod(existingModPath.ModKey, SkyrimRelease.SkyrimSE);
        mod.Npcs.AddNew(new FormKey(master, 0x12));
        var reimport = WriteAndRead(mod, fileSystem, existingModPath);
        reimport.ModHeader.MasterReferences.Select(x => x.Master)
            .ShouldEqualEnumerable(Mutagen.Bethesda.Skyrim.Constants.Skyrim, master);
        reimport.Npcs.Single().FormKey.ShouldBe(new FormKey(master, 0x12));
    }

    /// <summary>
    /// Fallout 3 and New Vegas load a plugin's archives only when it has a master, so the game's own stays when nothing is used.
    /// </summary>
    [Theory]
    [InlineData(GameRelease.Fallout3, "Fallout3.esm", "Fallout3.esm")]
    [InlineData(GameRelease.FalloutNV, "FalloutNV.esm", "FalloutNV.esm")]
    [InlineData(GameRelease.FalloutNV, "DeadMoney.esm", null)]
    [InlineData(GameRelease.FalloutNV, null, null)]
    [InlineData(GameRelease.Fallout4, "Fallout4.esm", null)]
    [InlineData(GameRelease.SkyrimSE, "Skyrim.esm", null)]
    public void ListedGameMasterThatNothingUses(GameRelease release, string? listed, string? kept)
    {
        var mod = ModFactory.Activator(TestConstants.PluginModKey, release);
        if (listed != null) mod.MasterReferences.Add(new MasterReference { Master = ModKey.FromFileName(listed) });
        var fileSystem = new MockFileSystem();
        fileSystem.Directory.CreateDirectory("C:/Folder");
        var path = new ModPath(Path.Combine("C:/Folder", mod.ModKey.FileName));
        mod.WriteToBinary(path, BinaryWriteParameters.Default with { FileSystem = fileSystem });
        using var reimport = ModFactory.ImportGetter(path, release, new BinaryReadParameters { FileSystem = fileSystem });
        reimport.MasterReferences.Select(x => x.Master.FileName.String)
            .ShouldEqualEnumerable(kept == null ? [] : [kept]);
    }

    /// <summary>
    /// The caller's own say about the masters holds for the one that would be kept too
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ListedGameMasterThatTheCallerTakesOut(bool explicitList)
    {
        var gameMaster = ModKey.FromFileName("FalloutNV.esm");
        var mod = ModFactory.Activator(TestConstants.PluginModKey, GameRelease.FalloutNV);
        mod.MasterReferences.Add(new MasterReference { Master = gameMaster });
        var fileSystem = new MockFileSystem();
        fileSystem.Directory.CreateDirectory("C:/Folder");
        var path = new ModPath(Path.Combine("C:/Folder", mod.ModKey.FileName));
        mod.WriteToBinary(path, BinaryWriteParameters.Default with
        {
            FileSystem = fileSystem,
            MastersContentCustomOverride = masters => explicitList ? [] : masters.Where(m => m != gameMaster).ToArray()
        });
        using var reimport = ModFactory.ImportGetter(path, GameRelease.FalloutNV, new BinaryReadParameters { FileSystem = fileSystem });
        reimport.MasterReferences.ShouldBeEmpty();
    }

    /// <summary>
    /// The master that is kept has no masters itself, so its file isn't needed to find them all
    /// </summary>
    [Fact]
    public void ListedGameMasterThatNothingUses_NeedsNoFile()
    {
        var gameMaster = ModKey.FromFileName("FalloutNV.esm");
        var mod = new Mutagen.Bethesda.Fallout3.Fallout3Mod(TestConstants.PluginModKey, Mutagen.Bethesda.Fallout3.Fallout3Release.FalloutNV);
        mod.ModHeader.MasterReferences.Add(new MasterReference { Master = gameMaster });
        var fileSystem = new MockFileSystem();
        fileSystem.Directory.CreateDirectory("C:/Folder");
        var path = new ModPath(Path.Combine("C:/Folder", mod.ModKey.FileName));
        mod.BeginWrite
            .ToPath(path)
            .WithLoadOrder(gameMaster)
            .WithDataFolder("C:/Folder")
            .WithFileSystem(fileSystem)
            .WithAllParentMasters()
            .Write();
        using var reimport = ModFactory.ImportGetter(path, GameRelease.FalloutNV, new BinaryReadParameters { FileSystem = fileSystem });
        reimport.MasterReferences.Select(x => x.Master).ShouldEqualEnumerable(gameMaster);
    }

    /// <summary>
    /// An extra master doesn't stand for the mod's own FormIDs below 0x800, unless it is the game's own
    /// </summary>
    [Theory, MutagenModAutoData(GameRelease.SkyrimSE)]
    public void LowerRangeWithExtraMaster(
        IFileSystem fileSystem,
        ModPath existingModPath,
        ModKey extra)
    {
        var gameMaster = Mutagen.Bethesda.Skyrim.Constants.Skyrim;
        var mod = new SkyrimMod(existingModPath.ModKey, SkyrimRelease.SkyrimSE);
        mod.Npcs.AddNew(new FormKey(mod.ModKey, 0x12));
        var writer = mod.BeginWrite
            .ToPath(existingModPath)
            .WithNoLoadOrder()
            .NoModKeySync()
            .WithFileSystem(fileSystem);
        Assert.Throws<LowerFormKeyRangeDisallowedException>(() => writer.WithExtraIncludedMasters(extra).Write());

        writer.WithExtraIncludedMasters(gameMaster).Write();
        SkyrimMod.Create(SkyrimRelease.SkyrimSE)
            .FromPath(existingModPath)
            .WithFileSystem(fileSystem)
            .Construct()
            .MasterReferences.Select(x => x.Master)
            .ShouldEqualEnumerable(gameMaster);
    }

    [Theory, MutagenModAutoData(GameRelease.Oblivion)]
    public async Task DifferentModKeyExport(
        OblivionMod mod,
        Mutagen.Bethesda.Oblivion.Npc npc,
        Mutagen.Bethesda.Oblivion.Race race,
        IFileSystem fileSystem,
        ModPath existingModPath)
    {
        var weap = mod.Weapons.AddNew(FormKey.Factory("123456:Skyrim.esm"));
        mod.ModKey.ShouldNotBe(existingModPath.ModKey);
        npc.Race.SetTo(race);
        await mod.BeginWrite
            .ToPath(existingModPath)
            .WithNoLoadOrder()
            .WithModKeySync(ModKeyOption.CorrectToPath)
            .WithFileSystem(fileSystem)
            .WriteAsync();

        // Check FormKeys
        using var reimport = OblivionMod.Create(OblivionRelease.Oblivion)
            .FromPath(existingModPath)
            .WithFileSystem(fileSystem)
            .Construct();
        var reimportWeapon = reimport.Weapons.First();
        reimportWeapon.FormKey.ShouldBe(weap.FormKey);
        var reimportNpc = reimport.Npcs.First();
        reimportNpc.FormKey.ModKey.ShouldBe(existingModPath.ModKey);
        reimportNpc.FormKey.ID.ShouldBe(npc.FormKey.ID);
        var reimportRace = reimport.Races.First();
        reimportRace.FormKey.ModKey.ShouldBe(existingModPath.ModKey);
        reimportRace.FormKey.ID.ShouldBe(race.FormKey.ID);
        reimportNpc.Race.FormKey.ShouldBe(reimportRace.FormKey);

        // Check OnDisk FormIDs
        using var stream =
            new MutagenBinaryReadStream(existingModPath, mod.GameRelease, masterFlagLookup: null, fileSystem: fileSystem);
        stream.ReadModHeaderFrame();
        while (stream.TryReadGroup(out var group))
        {
            if (group.ContainedRecordType == RecordTypes.NPC_)
            {
                var recs = group.EnumerateMajorRecords().ToArray();
                recs.Length.ShouldBe(1);
                recs[0].FormID.FullId.ShouldBe(reimportNpc.FormKey.ID);
                recs[0].FormID.FullMasterIndex.ShouldEqual(1);
            }
            else if (group.ContainedRecordType == RecordTypes.WEAP)
            {
                var recs = group.EnumerateMajorRecords().ToArray();
                recs.Length.ShouldBe(1);
                recs[0].FormID.FullId.ShouldBe(reimportWeapon.FormKey.ID);
                recs[0].FormID.FullMasterIndex.ShouldEqual(0);
            }
            else if (group.ContainedRecordType == RecordTypes.RACE)
            {
                var recs = group.EnumerateMajorRecords().ToArray();
                recs.Length.ShouldBe(1);
                recs[0].FormID.FullId.ShouldBe(reimportRace.FormKey.ID);
                recs[0].FormID.FullMasterIndex.ShouldEqual(1);
            }
            else
            {
                throw new NotImplementedException();
            }
        }
    }

    [Theory, MutagenModAutoData(GameRelease.SkyrimSE)]
    public async Task DisallowedLowerRangeFormIDThrows(
        IFileSystem fileSystem,
        ModPath existingModPath)
    {
        SkyrimMod mod = new SkyrimMod(TestConstants.PluginModKey, SkyrimRelease.SkyrimSE,
            forceUseLowerFormIDRanges: true);
        var npc = mod.Npcs.AddNew();
        npc.FormKey.ID.ShouldEqual(0);
        await Assert.ThrowsAsync<LowerFormKeyRangeDisallowedException>(async () =>
        {
            await mod.BeginWrite
                .ToPath(existingModPath)
                .WithNoLoadOrder()
                .NoModKeySync()
                .ThrowIfLowerRangeDisallowed()
                .WithFileSystem(fileSystem)
                .WriteAsync();
        });
    }

    /// <summary>
    /// A game's own main master may hold IDs below 0x800 without a master, as Skyrim.esm does, but not ID 0: FormID 00000000
    /// is no record, so the record would be gone when the plugin is read. Official refuses it (M104).
    /// </summary>
    [Theory]
    [InlineData(0u, true)]
    [InlineData(1u, false)]
    [InlineData(0x7FFu, false)]
    public void BaseMasterMayHoldTheLowerRangeButNotZero(uint id, bool refused)
    {
        var fileSystem = new MockFileSystem();
        var dir = new DirectoryPath(Path.Combine(Path.GetTempPath(), "BaseMasterZero"));
        fileSystem.Directory.CreateDirectory(dir);
        var mod = new SkyrimMod(Mutagen.Bethesda.Skyrim.Constants.Skyrim, SkyrimRelease.SkyrimSE);
        mod.Npcs.Add(new Mutagen.Bethesda.Skyrim.Npc(new FormKey(mod.ModKey, id), SkyrimRelease.SkyrimSE));
        var path = Path.Combine(dir, mod.ModKey.FileName);
        void Write() => mod.WriteToBinary(path, new BinaryWriteParameters { FileSystem = fileSystem });

        if (refused)
        {
            Assert.Throws<LowerFormKeyRangeDisallowedException>(Write);
            return;
        }
        Write();
        using var reimport = SkyrimMod.CreateFromBinaryOverlay(path, SkyrimRelease.SkyrimSE, new BinaryReadParameters { FileSystem = fileSystem });
        reimport.Npcs.Single().FormKey.ID.ShouldBe(id);
    }

    [Theory, MutagenModAutoData(GameRelease.SkyrimSE)]
    public async Task DisallowedLowerRangeFormIDPlaceholderModKey(
        IFileSystem fileSystem,
        ModPath existingModPath,
        ModKey modKey)
    {
        SkyrimMod mod = new SkyrimMod(TestConstants.PluginModKey, SkyrimRelease.SkyrimSE,
            forceUseLowerFormIDRanges: true);
        var npc = mod.Npcs.AddNew();
        npc.FormKey.ID.ShouldEqual(0);
        await mod.BeginWrite
            .ToPath(existingModPath)
            .WithNoLoadOrder()
            .NoModKeySync()
            .WithPlaceholderMasterIfLowerRangeDisallowed(modKey)
            .WithFileSystem(fileSystem)
            .WriteAsync();
        using var reimport = SkyrimMod.Create(SkyrimRelease.SkyrimSE)
            .FromPath(existingModPath)
            .WithFileSystem(fileSystem)
            .Construct();
        reimport.MasterReferences.Select(x => x.Master).ShouldEqualEnumerable(modKey);
    }

    [Theory, MutagenModAutoData(GameRelease.SkyrimSE)]
    public async Task DisallowedLowerRangeFormIDPlaceholderLoadOrderEmptyThrows(
        IFileSystem fileSystem,
        ModPath existingModPath)
    {
        SkyrimMod mod = new SkyrimMod(TestConstants.PluginModKey, SkyrimRelease.SkyrimSE,
            forceUseLowerFormIDRanges: true);
        var npc = mod.Npcs.AddNew();
        npc.FormKey.ID.ShouldEqual(0);

        var lo = new LoadOrder<ModListing>();

        await Assert.ThrowsAsync<LowerFormKeyRangeDisallowedException>(async () =>
        {
            await mod.BeginWrite
                .ToPath(existingModPath)
                .WithNoLoadOrder()
                .NoModKeySync()
                .WithPlaceholderMasterIfLowerRangeDisallowed(lo)
                .WithFileSystem(fileSystem)
                .WriteAsync();
        });
    }

    [Theory, MutagenModAutoData(GameRelease.SkyrimSE)]
    public async Task DisallowedLowerRangeFormIDPlaceholderLoadOrder(
        IFileSystem fileSystem,
        ModPath existingModPath,
        ModKey modKey)
    {
        SkyrimMod mod = new SkyrimMod(TestConstants.PluginModKey, SkyrimRelease.SkyrimSE,
            forceUseLowerFormIDRanges: true);
        var npc = mod.Npcs.AddNew();
        npc.FormKey.ID.ShouldEqual(0);

        var lo = new LoadOrder<ModListing>()
        {
            new ModListing()
            {
                ModKey = modKey
            }
        };

        await mod.BeginWrite
            .ToPath(existingModPath)
            .WithNoLoadOrder()
            .NoModKeySync()
            .WithPlaceholderMasterIfLowerRangeDisallowed(lo)
            .WithFileSystem(fileSystem)
            .WriteAsync();
        using var reimport = SkyrimMod.Create(SkyrimRelease.SkyrimSE)
            .FromPath(existingModPath)
            .WithFileSystem(fileSystem)
            .Construct();
        reimport.MasterReferences.Select(x => x.Master).ShouldEqualEnumerable(modKey);
    }

    [Theory, MutagenModAutoData(GameRelease.SkyrimSE)]
    public async Task ForcedLowerRangeDoesNotAddPlaceholderEvenWhenAvailable(
        IFileSystem fileSystem,
        ModPath existingModPath,
        ModKey someMaster,
        ModKey placeholderModKey)
    {
        SkyrimMod mod = new SkyrimMod(TestConstants.PluginModKey, SkyrimRelease.SkyrimSE,
            forceUseLowerFormIDRanges: true);
        var formList = mod.FormLists.AddNew();
        formList.Items.Add(FormKey.Factory($"000800:{someMaster}"));

        await mod.BeginWrite
            .ToPath(existingModPath)
            .WithNoLoadOrder()
            .NoModKeySync()
            .WithForcedLowerFormIdRangeUsage(true)
            .WithPlaceholderMasterIfLowerRangeDisallowed(placeholderModKey)
            .WithFileSystem(fileSystem)
            .WriteAsync();

        using var reimport = SkyrimMod.Create(SkyrimRelease.SkyrimSE)
            .FromPath(existingModPath)
            .WithFileSystem(fileSystem)
            .Construct();

        reimport.MasterReferences
            .Select(x => x.Master)
            .ShouldEqualEnumerable(someMaster);
    }

    [Theory, MutagenAutoData]
    public async Task LightMasterFormIDCompactionThrows(
        IFileSystem fileSystem,
        ModPath existingModPath)
    {
        StarfieldMod mod = new StarfieldMod(TestConstants.PluginModKey, StarfieldRelease.Starfield,
            forceUseLowerFormIDRanges: true);
        mod.IsSmallMaster = true;
        mod.Npcs.AddNew(new FormKey(mod.ModKey, 0x1FFF));

        await Assert.ThrowsAsync<FormIDCompactionOutOfBoundsException>(async () =>
        {
            await mod.BeginWrite
                .ToPath(existingModPath)
                .WithNoLoadOrder()
                .NoModKeySync()
                .WithFormIDCompactnessCheck(FormIDCompactionOption.Iterate)
                .WithFileSystem(fileSystem)
                .WriteAsync();
        });
    }

    [Theory, MutagenAutoData]
    public async Task LightMasterFormIDCompactionNoCheck(
        IFileSystem fileSystem,
        ModPath existingModPath)
    {
        StarfieldMod mod = new StarfieldMod(TestConstants.PluginModKey, StarfieldRelease.Starfield,
            forceUseLowerFormIDRanges: true);
        mod.IsSmallMaster = true;
        mod.Npcs.AddNew(new FormKey(mod.ModKey, 0x1FFF));
        await mod.BeginWrite
            .ToPath(existingModPath)
            .WithNoLoadOrder()
            .NoModKeySync()
            .NoFormIDCompactnessCheck()
            .WithFileSystem(fileSystem)
            .WriteAsync();
    }

    [Theory, MutagenAutoData]
    public async Task MediumMasterFormIDCompactionThrows(
        IFileSystem fileSystem,
        ModPath existingModPath)
    {
        StarfieldMod mod = new StarfieldMod(TestConstants.PluginModKey, StarfieldRelease.Starfield,
            forceUseLowerFormIDRanges: true);
        mod.IsSmallMaster = true;
        mod.Npcs.AddNew(new FormKey(mod.ModKey, 0x1FFFF));

        await Assert.ThrowsAsync<FormIDCompactionOutOfBoundsException>(async () =>
        {
            await mod.BeginWrite
                .ToPath(existingModPath)
                .WithNoLoadOrder()
                .NoModKeySync()
                .WithFormIDCompactnessCheck(FormIDCompactionOption.Iterate)
                .WithFileSystem(fileSystem)
                .WriteAsync();
        });
    }

    [Theory, MutagenAutoData]
    public async Task MediumMasterFormIDCompactionNoCheck(
        IFileSystem fileSystem,
        ModPath existingModPath)
    {
        StarfieldMod mod = new StarfieldMod(TestConstants.PluginModKey, StarfieldRelease.Starfield,
            forceUseLowerFormIDRanges: true);
        mod.IsSmallMaster = true;
        mod.Npcs.AddNew(new FormKey(mod.ModKey, 0x1FFFF));
        await mod.BeginWrite
            .ToPath(existingModPath)
            .WithNoLoadOrder()
            .NoModKeySync()
            .NoFormIDCompactnessCheck()
            .WithFileSystem(fileSystem)
            .WriteAsync();
    }

    [Theory, MutagenAutoData]
    public async Task MediumMasterFormIDCompactionCheck(
        IFileSystem fileSystem,
        ModPath existingModPath)
    {
        StarfieldMod mod = new StarfieldMod(TestConstants.PluginModKey, StarfieldRelease.Starfield,
            forceUseLowerFormIDRanges: true);
        mod.IsMediumMaster = true;
        mod.Npcs.AddNew(new FormKey(mod.ModKey, 0x1FFF));
        await mod.BeginWrite
            .ToPath(existingModPath)
            .WithNoLoadOrder()
            .NoModKeySync()
            .WithFormIDCompactnessCheck(FormIDCompactionOption.Iterate)
            .WithFileSystem(fileSystem)
            .WriteAsync();
    }
    
    /// <summary>Without own records the header's number stays, unless its header version doesn't allow it (1.7: none below 0x800)</summary>
    [Theory]
    [InlineData(1.71f, 0x12u, 0x12u)]
    [InlineData(1.7f, 0x12u, 0x800u)]
    [InlineData(1.7f, 0x812u, 0x812u)]
    public void HeldNextFormIDWithoutOwnRecords(float headerVersion, uint held, uint expected)
    {
        var fileSystem = new MockFileSystem();
        var dir = new DirectoryPath(Path.Combine(Path.GetTempPath(), "HeldNextFormID"));
        fileSystem.Directory.CreateDirectory(dir);
        var mod = new SkyrimMod(TestConstants.PluginModKey, SkyrimRelease.SkyrimSE, headerVersion: headerVersion);
        mod.ModHeader.Stats.NextFormID = held;
        var path = Path.Combine(dir, mod.ModKey.FileName);
        mod.WriteToBinary(path, new BinaryWriteParameters { FileSystem = fileSystem });
        using var reimport = SkyrimMod.CreateFromBinaryOverlay(path, SkyrimRelease.SkyrimSE, new BinaryReadParameters { FileSystem = fileSystem });
        reimport.ModHeader.Stats.NextFormID.ShouldBe(expected);
    }

    [Theory, MutagenModAutoData(GameRelease.Oblivion)]
    public async Task NoSyncOverridesRespected(
        OblivionMod mod,
        FormKey fk,
        FormKey fk2,
        FormKey fk3,
        IFileSystem fileSystem,
        DirectoryPath existingDir)
    {
        mod.Npcs.AddNew();
        mod.Npcs.AddNew(fk);
        mod.Npcs.AddNew(fk2);
        mod.Npcs.AddNew(fk3);
        await mod.BeginWrite
            .ToPath(Path.Combine(existingDir, mod.ModKey.FileName))
            .WithLoadOrderFromHeaderMasters()
            .WithNoDataFolder()
            .WithMastersListOrdering(MastersListOrderingOption.NoCheck)
            .WithFileSystem(fileSystem)
            .WriteAsync();
    }

}