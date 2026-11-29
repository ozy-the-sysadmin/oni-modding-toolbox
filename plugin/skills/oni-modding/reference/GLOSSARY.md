# Glossary

Build: U60-763325 (public_testing, buildid 26714353). Verified: 2026-11-17; performance/threading/rendering terms
added 2026-11-17 night; runtime and sim-thread terms 2026-11-18; the test mod in-game terms 2026-11-18 afternoon; robots, boosters, delivery trips and skins 2026-11-18 evening. Confidence: high (each entry points to the file that verifies it).
Read this when: you meet an ONI-specific term or class name and need a one-line meaning and where to read more.
Related: file-map.md (where classes live), README.md (index).

## Summary

- Alphabetical. Each entry: term, one-line meaning, then the doc that explains it (and the decompile file when
  useful). `AC/` = Assembly-CSharp, `FP/` = Assembly-CSharp-firstpass in `<refs>\game-src-u60-763796\` (see README "Conventions").
- Units used across the game: time in game-seconds (one cycle = 600 s), mass in kg, temperature in kelvin,
  energy in joules, power in watts, heat in DTU (= joules).

## A-C

- **Amount** - a stored stat with a current value and Min/Max/Delta attributes (Calories, HitPoints, Stress, Age);
  `AmountInstance` per entity. attributes-traits-skills-effects.md (`AC/Klei.AI/Amount.cs`).
- **APIVersion** - `mod_info.yaml` field; must be `2` or DLLs are not loaded. mod-loading-and-packaging.md.
- **archived_versions** - mod subfolders holding alternate builds; the loader picks one by DLC and
  `minimumSupportedBuild`. mod-loading-and-packaging.md.
- **Assets** - static prefab registry (`Assets.GetPrefab(tag)`, `Assets.Prefabs`, anims, sprites). entity-model.md
  (`AC/Assets.cs`).
- **AsyncPathProber** - one worker thread that runs path probes for dupes, rovers and drones, at most 4 work orders
  per frame; critters probe synchronously. navigation-and-pathing.md.
- **Attribute** - base value plus modifiers (Athletics, Insulation, ...); `AttributeInstance` per entity.
  attributes-traits-skills-effects.md.
- **AttributeModifier** - a (attribute id, value, description, is_multiplier) record added by traits, effects,
  equipment. attributes-traits-skills-effects.md.
- **AxialI** - hex coordinate (r, q) on the Spaced Out cluster map. rockets-and-cluster-map.md.
- **Behaviour tag** - tag toggled by a critter monitor (`ToggleBehaviour`) and required by a critter chore;
  cleared with `BehaviourComplete`. rooms-plants-critters.md.
- **Boxed\<T\>** - pooled box used for value-type event payloads; unbox with `Boxed<bool>.Unbox(data)`.
  entity-model.md, PITFALLS.md #51.
- **Brain** - per-entity AI driver (`MinionBrain`, `CreatureBrain`); updated by `BrainScheduler`, 1 dupe brain and 5
  critter brains per rendered frame (measured on 744825). duplicants-brains-chores.md.
- **Bucket / BucketGroup** - scheduler slot list per `UpdateRate`; slot counts 1, 2, 12, 60, 240 for the sim rates.
  frame-loop-and-scheduler.md (`FP/StateMachineUpdater.cs`).
- **BuildingDef** - ScriptableObject describing a building (size, materials, ports, power); its Complete,
  UnderConstruction and Preview prefabs are built from it. db-configs-and-buildings.md (`AC/BuildingDef.cs`).
- **CavityInfo** - a flood-filled region bounded by solid tiles/doors; becomes a Room if at most 128 cells.
  rooms-plants-critters.md.
- **Cell** - an `int` index into the shared grid: `cell = y * Grid.WidthInCells + x`. native-sim-grid-elements.md.
- **CellOffset** - (x, y) offset from an entity's origin cell; U60 APIs take `IReadOnlyList<CellOffset>`.
  navigation-and-pathing.md.
- **ChangeList / build number** - `KleiVersion.ChangeList`, 763612 on the current U60 (763325 before 2026-11-17 20:23);
  written into save headers.
  decompiling.md.
- **Chore** - a unit of work a consumer can perform (`Chore<T>`, `WorkChore<T>`, `FetchChore`), with preconditions.
  duplicants-brains-chores.md.
- **ChoreConsumer** - component on dupes/critters that collects and chooses chores. duplicants-brains-chores.md.
- **ChoreTable** - ordered list of critter behaviour state machines; earlier entries win. rooms-plants-critters.md.
- **ChoreType** - Db resource giving a chore its priority, interrupt priority and chore groups.
  duplicants-brains-chores.md (`AC/Database/ChoreTypes.cs`).
- **CircuitID** - `ushort` id of an electrical network; `ushort.MaxValue` = not connected. power-and-automation.md.
- **Cluster / ClusterManager** - the set of worlds (asteroids and rocket interiors) and its manager singleton.
  worlds-clusters-dlc.md (`AC/ClusterManager.cs`).
- **Clustercraft** - the invisible cluster-map entity that is a Spaced Out rocket. rockets-and-cluster-map.md.
- **Cmps\<T\>** - global registry lists in `Components` (e.g. `Components.LiveMinionIdentities`). entity-model.md.
- **Conduit / ConduitFlow** - pipe simulation per type (`Game.Instance.liquidConduitFlow`, `gasConduitFlow`), stepping
  once per game-second. storage-conduits-conveyor.md.
- **Conduit updater** - `Action<float>` registered with `AddConduitUpdater`, run after each flow step with `dt == 1`.
  storage-conduits-conveyor.md.
- **Content (KMod)** - mod content flags: LayerableFiles, Strings, DLL, Translation, Animation.
  mod-loading-and-packaging.md.
- **CraftModuleInterface** - a rocket's module list and launch-condition evaluator. rockets-and-cluster-map.md.
- **Crop.CropVal** - plant product list plus growth duration; a class with `List<ProductInfo>` in U60.
  rooms-plants-critters.md.

## D-H

- **Db** - the game database singleton (`Db.Get()`), a set of `ResourceSet<T>`s (ChoreTypes, Effects, Techs,
  StatusItems, ...), built in `Db.Initialize`. db-configs-and-buildings.md (`AC/Db.cs`).
- **Def (BaseDef)** - per-prefab state machine configuration added with `AddOrGetDef<T>()`; shared by all instances.
  state-machines.md.
- **Dev mod** - a mod under `mods\Dev` (distribution platform 4); never auto-disabled on crash; logs more.
  mod-loading-and-packaging.md.
- **DetailsScreen** - the selected-object panel that hosts info tabs and side screens. ui-screens-and-side-screens.md.
- **DLC ids** - `""` (base), `EXPANSION1_ID` (Spaced Out), `DLC2_ID` ... `DLC5_ID`; checks in `DlcManager`.
  worlds-clusters-dlc.md (`FP/DlcManager.cs`).
- **Duplicant (dupe, minion)** - colonist; code calls them minions (`MinionIdentity`, `MinionBrain`).
  duplicants-brains-chores.md.
- **Effect** - timed or permanent bundle of attribute modifiers (`Db.Get().effects`, `Effects` component);
  durations in seconds. attributes-traits-skills-effects.md.
- **Element** - a substance definition (solid/liquid/gas, properties) loaded from YAML; `Element.idx` is its index for
  the native sim. native-sim-grid-elements.md.
- **ElementLoader** - loads element YAML and builds the element table. native-sim-grid-elements.md.
- **enabledForDlc** - `mods.json` field listing the DLC contexts (`""`, `"EXPANSION1_ID"`) in which a mod is enabled.
  mod-loading-and-packaging.md.
- **EnergySim200ms** - per-200 ms power callback on generators, batteries and consumers. power-and-automation.md.
- **EntityTemplates** - helpers that build entity prefabs (`CreatePlacedEntity`, `ExtendEntityToBasicCreature`,
  `ExtendEntityToBasicPlant`). db-configs-and-buildings.md, rooms-plants-critters.md.
- **EventSystem / Trigger / Subscribe** - per-object event bus keyed by int hashes (`GameHashes`).
  entity-model.md (`FP/EventSystem.cs`).
- **F (frame cost)** - main-thread ms per frame outside the sim (engine, UI, animation, brains, GC slices); with M1
  gives `fps ≈ (1000 − speed·M1)/F`. performance-and-threading.md.
- **FetchManager / FetchChore** - item delivery matching and the chore that carries items. duplicants-brains-chores.md.
- **Fingerprint (patch target)** - normalised list of a game method's calls, fields and constants, compared per build
  so a patch stands down when Klei changes the method. designing-heavy-features.md §4, PITFALLS.md #72.
- **Fork-join round trip** - cost of one `GlobalJobManager.Run` wake + join: 13-32 µs; split only ≥150-200 µs of work.
  performance-and-threading.md.
- **G0b-jet100 / McBenchU60** - the project's 122-dupe (100 jet suits) stress colony and 40-dupe endgame colony used
  for U60 measurements. performance-and-threading.md.
- **GameClock** - game time and cycles (`GameClock.Instance.GetTime()`, `GetCycle()`). frame-loop-and-scheduler.md.
- **GameComps / KComponents** - struct-of-arrays component managers (e.g. structure temperatures). entity-model.md.
- **GameHashes** - enum of event ids used with `Subscribe`/`Trigger`. entity-model.md (`AC/GameHashes.cs`).
- **GameStateMachine** - Klei's hierarchical state machine framework used by most buildings and creatures.
  state-machines.md.
- **GameTags** - static `Tag` constants (`GameTags.Operational`, `GameTags.Creature`, ...). entity-model.md.
- **GlobalJobManager / JobManager / KWorker** - vanilla fork-join worker pool (core count - 1 threads named KWorker).
  performance-and-threading.md (`FP/JobManager.cs`).
- **Grid** - static class exposing per-cell arrays (element, mass, temperature, world id, ...) backed by native memory.
  native-sim-grid-elements.md (`AC/Grid.cs`).
- **Held save** - a save done while the game is held (sim stopped, frames rendered) with the object walk sliced
  over frames, instead of vanilla's one-frame freeze (a performance mod feature). performance-and-threading.md "Autosave".
- **Hooks (timing hooks)** - profiler patches on many methods; they cost ~20 % of fps, so numbers of record are
  taken with them off. performance-and-threading.md "Measurement pitfalls".
- **HashedString** - string plus precomputed hash used for ids such as port ids and plan categories.
  file-map.md (`FP/HashedString.cs`).

## I-O

- **IBuildingConfig / IEntityConfig / IMultiEntityConfig** - config types discovered by reflection over all
  assemblies; they create prefabs. db-configs-and-buildings.md.
- **IHasDlcRestrictions** - `GetRequiredDlcIds` / `GetForbiddenDlcIds` (+ default `GetAnyRequiredDlcIds`) for DLC
  gating. db-configs-and-buildings.md, PITFALLS.md #8.
- **Incremental GC** - Unity's time-sliced Boehm marking, enabled in U60 by `gc-max-time-slice=3` in `boot.config`.
  performance-and-threading.md.
- **Interrupt priority** - per-ChoreType value a new chore must exceed to replace the current one.
  duplicants-brains-chores.md.
- **ISim200ms, ISim1000ms, IRenderEveryTick, ...** - interfaces a `KMonoBehaviour` implements to be ticked by the
  scheduler at that rate. frame-loop-and-scheduler.md.
- **KAnim / kanim** - Klei's sprite animation format (`*_kanim` names; `KBatchedAnimController`). file-map.md.
- **KMod** - the game's mod loader namespace (`Manager`, `Mod`, `UserMod2`). mod-loading-and-packaging.md.
- **KMonoBehaviour** - Klei's base component (`OnPrefabInit`, `OnSpawn`, `OnCleanUp`, `Subscribe`, `Trigger`).
  entity-model.md (`FP/KMonoBehaviour.cs`).
- **KPlayerPrefs** - Klei's settings store (YAML file); keys such as `AutoResumeSaveFile`. debugging-and-testing.md.
- **KPrefabID** - identity component: `PrefabTag`, `InstanceID`, tag set. entity-model.md (`FP/KPrefabID.cs`).
- **KScreen** - base class of UI screens. ui-screens-and-side-screens.md.
- **KSelectable** - makes an object selectable and holds its status items. ui-screens-and-side-screens.md.
- **KSerialization** - Klei's reflection serializer for saves (`[SerializationConfig]`, `[Serialize]`).
  save-load-and-serialization.md.
- **LayerableFiles** - mod folders (`elements`, `worldgen`, `templates`, `codex`) mounted over StreamingAssets.
  mod-loading-and-packaging.md.
- **Load balancing** - splitting one type's instances across all slots of its update rate
  (`simRenderLoadBalance`). frame-loop-and-scheduler.md.
- **LocString / LocText** - static string field type (keyed into the strings table) / TextMeshPro text component.
  strings-and-localisation.md.
- **Logic clock** - `LogicCircuitManager` 0.1 s tick driven by render frames. power-and-automation.md.
- **LogicEvent / LogicValueChanged** - event fired when a logic port value changes; pooled payload
  `{portID, newValue, prevValue}`. power-and-automation.md.
- **M1** - main-thread sim cost in ms per game-second (`Game.SimEveryTick` inclusive). performance-and-threading.md.
- **Maturity** - plant growth amount. rooms-plants-critters.md.
- **mod.yaml / mod_info.yaml** - mod header (title, description, staticID) / packaging info (APIVersion,
  minimumSupportedBuild, version, DLC lists). mod-loading-and-packaging.md.
- **mods.json** - the mod database in `Documents\Klei\OxygenNotIncluded\mods\` (order, enabledForDlc, crash counts).
  mod-loading-and-packaging.md.
- **Mod safe mode** - a boot with no mods after an interrupted mod load. mod-loading-and-packaging.md.
- **MinionGroupProber** - global per-cell "reachable by some dupe" counter. navigation-and-pathing.md.
- **Morale** - QualityOfLife minus expectation; drives stress. attributes-traits-skills-effects.md.
- **NavGrid / NavType** - movement graph per entity class / how an entity occupies a cell (Floor, Ladder, Hover...).
  navigation-and-pathing.md.
- **Navigator** - movement component; `CanReach`, `GetNavigationCost`, `GoTo`. navigation-and-pathing.md.
- **Notification / Notifier** - top-of-screen alerts and the per-object component that posts them.
  ui-screens-and-side-screens.md.
- **OffsetTracker** - per-workable cache of the cells a dupe may stand on to work it; mutates on read, has
  invalidation holes. navigation-and-pathing.md, PITFALLS.md #71.
- **Operational** - building on/off state and requirement flags; `IsOperational`, `IsActive`, `SetActive`.
  entity-model.md; its `OnSerializing` mutates timers (PITFALLS.md #29).

## P-S

- **PathGrid / probe** - per-navigator flood fill of reachable cells with costs. navigation-and-pathing.md.
- **Personal priority** - per-dupe, per-chore-group 0-5 (0 = disabled); outranks the 1-9 errand priority.
  duplicants-brains-chores.md.
- **PLib** - Peter Han's MIT library (options screens, UI, localisation, lighting...). community-libraries.md.
- **PrimaryElement** - component giving an object its element, mass, temperature and germs. native-sim-grid-elements.md.
- **Prioritizable / PrioritySetting** - player errand priority (1-9 plus class). duplicants-brains-chores.md.
- **Publicizer** - Krafs.Publicizer; compiles against game assemblies with private members made public.
  project-setup-and-harmony.md.
- **ReachabilityMonitor** - per-workable SM that polls `MinionGroupProber` once per game-second and sets
  `GameTags.Reachable`. navigation-and-pathing.md.
- **Read log** - record of every game value a worker read, re-checked on the main thread before its result is used.
  designing-heavy-features.md §3.
- **ResourceSet\<T\>** - a typed collection in `Db`; `new Resource(id, parent)` adds itself. db-configs-and-buildings.md.
- **Ribbon** - 4-bit logic wire (values 0-15). power-and-automation.md.
- **RoomProber** - rebuilds cavities and rooms (`Game.Instance.roomProber`, ISim1000ms). rooms-plants-critters.md.
- **SaveGame** - the colony singleton object, saved first; host for global mod data. save-load-and-serialization.md.
- **SaveLoadRoot** - component that makes an object part of the save. save-load-and-serialization.md.
- **Save version** - `SaveManager.SAVE_MAJOR_VERSION`.`SAVE_MINOR_VERSION`: 7.39 on U60, 7.38 on 744825.
  save-load-and-serialization.md.
- **ScenePartitioner (GameScenePartitioner)** - spatial index of entities by cell and layer; removal is lazy (dirty
  nodes swept once per game-second); main-thread asserts on U60 dev build. entity-model.md, PITFALLS.md #4.
- **Stand down** - a feature switching itself off for the session (foreign patch, changed game method, unknown
  build), leaving vanilla behaviour. designing-heavy-features.md §4.
- **SideScreenContent** - base class of panels shown beside the details screen for a selected object.
  ui-screens-and-side-screens.md.
- **SimDLL** - native C++ simulation library (gas, liquid, heat, element state); talked to via `Sim` and
  `SimMessages`. native-sim-grid-elements.md.
- **SimHashes** - enum of element ids, each equal to `Hash.SDBMLower(elementId)`. native-sim-grid-elements.md.
- **SimMessages** - static P/Invoke wrappers that ask SimDLL to change cells; effects appear after a later sim step.
  native-sim-grid-elements.md.
- **SMI** - state machine instance: the per-entity half of a singleton GameStateMachine (`go.GetSMI<T.Instance>()`).
  state-machines.md.
- **staticID** - stable mod id from `mod.yaml`; also the Harmony id. mod-loading-and-packaging.md.
- **StateMachineController** - component holding an entity's Defs and SMIs. state-machines.md.
- **StatusItem** - a line in an object's status list (and optional notification); Db status item sets.
  ui-screens-and-side-screens.md.
- **StepTheSim / PrepareGameData** - the 200 ms rendezvous with SimDLL that re-points `Grid` arrays and replays sim
  events on the main thread. native-sim-grid-elements.md.
- **Storage** - component holding items; `Store`, `Drop`, `MassStored`. storage-conduits-conveyor.md.
- **StoredItemModifier** - Hide / Insulate / Seal / Preserve applied to stored items. storage-conduits-conveyor.md.
- **STRINGS / Strings** - static LocString tree in `AC/STRINGS/` / the global key-to-text table (`FP/Strings.cs`).
  strings-and-localisation.md.
- **Sub-tick** - one 1/60 game-second sim step; 12 make one 200 ms step. frame-loop-and-scheduler.md.
- **Support building / receptor** - U60 proximity boost system (`SupportBuilding*`, `Database/SupportBuildingBoosts`).
  db-configs-and-buildings.md.

## T-Z

- **Tag** - struct of name and SDBM hash; equality by hash. entity-model.md (`FP/Tag.cs`).
- **Tech / TechItem** - research node / unlockable entry. db-configs-and-buildings.md (`AC/Database/Techs.cs`).
- **Trait** - permanent modifier bundle on a dupe or creature (`Db.Get().CreateTrait`). attributes-traits-skills-effects.md.
- **TUNING** - namespace of static balance constants (BUILDINGS, CREATURES, DUPLICANTSTATS, ...).
  db-configs-and-buildings.md.
- **UpdateRate** - enum: RENDER_EVERY_TICK, RENDER_200ms, RENDER_1000ms, SIM_EVERY_TICK, SIM_33ms, SIM_200ms,
  SIM_1000ms, SIM_4000ms (`FP/UpdateRate.cs`). frame-loop-and-scheduler.md.
- **UserMod2** - a mod's entry class: `OnLoad(Harmony)` (default `PatchAll`), `OnAllModsLoaded`.
  mod-loading-and-packaging.md.
- **Verify mode** - dev-build switch that recomputes vanilla for every n-th skipped case and counts mismatches.
  designing-heavy-features.md §4.
- **Version stamp** - counter bumped by every writer of some data, compared by a reader to know whether its inputs
  changed. designing-heavy-features.md §3.
- **vsync** - always on in this game (`vSyncCount = 1`, no option); costs fps only between ~30 and 60 fps.
  performance-and-threading.md.
- **Workable** - component that defines work on an object (time, attribute converters, skill XP).
  duplicants-brains-chores.md.
- **World / WorldContainer / WorldIdx** - one asteroid or rocket interior; worlds are disjoint rectangles in one grid;
  `Grid.WorldIdx[cell]` gives the world (255 = none). worlds-clusters-dlc.md.

## Performance, threading, patching and rendering terms (added 2026-11-17 night)

Kept apart from the alphabetical list above because most are terms of the modding work, not of the game.

- **Active batch set** - a kanim batch set whose 32x32 chunk overlaps the view + 4 cells (or a UI/Always set); only
  these are uploaded and drawn. kanim-and-rendering.md.
- **AnimEventManager entry** - the per-playing-anim clock that fires sound events and queues `TriggerStop`, on screen
  or not; gameplay depends on it. kanim-and-rendering.md (`AC/AnimEventManager.cs`).
- **AnimQueueComplete** - `GameHashes` event raised by `TriggerStop` when a `Once` anim with an empty queue ends;
  state machines wait on it. kanim-and-rendering.md.
- **bucket / bucketFrames** - an `UpdateBucketWithUpdater<T>` holds the entries of one type and rate; a
  `BucketGroup.bucketFrames` holds one list of buckets per slot, one slot run per sub-tick.
  frame-loop-and-scheduler.md.
- **Bucket swap** - replacing a bucket object inside `bucketFrames` with a wrapper, so the dispatcher calls the
  wrapper while `Add`/`Remove` still reach the original; the safe alternative to patching the generic `Update`.
  frame-loop-and-scheduler.md.
- **Canary (JIT)** - a tiny patched test method used to detect whether inlining or generic sharing bypasses or
  spreads a patch. project-setup-and-harmony.md.
- **CapAtRefresh / 60 fps cap** - vsync off with `targetFrameRate` 60, the alternative to the game's forced vsync.
  performance-and-threading.md.
- **Coarse tick** - running a bucket's entries only every K-th call and delivering the owed time later via
  `lastUpdateTime`. frame-loop-and-scheduler.md.
- **dt-ignoring updater** - a bucket callback whose effect per call does not depend on `dt` (e.g. `ConvertMass`,
  `Transition` checks); calling it less often changes results. frame-loop-and-scheduler.md.
- **Fail closed** - any fingerprint, assembly MVID or foreign-patch mismatch turns a feature off and leaves vanilla
  running. designing-heavy-features.md.
- **Fingerprint (IL token list)** - normalised opcode and member list of a game method, compared at load to detect
  that a patch target changed. project-setup-and-harmony.md.
- **Funnel helper** - a small game method most Unity reads go through (`TransformExtensions.GetPosition`,
  `KPrefabIDExtensions.HasTag`, `KMonoBehaviour.transform`); transpiling it covers every caller.
  unity-api-and-threads.md.
- **Generic boundary** - a call from non-generic code into shared generic code (`GetSMI<T>`, state-machine
  `GoTo`), which Harmony cannot patch per instantiation on Mono. unity-api-and-threads.md.
- **gshared** - Mono's generic code sharing: all reference-type instantiations share one native body.
  project-setup-and-harmony.md.
- **Hand-off** - moving a whole unit of work (a bucket call) to another thread while the owner waits.
  unity-api-and-threads.md.
- **lastUpdateTime** - per-bucket-entry float subtracted from the next call's `dt`; set at registration so the first
  call gets the time since registration. frame-loop-and-scheduler.md.
- **Lockstep hash** - per-frame hash in sections (grid, clock/RNG, entities, state machines) compared across runs of
  one save to prove two execution modes identical. designing-heavy-features.md.
- **m_CachedPtr** - private `UnityEngine.Object` field holding the native pointer; zeroed on destruction, so `==`
  and liveness are managed; the index of exact Unity-read caches. unity-api-and-threads.md.
- **Marshal (synchronous)** - running one call on the parked main thread on behalf of a worker (~2.3 µs on Mono).
  unity-api-and-threads.md.
- **Ortho size** - `orthographicSize`: half the view height in cells (default 10, vanilla maximum 20).
  kanim-and-rendering.md.
- **Park / release** - the main thread blocking while another thread runs a sim chunk (park) and handing it the
  next chunk (release). designing-heavy-features.md.
- **RNG call trace** - an ordered (site, RNG state) log that pins the first divergent random draw between runs.
  designing-heavy-features.md.
- **Sub-tick merge** - running an every-tick bucket once for k sub-ticks with summed `dt`; not exact for movement.
  frame-loop-and-scheduler.md.
- **SYNC window** - the part of a frame where the main thread runs game code while a sim thread is parked; with a sim
  thread it is the fps budget. designing-heavy-features.md.
- **Touch set** - callers of small patched methods that are re-patched so they are re-JITed and stop running a stale
  inlined copy. project-setup-and-harmony.md.
- **UnityException (dev player)** - what the development player throws when a non-thread-safe Unity member is called
  off the main thread; a free detector in development. unity-api-and-threads.md.
- **Visibility chunk** - a 32x32-cell block (`KAnimBatchManager.CHUNK_SIZE`); kanim batching and visibility are
  decided per chunk, so the active area is 3-6x the screen. kanim-and-rendering.md.
- **VisibilityType** - `Default`, `OffscreenUpdate` or `Always` on a kanim controller: whether it updates off screen
  and on which time scale. kanim-and-rendering.md.

Added 2026-11-17 late night:
- **JIT flags (`-O=-gshared,-inline`)** - Mono options set through `mono_jit_parse_options` in `OnLoad`; turn off generic
  sharing and inlining for code JITted afterwards. project-setup-and-harmony.md.
- **MVID** - an assembly's module version id (a GUID that changes with every compile); key token-based tables by it.
  decompiling.md.
- **Normalised method diff** - comparison of every method body of two builds as opcodes plus member names with codegen
  noise removed; 763325 → 763612 showed 15 changed of 97,370. decompiling.md.
- **Render window** - the part of a frame after LateUpdate (canvases, cameras, end-of-frame coroutines, GC slice, vsync
  wait), ~3.1-3.5 ms; not idle engine time. frame-loop-and-scheduler.md.
- **Residual (main-thread calls)** - synchronous calls a sim running off the main thread still has to hand back per
  frame; 746-1,040 measured for the whole ONI sim. whole-sim-threading.md §1 (formerly unity-api-and-threads.md §11).
- **Versioned ancestor chain** - cache validity rule for child transforms: a world value is valid while every ancestor's
  version stamp matches the one recorded at fill time. unity-api-and-threads.md §3.4b.
- **Write-through (shadow)** - a deferred or hooked write whose value is stored in the cache at once, so the next read
  needs no engine call; checked against the engine when the write lands. unity-api-and-threads.md §3.4b.

Added 2026-11-18:
- **Development / release player** - the two `UnityPlayer.dll` variants Unity ships per version; the test branch uses
  the development one (main-thread checks, `MONO_ARGUMENTS`, profiler connection), the live branch the release one.
  mono-runtime-and-jit.md §1.
- **Entry-point census** - Harmony heads on every hookable member of the common UnityEngine types, used to count and
  classify every Unity call a code path makes. whole-sim-threading.md §2.
- **Hand-off (sim thread)** - a synchronous round trip from the sim thread to the main thread (cache miss, needs-immediate
  call); 455 per frame measured on the real sim thread. whole-sim-threading.md §3.
- **Icall** - a Unity internal call (`[MethodImpl(InternalCall)]`, often `*_Injected`): the native end of a managed Unity
  API; members that are icalls themselves have no IL body and cannot carry a Harmony head. whole-sim-threading.md.
- **Managed share** - the fraction of main-thread samples in JIT-compiled code plus the Mono runtime; 74 % on McBenchU60.
  main-thread-time.md.
- **`MONO_ARGUMENTS`** - environment variable the development `UnityPlayer.dll` passes to `mono_jit_parse_options`
  before `mono_jit_init`. mono-runtime-and-jit.md §2.1.
- **`MONO_INLINELIMIT`** - environment variable Mono reads at its first inlining decision; raises the 20-byte IL inline
  limit. mono-runtime-and-jit.md §2.
- **oni-moono** - a third-party (all rights reserved) replacement of Unity's engine and Mono by its own engine on .NET 10
  CoreCLR for ONI, started by a Steam launch option. mono-runtime-and-jit.md §9.
- **Overlap window** - the part of a frame a sim thread can run while the main thread does other work; ~2.4 ms of engine
  work after LateUpdate in the built design. whole-sim-threading.md §4.
- **Pre-loader (`version.dll` proxy)** - a DLL named like a system DLL, placed next to the exe, that runs code before
  UnityPlayer and Mono start and forwards the real exports. mono-runtime-and-jit.md §4.
- **S5 / S3** - the Mono `-O` sets `abcrem,ssa,leaf,sched,aggressive-inlining` (deployed) and
  `leaf,sched,aggressive-inlining` (rejected: slower in game), each with `,-float32`. mono-runtime-and-jit.md §3.
- **Start-up mask** - Unity's Mono optimisation set at launch: Mono's default (0x165169ff) minus `float32`.
  mono-runtime-and-jit.md §2.2.

### Terms added 2026-11-18 (the test mod in game)

- **Care package** - a Printing Pod card offering items or critters instead of a Duplicant (`CarePackageContainer`).
  ui-hud-overlays-and-game-screens.md "Duplicant selection screens".
- **CharacterContainer** - one Duplicant card on the colony-start screen or at the Printing Pod; its data is a
  `MinionStartingStats`. attributes-traits-skills-effects.md "Duplicant generation".
- **Cluster layout (cached vs mutated)** - `SettingsCache.clusterLayouts.clusterCache[id]` is the YAML-loaded layout;
  each new game works on a deep copy made by `WorldgenMixing.DoWorldMixing`. worlds-clusters-dlc.md.
- **Demolior** - the Prehistoric Planet Pack's large impactor: world season `LargeImpactor`, the blaster ruins
  template, the fixed trait `largeImpactorFragmentsAllowed` and the `DemoliorDifficulty` setting. worlds-clusters-dlc.md.
- **DigPlacer** - the prefab of a dig order on a cell (`ObjectLayer.DigPlacer`, a `Diggable`). PITFALLS #172.
- **Fixed traits** - per-world sunlight, cosmic radiation, northern lights and impactor fragments; not saved with the
  world, re-read at colony creation. worlds-clusters-dlc.md, PITFALLS #175.
- **Object layer / tile layer / replacement layer** - the `Grid.Objects[cell, layer]` slots a building claims, and the
  layers that decide what may be built over what. buildings-placement-and-build-menu.md.
- **Settings coordinate** - the shareable seed code `prefix-seed-settings-stories-mixing` (4-6 parts). PITFALLS #176.
- **TileMode** - the Materials overlay (`OverlayModes.TileMode`). ui-hud-overlays-and-game-screens.md.
- **Unstable ground** - loose solids (sand, regolith, snow) that fall as `UnstableGroundManager` objects when
  unsupported. native-sim-grid-elements.md "Falling solids".

### Terms added 2026-11-18 evening (test batches 6-7)

- **Bionic booster** - a `BionicUpgradeComponent` item (`Booster_*`) a Bionic Duplicant installs for attribute bonuses
  and extra perks; 0 W in U60. robots-bionics-and-remote-work.md.
- **Bottler** - the Canister Filler (`GasBottler`) / Bottle Filler (`LiquidBottler`) component that offers its filled
  item for pickup in place. storage-conduits-conveyor.md.
- **Facade / Blueprint (cosmetic)** - a building skin (`BuildingFacade.currentFacade`, a permit id); U60's
  `CopyCosmeticsTool` drags one onto buildings of the same type. buildings-placement-and-build-menu.md.
- **FetchAreaChore** - the chore a Duplicant actually runs for a delivery: one root fetch plus nearby fetches and extra
  stacks gathered in a 9x9 box. duplicants-brains-chores.md "How a delivery trip is decided".
- **Power Bank** - `Electrobank`, a 120 kJ portable battery (DLC3). power-and-automation.md.
- **Remote Worker / Dock / Remote Controller** - the DLC3 robot that works within 12 cells of its dock's row on behalf of
  a Duplicant at a `RemoteWorkTerminal`. robots-bionics-and-remote-work.md.
- **Rover / Biobot / Flydo** - `ScoutRover`, `MorbRover`, `FetchDrone`: robots with `RobotAi`, no `MinionResume`.
  robots-bionics-and-remote-work.md.
- **Stomp group** - `Effect.stompGroup` / `stompPriority`: effects of one group replace or refuse each other.
  attributes-traits-skills-effects.md "Effects".

## Released build, measurement and runtime terms (added 2026-11-19 evening)

- **763796 / released build** - U60 as released on the default Steam branch (buildid 26770249, 2026-11-19): Unity's
  release player, release-compiled game IL, same Mono code as the test builds 763325/763612. mono-runtime-and-jit.md §1b.
- **Release IL / debug IL** - game assemblies compiled with optimisation (`DebuggableAttribute(2)`, no `nop`s, no
  development code) vs the test builds' `DebuggableAttribute(263)` with ~10 % `nop`s. decompiling.md.
- **Relaxed fingerprint level** - a second comparison of a method's normalised body that ignores exactly the
  debug-vs-release Roslyn differences (default initialisers, hoisted locals, closure plumbing, returned 0/1 constants);
  used only when the strict one fails. decompiling.md.
- **Reviewed fingerprint** - a per-build approval (`fp-reviewed.txt`) of a method whose body changed but whose patched
  part was checked by hand to be equivalent. decompiling.md.
- **Pre-loader 1.1.0 / GetProcAddress pass-through** - the `version.dll` proxy's release-player route: a one-shot
  import-table hook that wraps `mono_jit_init_version` to call `mono_jit_parse_options` with the JIT set first.
  Handshake `MCCORE_PRELOAD_O`. mono-runtime-and-jit.md §4b.
- **P / M / V (session N)** - the performance mod + pre-loader / the performance mod alone (applies `-O` at mod load) / vanilla. mono-runtime-and-jit.md §3.1.
- **lean / leanplus / full** - the performance mod 0.13.0 build sets chosen at compile time: freeze removers and tools; plus 8
  borderline speed features; plus 15 features the audit dropped (for comparison). performance-and-threading.md.
- **W** - wall ms per game-second; 1000/speed whenever the game holds its speed, so it cannot rank variants then.
  performance-measuring.md §2.
- **A/A run** - alternating two identical conditions to measure the noise floor of a schedule (σ per block).
  performance-measuring.md §3.
- **Stand-down** - a performance mod feature switching itself off for the session (foreign patch on its targets, missing
  fingerprint, unknown runtime). performance-measuring.md §4.
- **LLVM JIT / mini** - Mono's LLVM-based code generator vs its default one; a rebuilt Mono can use either per method.
  mono-rebuild-llvm.md.
- **JIT walk** - compiling every method of every assembly offline in an embedding host to find compiler crashes before
  a game launch. mono-rebuild-llvm.md §3.
- **Tiering** - compiling with mini first and recompiling hot methods with LLVM in the background (designed, not built).
  mono-rebuild-llvm.md §6.
- **Owner's rule (compromises)** - no change to mechanics or contraption behaviour or timing; the rest case by case.
  compromise-speedups.md.
- **Speed governor** - holding a target fps by lowering game speed (`Time.timeScale`) instead of cutting work.
  compromise-speedups.md §3.
- **Zoom gate / ZoomAnimUpload / ZoomPropTex** - a once-per-frame orthographic-size switch with hysteresis; the performance mod 0.13's
  zoom-out batch-set upload throttle and shading-texture throttle. compromise-speedups.md §4.
- **Class A / B / C (overlap study)** - frame code that can overlap the sim as is / needs a snapshot / writes sim state.
  whole-sim-threading.md §5b.
- **QuitStallFix** - the performance mod's guard against the vanilla unpaused-quit stall, first in `App.OnPreLoadScene`.
  save-load-and-serialization.md "Leaving a colony".

## Not investigated

- Terms specific to areas the docs do not cover in depth: worldgen internals, codex, cosmetics/permits, audio.

## Sources

- The topical files listed per entry (each verifies its terms against the U60 decompile).
