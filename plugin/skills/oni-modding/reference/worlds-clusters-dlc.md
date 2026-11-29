# Worlds, clusters and DLC checks

Build: U60-763325 (public_testing, buildid 26714353). Verified: 2026-11-17; story traits and settings loading added 2026-11-17 from the test mod work; random story selection, non-fatal placement and `ignoreIfMissingTag` added after the test mod review fixes (code read). 2026-11-18: starmap placement (measured in game, ring rule corrected from the code), world traits, cluster composition, saved data and scenario content added from the test mod's ClusterSetup; the story-trait techniques (GeothermalStoryTrait, Demolior) ran in game on U60-763612. 2026-11-18 evening (the test mod leftovers batch, measured): radius fitting, the Aquatic imperative, the story list of the destination screen, template spawning on reveal, a rocket to an added asteroid. 2026-11-19: asteroid names and when the per-save DLC check is valid (the test mod's RenameAsteroids, code read and run in game; options audit). Confidence: high for ClusterManager/WorldContainer/DlcManager and the story-trait path; medium for the worldgen overview (structure only, generation algorithms not read).
Read this when: your code must know which asteroid an object is on or read or change its name, iterate worlds, react to world add/remove or world switching, gate content on a DLC, or touch worldgen settings.
Related: native-sim-grid-elements.md (Grid, cells), rockets-and-cluster-map.md (hex map, rockets, interiors in depth), mod-loading-and-packaging.md (mod.yaml DLC gating), save-load-and-serialization.md, frame-loop-and-scheduler.md.

## Summary

- **One shared grid.** Every asteroid and every rocket interior is a disjoint rectangle of the single `Grid`. `Grid.WorldIdx[cell]` (byte) says which world a cell belongs to; 255 (`ClusterManager.INVALID_WORLD_IDX`) means none. [code: AC/Grid.cs, AC/ClusterManager.cs]
- `ClusterManager.Instance` (`AC/ClusterManager.cs`) owns the list of `WorldContainer`s (`WorldContainers`, `GetWorld(id)`, `activeWorld`, `activeWorldId`, `SetActiveWorld`). It exists in the base game too, with one world. [code: Game.UnsafeSim200ms iterates `ClusterManager.Instance.WorldContainers` unconditionally]
- From any object: `go.GetMyWorldId()`, `go.GetMyWorld()`, `go.GetMyParentWorldId()` (extension methods in `AC/ClusterUtil.cs`; return -1 / null off-world). [code]
- `WorldContainer` (`AC/WorldContainer.cs`): `id`, `WorldOffset`, `WorldSize`, `minimumBounds`/`maximumBounds`, `IsDiscovered`, `IsStartWorld`, `IsModuleInterior` (rocket interior), `ParentWorldId`, `worldInventory`, traits, biomes.
- Events: `GameHashes.ActiveWorldChanged` (1983128072) on `Game.Instance` with a reused `Tuple<int,int>` payload (`first` = new id, `second` = old id; a field `ClusterManager.activeWorldChangedData`, so do not keep the reference); `GameHashes.WorldAdded` (-1280433810) / `WorldRemoved` (-1078710002) on `ClusterManager` with the world id. [code: ClusterManager.SetActiveWorld, CreateRocketInteriorWorld, UnregisterWorldContainer]
- DLC checks: `DlcManager.IsExpansion1Active()` (Spaced Out), `DlcManager.IsContentSubscribed(DlcManager.DLC2_ID)` etc. for the installation; `Game.IsDlcActiveForCurrentSave(id)` / `SaveLoader.Instance.IsDLCActiveForCurrentSave(id)` for the loaded save. Owning a DLC does not mean the current save uses it. [code: FP/DlcManager.cs, AC/Game.cs:2225, AC/SaveLoader.cs:1376]
- DLC ids: `""` (`VANILLA_ID`), `EXPANSION1_ID`, `DLC2_ID` (Frosty Planet), `DLC3_ID` (Bionic Booster), `DLC4_ID` (Prehistoric Planet), `DLC5_ID` (Aquatic Planet), `COSMETIC1_ID`, `COSMETIC2_ID`. [code: FP/DlcManager.cs constants]
- Undiscovered worlds are not sent to the native sim (`Game.UnsafeSim200ms` only adds `IsDiscovered` worlds to the active regions), but C# components on them still tick. [code]

## World layout on the grid

- At world generation, `ClusterManager.OnWorldGenComplete(Cluster)` creates one `WorldContainer` per generated asteroid (`CreateAsteroidWorldContainer`: instantiates prefab `"Asteroid"`, `SetID`, `SetWorldDetails`) and writes the id into `Grid.WorldIdx` for every cell of its rectangle, marking nav grid cells dirty. On load, `ClusterManager.InitializeWorldGrid()` re-stamps `Grid.WorldIdx` from each container's offset and size. [code: AC/ClusterManager.cs:217, :319]
- World ids come from `GetNextWorldId()`: the lowest unused id in 0..254; an assert fires at 255 worlds. Ids are reused after a world is removed. [code]
- Rocket interiors (Spaced Out): `ClusterManager.CreateRocketInteriorWorld(craft_go, templateName, callback)` asks `Grid.GetFreeGridSpace(ROCKETRY.ROCKET_INTERIOR_SIZE, out offset)` (best-fit placement in unused grid space; resizes native cells with `SimMessages.SimDataResizeGridAndInitializeVacuumCells`), adds `WorldInventory` and `WorldContainer` components to the craft object, stamps `Grid.WorldIdx`, places the interior template, and triggers `WorldAdded`. If no space fits, it logs an error and returns null. `DestoryRocketInteriorWorld` (sic) ejects or space-pods dupes, cancels chores, destroys buildings, unregisters the world and defers the cell cleanup to the next frame. [code: AC/ClusterManager.cs:563, :600; AC/Grid.cs GetFreeGridSpace]
- Worlds do not overlap, so "same world" checks are cheap: `Grid.AreCellsInSameWorld(a, b)`, `Grid.IsValidCellInWorld(cell, worldId)`, `Grid.IsActiveWorld(cell)`.
- `WorldContainer.maximumBounds` excludes the hidden top rows (`HiddenYOffset`); `Grid.IsValidBuildingCell` also excludes `Grid.TopBorderHeight` (2) rows. [code]
- Per-world systems are rare: measured on 744825, conduits, power, logic, state machines, GameComps and animation do not iterate per world [FINDINGS.md §5 "Worlds"]. Chore lists and fetches are keyed by **parent world id**, so a rocket interior shares chores with the asteroid it sits on (see duplicants-brains-chores.md).

## ClusterManager API (AC/ClusterManager.cs)

