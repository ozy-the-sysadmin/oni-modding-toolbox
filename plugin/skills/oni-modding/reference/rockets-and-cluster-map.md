# Rockets and the Cluster Map

Build: U60-763325 (public_testing, buildid 26714353). Verified: 2026-11-17; space POI figures and panel added the same day from the test mod work (code read); the test mod's SpacePoiInfo ran in game on 2026-11-18 (U60-763612). 2026-11-18 evening: interior placement rules and Power Banks in an interior (measured), rockets driven from code (the test mod leftovers batch: a rocket flew to and landed on an added asteroid). Confidence: medium (structure and module API verified in code; flight/landing state machines only skimmed).
Read this when: adding or patching a Spaced Out rocket module, engine, tank or cargo bay, working with the hex starmap (`ClusterGrid`, `AxialI`, `ClusterGridEntity`), rocket interiors, or touching base-game rockets.
Related: worlds-clusters-dlc.md (ClusterManager, WorldContainer, world ids, DLC checks), db-configs-and-buildings.md (IBuildingConfig, BuildingDef), storage-conduits-conveyor.md, state-machines.md, save-load-and-serialization.md, ui-screens-and-side-screens.md, rooms-plants-critters.md.

## Summary

- Spaced Out rockets (DLC `EXPANSION1_ID`) are a stack of building modules (`RocketModuleCluster`, a subclass of `RocketModule`) owned by one invisible `Clustercraft` entity whose `CraftModuleInterface` holds `List<Ref<RocketModuleCluster>> clusterModules` [code: AC/Clustercraft.cs, AC/CraftModuleInterface.cs].
- `Clustercraft : ClusterGridEntity` lives on the hex starmap at an `AxialI` location; `ClusterTraveler` moves it one hex each time accumulated `dt * speed` reaches 600 [code: AC/ClusterTraveler.cs Sim200ms].
- A module is an ordinary `IBuildingConfig` whose `DoPostConfigureComplete` ends with `BuildingTemplates.ExtendBuildingToRocketModuleCluster(go, null, burden, enginePower, fuelCostPerDistance)` [code: AC/BuildingTemplates.cs:196].
- Module building defs must require `EXPANSION1_ID` (asserted), set `Cancellable = false`, `ShowInBuildMenu = false`, `AttachmentSlotTag = GameTags.Rocket`, `CanMove = true`, call `BuildingTemplates.CreateRocketBuildingDef(def)`, and add a `BuildingAttachPoint` hard point tagged `GameTags.Rocket` at the module's top.
- New modules are only offered in the rocket module picker if their prefab id is in `SelectModuleSideScreen.moduleButtonSortOrder` (a public static `List<string>`); patch it [code: AC/SelectModuleSideScreen.cs:58, 343].
- Launch readiness = `ProcessCondition`s per `ProcessConditionType` (`RocketFlight`, `RocketPrep`, `RocketStorage`, `RocketBoard`) collected from all modules plus the pad; add one with `GetComponent<RocketModule>().AddModuleCondition(type, condition)`.
- Speed = `EnginePower / TotalBurden` (sums of every module's `RocketModulePerformance`) times pilot multipliers; range uses `FuelPerDistance` [code: AC/Clustercraft.cs Speed, EnginePower, TotalBurden].
- Habitat modules create a 32x32 rocket interior world (`ClusterManager.CreateRocketInteriorWorld`, max 16 interiors) [code: AC/ClusterManager.cs:563, TUNING/ROCKETRY.cs:175].
- New in U60: interior teardown is queued as `PendingRocketInteriorDestruction` and blocks saving until the next frame's cleanup finishes (see below).
- Base game (no Spaced Out) uses a different system: `LaunchableRocket`, `CommandModule`, `LaunchConditionManager`, `SpacecraftManager`, `Spacecraft`, `StarmapScreen`. Do not mix the two.

## Object model (Spaced Out)

| Type | File | Role |
|---|---|---|
| `Clustercraft` | AC/Clustercraft.cs | `ClusterGridEntity`, `ISim1000ms`, `ISim4000ms`. Name, `CraftStatus` (`Grounded, Launching, InFlight, Landing`), launch request, speed/range, landing checks. Layer `EntityLayer.Craft`. |
| `CraftModuleInterface` | AC/CraftModuleInterface.cs | `KMonoBehaviour`, `ISim4000ms` on the same GameObject. Module list, `AddModule`/`RemoveModule`, condition evaluation, fuel/oxidizer totals, `GetEngine()`, `GetPassengerModule()`, `GetRobotPilotModule()`, `GetInteriorWorld()`, `CurrentPad`, `TriggerEventOnCraftAndRocket(evt, data)`. |
| `RocketModuleCluster` | AC/RocketModuleCluster.cs | Component on each module building. `performanceStats` (`RocketModulePerformance`: burden, fuel kg per distance, engine power), `CraftInterface` back-reference. |
| `RocketModule` | AC/RocketModule.cs | Base (also used by base-game rockets). Per-module `ProcessCondition` lists, `MoveToSpace()`, `MoveToPad(cell)`, registers/deregisters components when the rocket leaves/returns. |
| `RocketEngineCluster` | AC/RocketEngineCluster.cs | `StateMachineComponent`. `fuelTag`, `requireOxidizer`, `efficiency`, `exhaustElement`, `exhaustTemperature`, `exhaustEmitRate`, `maxModules = 32`, `maxHeight`, `mainEngine`, `emitRadiation`. |
| `LaunchableRocketCluster` | AC/LaunchableRocketCluster.cs | Launch/landing animation SM: `grounded` -> `not_grounded.launch_setup/launch_loop/launch_pst/space/landing_setup/landing_loop/land`, driven by `GameHashes.DoLaunchRocket` / `DoReturnRocket`. |
| `LaunchPad` | AC/LaunchPad.cs | Building. `AddBaseModule(BuildingDef, IList<Tag>)` places the first module and instantiates the `"Clustercraft"` prefab; `LandedRocket`, `HasRocket()`, tower height, logic ports. `LaunchPad.GetLaunchPadsForDestination(AxialI)`. |
| `PassengerRocketModule` | AC/PassengerRocketModule.cs | Crew assignment (`AssignmentGroupController`), crew request/boarding, interior reverb snapshot. |
| `ClustercraftExteriorDoor` / `ClustercraftInteriorDoor` | AC/ClustercraftExteriorDoor.cs | Exterior door creates the interior world on first spawn (`interiorTemplateName`, e.g. `"expansion1::interiors/habitat_small"`) and destroys it in `OnCleanUp`. |
| `RocketClusterDestinationSelector` : `ClusterDestinationSelector` | AC/ClusterDestinationSelector.cs | Serialized destination `AxialI`; flags `requireAsteroidDestination`, `requireLaunchPadOnAsteroidDestination`, `canNavigateFogOfWar`, `dodgesHiddenAsteroids`, `requiredEntityLayer`. |
| `ClusterTraveler` | AC/ClusterTraveler.cs | `ISim200ms`. Path following; callbacks `getSpeedCB`, `getCanTravelCB`, `validateTravelCB`, `onTravelCB` are set by `Clustercraft.OnSpawn`. Reveals fog of war (`peekRadius = 2`). |

The `"Clustercraft"` prefab (`AC/ClustercraftConfig.cs`, requires `EXPANSION1`) has `SaveLoadRoot` (optional `WorldInventory`, `WorldContainer`, `OrbitalMechanics`), `Clustercraft`, `CraftModuleInterface`, `UserNameable`, `RocketClusterDestinationSelector`, `ClusterTraveler`, `AlertStateManager.Def`, `Notifier`, `RocketSelfDestructMonitor.Def`.

### How a rocket is assembled

1. The player picks a first module on a `LaunchPad`; `LaunchPad.AddBaseModule` builds/places it, instantiates `Clustercraft`, calls `CraftModuleInterface.AddModule(module)` and `Clustercraft.Init(padLocation, pad)` [code: AC/LaunchPad.cs:289-306].
2. Modules built on top: `RocketModuleCluster.OnNewConstruction` (event `2121280625`) adds the new module to the craft of the module it was built on; on spawn, `RegisterWithCraftModuleInterface` walks `AttachableBuilding.CollectAttachedBuildings` and joins the first neighbour that has a craft [code: AC/RocketModuleCluster.cs].
3. `AddModule` / `RemoveModule` trigger `GameHashes` id `1512695988` (rocket module changed) on the craft and every module. When the last module is removed the craft deletes itself next frame via `UIScheduler` [code: AC/CraftModuleInterface.cs:376-428].
4. Bottom module is recomputed by world Y (`SetBottomModule`). `OnLoad` repairs broken stacks (null modules) by collapsing them onto the pad and logs warnings.
5. Reordering/replacing modules goes through `ReorderableBuilding` and its `buildConditions` (`ResearchCompleted`, `MaterialsAvailable`, `PlaceSpaceAvailable`, `RocketHeightLimit`, plus `LimitOneEngine` + `EngineOnBottom` for engines and `NoFreeRocketInterior` for passenger modules), all added by `ExtendBuildingToRocketModuleCluster`.

### Launch and flight

- `Clustercraft.RequestLaunch(automated)` sets `LaunchRequested` if `CheckPreppedForLaunch()`; `Launch()` requires `CheckReadyToLaunch()`, sets `CraftStatus.Launching`, calls `CraftModuleInterface.DoLaunch()`, burns fuel and advances one hex [code: AC/Clustercraft.cs:666-707].
- Condition gates in `CraftModuleInterface` [code: AC/CraftModuleInterface.cs:509-531]:
  - `CheckPreppedForLaunch`: `RocketPrep`, `RocketStorage` and `RocketFlight` all not `Failure`.
  - `CheckReadyToLaunch`: the same plus `RocketBoard` not `Failure` (crew boarded).
  - Automated launch (logic/robo-pilot) requires `Ready`, not just non-failure.
- `ProcessCondition` (`AC/ProcessCondition.cs`): abstract `EvaluateCondition()` -> `Status` (`Failure, Warning, Ready`), `ShowInUI()`, `GetStatusMessage(status)`, `GetStatusTooltip(status)`. Stock examples: `ConditionProperlyFueled` (FuelTank, `RocketStorage`), `ConditionSufficientOxidizer` (OxidizerTank), `LoadingCompleteCondition`, `ConditionHasEngine`, `ConditionHasNosecone`, `ConditionDestinationReachable`. The pad adds its own via `LaunchPadConditions`.
- `CraftModuleInterface.Sim4000ms` re-evaluates conditions and triggers `GameHashes.LaunchConditionChanged` when the number of passing sets changes; `RocketModuleCluster` swaps between `grounded` / `ready_to_launch` / `launch` anims on that event.
- Speed [code: AC/Clustercraft.cs Speed]: `EnginePower / TotalBurden * PilotSkillMultiplier`; x1.5 with a robo-pilot holding more than 1 data bank and autopilot multiplier > 0.5; x0.5 when no dupe pilot is driving (autopilot <= 0.5) but a passenger module exists; 0 with neither pilot nor passenger module; +20% of base while `controlStationBuffTimeRemaining > 0` (mission control). Changed in U60-763612: `Speed` returns 0 first when the craft has no modules (`m_moduleInterface.ClusterModules.Count == 0`) [code: AC/Clustercraft.cs Speed, same in 763796].
- `ClusterTraveler.Sim200ms` accumulates `dt * getSpeedCB()` into `m_movePotential`; at 600 it calls `AdvancePathOneStep()` (if `validateTravelCB` allows), reveals fog, sets `Location`, then `onTravelCB` (Clustercraft burns fuel). `CraftModuleInterface.RangeInTiles = floor((Range + 0.001) / 600)`.
- Fuel: `CraftModuleInterface.FuelRemaining`, `OxidizerPowerRemaining`, `FuelCapacity`, `OxidizerCapacity`; burnable amount is `min(fuel, oxidizer)` only if `engine.requireOxidizer`. `Clustercraft.dlc1OxidizerEfficiencies` maps `OxyRock` (LOW), `LiquidOxygen` (HIGH), `Fertilizer` (VERY_LOW).
- Landing: `CanLandAtPad(pad, out failReason)` -> `PadLandingStatus` (`CanLandImmediately, CanLandEventually, CanNeverLand`), checks pad clearance vs `ModuleInterface.RocketHeight`; `CanLandAtAsteroid(location, mustLandImmediately)`; `LandAtPad(pad)` sets the pad as destination.

## Recipe: add a rocket module

```csharp
public class MyCargoModuleConfig : IBuildingConfig {
  public const string ID = "MyCargoModule";
  public override string[] GetRequiredDlcIds() => DlcManager.EXPANSION1;   // required by ExtendBuildingToRocketModuleCluster
  public override BuildingDef CreateBuildingDef() {
    var def = BuildingTemplates.CreateBuildingDef(ID, 3, 2, "rocket_my_module_kanim", 1000, 30f,
        TUNING.BUILDINGS.ROCKETRY_MASS_KG.DENSE_TIER0, TUNING.MATERIALS.ALL_METALS, 9999f,
        BuildLocationRule.Anywhere, TUNING.BUILDINGS.DECOR.NONE, TUNING.NOISE_POLLUTION.NOISY.TIER2);
    BuildingTemplates.CreateRocketBuildingDef(def);          // Invincible, "grounded", no structure temperature
    def.SceneLayer = Grid.SceneLayer.Building;
    def.ObjectLayer = ObjectLayer.Building;
    def.AttachmentSlotTag = GameTags.Rocket;
    def.attachablePosition = new CellOffset(0, 0);
    def.CanMove = true;
    def.Cancellable = false;                                 // ReorderableBuilding handles cancel
    def.ShowInBuildMenu = false;                             // picked from the module side screen
    def.Floodable = false;
    def.RequiresPowerInput = false;
    return def;
  }
  public override void ConfigureBuildingTemplate(GameObject go, Tag prefab_tag) {
    BuildingConfigManager.Instance.IgnoreDefaultKComponent(typeof(RequiresFoundation), prefab_tag);
    go.AddOrGet<BuildingAttachPoint>().points = new[] {
        new BuildingAttachPoint.HardPoint(new CellOffset(0, 2), GameTags.Rocket, null) };   // top of a 2-tall module
  }
  public override void DoPostConfigureComplete(GameObject go) {
    // module behaviour (Storage, CargoBayCluster via ExtendBuildingToClusterCargoBay, tanks, ...)
    BuildingTemplates.ExtendBuildingToRocketModuleCluster(go, null, TUNING.ROCKETRY.BURDEN.MINOR);
  }
}

// Anywhere before the module picker builds its buttons, e.g. in UserMod2.OnLoad:
if (!SelectModuleSideScreen.moduleButtonSortOrder.Contains(MyCargoModuleConfig.ID))
  SelectModuleSideScreen.moduleButtonSortOrder.Add(MyCargoModuleConfig.ID);   // list order = button order
```

- `SelectModuleSideScreen.SpawnButtons` iterates `moduleButtonSortOrder` and looks each id up in `Assets.GetPrefabsWithComponent<RocketModuleCluster>()`; ids not in the list never get a button, ids without a prefab log a warning [code: AC/SelectModuleSideScreen.cs:334-349]. Insert at a chosen index to place the button next to similar modules.
- Engines: add `RocketEngineCluster` (set `fuelTag`, `requireOxidizer`, `maxHeight` e.g. `ROCKETRY.ROCKET_HEIGHT.TALL`, `exhaustElement`) and pass `enginePower` and `fuelCostPerDistance` to `ExtendBuildingToRocketModuleCluster` (e.g. `ROCKETRY.BURDEN.MONUMENTAL, ROCKETRY.ENGINE_POWER.MID_WEAK, ROCKETRY.FUEL_COST_PER_DISTANCE.GAS_VERY_LOW` in `AC/SteamEngineClusterConfig.cs`). The helper then adds `LimitOneEngine` and `EngineOnBottom`.
- Tanks: `FuelTank` / `OxidizerTank` add their own `RocketStorage` condition; see `AC/SmallOxidizerTankConfig.cs` (Storage 450 kg, `FlatTagFilterable`, `OxidizerTank.supportsMultipleOxidizers`).
- Cargo: `BuildingTemplates.ExtendBuildingToClusterCargoBay(go, capacity, storageFilters, cargoType)` adds `Storage`, `CargoBayCluster` and a hex-cell collector def; the module helper adds `CargoBayConduit` when a `CargoBay` is present. Liquid cargo canisters hold 9 000 kg (small) and 27 000 kg (large): `ROCKETRY` 900 / 2700 x `CARGO_CAPACITY_SCALE` 10 [reported: the test mod's RemoteWork findings].
- Passenger modules: `PassengerRocketModule` + `ClustercraftExteriorDoor.interiorTemplateName` (a template path under the DLC templates folder) + `NoFreeRocketInterior` (added automatically).
- Stock modules also tag themselves `RoomConstraints.ConstraintTags.IndustrialMachinery`.
- Tuning tables: `TUNING.ROCKETRY` (`BURDEN`, `ENGINE_POWER`, `FUEL_COST_PER_DISTANCE`, `ROCKET_HEIGHT`, `MAX_MODULE_STACK_HEIGHT`, `DLC1_OXIDIZER_EFFICIENCY`, `CARGO_CONTAINER_MASS`, `ROCKET_INTERIOR_SIZE`) [code: AC/TUNING/ROCKETRY.cs].
- Building registration, research unlocks and strings: db-configs-and-buildings.md, strings-and-localisation.md.

## Rocket interiors

- `ClusterManager.CreateRocketInteriorWorld(GameObject craft_go, string interiorTemplateName, System.Action callback)`: finds free grid space for `ROCKETRY.ROCKET_INTERIOR_SIZE` (32x32) with `Grid.GetFreeGridSpace`, adds `WorldInventory` and `WorldContainer` to the **craft GameObject**, writes `Grid.WorldIdx` for every cell, dirties nav cells, places the template, then triggers `GameHashes.RocketInteriorComplete` on craft and modules; adds `OrbitalMechanics`; returns null and logs an error when no space is free [code: AC/ClusterManager.cs:563-598].
- `ClusterManager.MAX_ROCKET_INTERIOR_COUNT = 16`; `NoFreeRocketInterior` counts live interiors plus pending destructions [code: AC/NoFreeRocketInterior.cs].
- `world.IsModuleInterior` identifies interiors; the interior's `WorldContainer` and the `Clustercraft` share a GameObject, so `world.GetComponent<Clustercraft>()` works. World ids and the shared grid: worlds-clusters-dlc.md.
- What may be built inside: only `GameTags.NotRocketInteriorBuilding` (launch pads, port bridges) and
  `RocketInteriorBuilding` gate placement (`PlanScreen.GetBuildableStateForDef`); `RocketUsageRestriction` applies only to
  the listed amenity buildings [code: AC/PlanScreen.cs:1046-1050]. Measured: the Small/Large Power Bank Discharger and the
  Power Bank Charger are buildable in a habitat interior (state Complete; the Launch Pad shows RocketInteriorForbidden); a
  Duplicant inside delivered an Eco Power Bank in 9 s and a Floor Lamp on the interior circuit ran from the discharger
  [measured: test batch 7, U60-763612]. A grounded interior had no air (PITFALLS #192).

## Rockets driven from code (test recipe)

All game code, used by the test mod's harness to fly a minimal rocket to an asteroid a mod added (it passed: worlds-clusters-dlc.md
"Starmap placement") [measured: leftovers batch, U60-763612; reported: leftovers findings for the member details]:
- `ClusterManager.GetRandomSurfaceCell(worldId, 9)` gives the right end of a 9-wide run of cells that see the sky with
  floor below; a Launch Pad (7 wide, origin = centre) fits at x-4. `BuildingDef.TryPlace(..., facadeID)` places only on
  the **active** world (`restrictToActiveWorld: true`): `ClusterManager.Instance.SetActiveWorld` first.
- `LaunchPad.AddBaseModule(engineDef, mats)` creates the `Clustercraft`; `ReorderableBuilding.AddModule` stacks the next
  module (instant with `DebugHandler.InstantBuildMode`).
- `Clustercraft.Launch(false)` with instant build skips the launch conditions; InFlight after a few game seconds of
  ascent. Without fuel `ClusterTraveler.Sim200ms` never moves; `ClusterTraveler.AdvancePathOneStep()` does
  (`validateTravelCB` still checks the landing pad). `Clustercraft.Sim4000ms` then lands it on the destination pad.
- Moving a Duplicant to another world: `transform.SetPosition` + `ClusterManager.MigrateMinion(minion, target, prev)`
  (what `WarpPortal` does) [code: AC/ClusterManager.cs:421-439].

### Destruction and `PendingRocketInteriorDestruction` (new in U60)

`PendingRocketInteriorDestruction` (`AC/PendingRocketInteriorDestruction.cs`) is a plain struct: `position`, `size` (grid rect), `container` (`WorldContainer`), `inFlight`, `inventory` (`WorldInventory`), `rocketModuleWorldPos`, `noRefundTiles`, `clusterLocation` (`AxialI`), `elementID`, `saveBlockerID`.

`ClusterManager.DestoryRocketInteriorWorld(world_id, door)` (spelling as in code), called from `ClustercraftExteriorDoor.OnCleanUp` [code: AC/ClusterManager.cs:600-655]:
1. switches the active world away if needed, destroys `OrbitalMechanics`;
2. grounded: `world.EjectAllDupes(doorPos)`; in flight: `world.SpacePodAllDupes(location, element)`;
3. `world.CancelChores()`, `world.DestroyWorldBuildings(out noRefundTiles)`, `UnregisterWorldContainer(world)`;
4. appends a `PendingRocketInteriorDestruction` with `saveBlockerID = AddSaveBlocker(...)` and schedules `DeleteWorldObjects` on `UIScheduler.ScheduleNextFrame` (unscaled time, so it also runs while paused).

`DeleteWorldObjects` [code: AC/ClusterManager.cs:703-741] then, per entry: transfers resources to the parent world at the door (grounded) or to space debris at `clusterLocation` (in flight), destroys the `WorldInventory` and `WorldContainer` components, `Grid.FreeGridSpace(size, position)`, and in `finally` calls `RemoveSaveBlocker`.

Effects for modders:
- `ClusterManager.CanSave` is false while any save blocker is held; `Game.CanSave()` returns it and the save coroutines (`Game`, `SaveLoader`, `SaveScreen`) wait for it [code: AC/Game.cs:875-878, 1894; AC/SaveLoader.cs:812]. `ReorderableBuilding` also takes a blocker during instant module replacement.
- While pending, the rect is still reserved: `BestFit.GetGridOffset(existingWorlds, pendingRemovalWorlds, ...)` treats pending rects as occupied, so a new interior cannot be allocated over one not yet freed [code: AC/BestFit.cs:86-95, AC/Grid.cs:2106].
- Mods that destroy interiors or need to save must respect `CanSave` / use `AddSaveBlocker(description)` + `RemoveSaveBlocker(id)` (id 0 is invalid) around multi-frame work.

## Cluster map (hex starmap)

- `ClusterGrid` (`AC/ClusterGrid.cs`) is a plain class singleton `ClusterGrid.Instance`, created by `ClusterManager` with `numRings` from the cluster layout [code: AC/ClusterManager.cs:206, 220]. Main thread.
- Coordinates: `AxialI` (`FP/AxialI.cs`) struct with `r`, `q` (`R`, `Q`); constants `ZERO`, `INVALID`, six directions (`NORTHWEST (0,-1)`, `NORTHEAST (1,-1)`, `EAST (1,0)`, `SOUTHEAST (0,1)`, `SOUTHWEST (-1,1)`, `WEST (-1,0)`), `ToCube()`, `ToWorld()`. Helpers in `FP/AxialUtil.cs`: `GetRing`, `GetRings`, `GetAllPointsWithinRadius`, `GetDistance`, `IsAdjacent`, `IsWithinRadius`, `SpiralOut`.
- Queries: `IsValidCell`, `GetCellRing`, `IsCellVisible`, `GetCellRevealLevel`, `GetVisibleEntitiesAtCell`, `GetVisibleEntityOfLayerAtCell(cell, EntityLayer)`, `GetEntitiesOfLayerAtCell`, `GetAsteroidAtCell`, `GetEntitiesInRange(center, range)`, `GetPath(start, end, destinationSelector, out failReason, dodgeHiddenAsteroids)`, `GetLocationDescription`, `AddOrGetHexCellInventory(cell)`.
- `EntityLayer`: `Asteroid, Craft, POI, Telescope, Payload, FX, Meteor, Debri, None` [code: AC/EntityLayer.cs].
- `ClusterGridEntity` (`AC/ClusterGridEntity.cs`, abstract `KMonoBehaviour`): serialized `m_location`; abstract `Name`, `Layer`, `AnimConfigs` (list of `AnimConfig { animFile, initialAnim, playMode, ... }`), `IsVisible`, `IsVisibleInFOW` (`ClusterRevealLevel`); virtuals `ShowName`, `ShowProgressBar`, `GetProgress`, `SpaceOutInSameHex`, `ShowPath`, `GetUISprite`. `OnSpawn` registers with `ClusterGrid.Instance.RegisterEntity(this)` and pokes `ClusterMapScreen.Instance` (event `1980521255`) so the map creates a visualizer; `OnCleanUp` unregisters. Setting `Location` fires `ClusterLocationChangedEvent` (event `-1298331547`) on the entity and on `Game.Instance`.
- To put a custom object on the map: subclass `ClusterGridEntity`, implement the abstract members, set `m_location`/`Location`, add `ClusterTraveler` + a `ClusterDestinationSelector` if it moves. Fog of war: `ClusterFogOfWarManager` SMI on `SaveGame.Instance`.
- `ClusterMapScreen` (`AC/ClusterMapScreen.cs`, `KScreen`) keeps `Dictionary<ClusterGridEntity, ClusterMapVisualizer>`; `ShowInSelectDestinationMode(ClusterDestinationSelector)` is the destination picker.

### Space POIs (harvestable and artifact)

Read from U60 code for the test mod (SpacePoiInfo); the mod's extra panel rows ran in game on 2026-11-18 [code: AC/SpacePOISimpleInfoPanel.cs, AC/SimpleInfoScreen.cs, AC/HarvestablePOIStates.cs, AC/HarvestablePOIConfigurator.cs, AC/ArtifactPOIStates.cs, AC/ArtifactPOIConfigurator.cs, AC/ResourceHarvestModule.cs, AC/ClusterGrid.cs].
- Details panel: the "Point of Interest" section of the Status tab is `SpacePOISimpleInfoPanel` (a plain `SimpleInfoPanel`, not a `KMonoBehaviour`), owned by `SimpleInfoScreen.spaceSimpleInfoPOIPanel` and drawn into `SimpleInfoScreen.spacePOIPanel`. `Refresh(CollapsibleDetailContentPanel spacePOIPanel, GameObject selectedTarget)` runs on `OnSelectTarget` and from `SimpleInfoScreen.Sim4000ms` (so not while paused). Rows are `simpleInfoRoot.iconLabelRow` instances with `HierarchyReferences` "Icon" (`Image`), "NameLabel", "ValueLabel" (`LocText`); private fields `massHeader`, `elementRows` (`Dictionary<Tag, GameObject>`), `artifactsSpacer`, `artifactRow`, `rocketRows`. Each refresh rewrites the element rows' ValueLabel and moves artifact rows with `SetAsLastSibling`. `RefreshRocketsAtThisLocation` exists but is never called.
- Vanilla shows "Total Mass Remaining" (`HarvestablePOIStates.Instance.poiCapacity`), each element's weight share as a percent, and the artifact as "Available" or "Collected\nRecharge: {cycles}". Not shown: maximum capacity, refill rate, time to full, element masses, artifact recharge period.
- Harvestable numbers: `configuration.GetMaxCapacity()` and `GetRechargeTime()` (seconds to refill from empty), rolled from `HarvestablePOIType.poiCapacityMin/Max` and `poiRechargeMin/Max` with a seed of world seed + hex position. Refill is in whole steps: on each `GameHashes.NewDay` (from `GameClock`) while below max, `RechargePOI(600)` adds `max * 600 / rechargeTime`, clamped to max. A drillcone (`ResourceHarvestModule`) splits what it takes by element weight / total weight, so element mass = capacity * weight / total.
- Artifact POIs: `ArtifactPOIStates.Instance.poiCharge` runs 0..1, + 600 / rechargeTime per NewDay, only in the `recharging` state (no artifact lying in the hex's `StarmapHexCellInventory`). Charge resets to 0 when an artifact spawns, so a full `GetRechargeTime()` passes after pickup; `RechargeTimeRemaining()` rounds up to whole cycles. `configuration.DestroyOnHarvest()` POIs vanish after their one artifact.
- Fog of war: both POI entities have `IsVisibleInFOW = Peeked`; `ClusterGrid.GetVisibleEntitiesAtCell` (used by the map select tool) returns entities only for fully revealed hexes, so an unrevealed POI cannot be selected. Check with `ClusterGrid.Instance.IsCellVisible(entity.Location)`. There is no separate "analysed" state for space POIs.
- Formatting: `GameUtil.GetFormattedMass(ratePerSecond, TimeSlice.PerCycle)` multiplies by 600 and adds "/cycle"; `GetFormattedCycles` ignores its `formatString` (PITFALLS.md #106).

## Base-game rockets (vanilla, no Spaced Out)

- Modules use `BuildingTemplates.ExtendBuildingToRocketModule(go, vanillaBGAnim, clusterRocket: false)` (plain `RocketModule`); in Spaced Out that helper hides them from the build menu (`ShowInBuildMenu && !FeatureClusterSpaceEnabled()`) [code: AC/BuildingTemplates.cs:144-194].
- `LaunchConditionManager` (`ISim1000ms`, `ISim4000ms`) gathers conditions; `LaunchableRocket` is the launch SM; `CommandModule` is the crew module.
- `SpacecraftManager.instance` (`AC/SpacecraftManager.cs`) holds `List<SpaceDestination> destinations`, registers `Spacecraft` objects (`Spacecraft.MissionState`, `BeginMission`, `ProgressMission`), tracks destination analysis; `StarmapScreen` is the UI. Missions are timers, not hex travel.
- Both systems share `RocketModule` and `ProcessCondition`; `LaunchableRocketCluster` even reuses `Spacecraft.MissionState`.

## DLC gating

- Everything in "Object model", "Rocket interiors" and "Cluster map" requires Spaced Out: configs return `DlcManager.EXPANSION1` from `GetRequiredDlcIds()`. Check at runtime with `DlcManager.FeatureClusterSpaceEnabled()` (= `IsExpansion1Active()`) [code: FP/DlcManager.cs:707-725].
- `RocketModuleCluster.OnSpawn` only registers with a craft when `FeatureClusterSpaceEnabled()`.
- `ExtendBuildingToRocketModuleCluster` asserts `def.RequiredDlcIds` contains `"EXPANSION1_ID"`; `BuildingConfigManager.RegisterBuilding` fills `RequiredDlcIds` from `GetRequiredDlcIds()` before `DoPostConfigureComplete` [code: AC/BuildingConfigManager.cs:60-71].

## Changed in U60

Compared `AC@744825/` vs U60 for Clustercraft, ClusterManager, CraftModuleInterface, RocketModuleCluster, RocketModule, LaunchPad, ClusterGrid, ClusterTraveler, PassengerRocketModule, RocketEngineCluster, ClusterGridEntity, BestFit, NoFreeRocketInterior. Most diff lines are decompiler noise.

- **Interior destruction**: 744825 scheduled `TransferResourcesTo*` and `DeleteWorldObjects(world)` as separate `GameScheduler.ScheduleNextFrame` lambdas and freed grid space immediately. U60 queues a `PendingRocketInteriorDestruction`, frees grid space only after cleanup, reserves the rect in `BestFit`, counts it in `NoFreeRocketInterior`, and holds a save blocker (`ClusterManager.AddSaveBlocker`/`RemoveSaveBlocker`/`CanSave`, `Game.CanSave()`) [code@744825: AC/ClusterManager.cs DestoryRocketInteriorWorld].
- `CraftModuleInterface.RemoveModule` deletes an empty craft next frame via `UIScheduler` (was immediate `DeleteObject`). `LaunchPad` tower rebuild moved from `GameScheduler` to `UIScheduler`.
- `RocketModule` no longer calls `LogicPorts.OnMove()` when moving to space/pad; tag handlers now use `TagChangedEventData` and `GameUtil.SubscribeToTags(this, handler, this, triggerImmediately: true)` (was `false`).
- Event handler style changed from `EventSystem.IntraObjectHandler<T>` to `Action<object, object>` with `Subscribe(hash, handler, this)`; `GameScenePartitioner.Add` calls became `Add_obsolete` (see entity-model.md).
- `RocketModuleCluster`, `RocketModule.FindLaunchConditionManager` use pooled `AttachableBuilding.CollectAttachedBuildings` instead of `GetAttachedNetwork`.

## Not investigated

- `RocketEngineCluster` and `LaunchableRocketCluster` state details (exhaust, heat, radiation, landing animation timing).
- `PassengerRocketModule` crew request/boarding flow and `RoboPilotModule` data banks.
- `CargoBayCluster` transfer rules, `ResourceHarvestModule`, `ArtifactHarvestModule`, `RocketModuleHexCellCollector`, `StarmapHexCellInventory`.
- Rocket interior templates (`StreamingAssets/dlc/expansion1/templates/interiors/`), interior room/oxygen handling.
- Whether `ClusterGrid` exists (with what content) when Spaced Out is off.
- `SelectModuleSideScreen` categories and research gating of module buttons; whether patching `moduleButtonSortOrder` needs anything else.
- Telescopes, meteor showers on the map, `ClusterMapMeteorShower`. POIs: only their capacity/recharge figures and details panel were read (above); POI spawning and placement were not.
- Performance of rockets/cluster code (no project measurements).

## Sources

Decompile (U60): AC/Clustercraft.cs, ClustercraftConfig.cs, CraftModuleInterface.cs, RocketModuleCluster.cs, RocketModule.cs, RocketEngineCluster.cs, LaunchableRocketCluster.cs, LaunchPad.cs, PassengerRocketModule.cs, ClustercraftExteriorDoor.cs, ClusterManager.cs, PendingRocketInteriorDestruction.cs, NoFreeRocketInterior.cs, BestFit.cs, Grid.cs, Game.cs, SaveLoader.cs, ReorderableBuilding.cs, UIScheduler.cs, ClusterGrid.cs, ClusterGridEntity.cs, ClusterTraveler.cs, ClusterDestinationSelector.cs, ClusterMapScreen.cs, EntityLayer.cs, ProcessCondition.cs, BuildingTemplates.cs, BuildingConfigManager.cs, SelectModuleSideScreen.cs, SmallOxidizerTankConfig.cs, SteamEngineClusterConfig.cs, HabitatModuleSmallConfig.cs, FuelTank.cs, OxidizerTank.cs, TUNING/ROCKETRY.cs, SpacecraftManager.cs, Spacecraft.cs, LaunchConditionManager.cs, LaunchableRocket.cs, CommandModule.cs; FP/AxialI.cs, FP/AxialUtil.cs, FP/DlcManager.cs; 2026-11-18 evening: PlanScreen.cs (GetBuildableStateForDef), the test mod leftovers findings and batch 7. Old build: the same rocket/cluster files under AC@744825.
