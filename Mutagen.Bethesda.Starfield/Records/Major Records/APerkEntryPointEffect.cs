using Loqui.Internal;
using Mutagen.Bethesda.Plugins.Binary.Overlay;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;

namespace Mutagen.Bethesda.Starfield;

/// <summary>
/// An abstract class representing a Perk entry point effect.
/// Implemented by: [PerkEntryPointModifyValue, PerkEntryPointAddRangeToValue, PerkEntryPointModifyActorValue, PerkEntryPointAbsoluteValue
/// PerkEntryPointAddLeveledItem, PerkEntryPointAddActivateChoice, PerkEntryPointSelectSpell, PerkEntryPointSelectText, PerkEntryPointSetText]
/// </summary>
partial class APerkEntryPointEffect
{
    private byte? _perkConditionTabCount;

    /// <summary>
    /// The number of condition tabs of the effect's <see cref="EntryPoint"/>, not of its conditions. Fallout 4 never applies an effect with another one.
    /// Until it is set it is the number that the installed plugins have for the entry point, whichever that is, and 0 for one that none of
    /// them uses. A number that is set, by a program or from a file, stays as it is, a 0 too. A copy of an effect whose number isn't set
    /// has none set either.
    /// </summary>
    public byte PerkConditionTabCount
    {
        get => _perkConditionTabCount ?? TabCountOf(EntryPoint);
        set => _perkConditionTabCount = value;
    }

    internal bool IsPerkConditionTabCountSet => _perkConditionTabCount != null;

    internal void UnsetPerkConditionTabCount() => _perkConditionTabCount = null;

