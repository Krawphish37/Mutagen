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

`PerkConditionTabCount` is the number of condition tabs that the effect's `EntryPoint` has, not the number of its `Conditions`. A new effect has the right one as long as you don't set it: the number that existing effects of the same `EntryPoint` have (`ModAttackDamage`: 3). For an `EntryPoint` that no known plugin uses it is 0, and you have to set it. A number that you set, or that an effect was read with, stays as it is, a 0 too: when you give an existing effect another `EntryPoint`, set the number as well. In a copy it is as in the effect it was made from: one that you never set follows the copy's own `EntryPoint`. This is the same in all games. Keep each condition's `RunOnTabIndex` below the number. With another number the effect may never apply.

`PerkEntryPointModifyValues` (set, add, or multiply with two values) is a form that no plugin has, and Fallout 4 does nothing with it. Use `PerkEntryPointModifyValue`.
