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

`PerkConditionTabCount` is the number of condition tabs that the effect's `EntryPoint` has, not the number of its `Conditions`. Leave it at 0 and the right number is written: the one that existing effects of the same `EntryPoint` have (`ModAttackDamage`: 3). For an `EntryPoint` that no known plugin uses, 0 stays, and you have to set it. (In Starfield you always have to: a published plugin has effects with 0, so 0 is written as it is.) Keep each condition's `RunOnTabIndex` below the number. With another number the effect may never apply.

`PerkEntryPointModifyValues` (set, add, or multiply with two values) is a form that no plugin has, and Fallout 4 does nothing with it. Use `PerkEntryPointModifyValue`.