    /// <summary>
    /// The number of condition tabs of an entry point, as the perks of 56 plugins have it: one number for each of 145, in 4,054 of 4,062 effects
    /// (27BAFD in StarWarsGenesisOverridePatch.esm has 0).
    /// 0 for an entry point that none of them uses
    /// </summary>
    internal static byte TabCountOf(EntryType entryPoint) => entryPoint switch
    {
        (EntryType)251 or EntryType.AllowJetpack or EntryType.AllowScanTrackedItems or EntryType.ApplyCombatHitSpellAttacker
            or EntryType.ApplySneakingSpell or EntryType.ApplyStartCombatSlideSpell or EntryType.ApplyStartMantleSpell
            or EntryType.EnableJetpackHover or EntryType.EnablePlayerShipTargetingMode or EntryType.EnablePlayerShipThrusterMode
            or EntryType.EnableScannerZoom or EntryType.EnableScanningTargetedShipsCargoValue
            or EntryType.EnableScanningTargetedShipsCrewCount or EntryType.EnableScanningTargetedShipsDamageRating
            or EntryType.EnableScanningTargetedShipsHealthValues or EntryType.EnableScanningTargetedShipsInventory
            or EntryType.EnableScanningTargetedShipsPowerAllocation or EntryType.EnableScanningTargetedShipsWeaponStats
            or EntryType.EnableStealthMeter or EntryType.IgnoreRunningDuringDetection or EntryType.ModActorScopeStability
            or EntryType.ModFallingDamage or EntryType.ModIncomingExplosionDamage or EntryType.ModJetpackFuelDrainMult
            or EntryType.ModOxygenDrainRateforRunningwhileEncumbered or EntryType.ModOxygenUse
            or EntryType.ModPersuasion_Skill_Player_Success_Chance or EntryType.ModPlanetScanMaxDistance
            or EntryType.ModPlayerExplosionScale or EntryType.ModPlayerGravity or EntryType.ModPlayerZeroGWeaponRecoilScale
            or EntryType.ModPlayer_Bounty or EntryType.ModRecoveredHealth or EntryType.ModResearchCost
            or EntryType.ModResearchCritChance or EntryType.ModScopeHoldBreathOxygenDrainMult
            or EntryType.ModShipGravJumpCalculationTime or EntryType.ModShipGravJumpDistance or EntryType.ModShipGravJumpFuelCost
            or EntryType.ModShipSystemDamageMitigation or EntryType.ModShipSystemFullRepairChance or EntryType.ModShipSystemRepairRate
            or EntryType.ModShipTurnSpeedBoostMode or EntryType.ModShipTurnSpeedRegularMode or EntryType.ModShipTurnSpeedThrusterMode
            or EntryType.ModShipTurnSweetSpot or EntryType.ModShipWeaponAccuracy or EntryType.ModSneakDoorSoundLevel
            or EntryType.ModSprintOxygenDrainRate or EntryType.ModWorkshopBuildCost or EntryType.ModifyPilotedSpaceship
            or EntryType.ModifyShipBoostFuel or EntryType.ModifyShipBoostRechargeRate or EntryType.SetHighestPilotableClassRating
            or EntryType.SetMaxCarryWeight or EntryType.SetPlayerGateHacking or EntryType.ShipBoostDisengagesEnemies
            or EntryType.ShowGrenadeTrajectory => 1,
        EntryType.Activate or EntryType.AddHarvestedItems or EntryType.AddLeveledListOnDeath or EntryType.AllowPickpocket
            or EntryType.ApplyAimDownSightSpell or EntryType.ApplyJetpackSpell or EntryType.ApplySpellonShipBoost
            or EntryType.ApplySpellonSpaceshipTargetLockAcquired or EntryType.ModActivityMaxRepetitions or EntryType.ModAddictionChance
            or EntryType.ModAffinityGain or EntryType.ModArmorRating or EntryType.ModArmorWeight or EntryType.ModBashCriticalChance
            or EntryType.ModBashingDamage or EntryType.ModBleedoutChance or EntryType.ModBleedoutHealthPercent
            or EntryType.ModBleedoutRecoverChance or EntryType.ModBribeAmount or EntryType.ModBuyPrices
            or EntryType.ModCommandedActorLimit or EntryType.ModConeoffireMult or EntryType.ModCraftingCost
            or EntryType.ModCraftingFreebieChance or EntryType.ModCraftingModFreebieChance or EntryType.ModCraftingReturnQuantity
            or EntryType.ModCriticalChanceonTargetLockedSpaceship or EntryType.ModDetectionLight or EntryType.ModDetectionMovement
            or EntryType.ModDetectionSneakSkill or EntryType.ModFinalPlayerGroundCombatDamage
            or EntryType.ModFinalPlayerShipCombatDamage or EntryType.ModGunRangeMult or EntryType.ModIncomingStagger
            or EntryType.ModItemWeight or EntryType.ModKillExperience or EntryType.ModMagazineDrawSpeed or EntryType.ModMagazineSize
            or EntryType.ModMineExplodeChance or EntryType.ModPlayerExplosionDamage or EntryType.ModPlayerMagicSlowdown
            or EntryType.ModPowerAttackOxygen or EntryType.ModPowerGenerated or EntryType.ModSellPrices or EntryType.ModShipCargoMax
            or EntryType.ModShipWeaponRechargeRate or EntryType.ModSpellArea or EntryType.ModSpellCost
            or EntryType.ModWeaponReloadSpeed or EntryType.ModWeaponShotCount or EntryType.ModWeaponWeight
            or EntryType.ModWorkshopProductionTimer or EntryType.ModifyWeaponFireRate or EntryType.Modingredientsharvested
            or EntryType.OverrideWeaponProjectile or EntryType.SetActivateLabel or EntryType.SetFilterActivation
            or EntryType.SetSweepAttack or EntryType.SetUndetectable => 2,
        EntryType.ApplyCombatHitSpell or EntryType.ApplyCombatHitSpellSelf or EntryType.CanPickpocketEquippedItem
            or EntryType.ModArmorResistance or EntryType.ModDamageResistance or EntryType.ModExp or EntryType.ModIncomingLimbDamage
            or EntryType.ModIncomingSpellDuration or EntryType.ModIncomingSpellMagnitude or EntryType.ModIncomingWeaponDamage
            or EntryType.ModMyCriticalHitChance or EntryType.ModMyCriticalHitDamageMult or EntryType.ModPickpocketChance
            or EntryType.ModRicochetChance or EntryType.ModRicochetChanceSpaceship or EntryType.ModShipTargetingFireAPCost
            or EntryType.ModSneakAttackMult or EntryType.ModSocialSkillChanceBase or EntryType.ModSocialSkillChanceMaxLevelDelta
            or EntryType.ModSpellDuration or EntryType.ModSpellMagnitude or EntryType.ModTargetDamageResistance
            or EntryType.ModWeaponAttackDamage or EntryType.SetCanExplodePants => 3,
        EntryType.ModSpellEffectMagnitude or EntryType.ModTypedIncomingWeaponDamage or EntryType.ModTypedIncomingWeaponDamageSpaceship
            or EntryType.ModTypedWeaponAttackDamage => 4,
        _ => 0,
    };

