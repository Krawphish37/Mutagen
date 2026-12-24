using Loqui.Internal;

namespace Mutagen.Bethesda.Fallout4;

/// <summary>
/// An abstract class representing a Perk entry point effect.
/// Implemented by: [PerkEntryPointModifyValue, PerkEntryPointAddRangeToValue, PerkEntryPointModifyActorValue, PerkEntryPointAbsoluteValue
/// PerkEntryPointAddLeveledItem, PerkEntryPointAddActivateChoice, PerkEntryPointSelectSpell, PerkEntryPointSelectText, PerkEntryPointSetText]
/// </summary>
partial class APerkEntryPointEffect
{
    private byte? _perkConditionTabCount;

    /// <summary>
    /// The number of condition tabs of the effect's <see cref="EntryPoint"/>, not of its conditions. The game never applies an effect with another one.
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
    /// The number of condition tabs of an entry point, as the perks of 112 plugins have it: one number for each. With any other number the game never applies the effect. Two effects out of 2,053 have another one
    /// (00123A:RaiderOverhaul.esp and its patch).
    /// 0 for an entry point that none of them uses
    /// </summary>
    internal static byte TabCountOf(EntryType entryPoint) => entryPoint switch
    {
        EntryType.ApplySneakingSpell or EntryType.GetComponentRadarDistance or EntryType.IgnoreBrokenLock
            or EntryType.IgnoreRunningDuringDetection or EntryType.ModActorScopeStability or EntryType.ModBreathTimer
            or EntryType.ModDrawnWeaponWeightSpeedEffect or EntryType.ModExpLocation or EntryType.ModFallingDamage
            or EntryType.ModHackingGuesses or EntryType.ModIncomingExplosionDamage or EntryType.ModMaxPlaceableMines
            or EntryType.ModPercentBlocked or EntryType.ModPlayerExplosionScale or EntryType.ModPositiveChemDuration
            or EntryType.ModRadsforRadHealthMax or EntryType.ModRecoverArrowChance or EntryType.ModRecoveredHealth
            or EntryType.ModRestoreActionCostValue or EntryType.ModScopeHoldBreathAPDrainMult or EntryType.ModSprintAPDrainRate
            or EntryType.ModTerminalLockoutTime or EntryType.ModVATSConcentratedFireDamageMult or EntryType.ModVATSCriticalCharge
            or EntryType.ModVATSCriticalCount or EntryType.ModVATSCriticalFillChanceOnBank or EntryType.ModVATSCriticalFillChanceOnUse
            or EntryType.ModVATSHitChance or EntryType.ModVATSReloadActionPoints or EntryType.ModVATSShootExplosiveDamageMult
            or EntryType.SetFatiguetoAPMult or EntryType.SetLockpicksUnbreakable or EntryType.SetMaxCarryWeight
            or EntryType.SetPlayerGateHacking or EntryType.SetPlayerGateLockpick or EntryType.SetRadsToHealthMult
            or EntryType.SetRunWhileOverEncumbered or EntryType.SetVATSCriticalFillOnAPReward
            or EntryType.SetVATSCriticalFillOnStranger or EntryType.ShowGrenadeTrajectory => 1,
        EntryType.Activate or EntryType.AddLeveledListOnDeath or EntryType.ApplyBashingSpell or EntryType.InvestInVendor
            or EntryType.ModAddictionChance or EntryType.ModAmmoHealthMult or EntryType.ModArmorRating or EntryType.ModArmorWeight
            or EntryType.ModAutoHackingChance or EntryType.ModAutoLockpickingChance or EntryType.ModBashCriticalChance
            or EntryType.ModBashingDamage or EntryType.ModBuyPrices or EntryType.ModCharismaChallengeChance
            or EntryType.ModCommandedActorLimit or EntryType.ModConeoffireMult or EntryType.ModCriticalChargeMultonRicochet
            or EntryType.ModDetectionLight or EntryType.ModDetectionMovement or EntryType.ModDetectionSneakSkill
            or EntryType.ModExpSpeech or EntryType.ModGunRangeMult or EntryType.ModIncomingSpellDuration
            or EntryType.ModIncomingSpellMagnitude or EntryType.ModIncomingStagger or EntryType.ModKillExperience
            or EntryType.ModLockpickSweetSpot or EntryType.ModMineExplodeChance or EntryType.ModOutgoingExplosionLimbDamage
            or EntryType.ModPlayerExplosionDamage or EntryType.ModPowerAttackActionPoints or EntryType.ModScroungerFillAmmoChance
            or EntryType.ModSellPrices or EntryType.ModVATSBlitzDmgBonusDist or EntryType.ModVATSBlitzMaxDistance
            or EntryType.ModVATSGunFu2ndTargetDmgMult or EntryType.ModVATSGunFu3rdTargetDmgMult or EntryType.ModVATSHeadShotChance
            or EntryType.ModVATSPenetrationMinVisibility or EntryType.Modingredientsharvested or EntryType.SetActivateLabel
            or EntryType.SetCanExplodePants or EntryType.SetSweepAttack or EntryType.SetUndetectable
            or EntryType.SetVATSBlitzMaxDmgMult or EntryType.SetVATSGunFuNumTargetsForCrits => 2,
        EntryType.ApplyBloodyMessSpell or EntryType.ApplyCombatHitSpell or EntryType.ModEnemyCriticalHitChance or EntryType.ModExp
            or EntryType.ModIncomingBatteryDamage or EntryType.ModIncomingLimbDamage or EntryType.ModIncomingWeaponDamage
            or EntryType.ModMyCriticalHitChance or EntryType.ModMyCriticalHitDamageMult or EntryType.ModOutgoingLimbBashDamage
            or EntryType.ModOutgoingLimbDamage or EntryType.ModPickpocketChance or EntryType.ModReflectDamageChance
            or EntryType.ModRicochetChance or EntryType.ModRicochetDamage or EntryType.ModSneakAttackMult or EntryType.ModSpellDuration
            or EntryType.ModSpellMagnitude or EntryType.ModTargetDamageResistance or EntryType.ModVATSAttackActionPoints
            or EntryType.ModVATSConcentratedFireChanceBonus or EntryType.ModVATSHoldEmSteadyBonus
            or EntryType.ModVATSPlayerAPOnKillChance or EntryType.ModWeaponAttackDamage or EntryType.SetForceDecapitate
            or EntryType.SetPickpocketEquippedItem or EntryType.SetVATSFillCriticalBarOnHit or EntryType.VATSApplyParalyzingPalmSpell => 3,
        EntryType.ModTypedIncomingSpellMagnitude or EntryType.ModTypedIncomingWeaponDamage or EntryType.ModTypedSpellMagnitude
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
        ModPowerAttackActionPoints = 27,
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
        SetPickpocketEquippedItem = 61,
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
        ModVATSAttackActionPoints = 79,
        ModReflectDamageChance = 80,
        SetActivateLabel = 81,
        ModKillExperience = 82,
        ModPoisonDoseCount = 83,
        SetApplyPlacedItem = 84,
        ModArmorRating = 85,
        Modlockpickingcrimechance = 86,
        Modingredientsharvested = 87,
        ModSpellRangeTargetLoc = 88,
        ModCriticalChargeMultonRicochet = 89,
        Modlockpickingkeyrewardchance = 90,
        ModAutoLockpickingChance = 91,
        ModAutoHackingChance = 92,
        ModTypedWeaponAttackDamage = 93,
        ModTypedIncomingWeaponDamage = 94,
        ModCharismaChallengeChance = 95,
        ModSprintAPDrainRate = 96,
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
        ModVATSPlayerAPOnKillChance = 107,
        SetVATSFillCriticalBarOnHit = 108,
        ModVATSConcentratedFireChanceBonus = 109,
        ModVATSCriticalCount = 110,
        ModVATSHoldEmSteadyBonus = 111,
        ModTypedSpellMagnitude = 112,
        ModTypedIncomingSpellMagnitude = 113,
        SetVATSGunFuNumTargetsForCrits = 114,
        ModOutgoingLimbDamage = 115,
        ModRestoreActionCostValue = 116,
        ModVATSReloadActionPoints = 117,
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
        ApplyBloodyMessSpell = 136,
        ModVATSCriticalFillChanceOnBank = 137,
        ModVATSCriticalFillChanceOnUse = 138,
        SetVATSCriticalFillOnAPReward = 139,
        SetVATSCriticalFillOnStranger = 140,
        ModGunRangeMult = 141,
        ModScopeHoldBreathAPDrainMult = 142,
        SetForceDecapitate = 143,
        ModVATSShootExplosiveDamageMult = 144,
        ModScroungerFillAmmoChance = 145,
        SetCanExplodePants = 146,
        SetVATSPenetrationFullDamage = 147,
        ModVATSGunFu2ndTargetDmgMult = 148,
        ModVATSGunFu3rdTargetDmgMult = 149,
        ModVATSGunFu4thPlusTargetDmgMult = 150,
        ModVATSBlitzMaxDistance = 151,
        SetVATSBlitzMaxDmgMult = 152,
        ModVATSBlitzDmgBonusDist = 153,
        ModBashCriticalChance = 154,
        VATSApplyParalyzingPalmSpell = 155,
        ModFatigueforFatigueAPMax = 156,
        SetFatiguetoAPMult = 157,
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
        ActorValue = 8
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
