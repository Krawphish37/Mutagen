using Mutagen.Bethesda.Skyrim;
using Noggog;
using Xunit;
using Xunit.Abstractions;
using Constants = Mutagen.Bethesda.Plugins.Internals.Constants;
using Mutagen.Bethesda.Plugins.Order;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Records;
using Mutagen.Bethesda.Plugins.Cache;
using Mutagen.Bethesda.Plugins.Aspects;
using Mutagen.Bethesda.Testing;
using Mutagen.Bethesda.UnitTests.Plugins.Cache.Linking.Implementations;
using Mutagen.Bethesda.Testing.AutoData;

namespace Mutagen.Bethesda.UnitTests.Api;

/// <summary>
/// Some tests that are less about testing correct functionality, and more confirming
/// that a specific API call is able to compile.
/// </summary>
public class Api
{
    private readonly ITestOutputHelper _testOutputHelper;

    public Api(ITestOutputHelper testOutputHelper)
    {
        _testOutputHelper = testOutputHelper;
    }

    /// <summary>
    /// This API test is related to #106 on github
    /// Want to confirm that typical given FormLinks can resolve even if backing mod isn't a setter mod.
    /// </summary>
    [Theory, MutagenModAutoData(GameRelease.SkyrimSE)]
    public static void TypicalLinksLocate(SkyrimMod sourceMod, Race race)
    {
        using var cleanup = ImmutableOverlayTests.ConvertModToOverlay(sourceMod, out var sourceModGetter);
        var cache = sourceModGetter.ToImmutableLinkCache();
        var otherMod = new SkyrimMod(TestConstants.PluginModKey2, SkyrimRelease.SkyrimSE);
        var npc = otherMod.Npcs.AddNew();
        npc.Race.SetTo(race);
        Assert.True(npc.Race.TryResolve(cache, out var _));
    }

    [Theory, MutagenModAutoData(GameRelease.SkyrimSE)]
    public static void FormLinkListCovariance(SkyrimMod sourceMod, Armor armor)
    {
        void Tester(IReadOnlyList<IFormLinkGetter<IKeywordGetter>> tester)
        {
        }

        armor.Keywords = new ExtendedList<IFormLinkGetter<IKeywordGetter>>();
        Tester(armor.Keywords);
    }

    /// <summary>
    /// This API test is related to #108 on github
    /// Want to ensure we can interact with FormLink lists without requiring users to create FormLinks themselves
    /// </summary>
    [Theory, MutagenModAutoData(GameRelease.SkyrimSE)]
    public static void CleanFormLinkListAPI(SkyrimMod sourceMod)
    {
        FormKey key = sourceMod.GetNextFormKey();
        Keyword keyword = sourceMod.Keywords.AddNew();
        Armor armor = sourceMod.Armors.AddNew();
        armor.Keywords = new ExtendedList<IFormLinkGetter<IKeywordGetter>>();
        var test = armor.Keywords;
        test.Add(key);
        test.Add(keyword);
    }

    [Theory, MutagenModAutoData(GameRelease.SkyrimSE)]
    public static void FormLinkSetToNull(CameraShot cameraShot)
    {
        cameraShot.ImageSpaceModifier.Clear();
        cameraShot.ImageSpaceModifier.SetTo(FormKey.Null);
    }

    [Theory, MutagenModAutoData(GameRelease.SkyrimSE)]
    public static void IKeyworded(SkyrimMod mod, Armor armor)
    {
        void TestFunction<T>()
            where T : IKeywordedGetter<IKeywordGetter>
        {
        }
        void TestFunction2<T>()
            where T : IKeywordedGetter
        {
        }
        TestFunction<IWeaponGetter>();
        TestFunction2<IWeaponGetter>();

        IKeyworded<IKeywordGetter> keyworded = armor;
        keyworded.TryResolveKeyword(TestConstants.Form2, mod.ToImmutableLinkCache(), out var keyword);
    }

