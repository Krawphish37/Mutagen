# Packages
AI packages (`PACK`) hold several values that belong together. Mutagen writes them as they are set, so a few things are left to the program that makes or changes a package.

## A New Package
A new package has no schedule: `ScheduleDayOfWeek` is `Any`, `ScheduleHour` (`ScheduleTime` in Fallout 3 and New Vegas) is -1, and `ScheduleDate` is 0, as in the games' own packages without one.

- **Month:** any month is -1 in Skyrim, Fallout 3, and New Vegas, and 0 in Starfield. Fallout 4 has both: -1 in records below form version 122, where January is 0, and 0 from there on, where January is 1. When you copy `ScheduleMonth` alone from an old record into a new one, convert it. A whole copy keeps its form version and needs nothing.
- **Minute:** a new package has -1, as most packages do. With an hour set, Fallout 4 and Starfield take it as it stands, so 8 o'clock starts at 7:59. Set `ScheduleMinute` to 0 together with the hour.

## Data Inputs (Skyrim, Fallout 4, Starfield)
`Data` is keyed by the number of the input, 0 to 255. Everything that points at an input uses that number: `DataInputIndices` of a branch, conditions that run on package data, and locations.

- A topic input (`PackageDataTopic`) takes one topic. Behind a second one Fallout 4 no longer finds the inputs that follow.
- `DataInputVersion` tells saved games that the package has changed. When it is lower than the template's, Fallout 4 throws away how far an actor has come in the package at every load. Copy it from the template, and raise it when you change a package's inputs or tree.

## Templates and Trees (Skyrim, Fallout 4, Starfield)
A package either names a `PackageTemplate` or has a `ProcedureTree`, never both. When you turn a package with a tree into one that uses a template, clear the tree, and give it every input of the template.

`ProcedureTree` is a flat list: each branch is followed by its children, and `Root.BranchCount` says how many there are.

- When you add or remove a branch, change the `BranchCount` of the branch it belongs to. Mutagen can't tell from the list where a branch ends.
- The flag override of a `Simultaneous` branch stands behind the last of its children. It is read into `FlagsOverrideUnused` of that child, not into `FlagsOverride` of the branch (`095F46:Skyrim.esm`, `03F70E:Fallout4.esm`). Take it along when you replace the last child or add one behind it.

## The Second Location (Fallout 3, New Vegas)
The files hold a package's second location twice, in `Location2` and `DialogueLocation`, always with the same content. The games take the last one. When you change it, set both.
