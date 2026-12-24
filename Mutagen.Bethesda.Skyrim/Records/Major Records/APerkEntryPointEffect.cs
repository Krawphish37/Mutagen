using Loqui.Internal;

namespace Mutagen.Bethesda.Skyrim;

/// <summary>
/// An abstract class representing a Perk entry point effect.
/// Implemented by: [PerkEntryPointModifyValue, PerkEntryPointAddRangeToValue, PerkEntryPointModifyActorValue, PerkEntryPointAbsoluteValue
/// PerkEntryPointAddLeveledItem, PerkEntryPointAddActivateChoice, PerkEntryPointSelectSpell, PerkEntryPointSelectText, PerkEntryPointSetText]
/// </summary>
public partial class APerkEntryPointEffect
{
    private byte? _perkConditionTabCount;

    /// <summary>
    /// The number of condition tabs of the effect's <see cref="EntryPoint"/>, not of its conditions. Fallout 4 and New Vegas never apply an effect with another one.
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
    /// The number of condition tabs of an entry point, as the perks of 36 plugins have it: one number for each. In Fallout 4 an effect with any other number is never applied. Two effects out of 865 have another one
    /// (0C5BFF and 051B1A:Skyrim.esm).
    /// 0 for an entry point that none of them uses
    /// </summary>
    internal static byte TabCountOf(EntryType entryPoint) => entryPoint switch
    {
        EntryType.AdjustBookSkillPoints or EntryType.ApplySneakingSpell or EntryType.MakeLockpicksUnbreakable
            or EntryType.ModAlchemyEffectiveness or EntryType.ModFallingDamage or EntryType.ModNumAppliedEnchantmentsAllowed
            or EntryType.ModPercentBlocked or EntryType.ModRecoverArrowChance or EntryType.ModShieldDefectArrowChance
            or EntryType.ModShoutOk or EntryType.ModSkillUse or EntryType.PurifyAlchemyIngredients or EntryType.SetBooleanGraphVariable
            or EntryType.SetLockpickStartingArc => 1,
        (EntryType)48 or EntryType.Activate or EntryType.AllowMountActor or EntryType.ApplyBashingSpell or EntryType.CanDualCastSpell
            or EntryType.FilterActivation or EntryType.ModArmorRating or EntryType.ModArmorWeight or EntryType.ModBashingDamage
            or EntryType.ModBowZoom or EntryType.ModBuyPrices or EntryType.ModCommandedActorLimit or EntryType.ModDetectionLight
            or EntryType.ModDetectionSneakSkill or EntryType.ModIncomingSpellMagnitude or EntryType.ModIncomingStagger
            or EntryType.ModIngredientsHarvested or EntryType.ModInitialIngredientEffectsLearned or EntryType.ModLockpickSweetSpot
            or EntryType.ModLockpickingCrimeChance or EntryType.ModLockpickingKeyRewardChance or EntryType.ModPlayerIntimidation
            or EntryType.ModPlayerMagicSlowdown or EntryType.ModPotionsCreated or EntryType.ModPowerAttackStamina
            or EntryType.ModSellPrices or EntryType.ModSoulGemRecharge or EntryType.ModSpellCastingSoundEvent or EntryType.ModSpellCost
            or EntryType.ModSpellRange or EntryType.ModTargetStagger or EntryType.ModTemperingHealth
            or EntryType.ModWardMagickaAbsorptionPct or EntryType.SetActivateLabel or EntryType.SetSweepAttack => 2,
        EntryType.ApplyCombatHitSpell or EntryType.ApplyReanimateSpell or EntryType.ApplyWeaponSwingSpell
            or EntryType.CalculateMyCriticalHitChance or EntryType.CalculateMyCriticalHitDamage or EntryType.CalculateWeaponDamage
            or EntryType.CanPickpocketEquippedItem or EntryType.ModAttackDamage or EntryType.ModEnchantmentPower
            or EntryType.ModIncomingDamage or EntryType.ModPickpocketChance or EntryType.ModPoisonDoseCount
            or EntryType.ModPowerAttackDamage or EntryType.ModSneakAttackMult or EntryType.ModSoulPercentCapturedToWeapon
            or EntryType.ModSpellDuration or EntryType.ModSpellMagnitude or EntryType.ModTargetDamageResistance
            or EntryType.ShouldApplyPlacedItem => 3,
        _ => 0,
    };

    public enum EntryType
    {
        CalculateWeaponDamage = 0,
        CalculateMyCriticalHitChance = 1,
        CalculateMyCriticalHitDamage = 2,
        CalculateMineExplodeChance = 3,
        AdjustLimbDamage = 4,
        AdjustBookSkillPoints = 5,
        ModRecoveredHealth = 6,
        GetShouldAttack = 7,
        ModBuyPrices = 8,
        AddLeveledListOnDeath = 9,
        GetMaxCarryWeight = 10,
        ModAddictionChance = 11,
        ModAddictionDuration = 12,
        ModPositiveChemDuration = 13,
        Activate = 14,
        IgnoreRunningDurationDetection = 15,
        IgnoreBrokenLock = 16,
        ModEnemyCriticalHitChance = 17,
        ModSneakAttackMult = 18,
        ModMaxPlacableMinex = 19,
        ModBowZoom = 20,
        ModRecoverArrowChance = 21,
        ModSkillUse = 22,
        ModTelekinesisDistance = 23,
        ModTelekinesisDamageMult = 24,
        ModTelekinesisDamage = 25,
        ModBashingDamage = 26,
        ModPowerAttackStamina = 27,
        ModPowerAttackDamage = 28,
        ModSpellMagnitude = 29,
        ModSpellDuration = 30,
        ModSecondaryValueWeight = 31,
        ModArmorWeight = 32,
        ModIncomingStagger = 33,
        ModTargetStagger = 34,
        ModAttackDamage = 35,
        ModIncomingDamage = 36,
        ModTargetDamageResistance = 37,
        ModSpellCost = 38,
        ModPercentBlocked = 39,
        ModShieldDefectArrowChance = 40,
        ModIncomingSpellMagnitude = 41,
        ModIncomingSpellDuration = 42,
        ModPlayerIntimidation = 43,
        ModPlayerReputation = 44,
        ModFavorPoints = 45,
        ModBribeAmount = 46,
        ModDetectionLight = 47,
        ModSoulGemRecharge = 49,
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
        ModLockpicLevelAllowed = 62,
        SetLockpickStartingArc = 63,
        SetProgressionPicking = 64,
        MakeLockpicksUnbreakable = 65,
        ModAlchemyEffectiveness = 66,
        ApplyWeaponSwingSpell = 67,
        ModCommandedActorLimit = 68,
        ApplySneakingSpell = 69,
        ModPlayerMagicSlowdown = 70,
        ModWardMagickaAbsorptionPct = 71,
        ModInitialIngredientEffectsLearned = 72,
        PurifyAlchemyIngredients = 73,
        FilterActivation = 74,
        CanDualCastSpell = 75,
        ModTemperingHealth = 76,
        ModEnchantmentPower = 77,
        ModSoulPercentCapturedToWeapon = 78,
        ModSoulGemEnchanting = 79,
        ModNumAppliedEnchantmentsAllowed = 80,
        SetActivateLabel = 81,
        ModShoutOk = 82,
        ModPoisonDoseCount = 83,
        ShouldApplyPlacedItem = 84,
        ModArmorRating = 85,
        ModLockpickingCrimeChance = 86,
        ModIngredientsHarvested = 87,
        ModSpellRange = 88,
        ModPotionsCreated = 89,
        ModLockpickingKeyRewardChance = 90,
        AllowMountActor = 91,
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
