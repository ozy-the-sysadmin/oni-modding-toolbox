# Robots, Bionic boosters and remote work

Build: U60-763325 (public_testing, buildid 26714353) for code; in-game observations on U60-763612 (2026-11-18, the test mod
batch 7, 2560x1440). Written 2026-11-18 evening from the test mod RoverRecharge, RobotBoosters and RemoteWork feature
findings and the batch 7 test results; where a findings file and the test disagreed, the tested fact is written here.
2026-11-19: the RemoteWork rework (second findings pass, code read) and batch 9 (U60-763612, seen in game); later that
day the ladder-climbing attempts (batches 10-11a, failed, climbing switched off) and the worker animation path.
2026-11-20: the cause of the climbing failure (the item faller) and the fix, seen working in batch 14 (U60-763796).
Confidence: high (code paths named below, the measured lines), medium for lines tagged reported.
Read this when: a mod changes Rovers, Biobots, Flydos or Remote Workers, robot batteries or death, Bionic boosters, what
robots may build or carry, or the Remote Worker Dock and Remote Controller.
Related: duplicants-brains-chores.md (chores, preconditions, `WorkChore`), attributes-traits-skills-effects.md (skills,
perks, Bionic generation), power-and-automation.md "Power Banks", buildings-placement-and-build-menu.md "Replacement
construction and construction sites", save-load-and-serialization.md "Extra components and saves",
rockets-and-cluster-map.md, PITFALLS-seen-in-game.md #191, #195, #199, #207-209, #212, PITFALLS-game-logic.md #178,
#201-203, #217.

## Summary

- Rover (`ScoutRover`, Spaced Out) and Biobot (`MorbRover`, any game) come from `BaseRoverConfig.BaseRover`; Flydo
  (`FetchDrone`, DLC3) has its own config; all use `RobotAi` and a `CreatureBrain` in the Duplicant brain group.
- Robots have no `MinionResume`: `HasSkillPerk` fails, and construction sites above tech tier 2 add `IsMinion`, so
  robots never build advanced buildings even with a perk check patched (measured).
- A Rover's battery value **is** saved by the game (measured: 81 144 J before save and after load, with and without
  the test mod).
- Boosters cost 0 W in U60 (code; measured nothing drawn).
- The Remote Worker Dock and Remote Controller never become active: 0 W, and the controller's databank is never consumed
  (code and measured). Remote work has no world check: a controller linked to a dock on another asteroid works.
- Robots empty their first `Storage` at every chore start, as Duplicants do (`RobotAi`, `RoverModifiers`,
  `MinionModifiers` `OnBeginChore`).
