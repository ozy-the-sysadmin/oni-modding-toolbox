# File map: where to look for X

Build: U60-763325 (public_testing, buildid 26714353). Verified: 2026-11-17 (perf rows added in the evening; scheduler, thread and rendering rows at night; robot, delivery, bottler, Power Bank and skin rows 2026-11-18 evening). Confidence: high for paths, medium for
one-line roles (roles come from the topical docs, FINDINGS.md and type names; open the file before relying on a
detail).
Read this when: you know what you want to change but not which class owns it.
Related: decompiling.md (how to get the source), GLOSSARY.md, every topical file.

## Summary

- Paths are relative to the U60 decompile `<refs>\game-src-u60-763796\` (released
  build; first written against 763325; on 2026-11-26 all 279 `AC/`/`FP/` paths below were re-checked to exist there).
  `AC/` = `Assembly-CSharp\`, `FP/` = `Assembly-CSharp-firstpass\`. Types in the global namespace sit at the
  folder root (`AC/Game.cs`); namespaced types sit in a folder per namespace (`AC/Klei.AI/Effect.cs`).
- Every path below was checked to exist in the U60 tree on 2026-11-17.
- Rule of thumb: **FP** holds the foundations (KMonoBehaviour, KPrefabID, Tag, EventSystem, KSerialization,
  scheduler and update buckets, JobManager, CellChangeMonitor, KScreen, Strings, DlcManager, YamlDotNet, ProcGen
  base). **AC** holds everything game-specific (Game, Grid, Sim, buildings, AI, UI screens, KMod, Db, STRINGS,
  TUNING).
- Search tips: one type per file, so `Glob **/<TypeName>.cs` finds it. Nested types live inside their parent's
  file (`StateMachineUpdater+BucketGroup` is in `FP/StateMachineUpdater.cs`). Building configs are
  `AC/<Name>Config.cs` (e.g. `AC/TrampolineConfig.cs`). Name clashes exist: `Tag` (FP root and YamlDotNet),
  `GameHashes` (AC root and `AC/EventSystem2Syntax/`), `Storage` (AC root and `AC/TUNING/STORAGE.cs`).

## Mod platform

| You want | Look at |
|---|---|
| Mod discovery, enable/disable, load order, crash auto-disable | `AC/KMod/Manager.cs`, `AC/KMod/Mod.cs`, `AC/KMod/Label.cs` |
| Loading mod DLLs, calling `UserMod2` | `AC/KMod/DLLLoader.cs`, `AC/KMod/UserMod2.cs`, `AC/KMod/LoadedModData.cs` |
| mod.yaml / mod_info.yaml parsing, content types | `AC/KMod/KModHeader.cs`, `AC/KMod/Content.cs`, `AC/KMod/ModContentCompatability.cs` |
| Local / Steam distribution | `AC/KMod/Local.cs`, `AC/KMod/Steam.cs`, `AC/KMod/IDistributionPlatform.cs` |
| Mod error dialog | `AC/KMod/ModErrorsScreen.cs`, `AC/KMod/Event.cs`, `AC/KMod/EventType.cs` |
| Old-style config discovery, building/entity registration from mods | `AC/LegacyModMain.cs`, `AC/EntityConfigManager.cs`, `AC/BuildingConfigManager.cs` |
| Helpers for mods (plan screen, anims, strings) | `AC/ModUtil.cs` |
| DLC ids and checks | `FP/DlcManager.cs` |
| Build number | `AC/KleiVersion.cs` (`ChangeList`), `AC/BuildWatermark.cs` |
| Startup | `AC/LaunchInitializer.cs`, `AC/Global.cs`, `AC/MainMenu.cs` |
| Crash reporting, error dialogs | `AC/KCrashReporter.cs`, `FP/DebugUtil.cs` |
| Debug hotkeys, dev tools, sandbox | `AC/DebugHandler.cs`, `AC/DevToolManager.cs` (and other `AC/DevTool*.cs`), `AC/SandboxToolParameterMenu.cs` |
| Persistent settings | `FP/KPlayerPrefs.cs`, `FP/Klei/GenericGameSettings.cs` |

## Frame loop, scheduling, threads

| You want | Look at |
|---|---|
| Per-frame order, sim sub-ticks, 200 ms step | `AC/Game.cs` (`Update`, `LateUpdate`, `SimEveryTick`, `UnsafeSim200ms`, `StepTheSim`) |
| Update buckets (every tick / 33 / 200 / 1000 / 4000 ms) | `FP/StateMachineUpdater.cs`, `FP/UpdateBucketWithUpdater.cs` |
| `ISim200ms`-style interfaces and per-rate updaters | `FP/SimAndRenderScheduler.cs` |
| Game clock, cycles, speed, pause | `AC/GameClock.cs`, `AC/SpeedControlScreen.cs` |
| Worker-thread fork-join pool | `FP/JobManager.cs` |
| Async path probing thread | `AC/AsyncPathProber.cs` |
| Cell change notifications | `FP/CellChangeMonitor.cs` |
| Spatial queries (entities by cell/area, layers) | `AC/GameScenePartitioner.cs`, `AC/ScenePartitioner.cs` |
| Animation update and batching | `AC/KBatchedAnimUpdater.cs`, `AC/KBatchedAnimController.cs`, `AC/KAnimControllerBase.cs`, `FP/KAnimFile.cs` |
| Overlay data textures | `AC/PropertyTextures.cs` |
| Worker count, core count | `FP/CPUBudget.cs`, `FP/GlobalJobManager.cs` |
| Anim event (sound) playback, anim clock entries | `AC/AnimEventManager.cs` |
| vsync / frame-rate settings (only Klei's profiling sets them), display mode | `AC/PerformanceCaptureMonitor.cs`, `AC/GraphicsOptionsScreen.cs` |
| Development-build asserts | `FP/DevOnly.cs` |
| Bucket storage, slots, per-entry dt (`BucketGroup.bucketFrames`, `GetFrameTime`, `Entry.lastUpdateTime`) | `FP/StateMachineUpdater.cs`, `FP/UpdateBucketWithUpdater.cs`, `FP/SimAndRenderScheduler.cs` `Schedule` |
| GameComps managers' ticks (falling items, gravity) and the one-shot `FixedUpdate` spawn | `FP/KComponentSpawn.cs`, `FP/KComponents.cs` |
| Main-thread identity and its asserts | `AC/Game.cs` `IsOnMainThread`, `MainThread`; `FP/DevOnly.cs` |
| Tuning files loaded per thread | `FP/TuningSystem.cs` `Load` |
| Movement integration per transition (overshoot, sub-tick quantisation) | `AC/TransitionDriver.cs` `UpdateTransition` |
| Converter that ignores dt (1 s per call) | `AC/ElementConverter.cs` `ConvertMass` |
| Kanim batches per 32x32 chunk, dirty uploads, draw | `FP/KAnimBatchManager.cs`, `FP/KAnimBatch.cs`, `FP/KAnimBatchGroup.cs` (infinite bounds), `AC/World.cs` `LateUpdate` |
| Visible chunk range, view padding | `AC/KBatchedAnimUpdater.cs` `UpdateVisibility`, `AC/Grid.cs` `GetVisibleCellRangeInActiveWorld` |
| Cameras, zoom limits | `AC/CameraController.cs` (`OnPrefabInit`, `OrthographicSize`, `SetMaxOrthographicSize`) |
| What vanilla hides when zoomed out | `AC/NameDisplayScreen.cs`, `AC/AnimEventHandlerManager.cs`, `AC/SoundEvent.cs`, `AC/PropertyTextures.cs` |

Unity-member thread rules, exact Unity-read caches and running game code on workers: unity-api-and-threads.md.
The whole sim on another thread: whole-sim-threading.md. Rendering, visibility and zoom: kanim-and-rendering.md.
Outside the managed code: the Mono runtime `MonoBleedingEdge\EmbedRuntime\mono-2.0-bdwgc.dll`, the player
`UnityPlayer.dll`, `OxygenNotIncluded_Data\boot.config`, Unity's `Managed\UnityEngine.CoreModule.dll` (JIT settings,
pre-loader, GC: mono-runtime-and-jit.md; a rebuilt Mono with the LLVM JIT: mono-rebuild-llvm.md). Where the main
thread's time goes by module and method: main-thread-time.md. How to measure a change: performance-measuring.md.
Speedups that give something up (and the owner's rule): compromise-speedups.md. The released build's decompile is
`<refs>\game-src-u60-763796\`; reference DLLs are in `_refs\managed-764025\` (764025
differs from 763796 only in the build constant and one method) and `_refs\managed-763325\` (test build).

Measured hot spots on U60 (main-thread-ranking.md): dupe monitors (`AC/GasLiquidExposureMonitor.cs`,
`AC/OxygenBreather.cs`, jet suit monitors), `AC/Rottable.cs`, `AC/SuitMarker.cs`, `AC/PlantElementAbsorbers.cs`,
`FP/CellChangeMonitor.cs`, `AC/ScenePartitioner.cs` (Sim1000ms), `AC/AnimEventManager.cs`.

See frame-loop-and-scheduler.md, performance-and-threading.md and designing-heavy-features.md.

## Native sim, grid, elements, worlds

| You want | Look at |
|---|---|
| P/Invoke boundary to SimDLL | `AC/Sim.cs` |
| Messages that change cells (add/remove mass, set temperature, dig) | `AC/SimMessages.cs` |
| Cell arrays and cell math | `AC/Grid.cs` |
| Element definitions and loading (YAML) | `AC/Element.cs`, `AC/ElementLoader.cs`, `AC/SimHashes.cs`; data in `StreamingAssets\elements\` |
| Mass/temperature/germs of an object | `AC/PrimaryElement.cs` |
| Worlds (asteroids, rocket interiors) | `AC/ClusterManager.cs`, `AC/WorldContainer.cs` |
| World generation | `AC/ProcGenGame/WorldGen.cs`, `AC/ProcGenGame/*`, `FP/ProcGen/*`; data in `StreamingAssets\worldgen\` |
| World traits, starmap placement, cluster copy | `FP/ProcGen/SettingsCache.cs` (`GetRandomTraits`), `AC/ProcGenGame/Cluster.cs` (`AssignClusterLocations`), `AC/ProcGenGame/WorldgenMixing.cs` |
| Templates (POIs, starting bases) | `AC/TemplateLoader.cs`, `AC/TemplateClasses/*`; data in `StreamingAssets\templates\` |
| Custom game settings | `AC/Klei.CustomSettings/*` |

See native-sim-grid-elements.md and worlds-clusters-dlc.md.

## Entities, components, state machines, Db

| You want | Look at |
|---|---|
| Base component class and lifecycle | `FP/KMonoBehaviour.cs` |
| Component injection attributes | `FP/MyCmpGet.cs`, `FP/MyCmpReq.cs`, `FP/MyCmpAdd.cs` |
| Prefab identity and tags | `FP/KPrefabID.cs`, `FP/Tag.cs`, `AC/GameTags.cs` |
| Events | `FP/EventSystem.cs`, `AC/GameHashes.cs`, `FP/HashedString.cs` |
| Global component registries | `AC/Components.cs` |
| Struct-of-arrays component managers | `AC/GameComps.cs` |
| Prefab registry | `AC/Assets.cs` |
| Instantiation helpers | `AC/GameUtil.cs`, `FP/Util.cs` |
| Entity creation helpers | `AC/EntityTemplates.cs`, `AC/BuildingTemplates.cs` |
| Building definition | `AC/BuildingDef.cs`, `AC/BuildingConfigManager.cs`, configs `AC/*Config.cs` |
| State machines | `AC/StateMachine.cs`, `AC/GameStateMachine.cs`, `AC/StateMachineComponent.cs` |
| Operational state of buildings | `AC/Operational.cs` |
| Selection, status items on objects | `AC/KSelectable.cs`, `AC/StatusItem.cs` |
| Game database (all resource sets) | `AC/Db.cs`, `AC/Database/*` |
| Tuning numbers | `AC/TUNING/*` (BUILDINGS, CREATURES, CROPS, DUPLICANTSTATS, MATERIALS, DECOR, POWER, ...) |
| Research | `AC/Database/Techs.cs`, `AC/Database/TechItems.cs` |
| Recipes | `AC/ComplexRecipe.cs`, `AC/ComplexFabricator.cs` |
| Placement, object layers, building icons | `AC/BuildingDef.cs` (`IsValidPlaceLocation`, `IsValidBuildLocation`, `GetUISprite`), `AC/ObjectLayer.cs`, `AC/Def.cs`, `AC/BaseUtilityBuildTool.cs` |
| What a building is made of | `AC/Deconstructable.cs` (`constructionElements`) |
| Duplicant generation | `AC/MinionStartingStats.cs`, `AC/TUNING/DUPLICANTSTATS.cs` |

See entity-model.md, state-machines.md, db-configs-and-buildings.md, buildings-placement-and-build-menu.md.

## Duplicants and AI

| You want | Look at |
|---|---|
| Brains and scheduling | `AC/Brain.cs`, `AC/MinionBrain.cs`, `AC/CreatureBrain.cs`, `AC/BrainScheduler.cs` |
| Chore selection | `AC/ChoreConsumer.cs`, `AC/Chore.cs`, `AC/ChoreProvider.cs`, `AC/GlobalChoreProvider.cs` |
| Chore types and priorities | `AC/Database/ChoreTypes.cs`, `AC/Database/ChoreGroups.cs`, `AC/Prioritizable.cs` |
| Fetching | `AC/FetchManager.cs`, `AC/FetchChore.cs` |
| A delivery trip (grouping, extra stacks, remainder) | `AC/FetchAreaChore.cs` (`StatesInstance.Begin`), `AC/FetchOrder2.cs`, `AC/FilteredStorage.cs` |
| Robots (Rover, Biobot, Flydo) | `AC/BaseRoverConfig.cs`, `AC/FetchDroneConfig.cs`, `AC/RobotAi.cs`, `AC/RobotBatteryMonitor.cs`, `AC/RobotElectroBankMonitor.cs` |
| Remote work | `AC/RemoteWorkerDock.cs`, `AC/RemoteWorkTerminal.cs`, `AC/RemoteWorkerConfig.cs`, `AC/RemoteChore.cs` |
| Bionic boosters | `AC/BionicUpgradeComponentConfig.cs`, `AC/BionicUpgradeComponent.cs` |
| What a Duplicant eats | `AC/ClosestEdibleSensor.cs`, `AC/FetchManager.cs` (`FindEdibleFetchTarget`), `AC/Rottable.cs` |
| Dig errands, falling sand | `AC/Diggable.cs`, `AC/DigTool.cs`, `AC/UnstableGroundManager.cs` |
| Work on a building | `AC/Workable.cs` |
| Movement and paths | `AC/Navigator.cs`, `AC/NavGrid.cs`, `AC/PathFinder.cs`, `AC/PathProber.cs`, `AC/AsyncPathProber.cs` |
| Reachability | `AC/MinionGroupProber.cs`, `AC/ReachabilityMonitor.cs` |
| Stand-cell offsets for workables (cached, mutating) | `AC/OffsetTracker.cs`, `AC/OffsetTableTracker.cs` |
| Identity, skills | `AC/MinionIdentity.cs`, `AC/MinionResume.cs`, `AC/Database/Skills.cs`, `AC/Database/SkillPerks.cs` |
| Attributes, amounts, effects, traits, diseases | `AC/Klei.AI/*`, `AC/Database/Attributes.cs`, `AC/Database/Amounts.cs`, `AC/TUNING/TRAITS.cs` |
| Schedules | `AC/ScheduleManager.cs`, `AC/Schedule.cs`, `AC/Database/ScheduleBlockTypes.cs`, `AC/Database/ScheduleGroups.cs`, `AC/ScheduleScreenEntry.cs`, `AC/ScheduleBlockButton.cs` |
| Neural Vacillator (traits from a machine) | `AC/GeneShuffler.cs`, `AC/GeneShufflerConfig.cs`, `AC/GeneShufflerSideScreen.cs` |

See duplicants-brains-chores.md, navigation-and-pathing.md, attributes-traits-skills-effects.md, robots-bionics-and-remote-work.md.

## Building systems

| You want | Look at |
|---|---|
| Storage and items | `AC/Storage.cs`, `AC/Pickupable.cs` |
| Storage capacity and its slider | `AC/Storage.cs` (`capacityKg`), `AC/StorageLocker.cs`, `AC/CapacityControlSideScreen.cs`, `AC/CargoBayCluster.cs` |
| Canister / Bottle Fillers | `AC/Bottler.cs`, `AC/GasBottlerConfig.cs`, `AC/LiquidBottlerConfig.cs` |
| Power Banks | `AC/Electrobank.cs` |
| Building skins, Copy Blueprint | `AC/BuildingFacade.cs`, `AC/CopyCosmeticsTool.cs`, `AC/CosmeticsPanel.cs` |
| Pipes | `AC/ConduitFlow.cs` (+ `ConduitConsumer`, `ConduitDispenser`), `AC/SolidConduitFlow.cs` |
| Element I/O of machines | `AC/ElementConsumer.cs`, `AC/ElementConverter.cs` |
| Power | `AC/CircuitManager.cs`, `AC/EnergySim.cs` |
| Automation | `AC/LogicCircuitManager.cs`, `AC/LogicPorts.cs` |
| Rooms | `AC/RoomProber.cs`, `AC/Database/RoomTypes.cs` |
| Plants | `AC/Growing.cs`, `AC/Crop.cs`, `AC/PlantableSeed.cs` |
| Critters | `AC/CreatureBrain.cs`, `AC/ChoreTable.cs`, `AC/Diet.cs` |
| Rockets (Spaced Out) | `AC/Clustercraft.cs`, `AC/CraftModuleInterface.cs`, `AC/ClusterGrid.cs` |

See storage-conduits-conveyor.md, power-and-automation.md, rooms-plants-critters.md, rockets-and-cluster-map.md.

## UI and text

| You want | Look at |
|---|---|
| Screen base classes | `FP/KScreen.cs`, `AC/KModalScreen.cs` |
| Selected-object panel and side screens | `AC/DetailsScreen.cs`, `AC/SideScreenContent.cs`, `AC/SimpleInfoScreen.cs` |
| Overlays | `AC/OverlayModes.cs`, `AC/OverlayScreen.cs`, `AC/OverlayLegend.cs`, `AC/SimDebugView.cs` |
| Duplicant cards (start screen, Printing Pod) | `AC/CharacterSelectionController.cs`, `AC/CharacterContainer.cs`, `AC/CarePackageContainer.cs`, `AC/ImmigrantScreen.cs` |
| New-game destination screen | `AC/ColonyDestinationSelectScreen.cs`, `AC/DestinationSelectPanel.cs`, `AC/ColonyDestinationAsteroidBeltData.cs`, `AC/AsteroidDescriptorPanel.cs` |
| UI scale, screenshot mode, frame rate | `AC/KCanvasScaler.cs`, `AC/DebugHandler.cs`, `FP/PerformanceMonitor.cs` |
| Notifications | `AC/Notification.cs`, `AC/Notifier.cs`, `AC/NotificationScreen.cs`, `AC/NotificationManager.cs` |
| Colony achievements | `AC/ColonyAchievementTracker.cs`, `AC/ColonyAchievementStatus.cs`, `AC/Database/ColonyAchievements.cs`, `AC/RetiredColonyInfoScreen.cs`, `AC/AchievementWidget.cs` |
| Pause menu | `AC/PauseScreen.cs` |
| Asteroid names, renaming | `AC/AsteroidGridEntity.cs`, `AC/ClusterGridEntity.cs`, `AC/EditableTitleBar.cs`, `AC/DetailsScreen.cs` |
| Build menu, tools, top-right menus | `AC/PlanScreen.cs`, `AC/ToolMenu.cs`, `AC/DragTool.cs`, `AC/ManagementMenu.cs` |
| Right-click / user menu buttons on buildings | `AC/UserMenu.cs` |
| Text components | `AC/LocText.cs` |
| Strings and translation | `FP/Strings.cs`, `AC/LocString.cs`, `AC/Localization.cs`, `AC/STRINGS/*` |
| Value formatting (new namespace in U60) | `AC/KleiFormatters/*` (MassFormatter, TemperatureFormatter, WattageFormatter, ...) |

See ui-screens-and-side-screens.md, ui-hud-overlays-and-game-screens.md, strings-and-localisation.md.

## Save and load

| You want | Look at |
|---|---|
| Serializer and attributes | `FP/KSerialization/*` (`Manager`, `Serializer`, `Deserializer`, `SerializationConfig`, `Serialize`) |
| Per-object save root | `AC/SaveLoadRoot.cs` |
| Whole-save write/read, versions | `AC/SaveManager.cs` (`SAVE_MAJOR_VERSION` 7, `SAVE_MINOR_VERSION` 39 on U60), `AC/SaveLoader.cs` |
| Save header, colony-level state | `AC/SaveGame.cs` |
| Timelapse and colony summary written on save | `AC/Timelapser.cs`, `RetireColonyUtility` (AC) |

See save-load-and-serialization.md.

## Changed in U60

- New files of interest to modders (from the U60 added-files list, decompiling.md): `SupportBuilding*.cs` and
  `Database/SupportBuildingBoosts.cs` (support buildings that boost nearby stations), `Trampoline*.cs`,
  `RecreationWorkable.cs`, `SquirrelAquaticConfig.cs`, `SandboxBuilding*.cs`, `ValidationTests.cs` /
  `IValidationTest.cs`, `ElementTransitionValidations.cs`, `ITurboModeControl.cs`, `IReconstructableState.cs`,
  `PendingRocketInteriorDestruction.cs`, `ConduitDamageFeedback.cs`, `ConduitFlowKAnimVisualizer.cs`,
  `TemplateClasses/TemplateAmountValue.cs` (replaces nested `Prefab.template_amount_value`),
  `KleiFormatters/*`, FP `KleiMemoization/*`, `KleiStringBuilder.cs`, `HotQueue.cs`, `FixedCapacityDeque.cs`.
- Removed: `DiseaseOverlayWidget.cs`, `FabricatorListScreen.cs`, FP `FloatHOTQueue.cs`, FP `RingList.cs`.

## Not investigated

- Roles of the many small `AC/*Config.cs`, `*Monitor.cs` and `*SideScreen.cs` files beyond their names.

## Sources

- Directory listing of the 763325 and 744825 decompiles (2026-11-17); paths re-checked in 763796 (2026-11-26).
- The research project's `FINDINGS.md` section 5 (code map, build 744825; retired, its roles folded in above).
