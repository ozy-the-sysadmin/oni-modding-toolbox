# Options and saves

How an option turns a feature on and off, what "off" leaves behind, and how the options file moved at the rename.
Code: `Core/Feature.cs`, `Core/FeatureRegistry.cs`, `Core/PrefabComponents.cs`, `Core/ConfigMigration.cs`,
`Core/Options.cs`, `Core/OptionsScreen/`.

## The rule

- Every feature sits behind its own option.
- An option that was never used leaves no effect and adds nothing to a colony.
- Turning an option off stops offering new things. It does not remove what the player already built or set. Inert data
  may stay in saves and is used again when the option comes back on.
- Where an option changes a base-game building type itself (added ports, extra robot storage, room types), off removes
  that change from existing buildings too, without destroying anything (pipes stay, items drop beside the robot).

owner (rule as recorded, 2026-11-22): an off option offers nothing new and has no effect on a colony that never used
it; what a colony already has from it stays, inert or working as built, and comes back when the option is on again.

## Life of a feature

| Moment | What happens (code) |
|---|---|
| Mod load | `<Mod>Mod.OnLoad`: `ConfigMigration.Run`, PLib options registered, options screen hooks, `Ticker`, `PrefabComponents.Install`, then `FeatureRegistry.InstallAll`. |
| Install, option on | `Installed = true`, `InstallPatches()` applies every patch through `Prefix/Postfix/Finalizer/Transpiler`. |
| Install, option off and `RestartToEnable` | Only `KeepWhileOff()` runs. Nothing else is patched; `Active` stays false until a restart. |
| Install, option off, live toggle | Patches are applied anyway; each patch body returns early unless `Active`. |
| Missing patch target or failing patch | Feature marked `Broken`, one warning, the rest of the mod runs. |
| All mods loaded | `ResolveConflicts`: a feature whose `ConflictingMods` contains an enabled mod's `staticID` stands down. |
| Options applied (Apply in the options screen) | `Options.OnOptionsChanged` -> `FeatureRegistry.ApplyOptions` -> `SetWanted` + `OnOptionsChanged()` per feature. `OnActiveChanged()` runs when `Active` flips. |
| Leaving a colony | `ForgetOnSceneLoad` callbacks clear static lists (objects are destroyed without `OnCleanUp`). |

`Active = Wanted && Installed && !Broken && ConflictWith == null`.

`RestartToEnable` is true when the feature's on/off option (the bool property named like `Id`) has PLib's
`[RestartRequired]`. The mod's feature list says which. The options screen shows a
"Restart needed" chip for them and lists them in its status line.

Log lines at load: `feature '<id>': on`, `off`, `off, not patched until a restart`, or `broken`.

## Saved components that survive "off"

A feature that keeps per-object or per-colony data uses a `KMonoBehaviour` with
`[SerializationConfig(MemberSerialization.OptIn)]` and `[Serialize]` fields. `PrefabComponents` decides where it lives:

| Call | Use |
|---|---|
| `PrefabComponents.AddOrKeep<T>(prefab, on)` | In a prefab hook (`RegisterBuilding` postfix, `CreatePrefab` postfix). On: added. Off: declared optional. |
| `PrefabComponents.KeepIfSaved<T>(prefab)` | Declare optional only. |
| `PrefabComponents.KeepOnSaveGame<T>()` | Colony-wide data on the `SaveGame` object. Call once in `InstallPatches` (or `KeepWhileOff`); add the component yourself while on. |
| `PrefabComponents.Attach(prefabIds, add)` | From `OnActiveChanged` when turned on in game: adds to prefabs and every live object. |

How it works: the game's `SaveLoadRoot.DeclareOptionalComponent` list makes the loader create a component only on objects
whose save holds data for it. The game finds the type with `Type.GetType(name)`, which cannot see mod types, so
`PrefabComponents.Install` replaces that one call with a lookup of our kept types (transpiler on
`SaveLoadRoot.LoadInternal`). If the transpiler cannot apply, a warning is logged and off-feature data is dropped on
load, as without the mod.

Result:
- A colony that never used the feature gets nothing.
- A colony that did keeps the data, inert, on exactly the objects that had it, and saves it again.
- A save loaded without the mod: the game skips unknown component blocks and unknown building ids with a warning, no error.

Features using it: SkillQueue, AutoSuitDelivery, BottlerAutoDrop, WasteNot (freshness slider), RenameAsteroids, GermSensorFilter,
GermsAbsorbed (prefab components); ResearchQueue, CritterInventory, AchievementTracker, FilterableCompost, GymSchedule (colony-wide).