- Workables built for Duplicants can break with a robot worker (multitool anims, harvest handlers; PITFALLS #208).
- `Components.Cmps<T>.Register` replays every handler: a second dock makes the first dock list its targets again
  (measured; PITFALLS #178).

## Rovers and Biobots

[code: AC/BaseRoverConfig.cs, AC/RobotBatteryMonitor.cs, AC/RobotAi.cs, AC/DeathMonitor.cs, AC/TUNING/ROBOTS.cs]
- Attributes: Construction, Digging, CarryAmount, Machinery, Athletics (no Strength); converters exist for
  DiggingSpeed / ConstructionSpeed (0.25 per point), MovementSpeed (0.1), MachinerySpeed. Rover: Digging 1, Construction
  1, Athletics 1, carry 200 kg. Biobot: Athletics 3, carry 400 kg. [reported: RobotBoosters findings]
- Trait-disabled chore groups: Basekeeping, Cook, Art, Research, Farming, Ranching, MachineOperating, MedicalAid, Combat,
  LifeSupport, Recreation, Toggle (they dig, build, haul) [code: AC/BaseRoverConfig.cs:43-]. `IsPermittedOrEnabled` needs
  **every** group of a chore type allowed by traits, so they cannot take `RepairFetch` (Basekeeping + Hauling) but do
  take Hauling-only fetches. Measured: robots run `EquipmentFetch` for other robots (a Biobot carried a booster to a
  Rover).
- Battery: `Amounts.InternalChemicalBattery` (Biobot `InternalBioBattery`), shown in joules: max
  `TUNING.ROBOTS.SCOUTBOT.BATTERY_CAPACITY` = 180 000 J, -30 J/s (10 cycles). `RobotBatteryMonitor.Def.canCharge = false`,
  `lowBatteryWarningPercent = 0.2`. While stored in its rocket module a Rover gets effect `ScoutBotCharging` (defined
  in data, not in the decompiled code) [reported].
- `RobotBatteryMonitor` quirks: `NeedsRecharge` is `value <= 0 || GameClock.IsNighttime()`, so a non-charging Rover
  enters `needsRechargeStates` at the first night and stays (`ChargeComplete` also needs daytime and a full battery).
  `BatteryDead` = `!canCharge && value == 0`; `deadBattery.Enter` kills it (`Deaths.DeadBattery`), no exit. The
  instance constructor sets the amount to max, but the saved value is applied after it (measured, Summary).
  [code: AC/RobotBatteryMonitor.cs:38-90]
- Death chain: `DeathMonitor` alive -> `dying_creature` (the `RobotDeathStates` chore: "death" anim, Dead status; it
  triggers `GameHashes.Died` with the robot as data) -> `dead_creature` (adds `GameTags.Dead`, never removed by itself).
  `RobotAi.alive` -(tag Dead)-> `dead`: dead brain, `Deconstructable` enabled, `FallWhenDeadMonitor`, `DropAll` of the
  first `Storage`, deleted only if `Def.DeleteOnDead` (Rover/Biobot false, Flydo true). No way back in vanilla; a
  revival must clear `DeathMonitor`'s death parameter and go to alive, remove `Dead` (and `Corpse`), put `RobotAi` back
  in `alive` and the battery monitor in `drainingStates` [reported: RoverRecharge findings; the mod's revival ran in
  game]. The Biobot subscribes `Died` and queues its own deconstruction.
- A living Rover (fresh or loaded) shows the Deconstruct button: its `Deconstructable` is disabled but spawned, and
  `OnRefreshUserMenu` is reached through `Subscribe`, which ignores the enabled flag [measured: batch 7].
- Dig speed measured on identical Sandstone tiles (hardness 10): Digging 1 = 4.63 / 4.75 game s, Digging 6 = 2.63 s
  (1.8x; the converter alone predicts 2.0x, the rest is fixed pre/post animation) [measured: batch 7].

## What robots can do (skills and construction)

- No `MinionResume`: `ChorePreconditions.HasSkillPerk` returns false when `consumerState.resume` is null, so Rovers
  never dig hardness >= 50 nor build sites with a `requiredSkillPerk`. [code: AC/ChorePreconditions.cs HasSkillPerk]
- Even with that check patched, sites above tech tier 2 carry `IsMinion` (`Constructable.OnPrefabInit`:
  `GetTechTierForItem > 2` -> `requireMinionToWork`). Measured: a Rover with ConveyorBuild granted failed the Conveyor
  Rail's build chore on `IsMinion`; with that precondition removed it built the rail in 4 s. [code:
  AC/Constructable.cs:321-325, AC/WorkChore.cs:134-136]
- `WorkChore` with override anims adds `IsNotARobot` (e.g. Demolishable), so CanDemolish is useless for robots.
- `HasSkillPerk` is `canExecuteOnAnyThread = true`. `Chore.Precondition` is a struct copied into each chore, so
  replacing `ChorePreconditions.instance.HasSkillPerk.fn` must happen right after the instance is built (postfix its
  constructor; `_instance` is lazy and reset by `DestroyInstance`) [reported].
- **Never keep anything in a robot's first `Storage`:** `RobotAi.Instance.OnBeginChore` calls
  `GetComponent<Storage>().DropAll()` on every chore start (Rovers also through `RoverModifiers.OnBeginChore`; Duplicants
  do the same, duplicants-brains-chores.md "Carried items"), `RobotAi.dead` drops it too, and robot carry storages have
  `dropOnLoad = true`. A second `Storage` added by a mod is not dropped, but its items are lost when the mod is removed
  (save-load-and-serialization.md). [code: AC/RobotAi.cs:30-113]

## Sweepy (`SweepBot`) and Sweepy's Dock (`SweepBotStation`)

[code: U60-763796 AC/SweepBotStationConfig.cs:28-50, AC/SweepBotStation.cs, AC/SweepStates.cs, AC/SweepBotConfig.cs,
AC/StorageUnloadMonitor.cs, AC/DeliverToSweepLockerStates.cs; read for the test mod's SweepyDockPorts, not run in game]
- The dock has two `Storage`s: the **first** (`botMaterialStorage`, 25 kg, not clearable) holds the refined metal for a
  new Sweepy; the **second** (`sweepStorage`, 1000 kg, `allowItemRemoval`, `allowClearable`, `FetchCategory.StorageSweepOnly`)
  holds what Sweepy unloads. Both fields are private `[SerializeField]` on `SweepBotStation` (`SetStorages`). Anything
  that requires "the" Storage (`[MyCmpReq] Storage`, e.g. the game's conduit dispensers) gets the material storage.
- Mopped liquid is stored as liquid `SubstanceChunk`s (`LiquidSourceManager.CreateChunk`, temperature and germs kept),
  in the same storage as swept debris. Sweepy mops 10 kg/s while standing in liquid (at most 16 s per stop) and picks up
  at most 10 kg per sweep; its dustbin is its own **second** `Storage` (500 kg). It patrols its floor only
  (`maxProbeRadiusX = 32`, `maxProbeRadiusY = 1`).
- The "empty the dock" errand: every storage change, `SweepBotStation.OnStorageChanged` calls
  `Clearable.MarkForClear(restoringFromSave: false, allowWhenStored: true)` on every item of the sweep storage, so
  Duplicants sweep them out. It is the only caller passing `allowWhenStored` without `restoringFromSave`, which makes a
  `MarkForClear` prefix keyed on those two arguments a cheap way to change it. The same handler plays the dock's
  `"remove"` anim whenever the current anim has finished, and updates the meter.
- Full dock: `DeliverToSweepLockerStates.unloading` moves `min(dustbin, dock.RemainingCapacity())`; anything left sends
  Sweepy to `lockerFull` (react_bored) and back to the dock, in a loop.
- Sweepy docks on the dock's origin cell (bottom-left of the 2x2) and is spawned on the cell to its right. The dock's
  Functional flag `SweepBotStation.dockedRobot` is false while Sweepy is away, so the dock is non-operational (and draws
  none of its 240 W) then.
- The test mod's SweepyDockPorts adds a liquid output at (0,1) and a conveyor output at (1,1) (storage-conduits-conveyor.md
  "Secondary ports").

## Flydo (`FetchDrone`, DLC3)

- Second `Storage` with `storageID = GameTags.ChargedPortableBattery`, `ManualDeliveryKG` (21 kg, `RepairFetch`);
  `RobotElectroBankMonitor` drains the stored Power Bank directly (`Electrobank.RemovePower(j, dropWhenEmpty: true)`) at
  50 J/s against `InternalElectroBank` max 120 000 J (4 cycles per bank); `RobotElectroBankDeadStates` powers back up
  on `OnStorageChange`. Only attribute CarryAmount (400 kg). No disabled chore groups;
  `FetchChore.CanFetchDroneComplete` stops a Flydo delivering to itself. [reported: RoverRecharge/RobotBoosters findings]
- Delivery of a booster to a Flydo: not tested.

## Bionic boosters

[code: AC/BionicUpgradeComponentConfig.cs, AC/BionicUpgradeComponent.cs, AC/Assignable.cs, AC/Database/SkillPerks.cs]
- `BionicUpgradeComponentConfig` (an `IMultiEntityConfig`, DLC3 only) makes ids `Booster_Dig1`, `Booster_Dig2`,
  `Booster_Construct1`, `Booster_Carry1`, `Booster_Research1/2/3`, `Booster_Medicine1`, `Booster_Farm1`,
  `Booster_Ranch1`, `Booster_Cook1`, `Booster_Art1`, `Booster_Pilot1` (Spaced Out), `Booster_PilotVanilla1` (base),
  `Booster_Suits1`, `Booster_Tidy1`, `Booster_Op1`, `Booster_Op2`, `Booster_Mod_Swim`: loose 25 kg items, tags
  BionicUpgrade / MiscPickupable, component `BionicUpgradeComponent : Assignable`. Names carry `<link>` formatting
  (`ProperNameStripLink`).
- **0 W in U60:** every `CreateNewUpgradeComponent` call passes `wattageCost: 0f` (763325 and the installed 763612); the
  wattage plumbing (`BionicBatteryMonitor.WattageModifier`) is still there. Measured: boosters drew nothing.
- Effect (`BionicUpgrade_SkilledWorker`): attribute modifiers and `MinionResume.ApplyAdditionalSkillPerks` for as long
  as installed. Typical: +5 to its attribute, +2 Athletics, plus perks. Dig1: CanDigVeryFirm. Construct1: CanDemolish.
  Carry1: Strength +5 and `IncreasedCarryBionics`. Op2: CanBuildAdvancedPower + ConveyorBuild [reported for Op2].
- `MinionResume.HasPerk` is an exact id match: Dig2's perks (ids `CanDigAbyssalite`, `CanDigDiamondAndObsidan`, plus
  `CanDigCorium` in Spaced Out) do **not** include `CanDigVeryFirm`, so a Bionic with only Dig2 cannot dig hardness
  50-149. [code: AC/BionicUpgradeComponentConfig.cs:158, 237-247; AC/Database/SkillPerks.cs:255-258]
- Crafting: basic boosters (Dig1, Construct1, Carry1, Research1, Medicine1) at the Crafting Station from 2 Power Station
  Tools; the rest at the Soldering Station from 8; Mod_Swim from Suits1 + 4 tools [reported].
- Install: the Bionic itself fetches its assigned booster (`SeekAndInstallBionicUpgradeChore`) into
  `BionicUpgradeStorage`; uninstalling drops it. An assigned booster carries `GameTags.Assigned`.
- **Assignment silently fails** unless three preconditions pass: `OnlyOnBionics`, `HasAvailableSlots` (true when the
  Bionic is the selected object, otherwise needs an unlocked slot that is empty or holds this booster), and the base
  `Assignable` world check (Bionic on the booster's world or its parent). [code: AC/BionicUpgradeComponent.cs:59-60,
  AC/Assignable.cs:132-133; measured: batch 7]

## Remote work (Remote Worker Dock, Remote Controller)

[code: AC/RemoteWorkerDock.cs, AC/RemoteWorkTerminal.cs, AC/RemoteWorkerConfig.cs, AC/RemoteWorker.cs,
AC/RemoteWorkerExperienceProxy.cs, AC/RemoteWorkerCapacitor.cs, AC/RemoteChore.cs; read for the test mod's RemoteWork, which ran
in game]
- Types: `RemoteWorkerDockConfig` ("RemoteWorkerDock", 1x2, plastic, lubricating oil in, Liquid Gunk out),
  `RemoteWorkTerminalConfig` ("RemoteWorkTerminal", 3x3, databanks via `ManualDeliveryKG`, `ElementConverter`
  1/75 kg/s), `RemoteWorkerConfig` (the "RemoteWorker" robot, 200 kg Steel fetched into the dock). Tech `DataScience` /
  `DataScienceBaseGame`.
- Targets implement `IRemoteDockWorkTarget { Chore RemoteDockChore; IApproachable Approachable; }`, registered in
  `Components.RemoteDockWorkTargets` (by world): `RemoteWorkable` (manual generator, oil well), 
  `RemoteDockWorkTargetComponent` (ComplexFabricator; null when `!duplicantOperated`),
  `ManuallySetRemoteWorkTargetComponent` (ice fan, smoker, ranch station, compost, refinery/desalinator emptying,
  analysis stations, hive harvest).
- Range: `RemoteWorkerDock.canWork` = target `Approachable` cell on the dock's own row and `|dx| <= 12`, evaluated once
  per target in `considerProvider` (the `Register` on-add callback); never re-evaluated. Robot movement:
  `WalkerBabyNavGrid` (flat floor only), `maxProbeRadiusX = 12, maxProbeRadiusY = 1`; the PathGrid is sized from these
  in `Navigator.OnPrefabInit`, which reads `NavGridName` and the probe radii, so a prefix there (or a postfix on
  `RemoteWorkerConfig.CreatePrefab`) changes both per instance. Measured: with the probe widened the worker walked 18
  tiles and did a Rock Crusher job in 47.8 / 25.8 game s. [code: AC/RemoteWorkerDock.cs:328-340,
  AC/RemoteWorkerConfig.cs:69-74, AC/Navigator.cs OnPrefabInit]
- Climbing: "RobotNavGrid" (the Rovers' grid, navigation-and-pathing.md "Nav grids by id") would let the robot use
  ladders, but its anim files (`body_comp_default`, `anim_idles_default`, `anim_loco_new`,
  `anim_interacts_remote_work_dock`; not `anim_construction_default`, which Duplicants list second) lack
  `climb_up_2_1`, the anim of RobotNavGrid's 2-tile step-up; every ladder anim is there [seen: batch 9, U60-763612].
- **Climbing works in the test mod since batch 14 (2026-11-19) and is on** (`ClimbingEnabled = true`). The grid is built at
  run time from RobotNavGrid's floor and ladder moves (Floor->Floor 20 kept, 2 replaced; Floor->Ladder 11, Ladder->Floor
  11, Ladder->Ladder 6; `climb_up_2_1` played as `floor_floor_2_1`; 50 moves). In batches 10-11a a robot on it, sent one
  floor up, went down the shaft and then alternated every frame between the bottom ladder cell and the one above in a
  looping `Ladder->Ladder 0,1` move for 300+ game s (PITFALLS #227).
- **Why: the Remote Worker falls like an item.** It has a `Pickupable` and no `Health`. `Pickupable.OnSpawn` sets
  `handleFallerComponents = false` only when the object has `Health` (Duplicants; Rovers get it from `BaseRoverConfig`),
  so the robot keeps the item faller (`GameComps.Fallers`). `FallerComponents` listens to the object's cell changes and
  `OnSolidChanged` adds gravity (`GameComps.Gravities`, -9.8 m/s^2) whenever the cell under the feet
  (`pos.y - offset - 0.1`) is not `Grid.Solid`: never on a floor, but on **every ladder cell** (and the floor above a
  ladder top). Traced: one `AddGravity` per cell crossed going up the shaft, then at the bottom the looping climb (1
  tile/s up) against gravity, landing removing it and the next cell change re-adding it: 155 `AddGravity`, 37 landings,
  1212 frames with gravity, 0 `Navigator.Stop` in 60 s; path, target and state (`controlled.working.do_work`) constant,
  so no watchdog on stalled moves or failed paths fires. The robot has no falling of its own:
  `CreatureFallMonitor.ToggleBehaviour(Falling)` only adds a chore precondition and a tag, and it has no chore table
  for it. [code: AC/Pickupable.cs OnSpawn/AddFaller/OnTagsChanged, AC/FallerComponents.cs, AC/GravityComponents.cs;
  seen: batch 14, A/B with the faller removed in the same session]
- **Fix used (the test mod `RemoteWorkReach.cs`):** for a robot given the climbing grid (chosen in a `Navigator.OnPrefabInit`
  prefix) set `Pickupable.handleFallerComponents = false` there, before `Pickupable.OnSpawn`, so no faller is made; do
  falling yourself on the grid's `NavGrid.OnNavGridUpdateComplete` (called from `Pathfinding.UpdateNavGrids` in
  `Game.Update` every frame with the dirty cells): when a changed cell touches a climbing robot, it is held by a ladder
  at its feet or a floor under them (solid, fake floor, ladder or pole top); held only by the other nav type -> `Stop`,
  snap to the cell, switch nav type; held by nothing -> `Navigator.Stop()` and `GameComps.Gravities.Add(go, 0,
  onLanded)`; on landing remove gravity, set Floor (unless on a ladder), `cachedCell` and `UpdateProbe(true)`.
  Seen in batch 14 (U60-763796): jobs one floor up and two floors down done in 69-91 s with the robot back in its dock
  and 0 gravity frames; a save made mid-ladder reloaded on the climbing grid, nav Ladder, no faller (0.5 s in
  `incapacitated.lost` until the 4 s probe update, as vanilla would); ladder cells removed under or at the robot: it
  re-planned, or fell to the floor in ~1 s, landed and carried on. Dock range shown as y -16..16, no line of sight.
  Duplicants and Rovers are not touched (they have `Health`; code only).
- Movement facts for that work [code: AC/TransitionDriver.cs, AC/RemoteWorkerConfig.cs, AC/CreatureFallMonitor.cs]:
  without override layers a navigator moves at `Navigator.defaultSpeed` on floors and ladders alike (Duplicants and
  Rovers get 3.325 / 2.5 from `BipedTransitionLayer`; the Remote Worker has none, 1 tile/s, and no
  `DoorTransitionLayer`). Its abilities are `CreaturePathFinderAbilities` (only a submerged check); `RemoteWorkerSM`
  updates its 12 x 1 probe every 4000 ms and `CanReachDepot` reads it; `CreatureFallMonitor.ShouldFall` is false while
  moving or while the nav type is valid at the cell. Non-looping moves end only when their animation does
  (navigation-and-pathing.md "Transitions").
- Harvest animation: `StandardWorker.StartWork` plays the workable's work anims only when `workable.GetAnim()` gave no
  multitool smi and the worker `usesMultiTool` and has an `IExperienceRecipient`; then, with `workable.synchronizeAnims`
  (default **true** on every Workable), it plays them on the **workable's** controller and only syncs the worker; same
  switch in `StartPlayingPostAnim` and `StopWork`. Harvestable and Uprootable keep the defaults (`working_pre/loop`) and
  rely on the multitool for the Duplicant. With the multitool stripped for the Remote Worker, the plant was told to play
  `working_pre` (it has none), the robot froze in its last pose and the post wait ran to its 10 s cap; lowering
  `synchronizeAnims` around those three calls for the robot only makes it play the anims itself. [code:
  AC/StandardWorker.cs:409-437]
- The robot also needs a file with `working_*`: its own four files have none, and neither has
  `anim_construction_default_kanim` (48 anims, no `working_*`; PITFALLS #236). `anim_interacts_planttender_kanim` has
  exactly `working_pre/loop/pst` in the same batch group; added to the robot, with `synchronizeAnims` lowered, it played
  `working_loop` (a crouched tending pose) while harvesting [seen: batch 13, launch 3; seen again in a fresh launch
  with the final DLL in batch 14]. A prefix on `StandardWorker.StartWork(StartWorkInfo)` must read the argument
  (`start_work_info.workable`): the method sets `startWorkInfo` in its first statement and `StopWork` nulls it, so
  `GetWorkable()` in the prefix returns null or the previous workable (PITFALLS #237) [code: AC/StandardWorker.cs:316,
  378; seen: batch 13].
- On a Manual Generator the Remote Worker produced 400 W for the whole run; status lines Operating, Wattage 400 W, Heat
  Production, no Athletics bonus line (it has no attribute levels, below) [seen: batch 13].
- A Manual Generator's `RemoteDockChore` is its vanilla `chore` field (the Generate Power errand), so a Remote Worker
  gets that errand only through a dock (power-and-automation.md "Manual Generator"). `ChorePreconditions.IsMinion` is
  `consumerState.resume != null`; the robot has no `MinionResume` of its own (the dock evaluates jobs with the
  operator's resume copied in, above).
- Which workables a robot can take: `Harvestable`, `Uprootable` and `Toggleable` WorkChores pass no override anims, so
  they get no `IsNotARobot`. But `Workable.GetAnim` creates a `MultitoolController.Instance` for any workable with a
  `multitoolContext` (Harvestable, Uprootable) without checking `WorkerBase.UsesMultiTool()`; on the Remote Worker (no
  `SnapOn`, no `Facing`) its start throws inside `StandardWorker.StartWork` (LogError "RemoteWorker does not have
  component SnapOn"), the worker is left `State.Idle` with the workable set, and `Work()` ticks it forever without
  completing. Harvest handlers also assume a Duplicant: `PlantFiberProducer.OnHarvest` (`MinionResume`) and
  `SeedProducer.CropPicked` (`AttributeConverters`) on `Harvestable.completed_by` throw NRE (PITFALLS #208).
  `Harvestable.OnSpawn` does not call `base.OnSpawn()`; `Uprootable` and `Toggleable` go through `Workable.OnSpawn`.
  `Harvestable.chore` exists only while ready and marked; `Toggleable.targets` holds one chore per queued toggle.
  [code: AC/Workable.cs GetAnim, AC/StandardWorker.cs:232-239, AC/Harvestable.cs; seen: batch 9]
- **`Register` replays handlers:** each dock registers `considerProvider` on the same world list, and
  `Cmps<T>.Register` calls the whole `OnAdd` multicast for every existing item, so each later dock (and every dock on
  each load) makes earlier docks add their targets again. Measured: a dock listed its Rock Crusher twice after a second
  dock was built, and again after a reload. [code: AC/Components.cs Cmps.Register; PITFALLS #178]
- Chores: the terminal SM toggles a recurring `RemoteChore` (`RemoteOperate`, MachineOperating, run until complete)
  while linked and operational. `RemoteChore.CollectChores` asks the dock, which evaluates each target chore with the
  robot's `ChoreConsumerState` after copying the operator's `resume` into it: reach is the robot's, perks the
  operator's. `PrepareChore` -> `dock.SetNextChore(terminal, ctx)` claims the dock (`dock.terminal`), `End` clears it, so
  `dock.terminal` is a reliable "a job is in flight" flag. One `RemoteChore` per target job. [reported: RemoteWork
  findings]
- Attributes and XP: `RemoteWorker : StandardWorker` returns the operator's `GetAttributes()` /
  `GetAttributeConverter()` (full operator efficiency); `RemoteWorkerExperienceProxy` discards skill XP and the robot has
  no attribute levels, so the operator gets only passive XP. [code: AC/RemoteWorker.cs:9-24]
- Upkeep: robot capacitor 60 J, -0.1 J/s while controlled, low below 12 J, recharge 7.5 J/s in the dock
  [code: AC/RemoteWorkerCapacitor.cs:51-57]. Oil: the robot's tank holds 20 kg and drains 1/30 kg/s while controlled
  (`RemoteWorkerSM` `TickResources`, turned 1:1 into Liquid Gunk); `RemoteWorkerOilMonitor` only toggles status items
  (low below 4 kg, out at 0): no work penalty in vanilla [code: AC/RemoteWorkerSM.cs:376, AC/RemoteWorkerOilMonitor.cs].
  The controlled state keeps running `TickResources` while the robot is stuck in a job whose operator left [seen].
- Lubricant: elements tagged `LubricatingOil` (`StreamingAssets/elements/liquid.yaml`) are exactly Crude Oil and Phyto
  Oil (Milk Press: 100 kg Slime -> 70 kg Phyto Oil + 30 kg Dirt in 40 s). A loose liquid chunk carries its element's
  `oreTags` (`PrimaryElement` adds them to the KPrefabID), so a `ManualDeliveryKG` or `FetchChore` on
  `GameTags.LubricatingOil` picks up bottles of either [reported: RemoteWork findings, code read].
- Refill trap: `RemoteWorkerDock.WorkerOilRefiller.OnWorkTick` completes only when the robot's tank is full (it returns
  false while `20 - oil > 0`, whatever the dock holds). A robot returning to a dock with no oil stays in
  `uncontrolled.working.fill_oil` for good, `Available == false`, so no `RemoteChore` precondition passes. Vanilla never
  hits it because a dry dock is not operational; a mod that runs the dock without oil must bypass it (PITFALLS #207).
  [code: AC/RemoteWorkerDock.cs:237-253; seen: batch 9]
- The dock needs a power wire, an oil pipe and a gunk pipe to be operational at all (`RequireInputs` /
  `RequireOutputs` from `BuildingLoader`); without pipes it shows NeedLiquidIn / NeedLiquidOut and stops [seen]. Waiving
  them at run time takes three things: the `RequireInputs.RequiresInputConduit` setter (`CheckRequirements`, Sim200ms,
  then sets both flags true); a prefix on `RequireOutputs`' private `UpdateConnectionState(bool force_update)`, which
  sets "output connected" on partitioner changes (`ignoreFullPipe` covers only "pipe has room"); and the
  `ConduitDispenser`'s own Functional flag `output_conduit` (= pipe present), set on every conduit tick:
  `ConduitDispenser.operational = null` stops it touching the flag (and dispensing) (PITFALLS #209).
  [code: AC/RequireInputs.cs, AC/RequireOutputs.cs, AC/ConduitDispenser.cs:115-130; seen: batch 9]
- **Never active:** neither building calls `Operational.SetActive(true)` (checked in the 763612 DLL for the terminal),
  and `EnergyConsumer.WattsUsed` and the converter's default requirement both need Active. Measured (3 jobs): dock and
  controller stayed `IsActive == false`, 0 W each (the crusher drew 240 W), the controller's databank stayed at 20 kg.
  The terminal only needs >= 1/75 kg of databank stored to be operational.
- Making them draw: `Operational.SetActive(true)` has no operational check (`UpdateOperational` only forces inactive
  when operational is lost), and `EnergyConsumer` draws only while active. Measured with the test mod driving `SetActive`
  while a job runs: dock and controller 120 W each, 0 W idle; removing the dock's wire ended the job 1.1 s later.
  [code: AC/Operational.cs, AC/EnergyConsumer.cs; measured: batch 9]
- Throttling the databank converter: `ElementConverter.HasEnoughMassToStartConverting` multiplies the needed mass by
  `GetSpeedMultiplier()`, so `SetWorkSpeedMultiplier(0)` makes it true with an empty storage (the controller would be
  operational without databanks; PITFALLS #217). To stop consumption but keep the "needs input" rule, skip the private
  `ConvertMass` (SIM_1000ms in the `converting` state; its status item shows only while the accumulated rate is > 0).
  [code: AC/ElementConverter.cs]
- Databank supply: the Data Miner (DLC3; 1000 W, 5 kg Plastic per databank, recipe 200 s) runs at
  `EfficiencyRate` 0.6x at >= 325 K up to 5.33x at <= 10 K, linear in building temperature: about 2.9 databanks per
  cycle at 300 K, 4.1 at 273 K, 6.4 at 223 K; it also honours `ComplexFabricator.AddSpeedModifier`.
  [code: AC/DataMiner.cs, AC/DataMinerConfig.cs, AC/ComplexFabricator.cs:377-425]
- Side screen `RemoteWorkTerminalSidescreen` lists `Components.RemoteWorkerDocks.GetItems(world)` plus "nothing"; a click
  sets `FutureDock`, whose setter is `CurrentDock = value` (immediate).
- **No world check anywhere:** `RemoteChore` (on the controller's world) reads the dock's target chores by reference
  and evaluates them with the robot's consumer state, so a controller linked to a dock on another world works in
  vanilla code. Measured without the test mod: a controller linked (from code) to a piped dock on another asteroid ran a job
  there, and no databank was used. [code: AC/RemoteChore.cs; measured: batch 9]
- Test traps (measured): an instant-built dock with default materials is Solid Visco-Gel and melts at once (pass
  Polypropylene, PITFALLS #191); storing the dock's 200 kg of steel from code right after spawn leaves its first
  `FetchList2` open ("Awaiting Delivery: Steel 200 kg" with a worker present); killing a dock from code while its robot
  lives makes `RemoteWorkerSM.States.CanReachDepot` throw NRE every tick (PITFALLS #212).

## Power Banks and robots in rocket interiors

Power Bank capacities, dischargers and the charger: power-and-automation.md "Power Banks". The dischargers and charger
have neither `RocketInteriorBuilding` nor `NotRocketInteriorBuilding`, so they can be built inside a rocket; measured in
a habitat interior (rockets-and-cluster-map.md).

## Bionic stress reactions and the gunk tank [read + measured 2026-11-23, the test mod's BionicStressReactions]

- A new Duplicant's stress reaction is `personality.stresstrait`, copied in `MinionStartingStats.GenerateTraits`
  (`stressTrait`, line ~210, before the Bionic early return); every Bionic personality says `StressShocker`. The trait is
  saved in `Traits`, so changing `stats.stressTrait` before `Apply`/`Deliver` is all a mod needs; saved Duplicants never change.
  `StressShockChore` needs `BionicBatteryMonitor` (`[MySmiReq]`), so Stunner is Bionic-only. [read]
- Overjoyed responses: `JOYTRAITS` = BalloonArtist, SparkleStreaker, StickerBomber, SuperProductive, HappySinger (Yodeler),
  DataRainer (Rainmaker, DLC3), RoboDancer (Flash Mobber, DLC3); copied from `personality.joyTrait` the same way. Bionic
  personalities (CHIP, EDWIREDO, GIZMO: DataRainer; SONYAR, STEELA, ULTI: RoboDancer) all have `stickerType` "". Each joy
  trait's `OnAdd` starts its SM plus a `JoyBehaviourMonitor` (loco anims, expression); `GoToOverjoyed()` forces it for
  `JOY_REACTION_DURATION` 1800 s. DataRainer already uses Super Productive's loco anims on Bionics; Super Productive (gear
  glow, `productive` cheer) and Sparkle Streaker (trail FX) draw correctly on a Bionic. Super Productive's cheer is a
  `SelfEmoteReactable` that lives 1 s and fires on a navigation step: to see it in a test, play
  `Emotes.Minion.ProductiveCheer` as an `EmoteChore`. [read + measured]
- Destructive (`AggressiveChore`), Banshee (`BansheeChore`), Ugly Crier (`UglyCryChore`) and Vomiter (`VomitChore`) run
  unchanged on a Bionic: no calorie/bladder/breath assumption; their tier-one emotes and loco anims draw correctly on the
  Bionic body; `VomitChore` already switches to `anim_bionic_vomit_kanim` (purple stream) and to `LiquidGunk` for Bionics.
  Banshee's `AirConsumptionRate` effects drain the Bionic's oxygen tank (~15 kg of 240 kg per wail measured). [measured, Moono]
- **`VomitChore`'s constructor ignores its `chore_type` argument** and always uses `ChoreTypes.Vomit`: a stress vomit
  (`TRAITS.OnAddStressVomiter` passes `StressVomit`) and a radiation vomit have the same chore type; to tell them apart,
  check the owner's `StressBehaviourMonitor` is in `stressed.tierTwo.actingOut` (the test mod treats all Bionic vomit alike).
  Replacing only `StatesInstance.SpawnVomitLiquid` leaves radiation sickness intact: the vomit state's exit still removes
  min(rads, 20) (measured 50 -> 30). Vomit sources: stress, `RadiationMonitor`, `AstronautTrainingCenter` (`isPositive`). [read + measured]
- Vanilla Bionic vomit makes gunk from nothing (`elementToVomit`, `VOMIT_AMOUNT` 0.9 kg spread over `vomit_loop`; about
  0.72 kg standard / 0.61 kg Bionic actually comes out because the loop ends before its `totalTime` is summed). Tears:
  `TEARS_RATE` 0.04 kg/s for the 18 s `cry_loop` = 0.72 kg, water. [measured]
- Gunk tank: `Amounts.BionicGunk`, capacity `GunkMonitor.GUNK_CAPACITY` 80 kg; filled only by burnt oil
  (`BionicOilMonitor` 200 kg / 6000 s, about 20 kg per cycle) via `OnOilValueChanged`; `GunkMonitor.Instance.SetGunkMassValue`
  sets it and signals the urge states; at 100% `BionicGunkSpillChore` dumps all 80 kg. Gunk from the tank carries
  FoodPoisoning germs, `DISEASE_PER_PEE` (100000) per 80 kg (`ExpellGunk`). [read]
- Test trap: `BionicOilMonitor` turns any drop of the oil amount it sees (`LastOilAmountMassRecorded`) into gunk, so a test
  that sets oil to 0 fills the gunk tank and the Duplicant spills 80 kg; set `LastOilAmountMassRecorded = 0` too. [measured]
- Test trap: forcing stress straight to 100 skips tier two: `StressMonitor` fires `StressedHadEnough` before
  `StressBehaviourMonitor` has entered `stressed`, so the Duplicant stays in tier one. Hold 80 until the behaviour monitor
  is in `stressed`, then 100 (`tools\tests\BionicStressTest.cs`). [measured]

## Not investigated

- Booster delivery to a Flydo; Flydo behaviour with a mod's extra storage.
- Several controllers on one dock beyond the duplicate-target symptom; remote work into a rocket interior (code has no
  world check, not run).
- What `ScoutBotCharging` does (data file, not code).

## Sources

- Decompile (U60-763325): the files named per section, plus `AC/ChorePreconditions.cs`, `AC/Components.cs`,
  `AC/Electrobank.cs`, `AC/SaveLoadRoot.cs`.
- The test mod findings 2026-11-18 (RoverRecharge, RobotBoosters, RemoteWork) and harness batch 7 (`tools\tests\B7Test.cs`,
  `B7NoMod.cs`), U60-763612; 2026-11-19 RemoteWork second pass (`AC/RemoteWorkerSM.cs`, `AC/RemoteWorkerOilMonitor.cs`,
  `AC/RequireInputs.cs`, `AC/RequireOutputs.cs`, `AC/ConduitDispenser.cs`, `AC/ElementConverter.cs`, `AC/Harvestable.cs`,
  `AC/DataMiner.cs`) and batch 9.