    [Fact]
    public static void TypeSolidifier()
    {
        IEnumerable<IModListingGetter<ISkyrimModGetter>> listings = [];
        IEnumerable<IAmmunitionGetter> ammun = listings.Ammunition().WinningOverrides();
        IEnumerable<IPlacedGetter> placed = listings.IPlaced().WinningOverrides();
        IEnumerable<IModContext<ISkyrimMod, ISkyrimModGetter, ICell, ICellGetter>> cells = listings.Cell().WinningContextOverrides(linkCache: null!);
        IEnumerable<ISkyrimModGetter> mods = [];
        ammun = mods.Ammunition().WinningOverrides();
        placed = mods.IPlaced().WinningOverrides();
        cells = mods.Cell().WinningContextOverrides(linkCache: null!);
    }

    [Fact]
    public void DisableAPI()
    {
        // Some calls assuring the Disable() API is accessible and working.
        SkyrimMod sourceMod = new SkyrimMod(TestConstants.PluginModKey, SkyrimRelease.SkyrimSE);
        FormKey key = sourceMod.GetNextFormKey();
        PlacedObject placedObject = new PlacedObject(key, SkyrimRelease.SkyrimSE);

        // Simplistic Disable access and verification.
        PlacedObject disabledObj = placedObject;
        disabledObj.Disable();
        //_testOutputHelper.WriteLine($"{disabledPlacedObject.MajorRecordFlagsRaw}");
        Assert.True(Enums.HasFlag(disabledObj.MajorRecordFlagsRaw, Constants.InitiallyDisabled));
        MajorRecord majorRecord = placedObject;
        majorRecord.Disable();
        Assert.True(Enums.HasFlag(majorRecord.MajorRecordFlagsRaw, Constants.InitiallyDisabled));
        IMajorRecord interfaceRecord = placedObject;
        interfaceRecord.Disable();
        Assert.True(Enums.HasFlag(interfaceRecord.MajorRecordFlagsRaw, Constants.InitiallyDisabled));
        IPlaced interfacePlaced = placedObject;
        interfacePlaced.Disable();
        Assert.True(Enums.HasFlag(interfacePlaced.MajorRecordFlagsRaw, Constants.InitiallyDisabled));

        // Sanity test both API are invokable under Placed context.
        PlacedTrap placedTrap = new PlacedTrap(key, SkyrimRelease.SkyrimSE);
        placedTrap.Disable(IPlaced.DisableType.DisableWithoutZOffset);
        interfacePlaced = placedTrap;
        interfacePlaced.Disable(IPlaced.DisableType.JustInitiallyDisabled);
        IPlaced abstractPlaced = placedTrap;
        abstractPlaced.Disable();
        abstractPlaced.Disable(IPlaced.DisableType.SafeDisable);

        //Try any other object other than Placed (invoke MajorRecord.Disable() and see if it works)
        var armor = new Armor(key, SkyrimRelease.SkyrimSE);
        armor.Disable();
        Assert.True(Enums.HasFlag(armor.MajorRecordFlagsRaw, Constants.InitiallyDisabled));
    }

    /// <summary>
    /// With an enable parent the game doesn't go by an object's own flag, so Disable() changes the parent too in Skyrim, Fallout 4,
    /// Fallout 3 and New Vegas. The last two share their classes, and only the record's own FormKeys tell which it is for
    /// </summary>
    [Fact]
    public void DisableWithEnableParent()
    {
        foreach (IPlaced placed in new IPlaced[]
                 {
                     new PlacedObject(FormKey.Factory("000800:Mine.esp"), SkyrimRelease.SkyrimSE),
                     new PlacedNpc(FormKey.Factory("000800:Mine.esp"), SkyrimRelease.SkyrimSE),
                     new PlacedTrap(FormKey.Factory("000800:Mine.esp"), SkyrimRelease.SkyrimSE)
                 })
        {
            placed.Placement = new Placement { Position = new P3Float(1, 2, 3) };
            placed.EnableParent = new EnableParent { Reference = FormKey.Factory("0142AC:Skyrim.esm").ToLink<IPlacedGetter>() };
            Assert.True(placed.Disable());
            Assert.True(Enums.HasFlag(placed.MajorRecordFlagsRaw, Constants.InitiallyDisabled));
            Assert.Equal(FormKey.Factory("000014:Skyrim.esm"), placed.EnableParent.Reference.FormKey);
            Assert.Equal(EnableParent.Flag.SetEnableStateToOppositeOfParent, placed.EnableParent.Flags);
            Assert.Equal(new P3Float(1, 2, 3), placed.Placement.Position);
        }

        var fo4 = new Fallout4.PlacedObject(FormKey.Factory("000800:Mine.esp"), Fallout4.Fallout4Release.Fallout4)
        {
            EnableParent = new Fallout4.EnableParent { Reference = FormKey.Factory("1342C6:Fallout4.esm").ToLink<Fallout4.IPlacedGetter>() }
        };
        Assert.True(fo4.Disable());
        Assert.Equal(FormKey.Factory("000014:Fallout4.esm"), fo4.EnableParent.Reference.FormKey);
        Assert.Equal(Fallout4.EnableParent.Flag.SetEnableStateToOppositeOfParent, fo4.EnableParent.Flags);

        foreach (var (own, player) in new[] { ("084238:FalloutNV.esm", "000014:FalloutNV.esm"), ("000800:Zeta.esm", "000014:Fallout3.esm"), ("000800:Mine.esp", null) })
        {
            var older = new Fallout3.PlacedObject(FormKey.Factory(own), Fallout3.Fallout3Release.FalloutNV)
            {
                EnableParent = new Fallout3.EnableParent { Reference = FormKey.Factory("000801:Mine.esp").ToLink<Fallout3.IPlacedGetter>() }
            };
            Assert.True(older.Disable());
            Assert.True(Enums.HasFlag(older.MajorRecordFlagsRaw, Constants.InitiallyDisabled));
            // Without a plugin of either game the parent goes, and the flag counts
            Assert.Equal(player == null ? (FormKey?)null : FormKey.Factory(player), older.EnableParent?.Reference.FormKey);
        }
    }


