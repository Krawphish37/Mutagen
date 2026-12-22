using System.IO.Abstractions;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Starfield;
using Mutagen.Bethesda.Testing.AutoData;
using Shouldly;
using Xunit;

namespace Mutagen.Bethesda.UnitTests.Plugins.Records.Starfield;

public class PerkFunctionParametersTests
{
    private static IStarfieldModDisposableGetter WriteAndReread(
        IFileSystem fileSystem,
        ModPath modPath,
        StarfieldMod mod)
    {
        mod.BeginWrite
            .ToPath(modPath)
            .WithNoLoadOrder()
            .NoModKeySync()
            .WithFileSystem(fileSystem)
            .Write();
        return StarfieldMod.Create(mod.StarfieldRelease)
            .FromPath(modPath)
            .WithNoLoadOrder()
            .WithFileSystem(fileSystem)
            .Construct();
    }

    [Theory, MutagenModAutoData(GameRelease.Starfield)]
    public void ActivateChoiceWithoutFlags_RereadsWithoutFlags(
        IFileSystem fileSystem,
        ModPath modPath,
        StarfieldMod mod,
        Perk perk)
    {
        perk.Ranks.Add(new PerkRank
        {
            Effects =
            {
                new PerkEntryPointAddActivateChoice
                {
                    Flags = null,
                },
            },
        });

        using var reread = WriteAndReread(fileSystem, modPath, mod);

        reread.Perks.ShouldHaveSingleItem().Ranks.ShouldHaveSingleItem().Effects.ShouldHaveSingleItem()
            .ShouldBeAssignableTo<IPerkEntryPointAddActivateChoiceGetter>().ShouldNotBeNull()
            .Flags.ShouldBeNull();
    }

    [Theory, MutagenModAutoData(GameRelease.Starfield)]
    public void ActivateChoiceWithFlags_RereadsThem(
        IFileSystem fileSystem,
        ModPath modPath,
        StarfieldMod mod,
        Perk perk,
        string buttonLabel,
        APerkEffect.Flag flags)
    {
        perk.Ranks.Add(new PerkRank
        {
            Effects =
            {
                new PerkEntryPointAddActivateChoice
                {
                    ButtonLabel = buttonLabel,
                    Flags = flags,
                },
            },
        });

        using var reread = WriteAndReread(fileSystem, modPath, mod);

        var choice = reread.Perks.ShouldHaveSingleItem().Ranks.ShouldHaveSingleItem().Effects.ShouldHaveSingleItem()
            .ShouldBeAssignableTo<IPerkEntryPointAddActivateChoiceGetter>().ShouldNotBeNull();
        choice.ButtonLabel.ShouldNotBeNull().String.ShouldBe(buttonLabel);
        choice.Flags.ShouldBe(flags);
    }

    // EPFB, EPF2 and EPF3 sit with an entry point's function data (EPFT): the entry ID on every entry point, the button
    // label and flags on Add Activate Choice only, as the files hold them (ffb8b3b6).
    [Theory, MutagenModAutoData(GameRelease.Starfield)]
    public void EntryPointWithFunctionData_RereadsItsEntryId(
        IFileSystem fileSystem,
        ModPath modPath,
        StarfieldMod mod,
        Perk perk,
        ushort perkEntryId)
    {
        perk.Ranks.Add(new PerkRank
        {
            Effects =
            {
                new PerkEntryPointAddRangeToValue
                {
                    PerkEntryID = perkEntryId,
                    From = 1,
                    To = 2,
                },
            },
        });

        using var reread = WriteAndReread(fileSystem, modPath, mod);

        reread.Perks.ShouldHaveSingleItem().Ranks.ShouldHaveSingleItem().Effects.ShouldHaveSingleItem()
            .ShouldBeAssignableTo<IPerkEntryPointAddRangeToValueGetter>().ShouldNotBeNull()
            .PerkEntryID.ShouldBe(perkEntryId);
    }

    // An entry point with no function data keeps a PerkEntryID that is set: an EPFT of None is written before its EPFB, as
    // every EPFB in the files follows an EPFT (M6)
    [Theory, MutagenModAutoData(GameRelease.Starfield)]
    public void EntryPointWithoutFunctionData_KeepsEntryId(
        IFileSystem fileSystem,
        ModPath modPath,
        StarfieldMod mod,
        Perk perk,
        ushort perkEntryId)
    {
        perk.Ranks.Add(new PerkRank
        {
            Effects =
            {
                new PerkEntryPointAbsoluteValue
                {
                    PerkEntryID = perkEntryId,
                },
            },
        });

        using var reread = WriteAndReread(fileSystem, modPath, mod);

        reread.Perks.ShouldHaveSingleItem().Ranks.ShouldHaveSingleItem().Effects.ShouldHaveSingleItem()
            .ShouldBeAssignableTo<IPerkEntryPointAbsoluteValueGetter>().ShouldNotBeNull()
            .PerkEntryID.ShouldBe(perkEntryId);
    }

    // The members are where the game keeps them: not on every effect
    [Fact]
    public void FunctionDataMembers_AreOnTheirOwnClasses()
    {
        typeof(IAPerkEffectGetter).GetProperty("PerkEntryID").ShouldBeNull();
        typeof(IAPerkEffectGetter).GetProperty("ButtonLabel").ShouldBeNull();
        typeof(IAPerkEffectGetter).GetProperty("Flags").ShouldBeNull();
        typeof(IAPerkEntryPointEffectGetter).GetProperty("PerkEntryID").ShouldNotBeNull();
        typeof(IAPerkEntryPointEffectGetter).GetProperty("ButtonLabel").ShouldBeNull();
        typeof(IPerkEntryPointAddActivateChoiceGetter).GetProperty("ButtonLabel").ShouldNotBeNull();
        typeof(IPerkEntryPointAddActivateChoiceGetter).GetProperty("Flags").ShouldNotBeNull();
    }
}