Hidden buildings: BuildableBackwall and BuildableVacillator always register their building defs, hidden (no build menu,
no research, no codex) when the option is off, so built ones and orders still load and work.

Not kept on purpose (the change is to a base-game building type): ports of PipedSodaFountain, PipedSuperComputer,
SweepyDockPorts, SuitTrashOutput, IncubatorSignal (pipes stay, carry nothing); RobotBoosters and RoverRecharge storages
(items drop beside the robot); BottleTransport (bottles in Conveyor Loaders drop beside them); NoManualDelivery
(unticked boxes forgotten: keeping them would block deliveries); RemoteWork off-world home dock; MoreRooms room types.

## Testing "off"

- `tools/tests/AllOff.cs`: `write` an all-off `config.json` into the run home, restart, then `Audit ""` on a colony that
  never used the mod (expect nothing of ours on prefabs, objects or `SaveGame`; restart-required features unpatched)
  and `Audit live` (turn the live features on, components arrive, turn off). `Seed` / `Load` / `Kept` / `Restored` check
  the keep-when-off path across a restart. `delete` removes the file.
- `tools/tests/KeepOffTest.cs`: Vacillator, Vacillator site and backwall order built with the options on, loaded after
  a restart with them off.
- Trap: turning a live feature on in a session puts its component on the prefabs until the restart. Check "kept only
  where saved" after a restart, never with an in-session load.
- Trap: an object spawned and saved in the same frame is not in the save (it joins the save lists in `OnSpawn`).

Last measured (2026-11-22, Moono, test session 2): `Audit ""` 28/28 on a never-used colony, `Kept` 19/19, `Restored`
17/17, KeepOff 20/20; at the rename (2026-11-25) `Audit ""` 28/28 and `live` 42/42.

## The options file

- PLib options, `[ConfigFile(IndentOutput: true, SharedConfigLocation: true)]`: stored in
  `Documents/Klei/OxygenNotIncluded/mods/config/<Mod>/config.json`, outside the mod folder, so a Workshop
  update does not wipe it.
- Only `[JsonProperty]` members are written. Some are edited by using the game, not in the options screen:
  `PanelOffsets`, `MutedBuildings`, `LoadSeconds`, `BlueprintsWindow`, `PerfMonitorWindowPlace`, `VsyncSettingOn`.
- `VsyncSettingOn` (the Vertical Sync toggle in the game's Graphics options) is a graphics preference, which the game
  keeps in its player prefs; it is kept here instead so that removing the mod leaves the game's own files as they were.
  It is written only once the toggle is used (null is not written).
- Unknown keys in an old file are ignored; PLib rewrites the file without them.
- Migration (`Core/ConfigMigration.cs`): PLib names the folder after the assembly, so the rename moved it. At load,
  before the options are registered: if the new `config.json` does not exist, a folder under `mods/config/` whose
  lower-case name has the FNV-1a-64 hash `0x47BDAEEEE8F581DA` (the pre-rename folder) is searched for `config.json`,
  which is copied (never moved or deleted). Log line: `options copied from the install made before the rename`. The hash
  keeps the old name out of the DLL. Not migrated: performance recordings, the sandbox destroy-filter choice.
- Colonies saved by the pre-rename build lose the mod's saved data and buildings (old type and building ids), as when
  the mod is removed. Tested at the rename: three "Could not find prefab" warnings, no error.

## The options screen

`Core/OptionsScreen/` replaces PLib's dialog: opened from the Mods screen's Options button and a "the mod"
button in the pause menu (`OptionsScreenHooks`); PLib's own dialog opens if the screen cannot be built.

- One card per feature, from `FeatureRegistry`. An option belongs to the feature whose `Id` is the longest prefix of
  its property name, or the one named by `[FeatureOption("Id")]`.
- Card category, icon, chips (Adds buildings, Changes balance, Saved with colony, DLC), title and summary come from
  `[FeatureInfo]` on the feature class. "Restart needed" comes from `[RestartRequired]`.
- Tabs per category, "All features", "Changed from default", search over names, descriptions and setting names.
- Every string of the screen is in `OptionsText.cs`; feature texts come from the `[Option]` attributes.
- Previews in the help pane: `src/<Mod>/previews/<FeatureId>.png` (our own screenshots only).
- Tests: `OptionsScreenTest.cs`, `OptionsTextFieldTest.cs` (open with `UiShots opt:open`, expand a card with
  `opt:expand:<Id>` first).
