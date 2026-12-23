# Skyrim Perks
## Perk Effect Types
The abstract base class is `APerkEffect` which is inherited by:

- `PerkQuestEffect`
- `PerkAbilityEffect`
- `APerkEntryPointEffect`

## Perk Entry Point Effect Types
The abstract base class is `APerkEntryPointEffect` which is inherited by:

- `PerkModifyValue`
- `PerkAddRangeToValue`
- `PerkModifyActorValue`
- `PerkAbsoluteValue`
- `PerkAddLeveledItem`
- `PerkAddActivateChoice`
- `PerkSelectSpell`
- `PerkSelectText`
- `PerkSetText`

`PerkConditionTabCount` is the number of condition tabs that the effect's `EntryPoint` has, not the number of its `Conditions`. Mutagen doesn't work it out: a new effect has 0, which no effect in `Skyrim.esm` has. Set it to what existing effects of the same `EntryPoint` have (`ModAttackDamage`: 3), and keep each condition's `RunOnTabIndex` below it. With another number the effect may never apply.