| Member | Notes |
|---|---|
| `static ClusterManager Instance` | set in `OnPrefabInit` |
| `List<WorldContainer> WorldContainers`, `int worldCount` | unordered; do not mutate |
| `WorldContainer GetWorld(int id)` | linear search; null if none |
| `int activeWorldId`, `WorldContainer activeWorld` | the world the camera shows |
| `void SetActiveWorld(int id)` | triggers `ActiveWorldChanged` on `Game.Instance` |
| `List<int> GetWorldIDsSorted()`, `GetDiscoveredAsteroidIDsSorted()` | by discovery time; returns a shared cached list (copy it) |
| `WorldContainer GetStartWorld()` | |
| `WorldContainer GetWorldFromPosition(Vector3)`, `bool IsPositionInActiveWorld(Vector3)` | |
| `Dictionary<int, List<IAssignableIdentity>> MinionsByWorld` | rebuilt on every get (allocates; do not call per tick) |
| `int GetRandomClearCell(int worldId)`, `GetRandomSurfaceCell(int worldID, int width = 1, bool excludeTopBorderHeight = true)`, `GetLandingBeaconLocation(int worldId)` | |
| `MigrateMinion(MinionIdentity, int targetID[, int prevID])`, `MigrateCritter(GameObject, int targetID[, int prevID])` | moving creatures between worlds |
| `float CountAllRations()` | |
| `ClusterPOIManager GetClusterPOIManager()` | Spaced Out POIs |
| `int AddSaveBlocker(string)`, `RemoveSaveBlocker(int)`, `bool CanSave` | new in U60; `Game.CanSave()` returns false while a blocker is held |
| `static int MAX_ROCKET_INTERIOR_COUNT = 16` | |

## WorldContainer (AC/WorldContainer.cs)

| Member | Notes |
|---|---|
| `int id` | world id (= value in `Grid.WorldIdx`) |
| `Vector2I WorldOffset`, `WorldSize`, `int Width`, `Height`, `HiddenYOffset` | rectangle on the shared grid |
| `Vector2 minimumBounds`, `maximumBounds`, `bool ContainsPoint(Vector2)` | |
| `bool IsDiscovered` (also true with `DebugHandler.RevealFogOfWar`), `SetDiscovered(bool reveal_surface = false)` | |
| `bool IsStartWorld`, `IsModuleInterior`, `IsDupeVisited`, `IsRoverVisted` (sic), `IsSurfaceRevealed`, `DiscoveryTimestamp` | |
| `int ParentWorldId` | for an asteroid, its own id (`SetID`, `OnDeserialized`); for a rocket interior, the asteroid the rocket is landed on. `GetMyWorldLocation()` on an object inside an interior returns the rocket's hex [reported: the test mod's RemoteWork findings, code read] |
| `WorldInventory worldInventory` | per-world resource counts |
| `AlertStateManager.Instance AlertManager` | red/yellow alert per world |
| `List<string> Biomes`, `WorldTraitIds`, `StoryTraitIds`, `worldName`, `worldType`, `worldTags` | from worldgen |
| sunlight / cosmic radiation fields (`sunlight`, `currentSunlightIntensity`, `cosmicRadiation`, `currentCosmicIntensity`), northern lights, impactor fragments | fixed traits; passed to the native sim each 200 ms step |

New cycle: `GameClock` triggers `GameHashes.NewDay` on every `WorldContainer` as well as on itself (frame-loop-and-scheduler.md).

### Mod-code patterns

```csharp
// Which asteroid is this building on? (main thread)
int worldId = this.GetMyWorldId();                 // -1 if not on a world
WorldContainer world = ClusterManager.Instance.GetWorld(worldId);
bool onRocket = world != null && world.IsModuleInterior;

// Iterate asteroids only (skip rocket interiors)
foreach (WorldContainer w in ClusterManager.Instance.WorldContainers)
{
    if (w.IsModuleInterior || !w.IsDiscovered) continue;
    // ...
}

// React to the player switching asteroid
Game.Instance.Subscribe((int)GameHashes.ActiveWorldChanged, data => { /* refresh UI */ });
```

### Asteroid names

[code: AC/AsteroidGridEntity.cs, AC/ClusterGridEntity.cs, AC/ClusterManager.cs, AC/WorldContainer.cs, AC/Timelapser.cs,
AC/RetireColonyUtility.cs, AC/MeterScreen.cs, AC/ClusterMapScreen.cs; read for the test mod's RenameAsteroids, which ran in game
(batches 11b-12)]
- Two copies. `AsteroidGridEntity.m_name` (`[Serialize]`, returned by the `Name` override) is set once by
  `ClusterManager.CreateAsteroidWorldContainer` from `WorldContainer.GetRandomName()`, which resolves `overrideName`
  with `Strings.Get` (or `GameUtil.GenerateRandomWorldName`): the save holds **literal text in the language of the
  moment**, not a key, so a name stays in its generation language. The world object's `KSelectable.entityName` (not
  saved) is copied from `Name` in `ClusterGridEntity.OnSpawn`.
- Readers of `GetProperName()` (the KSelectable): starmap label (`ClusterNameDisplayScreen.UpdateName`), details title,
  `WorldDetectedMessage`, `Telephone` "{Asteroid}", `AsteroidDescriptorPanel`, `AchievementWidget`. Readers of
  `ClusterGridEntity.Name`: `WorldSelector.RefreshToggles`, `ScheduleMinionWidget`, `SkillsScreen`, `MeterScreen`'s
  population tooltip, the `SaveGame` tooltip, `DetailsScreen.TrySetRocketTitle`. A rename must set both.
