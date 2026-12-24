using Loqui.Internal;

namespace Mutagen.Bethesda.Fallout3;

public partial class APerkEntryPointEffect
{
    private byte? _perkConditionTabCount;

    /// <summary>
    /// The number of condition tabs of the effect's <see cref="EntryPoint"/>, not of its conditions. New Vegas never applies an effect with another one.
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
    /// The number of condition tabs of an entry point, as the perks of Fallout 3 and New Vegas have it: one number for each. With any
    /// other number the games never apply the effect.
    /// 0 for an entry point that none of them uses
    /// </summary>
    internal static byte TabCountOf(EntryType entryPoint) => entryPoint switch
    {
        EntryType.AdjustBookSkillPoints or EntryType.AdjustDrinkingRadiation or EntryType.AdjustExperiencePoints
            or EntryType.AdjustGainedSkillPoints or EntryType.GetMaxCarryWeight or EntryType.HasConcentratedFire
            or EntryType.HasFastTravelAlways or EntryType.HasImprovedDetection or EntryType.HasImprovedItemDetection
            or EntryType.HasImprovedSpotting or EntryType.HasJuryRigging or EntryType.HasMeltdown or EntryType.HasParalyzingPalm
            or EntryType.HasUnarmedBackPowerAttack or EntryType.HasUnarmedCounterAttack or EntryType.HasUnarmedForwardPowerAttack
            or EntryType.HasUnarmedLeftPowerAttack or EntryType.HasUnarmedRightPowerAttack or EntryType.IgnoreBrokenLock
            or EntryType.IgnoreLockedTerminal or EntryType.IgnoreRunningDuringDetection or EntryType.MissFortune
            or EntryType.ModifyAddictionChance or EntryType.ModifyHeavyWeaponWeight or EntryType.ModifyItemDamage
            or EntryType.ModifyLightItems or EntryType.ModifyPositiveChemDuration or EntryType.ModifyRadiationConsumed
            or EntryType.ModifyRecoveredHealth or EntryType.ModifyRunSpeed or EntryType.MysteriousStranger or EntryType.SeeEnemyHealth
            or EntryType.VATSHelperChance => 1,
        EntryType.ActionPointCost or EntryType.ActionPointRegen or EntryType.Activate or EntryType.AddLeveledListOnDeath
            or EntryType.AdjustExplosionRadius or EntryType.CalculateBuyPrice or EntryType.CalculateGunSpread
            or EntryType.CalculateMineExplodeChance or EntryType.CalculateWeaponAttackAPCost or EntryType.EquipSpeed
            or EntryType.KnockdownChance or EntryType.ModifyAttackSpeed or EntryType.ModifyChanceForAmmoItem
            or EntryType.ModifySpreadWhileMoving or EntryType.ModifyThrowingVelocity or EntryType.ModifyWeaponStrengthReq
            or EntryType.ReloadSpeed => 2,
        EntryType.AdjustLimbDamage or EntryType.CalculateMyCriticalHitChance or EntryType.CalculateMyCriticalHitDamage
            or EntryType.CalculateToHitChance or EntryType.CalculateWeaponDamage or EntryType.ModifyDamageThresholdAttacker
            or EntryType.ModifyDamageThresholdDefender or EntryType.ModifyEnemyCriticalHitChance or EntryType.PlayerKillAPReward => 3,
        _ => 0,
    };

    public enum EntryType
    {
        CalculateWeaponDamage = 0,
        CalculateMyCriticalHitChance = 1,
        CalculateMyCriticalHitDamage = 2,
        CalculateWeaponAttackAPCost = 3,
        CalculateMineExplodeChance = 4,
        AdjustRangePenalty = 5,
        AdjustLimbDamage = 6,
        CalculateWeaponRange = 7,
        CalculateToHitChance = 8,
        AdjustExperiencePoints = 9,
        AdjustGainedSkillPoints = 10,
        AdjustBookSkillPoints = 11,
        ModifyRecoveredHealth = 12,
        CalculateInventoryAPCost = 13,
        GetDisposition = 14,
        GetShouldAttack = 15,
        GetShouldAssist = 16,
        CalculateBuyPrice = 17,
        GetBadKarma = 18,
        GetGoodKarma = 19,
        IgnoreLockedTerminal = 20,
        AddLeveledListOnDeath = 21,
        GetMaxCarryWeight = 22,
        ModifyAddictionChance = 23,
        ModifyAddictionDuration = 24,
        ModifyPositiveChemDuration = 25,
        AdjustDrinkingRadiation = 26,
        Activate = 27,
        MysteriousStranger = 28,
        HasParalyzingPalm = 29,
        HackingScienceBonus = 30,
        IgnoreRunningDuringDetection = 31,
        IgnoreBrokenLock = 32,
        HasConcentratedFire = 33,
        CalculateGunSpread = 34,
        PlayerKillAPReward = 35,
        ModifyEnemyCriticalHitChance = 36,
        // FNV-only entry points below
        ReloadSpeed = 37,
        EquipSpeed = 38,
        ActionPointRegen = 39,
        ActionPointCost = 40,
        MissFortune = 41,
        ModifyRunSpeed = 42,
        ModifyAttackSpeed = 43,
        ModifyRadiationConsumed = 44,
        HasPipHacker = 45,
        HasMeltdown = 46,
        SeeEnemyHealth = 47,
        HasJuryRigging = 48,
        ModifyThreatRange = 49,
        ModifyThread = 50,
        HasFastTravelAlways = 51,
        KnockdownChance = 52,
        ModifyWeaponStrengthReq = 53,
        /// <summary>
        /// Run 'n Gun (14609D:FalloutNV.esm): less spread of a gun while walking or running
        /// </summary>
        ModifySpreadWhileMoving = 54,
        ModifyLightItems = 55,
        ModifyDamageThresholdDefender = 56,
        ModifyChanceForAmmoItem = 57,
        ModifyDamageThresholdAttacker = 58,
        ModifyThrowingVelocity = 59,
        ChanceForItemOnFire = 60,
        HasUnarmedForwardPowerAttack = 61,
        HasUnarmedBackPowerAttack = 62,
        HasUnarmedCrouchedPowerAttack = 63,
        HasUnarmedCounterAttack = 64,
        HasUnarmedLeftPowerAttack = 65,
        HasUnarmedRightPowerAttack = 66,
        VATSHelperChance = 67,
        ModifyItemDamage = 68,
        HasImprovedDetection = 69,
        HasImprovedSpotting = 70,
        HasImprovedItemDetection = 71,
        AdjustExplosionRadius = 72,
        /// <summary>
        /// Heavyweight (011468:DeadMoney.esm): the weight of weapons of 10 pounds or more
        /// </summary>
        ModifyHeavyWeaponWeight = 73,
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