    public enum EntryType
    {
        ModBreathTimer = 0,
        ModMyCriticalHitChance = 1,
        ModMyCriticalHitDamageMult = 2,
        ModMineExplodeChance = 3,
        ModIncomingLimbDamage = 4,
        ModBookActorValueBonus = 5,
        ModRecoveredHealth = 6,
        SetShouldAttack = 7,
        ModBuyPrices = 8,
        AddLeveledListOnDeath = 9,
        SetMaxCarryWeight = 10,
        ModAddictionChance = 11,
        ModAddictionDuration = 12,
        ModPositiveChemDuration = 13,
        Activate = 14,
        IgnoreRunningDuringDetection = 15,
        IgnoreBrokenLock = 16,
        ModEnemyCriticalHitChance = 17,
        ModSneakAttackMult = 18,
        ModMaxPlaceableMines = 19,
        ModBowZoom = 20,
        ModRecoverArrowChance = 21,
        ModExp = 22,
        ModTelekinesisDistance = 23,
        ModTelekinesisDamageMult = 24,
        ModTelekinesisDamage = 25,
        ModBashingDamage = 26,
        ModPowerAttackOxygen = 27,
        ModPowerAttackDamage = 28,
        ModSpellMagnitude = 29,
        ModSpellDuration = 30,
        ModSecondaryValueWeight = 31,
        ModArmorWeight = 32,
        ModIncomingStagger = 33,
        ModTargetStagger = 34,
        ModWeaponAttackDamage = 35,
        ModIncomingWeaponDamage = 36,
        ModTargetDamageResistance = 37,
        ModSpellCost = 38,
        ModPercentBlocked = 39,
        ModShieldDeflectArrowChance = 40,
        ModIncomingSpellMagnitude = 41,
        ModIncomingSpellDuration = 42,
        ModPlayerIntimidation = 43,
        ModRicochetChance = 44,
        ModRicochetDamage = 45,
        ModBribeAmount = 46,
        ModDetectionLight = 47,
        ModDetectionMovement = 48,
        ModScrapRewardMult = 49,
        SetSweepAttack = 50,
        ApplyCombatHitSpell = 51,
        ApplyBashingSpell = 52,
        ApplyReanimateSpell = 53,
        SetBooleanGraphVariable = 54,
        ModSpellCastingSoundEvent = 55,
        ModPickpocketChance = 56,
        ModDetectionSneakSkill = 57,
        ModFallingDamage = 58,
        ModLockpickSweetSpot = 59,
        ModSellPrices = 60,
        CanPickpocketEquippedItem = 61,
        SetPlayerGateLockpick = 62,
        SetLockpickStartingArc = 63,
        SetProgressionPicking = 64,
        SetLockpicksUnbreakable = 65,
        ModAlchemyEffectiveness = 66,
        ApplyWeaponSwingSpell = 67,
        ModCommandedActorLimit = 68,
        ApplySneakingSpell = 69,
        ModPlayerMagicSlowdown = 70,
        ModWardMagickaAbsorptionPct = 71,
        ModInitialIngredientEffectsLearned = 72,
        PurifyAlchemyIngredients = 73,
        SetFilterActivation = 74,
        SetDualCast = 75,
        ModOutgoingExplosionLimbDamage = 76,
        ModEnchantmentPower = 77,
        ModSoulPctCapturedtoWeapon = 78,
        ModVATSAttackOxygen = 79,
        ModReflectDamageChance = 80,
        SetActivateLabel = 81,
        ModKillExperience = 82,
        ModPoisonDoseCount = 83,
        SetApplyPlacedItem = 84,
        ModArmorRating = 85,
        Modlockpickingcrimechance = 86,
        Modingredientsharvested = 87,
        ModSpellRangeTargetLocation = 88,
        ModCriticalChargeMultonRicochet = 89,
        Modlockpickingkeyrewardchance = 90,
        ModAutoLockpickingChance = 91,
        ModAutoHackingChance = 92,
        ModTypedWeaponAttackDamage = 93,
        ModTypedIncomingWeaponDamage = 94,
        ModCharismaChallengeChance = 95,
        ModSprintOxygenDrainRate = 96,
        ModDrawnWeaponWeightSpeedEffect = 97,
        SetPlayerGateHacking = 98,
        ModPlayerExplosionDamage = 99,
        ModPlayerExplosionScale = 100,
        SetRadsToHealthMult = 101,
        ModActorScopeStability = 102,
        ModActorGrenadeSpeedMult = 103,
        ModExplosionForce = 104,
        ModVATSPenetrationMinVisibility = 105,
        ModRadsforRadHealthMax = 106,
        ModVATSPlayerO2OnKillChance = 107,
        SetVATSFillCriticalBarOnHit = 108,
        ModVATSConcentratedFireChanceBonus = 109,
        ModVATSCriticalCount = 110,
        ModVATSHoldEmSteadyBonus = 111,
        ModTypedSpellMagnitude = 112,
        ModTypedIncomingSpellMagnitude = 113,
        SetVATSGunFuNumTargetsForCrits = 114,
        ModOutgoingLimbDamage = 115,
        ModRestoreOxygenCostValue = 116,
        ModVATSReloadOxygen = 117,
        ModIncomingBatteryDamage = 118,
        ModVATSCriticalCharge = 119,
        ModExpLocation = 120,
        ModExpSpeech = 121,
        ModVATSHeadShotChance = 122,
        ModVATSHitChance = 123,
        ModIncomingExplosionDamage = 124,
        ModAmmoHealthMult = 125,
        ModHackingGuesses = 126,
        ModTerminalLockoutTime = 127,
        SetUndetectable = 128,
        InvestInVendor = 129,
        ModOutgoingLimbBashDamage = 130,
        SetRunWhileOverEncumbered = 131,
        GetComponentRadarDistance = 132,
        ShowGrenadeTrajectory = 133,
        ModConeoffireMult = 134,
        ModVATSConcentratedFireDamageMult = 135,
        ModOxygenUse = 136,
        ModVATSCriticalFillChanceOnBank = 137,
        ModVATSCriticalFillChanceOnUse = 138,
        SetVATSCriticalFillOnOxygenReward = 139,
        SetVATSCriticalFillOnStranger = 140,
        ModGunRangeMult = 141,
        ModScopeHoldBreathOxygenDrainMult = 142,
        SetForceDecapitate = 143,
        ModVATSShootExplosiveDamageMult = 144,
        ModScroungerFillAmmoChance = 145,
        SetCanExplodePants = 146,
        SetVATSPenetrationFullDamage = 147,
        ModVATSGunFu2ndTargetDmgMult = 148,
        ModVATSGunFu3rdTargetDmgMult = 149,
        ModVATSGunFu4thTargetDmgMult = 150,
        ModVATSBlitzMaxDistance = 151,
        SetVATSBlitzMaxDmgMult = 152,
        ModVATSBlitzDmgBonusDist = 153,
        ModBashCriticalChance = 154,
        ModJumpingOxygen = 155,
        ModCarbonDioxideforCarbonDioxideOxygenMax = 156,
        SetCarbonDioxidetoOxygenMult = 157,
        ModOxygenDrainRateforRunningwhileEncumbered = 158,
        IronSightsActivate = 159,
        ModRecoveredStarPower = 160,
        ModWorkshopProductionTimer = 161,
        ModActivityMaxRepetitions = 162,
        ModShipSystemRepairRate = 163,
        ModMagazineSize = 164,
        ModTypedIncomingWeaponDamageSpaceship = 165,
        ModWeaponReloadSpeed = 166,
        ModMagazineDrawSpeed = 167,
        ModResearchCritChance = 168,
        ModResearchCost = 169,
        ModShipCargoMax = 170,
        ModShipGravJumpFuelCost = 171,
        ModShipGravJumpCalculationTime = 172,
        ModPlayerGravity = 173,
        ModWorkshopBuildCost = 174,
        ModWorkshopRepairCost = 175,
        ModPersuasion_Skill_Player_Success_Chance = 176,
        ModPlayer_Bounty = 177,
        ModCraftingDupeChance = 178,
        ModCraftingReturnQuantity = 179,
        ModSpellArea = 180,
        ModCraftingCreationRecipeLevel = 181,
        ApplyCombatHitSpellSelf = 182,
        ModItemWeight = 183,
        ModShipTargetingFireAPCost = 184,
        ModSpellEffectMagnitude = 185,
        ModSpellEffectDuration = 186,
        ModSpellEffectArea = 187,
        ModShipGravJumpDistance = 188,
        ModSocialSkillChanceBase = 189,
        ModSocialSkillChanceBonus = 190,
        ModSocialSkillChanceMaxLevelDelta = 191,
        SetZeroGSkillRank = 192,
        ModShipWeaponRechargeRate = 193,
        ModShipWeaponExplosionScale = 194,
        ModShipWeaponAccuracy = 195,
        ModShipTurnSpeedRegularMode = 196,
        ModShipTurnSpeedBoostMode = 197,
        ModShipTurnSpeedThrusterMode = 198,
        ModShipTurnSweetSpot = 199,
        ModPlanetScanMaxDistance = 200,
        ApplyJetpackSpell = 201,
        ModShipSystemFullRepairChance = 202,
        ModPlayerZeroGWeaponRecoilScale = 203,
        ModCraftingFreebieChance = 204,
        ModWeaponShotCount = 205,
        OverrideWeaponProjectile = 206,
        AllowPickpocket = 207,
        ModBleedoutChance = 208,
        ModBleedoutRecoverChance = 209,
        ModBleedoutHealthPercent = 210,
        ApplyStartMantleSpell = 211,
        ApplyStartCombatSlideSpell = 212,
        ApplyCombatHitSpellAttacker = 213,
        ShipBoostDefeatsMissiles = 214,
        ShipBoostDisengagesEnemies = 215,
        AddProducedItems = 216,
        ApplySpellonSpaceshipTargetLockAcquired	 = 217,
        AddHarvestedItems = 218,
        ModPowerGenerated = 219,
        EnableStealthMeter = 220,
        ApplyAimDownSightSpell = 221,
        ModAffinityGain = 222,
        AllowJetpack = 223,
        ModSneakDoorSoundLevel = 224,
        ModCraftingCost = 225,
        EnablePlayerShipThrusterMode = 226,
        ModWeaponWeight = 227,
        ModDamageResistance = 228,
        SetHighestPilotableClassRating = 229,
        ModCriticalChanceonTargetLockedSpaceship = 230,
        ModJetpackFuelDrainMult = 231,
        EnableJetpackHover = 232,
        EnablePlayerShipTargetingMode = 233,
        EnableScanningTargetedShipsInventory = 234,
        ModifyPilotedSpaceship = 235,
        ModifyWeaponFireRate = 236,
        ModifyShipBoostFuel = 237,
        ModifyShipBoostRechargeRate = 238,
        ModShipSystemDamageMitigation = 239,
        ApplySpellonShipBoost = 240,
        AllowScanTrackedItems = 241,
        EnableScannerZoom = 242,
        ModCraftingModFreebieChance = 243,
        EnableScanningTargetedShipsPowerAllocation = 244,
        EnableScanningTargetedShipsCargoValue = 245,
        EnableScanningTargetedShipsCrewCount = 246,
        EnableScanningTargetedShipsHealthValues = 247,
        EnableScanningTargetedShipsDamageRating = 248,
        EnableScanningTargetedShipsWeaponStats = 249,
        ModArmorResistance = 250,
        ModFinalPlayerGroundCombatDamage = 252,
        ModFinalPlayerShipCombatDamage = 253,
        ModRicochetChanceSpaceship = 254,
    }