- `Name` is also a **file name**: `Timelapser.BuildScreenshotPath` (`<D5 world id>\<Name>_cycle_NNNN.png`) and
  `RetireColonyUtility.SaveColonySummaryData` (migrates a legacy folder named after the world): keep path-unsafe
  characters out, or give these two the original name. In `SaveColonySummaryData` the lookup is
  `<colony folder>\<Name>`, beside the `<D5 world id>` folders, and whatever it finds is MOVED into this world's id
  folder: a name such as `00002`, `..\Other`, or one with `"`/`|` (Mono's `Path.Combine` throws, inside
  `SaveLoader.Save`) is dangerous. The test mod's RenameAsteroids strips `Path.GetInvalidFileNameChars()`, trailing dots
  and spaces, refuses all-digit names, re-sanitizes on load, and so leaves `SaveColonySummaryData` unpatched (a
  patch there makes the performance mod's background colony-summary step aside); only `BuildScreenshotPath` gets the original
  name. Cost: a pre-id legacy folder of a renamed asteroid is not migrated while the custom name stands.
- `WorldContainer.worldName` is the settings path (`expansion1::worlds/...`), not a display name. A rocket interior's
  `WorldContainer` sits on the Clustercraft itself, with no `AsteroidGridEntity`: "has AsteroidGridEntity" means a real
  asteroid. The `Asteroid` prefab (`AsteroidConfig`) has a `SaveLoadRoot`, so a component added in a `CreatePrefab`
  postfix is saved.
- Refreshing after a rename: `GameHashes.WorldRenamed` (1943181844) on `ClusterManager.Instance` (triggered by the game
  only from `Clustercraft.SetRocketName`; its one listener, `WorldSelector`, refreshes its rows); `MeterScreen` rebuilds
  its population tooltip only when the minion count changes (`cachedMinionCount = -1` forces it).
  `ClusterMapScreen.GetRevealLevel(entity)` (static): `Visible` shows the real name and art, `Peeked` the unknown icon;
  `ClusterNameDisplayScreen` labels only `Visible` entities. Renaming UI: ui-screens-and-side-screens.md "Renaming from
  the title bar". Text a mod builds from the name when it draws follows a rename: the test mod's Remote Controller
  row "Dock 122 (Impassista, ...)" read "Dock 122 (Testoria Prime, ...)" after one [seen: batch 13].

## DLC ids and checks (FP/DlcManager.cs)

| Constant | Value | Letter | Product |
|---|---|---|---|
| `VANILLA_ID` | `""` | V | base game |
| `EXPANSION1_ID` | `"EXPANSION1_ID"` | S | Spaced Out |
| `DLC2_ID` | `"DLC2_ID"` | C | The Frosty Planet Pack |
| `DLC3_ID` | `"DLC3_ID"` | R | The Bionic Booster Pack |
| `DLC4_ID` | `"DLC4_ID"` | P | The Prehistoric Planet Pack |
| `DLC5_ID` | `"DLC5_ID"` | A | The Aquatic Planet Pack |
| `COSMETIC1_ID` | `"COSMETIC1_ID"` | N | Neutronium Cosmetics Pack (content-only) |
| `COSMETIC2_ID` | `"COSMETIC2_ID"` | (none) | new in U60, unnamed, content-only |

Array forms: `DlcManager.EXPANSION1`, `DLC2`, ..., `DLC5`, `COSMETIC1`, `COSMETIC2` (`string[]` of one id). `RELEASE_ORDER = { "", EXPANSION1_ID }` plus `DLC_PACKS.Keys` gives `RELEASED_VERSIONS`. Content folders: `StreamingAssets/dlc/expansion1`, `dlc2`, `dlc3`, `dlc4`, `dlc5`, `cosmetic1` (`GetContentDirectoryName`).

| Check | Meaning |
|---|---|
| `IsContentSubscribed(id)` | platform reports it installed/subscribed **and** the player has not disabled it (`KPlayerPrefs "<id>.ENABLED"`, default 1). Vanilla is always true |
| `IsExpansion1Active()` | `IsContentSubscribed(EXPANSION1_ID)`. Spaced Out changes the game mode (cluster map, rockets with interiors, radiation): `FeatureRadiationEnabled()`, `FeaturePlantMutationsEnabled()`, `FeatureClusterSpaceEnabled()` all return it |
| `IsPureVanilla()` | `!IsExpansion1Active()` (base-game mode, other DLC may still be active) |
| `IsAllContentSubscribed(string[])`, `IsAnyContentSubscribed(string[])`, `IsCorrectDlcSubscribed(required, forbidden)`, `IsCorrectDlcSubscribed(IHasDlcRestrictions)` | list checks; null list = true for "all", false for "any" |
| `IsContentOwned(id)`, `GetOwnedDLCIds()`, `GetActiveDLCIds()` | ownership vs active |
| `GetActiveContentLetters()` | e.g. `"SCRP"` |
| `IHasDlcRestrictions` (FP/IHasDlcRestrictions.cs): `GetRequiredDlcIds()`, `GetForbiddenDlcIds()`, `GetAnyRequiredDlcIds()` (default null) | implemented by configs (buildings, entities) to gate content; see db-configs-and-buildings.md |
| `Game.IsDlcActiveForCurrentSave(id)`, `Game.IsCorrectDlcActiveForCurrentSave(IHasDlcRestrictions)`; `SaveLoader.Instance.IsDLCActiveForCurrentSave(id)`, `IsDlcListActiveForCurrentSave(ids)`, `IsAllDlcActiveForCurrentSave(ids)`, `IsCorrectDlcActiveForCurrentSave(required, forbidden)` | **per save**: the DLCs the loaded colony was created with (`SaveLoader.GameInfo.dlcIds`). `Game.*` logs a dev error when no game is running |

Rules of thumb:
- Spaced Out vs base game is a **game mode** chosen at startup (toggling it restarts the game: `DlcManager.ToggleDLC` only accepts `""` or `EXPANSION1_ID`). The other DLC packs are content packs that apply to either mode and are chosen per save at world creation.
- Use the per-save checks for anything that depends on the colony (spawning DLC critters, recipes); use `IsContentSubscribed` for assets/strings registration at load, before a save exists.
- When the per-save answer is valid: `Game.IsDlcActiveForCurrentSave(id)` = `SaveLoader.Instance.GameInfo.dlcIds.Contains(id)`
  (cosmetic ids answer "subscribed"); `GameInfo` is set in `SaveLoader.Load` (from the header, before objects are
  deserialised) or `LoadFromWorldGen` (cluster's required DLC plus mixing DLC), both from `SaveLoader.OnSpawn`, so it is
  valid by the time any building or workable spawns; it DevLogErrors while `Game.Instance` is null. `DLC3_ID` (Bionic)
  is not content-only: owning it is not the save having it. `FeatureClusterSpaceEnabled()` =
  `IsContentSubscribed(EXPANSION1_ID)` is valid at prefab creation. [code: AC/Game.cs, AC/SaveLoader.cs, FP/DlcManager.cs]
- Obsolete (still compiled, avoid): `AVAILABLE_*` arrays, `IsDlcListValidForCurrentContent`, `IsContentActive` (logs a warning that a mod is calling it), `IsExpansion1Installed`, `GetHighestActiveDlcId`, `HasAllContentSubscribed`. [code: `[Obsolete]` attributes]

## Worldgen overview

Structure only; algorithms were not read.

| Piece | Where |
|---|---|
| Settings YAML | `StreamingAssets/worldgen/` (`clusters/`, `worlds/`, `subworlds/`, `biomes/`, `features/`, `noise/`, `traits/`, `storytraits/`, plus `defaults.yaml`, `layers.yaml`, `mobs.yaml`, `rivers.yaml`, `rooms.yaml`, `temperatures.yaml`, `borders.yaml`) and per DLC `StreamingAssets/dlc/<dir>/worldgen/` (DLC2/4/5 add `worldMixing/`, `subworldMixing/`) |
| Templates (POIs, bases, geysers, rocket interiors) | `StreamingAssets/templates/`, `StreamingAssets/dlc/<dir>/templates/` (e.g. `expansion1/templates/interiors`) |
| Settings cache | `ProcGen.SettingsCache` (`FP/ProcGen/SettingsCache.cs`): `clusterLayouts`, `worlds`, `subworlds`, `biomes`, `noise`, mixing settings; scoped paths `"<dlcdir>::worlds/Name"` (`GetScope`, `RewriteWorldgenPath`, `GetDlcIdAndPath`) |
| Data classes | `FP/ProcGen/`: `ClusterLayout`, `World`, `SubWorld`, `WorldTrait`, `WorldPlacement`, `DlcMixingSettings`, `WorldMixingSettings`, `SubworldMixingSettings`, `MutatedClusterLayout` |
| Generation | `ProcGenGame.Cluster.Generate(...)` (AC/ProcGenGame/Cluster.cs:220) starts a **background thread** (`new Thread(ThreadMain)`, :231) that runs `WorldGen.GenerateOffline()` / `RenderOffline(...)` per world (AC/ProcGenGame/WorldGen.cs); `WorldGen.LoadSettings(in_async_thread)` can run in `Task.Run` |
| Hand-off | `SaveLoader.OnWorldGenComplete` -> `ClusterManager.OnWorldGenComplete(Cluster)` builds the `WorldContainer`s and `Grid.WorldIdx` |

Cluster YAML keys seen: `name`, `description` (string keys), `requiredDlcIds` / `forbiddenDlcIds`, `clusterCategory` (e.g. `Vanilla`, `Special`), `difficulty`, `menuOrder`, `coordinatePrefix`, `skip` (e.g. `EditorOnly`), `disableStoryTraits`, `numRings`, `startWorldIndex`, `worldPlacements` (list of `world`, `locationType`, `allowedRings: {min, max}`). Base `worldgen/clusters/` has 13 files, `dlc/expansion1/worldgen/clusters/` 24. [measured: file scan, U60 install]

Mods add worldgen by shipping a `worldgen/` (and `templates/`) folder: `KMod.Mod.AddDirectory` treats both as `Content.LayerableFiles`, layered in front of the game's files through `Klei.FileSystem` [code: AC/KMod/Mod.cs:556-560]. Whether a layered file overrides or adds to a given settings set depends on how each loader enumerates files (not verified per loader). The mount is the whole mod folder: `KMod.Directory` creates `AliasDirectory(root, root, Application.streamingAssetsPath, isModded: true)`, so once mounted, `dlc/<dir>/worldgen/...` and `dlc/<dir>/templates/...` paths in the mod are served too; but only the top-level names `codex`, `elements`, `templates`, `worldgen` set the flag, so a mod whose only content is under `dlc/` is not mounted [code: AC/KMod/Directory.cs, AC/KMod/Mod.cs AddDirectory]. Template names in rules can be DLC-scoped: `dlc2::poi/geothermal/geothermal_controller`.

### Loading the settings (thread, reload, errors)

- `Global.Awake` calls `WorldGen.LoadSettings(in_async_thread: true)` right after `modManager.Load(Content.LayerableFiles)`; that runs `SettingsCache.LoadFiles(List<YamlIO.Error>)` (the public overload) inside `Task.Run`. A Harmony postfix on `LoadFiles` therefore runs **off the main thread**, and an exception escaping it is rethrown on the main thread by `WorldGen.ListenForLoadSettingsErrorRoutine` (crash). `MainMenu` waits for the task (`WorldGen.WaitForPendingLoadSettings`); later synchronous `LoadSettings()` calls (new game, load, codex, retired colonies) wait for it too. [code: AC/Global.cs:382, AC/ProcGenGame/WorldGen.cs LoadSettings, ListenForLoadSettingsErrorRoutine; AC/MainMenu.cs] (PITFALLS.md #98)
- `LoadFiles` returns false without reloading when `worlds.worldCache` is non-empty; `SettingsCache.Clear()` empties everything, story traits included. [code: FP/ProcGen/SettingsCache.cs]
- `YamlIO.Parse<T>(string text, FileHandle debugHandle, ErrorHandler handler)` (`FP/Klei/YamlIO.cs`) parses YAML from a string. Pass your own `ErrorHandler`: the default logs with `Debug.LogErrorFormat`, i.e. the crash screen. A net8 console app referencing the game's `Assembly-CSharp-firstpass.dll` and `UnityEngine.CoreModule.dll` can call it to validate a `ProcGen.WorldTrait` YAML outside the game [measured: offline test in the test mod project, 2026-11-17].

### Starmap placement (measured in game, the test mod's ClusterSetup, 2026-11-18)

- `ProcGenGame.Cluster.AssignClusterLocations` (worldgen thread, after every world is generated) places the asteroids in
  `worlds` order with placement rules taken by index from `SettingsCache.clusterLayouts.clusterCache[Id]` (the cached,
  unmixed layout; PITFALLS #174), one `SeededRandom(seed)`: candidate hexes are `AxialUtil.GetRings(ZERO,
  allowedRings.min, min(max, numRings-1))` minus taken hexes, minus the `buffer` rings of every asteroid placed before
  and minus the candidate's own `buffer` rings around them. If none is left: `DevLogError` (only a warning) and a second
  pass that keeps just 2 rings around every placed asteroid. No hex even then =
  `DebugUtil.LogErrorArgs("Could not find a spot ... EVEN AFTER REDUCING BUFFERS")` + `ReportWorldGenError` = the "not all
  seeds germinate" dialog for the whole colony. Consequence: asteroids end up at least 3 hexes apart; with the start
  world on the centre hex (standard clusters list it first with `allowedRings` 0-0) **no other asteroid can be placed on
  ring 1 or 2**, and scaling a layout's rings down (radius 12 -> 9 put the teleporter asteroid's `3-3` on `2-2`) failed
  every seed (PITFALLS #186). Corrected 2026-11-18 from the code: an earlier wording said "never" for all clusters; Mini
  clusters (`MiniCluster*.yaml`) list a world with rings 0-1 first (the warp destination in some) and the start after
  it, so the centre is not always the start. [code: AC/ProcGenGame/Cluster.cs:385-444; install:
  `dlc/expansion1/worldgen/clusters/*.yaml`; measured: seed V-SNDST-C-717171]
- The points of interest follow on the same random sequence (`poiPlacements` plus each enabled DLC mixing's `spacePois`,
  appended by the Cluster constructor); one that finds no hex is only `Debug.LogWarning("There is no room for a Space
  POI ...")`, so a small starmap silently loses them (radius 9 with 10 asteroids: 13 of ~30 POIs, no artifact POI). The
  unmodified clusters already miss 2-6 POI rolls per seed at their own radius. The whole loop is deterministic and can be
  replayed before generation (the test mod `ClusterSetupModel.Simulate`); its POI counts matched the generated colonies exactly
  in one case and were 1-2 high in five (cause not found: a POI that spawns no grid entity, or a detail of the replay).
- **Fitting is not monotone in the radius:** each radius draws its own `SeededRandom` sequence, so a radius control that
  promises only fitting radii must simulate every radius of the range, not stop at the first failure.
  `ColonyDestinationAsteroidBeltData.ReInitialize(int seed)` runs on every seed or cluster change (and from
  `RefreshRowsAndDescriptions`): a good hook to re-check a stored radius for the new seed. The test mod's control now offers
  only fitting radii (ran in game, leftovers batch). [code: AC/ColonyDestinationAsteroidBeltData.cs:73-90]
- The new-game destination screen's big asteroid picture (`DestinationAsteroid2.SetAsteroid`) returns early for the same
  cluster, and assigning `AnimFiles` to its already-playing `KBatchedAnimController` does nothing: use `SwapAnims`.
- Demolior (`LargeImpactorEvent`) runs on any cluster when its world season `LargeImpactor` is present; the impactor is
  created on the cluster map at once (`LargeImpactor` in Spaced Out, `LargeImpactorVanilla` in the base game) but the
  reveal sequence and countdown notification (`LargeImpactorNotificationMonitor`) wait for `GameHashes.DiscoveredSpace`
  (a Duplicant reaching space) or the Prehistoric `DLCPOICompleted` POI. Without that POI the player sees nothing until
  the surface is reached.
- New colonies: the initial save goes to `SaveLoader.GetActiveSaveFilePath()`, set from the colony name on the Duplicant
  screen (`BaseNaming`), into `cloud_save_files\<id>\<name>` when cloud saves are on.
- Rockets to an asteroid a mod added to the layout work: a customised colony (asteroids added and removed) with a rocket
  that flew to and landed on an added asteroid saved, reloaded, and loaded without the test mod with no errors; world rects,
  `WorldIdx`, starmap entities and worldgen spawnables were consistent [measured: the test mod leftovers batch,
  U60-763612]. Driving such a flight from test code: rockets-and-cluster-map.md "Rockets driven from code".

### World traits: one choke point for the screen and generation

[code: FP/ProcGen/SettingsCache.cs GetRandomTraits, LoadTrait; AC/ProcGenGame/Cluster.cs InitializeWorlds;
AC/ColonyDestinationAsteroidBeltData.cs; read for the test mod's ClusterSetup, which ran in game on 2026-11-18 (batch 5)]
- `SettingsCache.GetRandomTraits(int seed, ProcGen.World world)` has exactly two callers: `ProcGenGame.Cluster.InitializeWorlds`
  (from the `Cluster` constructor, main thread, seed + placement index, only when `worldTraitsEnabled = seed > 0 &&
  !skipWorldTraits`) and `ColonyDestinationAsteroidBeltData.GetWorldTraits` (seed + the world's index in the mutated
  layout), through which every trait the destination screen shows passes. A postfix that replaces the result for a
  given `world.filePath` therefore changes what the screen shows and what is generated alike (the screen side:
  ui-hud-overlays-and-game-screens.md "New-game destination screen").
- Filters per `World.TraitRule`: `specificTraits` always added, then random picks among traits passing `requiredTags`
  (contains all), `forbiddenTags` (contains one), `forbiddenTraits` (file paths) and `WorldTrait.IsValid(world)`
  (`globalFeatureMods` x `worldTraitScale` must leave at least one feature); count `min..max`; exclusivity: the
  candidate's `exclusiveWith` against picked ids and `exclusiveWithTags` against the tags of earlier picks.
  `forbiddenDLCIds` is applied at load (`LoadTrait` skips the trait when a forbidden DLC is subscribed). Seed 0,
  `world.disableWorldTraits` or null `worldTraitRules` give an empty list.

### Cluster composition, the layout copy, and what is saved

[code: AC/ProcGenGame/WorldgenMixing.cs DoWorldMixing, AC/ProcGenGame/Cluster.cs, AC/WorldContainer.cs SetWorldDetails,
FP/ProcGen/World.cs, AC/ColonyDestinationAsteroidBeltData.cs; read for the test mod's ClusterSetup, ran in game]
- `WorldgenMixing.DoWorldMixing(ClusterLayout, seed, isRunningWorldgenDebug, muteErrors)` is the single entry of both
  the destination screen (`ColonyDestinationAsteroidBeltData.ReInitialize`, debug = true, errors muted) and
  `Cluster.InitializeWorlds` (debug = false). It deep-copies the layout (`MutatedClusterLayout` ->
  `ObjectCloner.SerializingCloner.Copy`); handing it another `ClusterLayout` (a prefix on `ref layout`) changes the
  composition for screen and generation, while the cluster id (`Cluster.Id`, the `CustomGameSettings` ClusterLayout
  setting, the saved `ClusterLayoutSave.ID`) stays the original. Placement still reads the cached layout by index
  (PITFALLS #174): the test mod swaps the cached entry for its copy around `AssignClusterLocations` and restores it.
- `World.seasons`, `fixedTraits` and `worldTemplateRules` are mutable lists on the per-generation copy
  (`MutatedWorldData` copies the `World`); `World.ReplaceSeasons` / `AddSeasons` exist; world mixing can add seasons
  (`worldPlacement.worldMixing.additionalSeasons` -> `World.AddSeasons` in `InitializeWorlds`). Seasons are not part of
  `WorldTrait`.
- Saved per world in the worldgen file (`ClusterLayoutSave.World`): name, traits, story traits, seasons, generated
  subworlds. **Not saved: fixed traits** (sunlight, cosmic radiation, northern lights, impactor fragments).
  `Cluster.Load` rebuilds each `WorldGen` from `SettingsCache` by world name, and `WorldContainer.SetWorldDetails(WorldGen)`
  (new colony only) copies `Settings.world.fixedTraits` into serialized `WorldContainer` fields, so a mod changing fixed
  traits must re-apply them there (PITFALLS #175).
- **Trait template rules are shared objects.** `MutatedWorldData.ApplyTrait` adds `trait.additionalWorldTemplateRules`
  to the world copy *by reference* (the world itself is a `SerializingCloner` deep copy, the trait rules are not): a mod
  that changes `times`, `names` etc. of a rule in a generation's world copy must replace it with a copy first, or it
  changes the cached `WorldTrait` for every later generation. Removing or adding rules is safe. Remix rules
  (`worldMixing.additionalWorldTemplateRules`) are added by reference too, from the per-generation layout copy.
  [code: FP/ProcGen/MutatedWorldData.cs ApplyTrait; AC/ProcGenGame/Cluster.cs InitializeWorlds; read for the test mod New colony, 2026-11-22]
- `SerializingCloner.Copy` is a `BinaryFormatter` round trip, so `[NonSerialized]` members are lost:
  `WorldPlacement.WorldMixing.mixingWasApplied` / `previousWorld` do not survive `new MutatedClusterLayout(layout)`. A
  prefix that returns its own `MutatedClusterLayout` from `DoWorldMixing` must set them again on the result, or
  `InitializeWorlds` skips the remix rules, subworlds and seasons. [code: FP/ObjectCloner/SerializingCloner.cs, FP/ProcGen/WorldPlacement.cs]
- A world has a start location (`WorldGenTags.StartLocation`) only when its yaml names a `startSubworldName`;
  `TemplateSpawning.SpawnStartingTemplate` places `startingBaseTemplate` on **any** world that has one (the teleporter
  far ends and Experiment 52B's room are such "start bases" on outer asteroids), and dereferences the start cell without a
  check, so giving a base to a world without a start subworld fails generation. [code: AC/ProcGenGame/TemplateSpawning.cs
  SpawnStartingTemplate, AC/ProcGen/WorldLayout.cs]
- Victory imperatives: `ColonyAchievement`s with a `clusterTag` (`GeothermalImperative`, `DemoliorImperative`) are
  listed from `CustomGameSettings.GetCurrentClusterLayout().clusterTags`, i.e. the cached layout of the saved cluster
  id, at run time; a changed composition does not change them.
- Aquatic (DLC5) imperative: victory `MinnowRecruited` (cluster tag `MinnowRecruitedAchievement`) = three requirements,
  one per `MinnowImperativePOIStates` instance (prefabs `MinnowImperativePOIA/B/C`), asking 200 kg Pearl (A), 10 kg Maki
  (B, shown as its calories) and 10 kg Caviar (C) [code: AC/MinnowImperativePOIStates.cs:152-199]. The POIs are templates
  `dlc5::poi/imperative/minnowPOI_A/B/C(_small)` placed by the Aquatic start worlds' own `worldTemplateRules` in zone
  types Reef / KelpForest / Abyss, and the templates are biome terrain themselves; no outer asteroid has those zones,
  so they cannot honestly be placed elsewhere. With no POIs the achievement never succeeds and nothing throws
  (`GetMinnowInstance` null -> false) [reported: leftovers findings]. The test mod now states the goal as unachievable when the
  Aquatic start is replaced.
- The settings coordinate (seed code) is `prefix-seed-settings-stories-mixing` and cannot carry a mod's choices
  (PITFALLS #176).

### Scenario content tied to particular clusters (YAML survey, U60 install)

[install: `StreamingAssets/worldgen`, `StreamingAssets/dlc/*/worldgen`, `.../templates`; code: AC/Database/GameplaySeasons.cs,
AC/LargeImpactorEvent.cs, AC/Klei.CustomSettings/CustomGameSettingConfigs.cs, AC/CustomGameSettingListWidget.cs, AC/WarpPortal.cs]
- Almost all world-specific templates are tied to the world's own biomes by `allowedCellsFilter` (zone types or
  subworld names): the Aquatic minnow-imperative POIs (Reef / KelpForest / Abyss zones), Prehistoric geysers (Raptor /
  Wetlands zones), `dlc4::poi/blaster_ruins` (subworld `SpaceWithPrehistoricBorder`), research-unlock POIs (start
  subworld). Moving such a world elsewhere keeps them; giving their content to another world needs new rules.
- Demolior (the DLC4 large impactor) = the world season `LargeImpactor` (GameplaySeasons, DLC4, start-active) on the
  start world + the blaster ruins template + the fixed trait `largeImpactorFragmentsAllowed` + the quality setting
  `DemoliorDifficulty`, whose `SettingConfig` is built with the tag list `{ "DemoliorImperative" }` and is shown only for
  clusters with that tag (`IsAvailableForCluster` in `CustomGameSettingListWidget`; elsewhere its stored value is
  whatever was last set [inferred]). The `LargeImpactor` event precondition is `DemoliorDifficulty != Off` or the cluster
  tag `DemoliorImminentImpact`; the impact time also reads the setting. `DemoliorImperative` is on the 3 Prehistoric
  clusters (not the shattered ones). `MissileLauncher` is researchable (tech "Missiles"); the ruins only give an early
  one. Reveal and countdown: "Starmap placement" above.
- Template objects (POI rooms: tiles, drywall, doors) exist only once their cells are revealed (`Grid.Reveal` takes
  `Spawnable[cell]` above 0); unrevealed areas look empty in `Grid.Objects` (PITFALLS #188) [measured: batch 6].
- `WarpPortal` targets the first `WarpReceiver` on another world (`Object.FindObjectsByType`); every Spaced Out start
  world carries the warp sender, receiver and teleporter templates, no base-game start does.
- `dlc5` (Aquatic Planet Pack, `DLC5_ID`) has worldgen data in U60: 3 clusters, 4 worlds, worldMixing and
  subworldMixing.
- The test mod's ClusterSetup offers Demolior as a story trait on any cluster (season and fixed trait put on the start world
  when the trait is generated, the ruins as the trait's template). It ran in game on 2026-11-18; the harness's
  `ClusterSetupTest.cs` (`colony`, `events`, `discover`) inspects seasons, fixed traits and the Demolior reveal of a
  generated colony. Outside clusters tagged `DemoliorImperative` there is no "defeat Demolior" imperative.
- **`CustomGameSettingConfigs.ClusterLayout` has no levels at the main menu**: it is built with `levels = null` and filled
  by `CustomGameSettings.LoadClusters()`, which only `ModeSelectScreen` (on spawn), `NewGameSettingsPanel` and
  `SaveLoader` call. Before that any `GetCurrentQualitySetting(ClusterLayout)` (also `SetQualitySetting(ClusterLayout, ..)`,
  which notifies with the current level) throws NRE in `ListSettingConfig.GetLevel`. A mod that starts a new game without the
  game's screens calls `LoadClusters()` first when `ClusterLayout.levels == null`. [measured: the test mod New colony, 2026-11-22]
- **Russell's Teapot never shows on a new colony's starmap**: its `ArtifactPOIType` is `destroyOnHarvest`, so on spawn
  `ArtifactPOIStates` (fully charged) drops the artifact into the hex's `StarmapHexCellInventory` and the
  `destroyOnArtifactSpawned` state destroys the POI. Worldgen does place it (its hex then holds only the inventory with
  the artifact). [measured, `AC/ArtifactPOIStates.cs`]
- World generation errors: `Cluster`/`WorldGen` call `OfflineWorldGen.OnError(ErrorInfo { errorDesc, exception })`
  (worldgen thread); `Update` then shows a `ConfirmDialogScreen` with `errorDesc` (several lines: a header, the seed
  coordinate, "Unfortunately, not all seeds germinate...") whose OK loads the front end. A start world shrunk to 25 %
  fails this way with the exception "World layout with fewer than 5 points" (also logged as `[ERROR]`). [measured]
- Under Moono a 9-10 asteroid Spaced Out cluster generates in 8-10 s (start to Duplicant selection). [measured]
- **A harvestable field's capacity and refill time are predictable before generation**: `HarvestablePOIConfigurator.
  CreateRandomInstance` seeds `KRandom` with `clusterDetailSave.globalWorldSeed + (int)pos.x + (int)pos.y`, `pos` =
  `AxialUtil.AxialToWorld(r, q)` of its hex (alone on the hex), and draws capacityRoll then rechargeRoll in `presetMin..presetMax`;
  values = `ReRange(roll, 0, 1, type min, type max)`. `globalWorldSeed` is the **last** world's seed: `OfflineWorldGen` passes the
  seed, `Cluster.Generate` gives world i `seed + i`, `SaveLoader` keeps the last one it loads, so = seed + world count - 1.
  `ArtifactPOIConfigurator` (recharge) and `GeyserConfigurator` use the same scheme. [measured: 31/31 fields matched, the test mod
  `ColonyCatalog.PoiRolls`, 2026-11-22]
- Meteor seasons: in U60 six world seasons have no events (SpacedOutStyleStart, Tundra/Marshy/Niobium/Water moonlets,
  MiniFlipped) and two pairs are identical (SpacedOutStyleWarp = ClassicStyleStart, SpacedOutStyleRocket = MiniForestFrozen).
  Base-game `MeteorShowerEvent`s have no `clusterMapMeteorShowerID`, so their names come from their comets
  (`GetMeteorsInfo()`). Some worlds' yaml name seasons that do not exist ("world Asteroid has invalid season
  TerraMoonletMeteorShowers" in the log; the game skips them). [read + measured]
- Art typo: `harvestable_space_poi_kanim` has the anim `aquatic_mix` but its symbol is `aquatic_miix`, so
  `Def.GetUISpriteFromMultiObjectAnim` (and `ClusterGridEntity.GetUISprite`) returns the "unknown" sprite for
  `HarvestableSpacePOI_DLC5AquaticMixingField`; `Def.GetSpriteFromKAnimFile(file, ..., anim, false, "aquatic_miix")` gives the
  picture. [measured, U60-764025]
- No upper bound on the starmap radius in game code (`ClusterGrid` is a dictionary, `ClusterMapScreen` scrolls). Radius 40
  (4,681 hexes) generates and plays; the game's starmap screen then runs at ~32 fps against ~59 (Moono). [measured]

### Stamping templates (`TemplateLoader.Stamp`) and networks across worlds

- `TemplateLoader.Stamp(template, root, callback)` (StampTool, POIs, story traits): phase 1 calls `ClearPickups`, then
  `ClearEntities<Crop>`, `ClearEntities<Health>`, `ClearEntities<Geyser>` over the template's cells, so **Duplicants
  standing there are destroyed**; move them out first. `PlaceUtilityConnection` restores connections only for a fixed list
  of prefab ids (wires, gas and liquid conduits, ...), so other networks (logic ribbons) come out unconnected. A template
  carries no pipe or rail contents, logic values, state-machine state, chores, research, rocket modules, portals or
  teleporters. To copy live cells, capture a `TemplateContainer` the way `DebugBaseTemplateButton.GetSelectionAsAsset`
  does, then trigger `GameHashes.CopySettings` (-905833192) from each source building onto its copy (filters, recipes,
  thresholds), and remove the `TemplateBuilding` tag so copies count as player buildings. Clearing an area with vines in it:
  PITFALLS #281. [code: AC/TemplateLoader.cs:85-92 BuildPhase1, PlaceUtilityConnection, 763796; report:
  reports/g0-stress-colony.md §1, reports/g0b-design.md §4.1]
- Gas, liquid, conveyor and logic networks never span worlds. **Power networks can span a rocket interior and the world
  it stands on** (`WireUtilitySemiVirtualNetworkLink`, the rocket power plug), so anything split per world (a per-world
  `CircuitManager` pass, per-world statistics) must group an interior with its parent world. [report: reports/lanes-u60.md
  §2.2, code audit U60-763325]

## Story traits

A story trait has two halves joined by a string key; a mod must add both [code: FP/ProcGen/SettingsCache.cs; AC/Database/Stories.cs, AC/Database/Story.cs]:

- **Worldgen half:** a `ProcGen.WorldTrait` (the same class as world traits: `name`, `description` (string keys), `icon`, `colorHex`, `additionalWorldTemplateRules`, `forbiddenDLCIds`, ...) in `SettingsCache`'s private `storyTraits` dictionary. It is loaded from `<content>/worldgen/storytraits/*.yaml` for every subscribed DLC (`LoadStoryTraits`, called from the private per-folder `LoadFiles`). Key = scoped path without extension, e.g. `storytraits/MegaBrainTank`, also kept in `WorldTrait.filePath`. `SettingsCache.GetCachedStoryTraitsDictionary()` returns the live dictionary, so a mod can add a trait in code; `GetCachedStoryTraits`/`...Names` have no callers in Assembly-CSharp.
- **Db half:** a `Database.Story` in `Db.Get().Stories`: `new Story(id, worldgenStoryTraitKey, displayOrder)` (the game's six use the 6-argument ctor with `kleiUseOnlyCoordinateOrder`, `updateNumber`, `sandboxStampTemplateId`). Mods call `Stories.AddStoryMod(story)`, which sets `kleiUseOnlyCoordinateOrder = -1` and re-sorts by `displayOrder` (vanilla 0..5). `Stories.GetStoryTrait(id, assertMissingTrait)` and `GetStoryFromStoryTrait(key)` map between the halves.

How the game uses them [code: AC/CustomGameSettings.cs OnPrefabInit; AC/StoryContentPanel.cs; AC/AsteroidDescriptorPanel.cs; AC/OfflineWorldGen.cs DoWorldGenInitialize; AC/ProcGenGame/Cluster.cs; AC/ProcGenGame/TemplateSpawning.cs SpawnStoryTraitTemplates; AC/StoryManager.cs]:

- Settings: `CustomGameSettings.OnPrefabInit` builds one `ListSettingConfig` per Story (levels `Disabled` / `Guaranteed`). A story with coordinate order -1 gets `coordinate_range = -1`: it is **not part of the settings coordinate** (the shareable seed string). `currentStoryLevelsBySetting` is not serialized.
- New-game screen: `StoryContentPanel.SpawnRows` dereferences `story.StoryTrait.name` / `.icon` for every Story without a null check, so a Story whose WorldTrait is missing throws there; `RefreshDescriptionPanel` asserts on a missing trait. The large picture is `Assets.GetSprite(icon.Replace("_icon", "_image"))`. In base-game mode `AsteroidDescriptorPanel.SetTraitDescriptors` uses `Strings.Get(description + "_SHORT")` as the tooltip, so a story trait needs a `<DESCRIPTION>_SHORT` string too.
  The trait panels read `StoryContentPanel.GetActiveStories()` (a fresh list of the Guaranteed story ids) from
  `RefreshRowsAndDescriptions` (Spaced Out: `RefreshAsteroidLines` / `SelectWholeClusterDetails`; base game:
  `SetTraitDescriptors`); a postfix adding an id there lists it by name under Story Traits (seen: "Geothermal Heat
  Pump", "Demolior"). `CustomGameSettings.GetCurrentStories()` lists the same ticked ids. [code: AC/StoryContentPanel.cs:61]
- Icons: looked up in `Assets.Sprites` (`Dictionary<HashedString, Sprite>`, filled in `Assets.OnPrefabInit` before `CreatePrefabs` -> `Db.Get()`); a mod can add entries, e.g. to reuse game art. Sprite names `<Name>_icon` / `<Name>_image` exist for the six vanilla traits, and `geothermalplant` (the ACTIVATEGEOTHERMALPLANT achievement badge) [measured: asset scan of sharedassets0.assets, U60 install].
- Generation: `OfflineWorldGen.DoWorldGenInitialize` maps `CustomGameSettings.GetCurrentStories()` to trait keys and calls `new Cluster(name, seed, keys, assertMissingTraits: true, ...)`, which fills `unplacedStoryTraits` / `chosenStoryTraitIds` (skipped when `clusterLayout.disableStoryTraits`). `Cluster.ThreadMain` generates worlds sorted by hex distance from the start world; each world gets every still-unplaced trait as a candidate. `TemplateSpawning.SpawnStoryTraitTemplates` runs **after** the world's own template rules, applies a trait's rules by priority, and rolls the whole trait back if any rule fails, so the trait moves on to the next world. A trait no world accepts fails worldgen with `WORLD_GEN_FAILURE_STORY` (error dialog, not a crash; the story path does not call `LogErrorArgs`, the world-rule path does).
- New colony: `StoryManager.InitialSaveSetup` maps each world's `StoryTraitIds` back through `Stories.GetStoryFromStoryTrait` and creates a serialized `StoryInstance` (story id string). A null Story there throws, so a trait must never be placed without its Story.
- Save without the mod: `WorldContainer.m_storyTraitIds` and `StoryInstance.storyId` are resolved only on demand (`StoryInstance.GetStory`, used only by `CompleteStoryEvent`); `StoryManager.OnGameLoaded` uses `StorySettings.TryGetValue`. A removed modded story does not break loading.
- Random selection includes modded stories. `StoryContentPanel.SelectRandomStories(min, max, useBias)` copies **all**
  of `Db.Get().Stories.resources`, shuffles, keeps 5 (with `useBias`, 70 % of the time it swaps one for a story that
  `IsNew()` if none was picked) and forces `HijackedHeadquarters` in, dropping the first pick. It runs when the
  destination screen opens (`ColonyDestinationSelectScreen`, `(5, 5, useBias: true)`) and on the shuffle button
  (`StoryTraitShuffleClicked`), so a modded story is Guaranteed in some new games without the player choosing it.
- Making a modded trait's placement failure non-fatal (technique used by the test mod, ran in game 2026-11-18): after the `Cluster`
  constructor, remove the trait from `Cluster.unplacedStoryTraits` (so the final "Story trait failure, unable to place
  on any world" check in `GenerateClusterWorlds` ignores it), and in a prefix on
  `WorldGenSettings.SetStoryTraitCandidates(List<WorldTrait>)` add it to the list while it is still unplaced: the list
  is a fresh copy of `unplacedStoryTraits` per world. Detect placement from the `ref List<WorldTrait>
  placedStoryTraits` argument of `WorldGen.RenderOffline` (a postfix sees what that world placed). StoryInstances come
  from each world's placed traits (`WorldContainer.StoryTraitIds`, above); `Cluster.chosenStoryTraitIds` is only
  logged. [code: AC/ProcGenGame/Cluster.cs ctor, GenerateClusterWorlds; FP/ProcGen/WorldGenSettings.cs;
  AC/ProcGenGame/WorldGen.cs RenderOffline] (PITFALLS.md #112)
- Template rules: a `DistanceFromTag` filter on `AtStart` needs `ignoreIfMissingTag: true` for worlds without a start
  (every non-start world a story trait may be offered). Without it `TemplateSpawning.DoesCellMatchFilter` logs
  `DevLogError` (which is only `Debug.LogWarningFormat` in U60) for `AtStart`, and for any other missing tag fails a
  `Debug.Assert`, which calls `Debug.LogError` (on the worldgen thread, PITFALLS.md #82). [code:
  AC/ProcGenGame/TemplateSpawning.cs DoesCellMatchFilter, FP/DebugUtil.cs DevLogError, FP/Debug.cs Assert]
- Sandbox: `SandboxSettings` defaults the story stamp tool to the **last** Story in `resources` (`resources[Count-1]`;
  `AddStoryMod` sorts by `displayOrder`, vanilla 0..5, so a modded story with a higher `displayOrder` becomes that
  default); a Story with `sandboxStampTemplateId == null` shows "-" there. Give a sandbox template only to a story whose prefab calls `StoryManager.ForceCreateStory`: `SandboxStoryTraitTool.OnLeftClickDown` dereferences `GetStoryInstance(story)` after stamping.

### Example: the DLC2 geothermal plant is not a story trait

[code: AC/GeothermalVent.cs OnSpawn, AC/Database/ColonyAchievements.cs, AC/ResearchDatabankConfig.cs, AC/SaveLoader.cs; install: StreamingAssets/dlc/dlc2]
- Templates in `StreamingAssets/dlc/dlc2/templates/poi/geothermal/`: `geothermal_controller` (27x17), `geothermal_vent_1/2/3`, `geothermal_vent_forest`, and `shattered_*` variants. World rules (not a story trait) place them in all six Ceres clusters' worlds: controller `AtDepths` 1-2 (`GuaranteeAll`, priority 500), three vents `AtDepths` 0-1 (`GuaranteeRange`, priority 100).
- Runtime logic is per world: `Components.GeothermalVents` / `GeothermalControllers` keyed by world id; the third vent to register on a world becomes the entombed quest vent (`GeothermalVent.OnSpawn`). Nothing depends on Ceres itself.
- The ACTIVATEGEOTHERMALPLANT achievement is gated on the cluster tag `GeothermalImperative`; the `CeresCluster` tag gates research databank behaviour (`ResearchDatabankConfig`, `OrbitalResearchDatabankConfig`).
- A new colony's DLC list = the cluster's `requiredDlcIds` + `CustomGameSettings.GetCurrentDlcMixingIds()` (`SaveLoader` new-game path); the DLC2 mixing setting id is `"DLC2_ID"`.

A mod that turns the plant into a story trait (the test mod "GeothermalStoryTrait") registers a `WorldTrait` in a `SettingsCache.LoadFiles` postfix and a `Story` with `AddStoryMod`; it ran in game on 2026-11-18 (U60-763612), as did the non-fatal placement technique above (the test mod shares it between GeothermalStoryTrait and the Demolior story trait of ClusterSetup).

## Changed in U60

Compared `ClusterManager.cs`, `WorldContainer.cs`, `DlcManager.cs`, `Grid.cs`, `Game.cs` with `AC@744825/`.
- `ClusterManager`: **save blockers** (`AddSaveBlocker` / `RemoveSaveBlocker` / `CanSave`, used by `Game.CanSave()`), and rocket-interior destruction is now **deferred**: `DestoryRocketInteriorWorld` records a `PendingRocketInteriorDestruction` (with a save blocker) and `DeleteWorldObjects` runs next frame via `UIScheduler.Instance.ScheduleNextFrame`, transferring resources to the parent world or to space debris. `Grid.GetFreeGridSpace` takes pending destructions into account.
- `DlcManager`: `COSMETIC2_ID` / `COSMETIC2` added; `CONTENT_ONLY_DLC_IDS` now includes it. Other diffs are codegen.
- `Game`: subscribes to `ActiveWorldChanged` to force an overlay refresh; an added pass digs solid non-Unobtanium cells in the top border rows of discovered asteroids (seen in the diff; context not read).
- `WorldContainer.cs` has a 213-line diff that was not reviewed beyond the members listed.

## Not investigated

- Worldgen algorithms (layout graph, noise, feature placement, settle), seeds, world mixing rules. Story traits: the registration, settings and placement path is above; `StoryManager` event flow and keepsakes were not read.
- `ClusterGrid` hex map, `ClusterGridEntity`, `AxialI` (see rockets-and-cluster-map.md).
- `WorldInventory` internals, `AlertStateManager`.
- Which `Tuple<,>` type the `ActiveWorldChanged` payload is (declared `Tuple<int, int>` with `first`/`second` fields in `ClusterManager`; the namespace was not checked, it is not `System.Tuple`'s `Item1/Item2` shape).
- How mod `worldgen/` files merge with base files for each loader.

## Sources

- Decompile (U60): `AC/ClusterManager.cs`, `AC/WorldContainer.cs`, `AC/ClusterUtil.cs`, `AC/Grid.cs` (WorldIdx, GetFreeGridSpace, world checks), `AC/Game.cs` (UnsafeSim200ms, IsDlcActiveForCurrentSave), `AC/SaveLoader.cs` (IsDLCActiveForCurrentSave and siblings), `AC/GameHashes.cs`, `AC/GameClock.cs`, `FP/DlcManager.cs`, `FP/IHasDlcRestrictions.cs`, `FP/ProcGen/SettingsCache.cs`, `AC/ProcGenGame/Cluster.cs`, `AC/ProcGenGame/WorldGen.cs`, `AC/KMod/Mod.cs`, `AC/KMod/Directory.cs`; story traits: `AC/Database/Stories.cs`, `Story.cs`, `AC/CustomGameSettings.cs`, `AC/StoryContentPanel.cs`, `AC/AsteroidDescriptorPanel.cs`, `AC/OfflineWorldGen.cs`, `AC/ProcGenGame/TemplateSpawning.cs`, `AC/StoryManager.cs`, `AC/SandboxStoryTraitTool.cs`, `FP/Klei/YamlIO.cs`, `AC/GeothermalVent.cs`, `AC/SandboxSettings.cs`, `AC/ColonyDestinationSelectScreen.cs`, `FP/ProcGen/WorldGenSettings.cs`, `FP/DebugUtil.cs`.
- The test mod findings (`GeothermalStoryTrait`), 2026-11-17; (`ClusterSetup`) 2026-11-18, with `FP/ProcGen/SettingsCache.cs`
  GetRandomTraits, `AC/ProcGenGame/WorldgenMixing.cs`, `AC/ColonyDestinationAsteroidBeltData.cs`,
  `AC/LargeImpactorEvent.cs`, `AC/Klei.CustomSettings/CustomGameSettingConfigs.cs`, `AC/WarpPortal.cs`; the test mod in-game
  test batch 5 (2026-11-18); leftovers batch (2026-11-18 evening): `AC/MinnowImperativePOIStates.cs`, the Aquatic
  start worlds' YAML, rocket and save checks of an added asteroid.
- Install: `StreamingAssets/worldgen`, `StreamingAssets/dlc/*` (directory scan, two cluster files read).
- The retired research project's `FINDINGS.md` §5 "Worlds" and "Duplicant AI pipeline" (744825; not kept, folded in above).