    [Fact]
    public static void FormLink()
    {
        var mod = new SkyrimMod(TestConstants.LightModKey, SkyrimRelease.SkyrimLE);
        var light = mod.Lights.AddNew();
        var cache = mod.ToImmutableLinkCache();

        var link = new FormLink<ISkyrimMajorRecordGetter>(light.FormKey);
        var nullableLink = new FormLinkNullable<ISkyrimMajorRecordGetter>(light.FormKey);
        IFormLinkGetter<ISkyrimMajorRecordGetter> iLink = link;

        // Normal resolution
        link.TryResolve(cache, out var _);
        link.TryResolve<ISkyrimMajorRecordGetter>(cache, out var _);
        link.Resolve(cache);
        link.TryResolve<ILightGetter>(cache, out var _);
        link.TryResolve(cache, out ILightGetter _);
        link.Resolve<ILightGetter>(cache);

        nullableLink.TryResolve(cache, out var _);
        nullableLink.TryResolve<ISkyrimMajorRecordGetter>(cache, out var _);
        nullableLink.Resolve(cache);
        nullableLink.TryResolve<ILightGetter>(cache, out var _);
        nullableLink.TryResolve(cache, out ILightGetter _);
        nullableLink.Resolve<ILightGetter>(cache);

        iLink.TryResolve(cache, out var _);
        iLink.Resolve(cache);
        iLink.TryResolve<ISkyrimMajorRecordGetter, ILightGetter>(cache, out var _);
        iLink.TryResolve(cache, out ILightGetter _);
        iLink.Resolve<ISkyrimMajorRecordGetter, ILightGetter>(cache);

        // Context resolution
        link.TryResolveContext<ISkyrimMod, ISkyrimModGetter, ISkyrimMajorRecord, ISkyrimMajorRecordGetter>(cache, out var _);
        link.TryResolveContext<ISkyrimMod, ISkyrimModGetter, ISkyrimMajorRecord, ISkyrimMajorRecordGetter>(cache, out IModContext<ISkyrimMod, ISkyrimModGetter, ISkyrimMajorRecord, ISkyrimMajorRecordGetter> _);
        link.ResolveContext<ISkyrimMod, ISkyrimModGetter, ISkyrimMajorRecord, ISkyrimMajorRecordGetter>(cache);
        link.TryResolveContext<ISkyrimMod, ISkyrimModGetter, ISkyrimMajorRecordGetter, ILight, ILightGetter>(cache, out var _);
        link.TryResolveContext(cache, out IModContext<ISkyrimMod, ISkyrimModGetter, ILight, ILightGetter> _);
        link.ResolveContext<ISkyrimMod, ISkyrimModGetter, ISkyrimMajorRecordGetter, ILight, ILightGetter>(cache);

        nullableLink.TryResolveContext<ISkyrimMod, ISkyrimModGetter, ISkyrimMajorRecord, ISkyrimMajorRecordGetter>(cache, out var _);
        nullableLink.TryResolveContext<ISkyrimMod, ISkyrimModGetter, ISkyrimMajorRecord, ISkyrimMajorRecordGetter>(cache, out IModContext<ISkyrimMod, ISkyrimModGetter, ISkyrimMajorRecord, ISkyrimMajorRecordGetter> _);
        nullableLink.ResolveContext<ISkyrimMod, ISkyrimModGetter, ISkyrimMajorRecord, ISkyrimMajorRecordGetter>(cache);
        nullableLink.TryResolveContext<ISkyrimMod, ISkyrimModGetter, ISkyrimMajorRecordGetter, ILight, ILightGetter>(cache, out var _);
        nullableLink.TryResolveContext(cache, out IModContext<ISkyrimMod, ISkyrimModGetter, ILight, ILightGetter> _);
        nullableLink.ResolveContext<ISkyrimMod, ISkyrimModGetter, ISkyrimMajorRecordGetter, ILight, ILightGetter>(cache);

        iLink.TryResolveContext<ISkyrimMod, ISkyrimModGetter, ISkyrimMajorRecord, ISkyrimMajorRecordGetter>(cache, out var _);
        iLink.ResolveContext<ISkyrimMod, ISkyrimModGetter, ISkyrimMajorRecord, ISkyrimMajorRecordGetter>(cache);
        iLink.TryResolveContext<ISkyrimMod, ISkyrimModGetter, ISkyrimMajorRecordGetter, ILight, ILightGetter>(cache, out var _);
        iLink.TryResolveContext(cache, out IModContext<ISkyrimMod, ISkyrimModGetter, ILight, ILightGetter> _);
        iLink.ResolveContext<ISkyrimMod, ISkyrimModGetter, ISkyrimMajorRecordGetter, ILight, ILightGetter>(cache);

        // Getter interface conversion
        IPerkGetter getter = new Perk(TestConstants.Form1, SkyrimRelease.SkyrimLE);
        Perk direct = new Perk(TestConstants.Form2, SkyrimRelease.SkyrimLE);
        IPerk setter = new Perk(TestConstants.Form2, SkyrimRelease.SkyrimLE);
        IFormLink<IPerkGetter> formLink = new FormLink<IPerkGetter>();
        formLink = getter.ToLink();
        formLink = direct.ToLink();
        formLink = setter.ToLink();
        formLink.SetTo(direct);
        formLink.SetTo(getter);
        formLink.SetTo(setter);
        formLink.SetTo(formLink);

        IObjectEffectGetter objGetter = null!;
        IFormLink<IEffectRecordGetter> aLink = new FormLink<IEffectRecordGetter>();
        aLink.SetTo(objGetter);

        IFormLink<ISkyrimMajorRecordGetter> majRecordLink = new FormLink<ISkyrimMajorRecordGetter>();
        IFormLink<IKeywordGetter> keywordLink = new FormLink<IKeywordGetter>();
        majRecordLink.SetTo(keywordLink);
        majRecordLink.TryResolve<IKeywordGetter>(cache, out var keyw);
    }

    [Fact]
    public static void LoadOrderTryGetValue()
    {
        var lo = new LoadOrder<ISkyrimModGetter>();
        lo.TryGetValue(TestConstants.LightModKey, out var item);
    }

    [Fact]
    public static void GroupAccessors()
    {
        var mod = new SkyrimMod(TestConstants.LightModKey, SkyrimRelease.SkyrimSE);
        var group = new SkyrimGroup<Npc>(mod);
        if (group.TryGetValue(TestConstants.Form1, out var npc))
        {
        }
    }

    [Fact]
    public static void ImplicitsApi()
    {
        Implicits.Listings.Skyrim(SkyrimRelease.SkyrimSE).Contains(TestConstants.PluginModKey);
    }

    public static void LoadOrderOnlyEnabledAndExisting()
    {
        ILoadOrderGetter<IModListing<ISkyrimMod>>? lo = null!;
        IModListing<ISkyrimMod>[]? test = lo?.PriorityOrder.OnlyEnabledAndExisting().ToArray();
    }
}