    public enum FunctionType
    {
        SetValue = 1,
        AddValue = 2,
        MultiplyValue = 3,
        AddRangeToValue = 4,
        AddActorValueMult = 5,
        AbsoluteValue = 6,
        NegativeAbsoluteValue = 7,
        AddLeveledList = 8,
        AddActivateChoice = 9,
        SelectSpell = 10,
        SelectText = 11,
        SetToActorValueMult = 12,
        MultiplyActorValueMult = 13,
        MultiplyOnePlusActorValueMult = 14,
        SetText = 15,
        LegendaryMagicEffectEvent = 16,
        LegendaryGravitational = 17,
    }

    public enum ParameterType
    {
        None = 0,
        Float = 1,
        FloatFloat = 2,
        LeveledItem = 3,
        SpellWithStrings = 4,
        Spell = 5,
        String = 6,
        LString = 7,
        ActorValue = 8,
        ReplacementProjectile = 9,
    }
}

partial class APerkEntryPointEffectSetterCommon
{
    private static void PerkConditionTabCountCustomClear(IAPerkEntryPointEffect item)
    {
        ((APerkEntryPointEffect)item).UnsetPerkConditionTabCount();
    }
}

partial class APerkEntryPointEffectSetterTranslationCommon
{
    partial void DeepCopyInCustom(
        IAPerkEntryPointEffect item,
        IAPerkEntryPointEffectGetter rhs,
        ErrorMaskBuilder? errorMask,
        TranslationCrystal? copyMask,
        bool deepCopy)
    {
        // A number that nobody has set isn't set in the copy either: a copy of a pattern gets its own entry point afterwards
        if ((copyMask?.GetShouldTranslate((int)APerkEntryPointEffect_FieldIndex.PerkConditionTabCount) ?? true)
            && rhs is APerkEntryPointEffect { IsPerkConditionTabCountSet: false })
        {
            ((APerkEntryPointEffect)item).UnsetPerkConditionTabCount();
        }
    }
}
