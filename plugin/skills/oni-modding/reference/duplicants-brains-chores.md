# Duplicant brains, chores and priorities

Build: U60-763325 (public_testing, buildid 26714353). Verified: 2026-11-17. Updated 2026-11-17 night from reports up to test14-caches-subtick.md, and from the test mod work (fetch pinning, suit docks; code read, mod side not run); waiting via `FindNextChore`, pinned-fetch checks, suit-dock re-requests and fetch cancellation added after the test mod review fixes (code read; techniques compiled, not run). 2026-11-18: food choice and dig errands added (code read for the test mod's WasteNot and FallingSand); the test mod features using fetch pinning, suit-dock re-requests, waiting in `FindNextChore` (QueueForSinks, WrangleAndCarry) and these sections all ran in game on U60-763612. 2026-11-18 evening: "How a delivery trip is decided" (the test mod's EfficientSupply; trip sizes measured in game) and a pointer to robots-bionics-and-remote-work.md. 2026-11-19: Conveyor Loaders automation-only by default (measured, batch 8; closes the "request never taken" question); "Carried items" (the test mod's NoDrop, code read) corrects how a Duplicant drops what it carries; later that day (batches 10-11a, seen in game) when an interruption is taken, how to read a delivery's teardown, `WorkChore<T>` and errand re-creation; "Suit docks and checkpoints" moved to storage-deliveries-and-requesters.md. Confidence: high (code paths), medium (mod recipes; exercised by one mod in game, not every edge case).
Read this when: you need to know how a duplicant picks what to do, add a chore type or errand, write a Workable, or patch chore selection.
Related: navigation-and-pathing.md, attributes-traits-skills-effects.md, state-machines.md, entity-model.md, db-configs-and-buildings.md, performance-and-threading.md, frame-loop-and-scheduler.md.

## Summary

- One duplicant brain is re-evaluated per rendered frame (`BrainScheduler`, dupe group `initialProbeCount = 1`), plus 5 critter brains. With N dupes each dupe re-plans roughly every N frames, faster when it just finished a chore (priority queue, served only every other frame). Measured on U60: 0.9 s between decisions at 40 dupes, 7-8 s (p90 15 s) at 122 dupes. [code: AC/BrainScheduler.cs DupeBrainGroup.Tuning; measured: reports/test10-panels-jet.md, U60]
- Pipeline: `BrainScheduler.RenderEveryTick` -> `Brain.UpdateBrain` -> sensors (`Brain.onPreUpdate`) -> `ChoreConsumer.FindNextChore` -> every `ChoreProvider.CollectChores` -> sort by `Chore.Precondition.Context.CompareTo` -> `ChooseChore` -> `ChoreDriver.SetChore`. All on the main thread except an optional parallel pre-filter. [code: AC/Brain.cs, AC/ChoreConsumer.cs FindNextChore]
- Sort key, most significant first: precondition success, `PriorityClass` (idle/basic/high/personalNeeds/topPriority/compulsory), **personal priority (0-5)**, player priority value (1-9), chore type priority, `priorityMod`, `consumerPriority`, lower navigation cost, chore id. Personal priority beats the 1-9 building priority. [code: AC/Chore.cs Precondition.Context.CompareTo]
- Equal-priority build / deconstruct errands therefore go nearest-first from where the dupe stands (ties: newest chore).
  Tile pieces (tiles, ladders, poles) use `OffsetGroups.InvertedStandardTableWithCorners` work cells (dx up to 2 either
  side, standing on top of the piece or, for ladders, inside it), so a row held at one end is taken apart from the held
  end (the rest becomes unreachable) or, by a dupe already on it, under its own feet. Reorder within equal priority by
  adding to `context.cost` in a precondition placed before `CanMoveTo` (sortOrder -1); change where the dupe may stand
  with `Workable.SetOffsetTable` (the reachability tables are cached per def, so cache a filtered copy per original).
  Measured fix: the test mod `SafeRowDeconstruct` (8-tile one-sided row cleared far end first in 13 game s, dupe
  back on the ledge). [code: AC/Deconstructable.cs OnSpawn, AC/OffsetTableTracker.cs, AC/OffsetGroups.cs]
- A dupe that already has a chore switches only to a chore whose `ChoreType.interruptPriority` is strictly higher (top priority / "red alert" class uses `ChoreTypes.TopPriority.interruptPriority`). All ordinary work errands share one interrupt value, so dupes finish an errand before taking another. [code: AC/ChoreConsumer.cs ChooseChore; AC/Database/ChoreTypes.cs ctor]
- `ChoreTypes.Add` is private. To add a chore type, Harmony-postfix the `Database.ChoreTypes` constructor and call `new ChoreType(...)` with `__instance` as parent, then set `interruptPriority` yourself (copy a peer's). See "Adding a chore type".
- For "a dupe goes to my building and works for N seconds" use a `Workable` subclass plus `new WorkChore<MyWorkable>(choreType, this)`. `WorkChore` adds the standard preconditions (reachability, schedule = Work, operational, skill perk, assignment). [code: AC/WorkChore.cs ctor]
- Custom preconditions: `Chore.Precondition { id, description, sortOrder, fn, canExecuteOnAnyThread }`. Set `canExecuteOnAnyThread = true` only if `fn` is safe on a JobManager worker; anything touching Unity objects, `Navigator` costs, schedules or the world must leave it false. [code: AC/Chore.cs DoPreconditions]
- Chores live in per-provider lists keyed by **parent world id**; a dupe only sees chores on its own parent world. Fetch chores live in `GlobalChoreProvider.fetchMap`. [code: AC/ChoreProvider.cs AddChore; AC/GlobalChoreProvider.cs AddChore]

## Where things live (U60 decompile)

| Type | File | Role |
|---|---|---|
| `Brain`, `MinionBrain`, `CreatureBrain` | `AC/Brain.cs`, `AC/MinionBrain.cs`, `AC/CreatureBrain.cs` | per-entity think step; `MinionBrain` sets `MinionPathFinderAbilities`, `CreatureBrain` probes paths synchronously in `onPreUpdate` |
| `BrainScheduler` | `AC/BrainScheduler.cs` | `IRenderEveryTick` component on the Game object (`Game.BrainScheduler`), groups `DupeBrainGroup` (tag `GameTags.DupeBrain`) and `CreatureBrainGroup` (`GameTags.CreatureBrain`) |
| `Sensors`, `Sensor` and subclasses | `AC/Sensors.cs`, `AC/Sensor.cs`, `AC/PickupableSensor.cs`, `AC/PathProberSensor.cs`, `AC/ClosestEdibleSensor.cs`, `AC/SafeCellSensor.cs`, `AC/IdleCellSensor.cs`, `AC/AssignableReachabilitySensor.cs`, `AC/MingleCellSensor.cs`, `AC/BalloonStandCellSensor.cs`, `AC/ToiletSensor.cs`, `AC/ClosestPickupableSensor.cs` | run before each brain update |
| `ChoreConsumer`, `ChoreConsumerState` | `AC/ChoreConsumer.cs`, `AC/ChoreConsumerState.cs` | chore search, personal priorities, urges, chore-group permissions |
| `Chore`, `Chore<T>`, `StandardChoreBase` | `AC/Chore.cs`, `AC/StandardChoreBase.cs` | abstract chore, preconditions, begin/end/cancel |
| `ChorePreconditions` | `AC/ChorePreconditions.cs` | the shared precondition instances (`ChorePreconditions.instance.X`) |
| `ChoreProvider`, `GlobalChoreProvider` | `AC/ChoreProvider.cs`, `AC/GlobalChoreProvider.cs` | chore lists; global provider holds fetches and clearables (sweep) |
| `MultithreadedCollectChoreContext<T>` | `AC/MultithreadedCollectChoreContext.cs` | parallel pre-filter of chores |
| `ChoreDriver` | `AC/ChoreDriver.cs` | state machine that runs the current chore |
| `ChoreType`, `ChoreTypes`, `ChoreGroup(s)` | `AC/ChoreType.cs`, `AC/Database/ChoreTypes.cs`, `AC/Database/ChoreGroups.cs` | `Db.Get().ChoreTypes.X`, `Db.Get().ChoreGroups.X` |
| `PrioritySetting`, `Prioritizable`, `PriorityScreen.PriorityClass` | `AC/PrioritySetting.cs`, `AC/Prioritizable.cs`, `AC/PriorityScreen.cs` | player 1-9 priority and class |
| `WorkChore<T>`, `Workable`, `StandardWorker` | `AC/WorkChore.cs`, `AC/Workable.cs`, `AC/StandardWorker.cs` | work errands |
| `FetchChore`, `FetchList2`, `FetchManager`, `ClearableManager` | `AC/FetchChore.cs`, `AC/FetchList2.cs`, `AC/FetchManager.cs`, `AC/ClearableManager.cs` | delivery and sweeping |
| `ChoreTable` | `AC/ChoreTable.cs` | critter / robot behaviour tables (see rooms-plants-critters.md) |

## How a duplicant picks a chore, end to end

1. **Scheduling.** `Game.LateUpdate` runs render-rate state-machine buckets, which call `BrainScheduler.RenderEveryTick` once per rendered frame (skipped while quitting or loading). For each group it calls `group.RenderEveryTick` then `group.PostRenderEveryTick`. [code: AC/BrainScheduler.cs RenderEveryTick; measured path: reports/phase3-brains-build.md sec. 1.1, 744825]
2. **Which brain.** `BrainGroup.RenderEveryTick` updates up to `InitialProbeCount()` running brains: dupe group 1, critter group 5. The dupe group alternates frames between "serve the priority queue first" and "round-robin only" (`usePriorityBrain` toggled in `BeginBrainGroupUpdate`). A non-running brain consumes an iteration but not the count. Rovers and fetch drones are in the dupe group too. [code: AC/BrainScheduler.cs BrainGroup.RenderEveryTick; reports/phase3-brains-build.md sec. 1.1]
3. **Priority queue.** `BrainScheduler.PrioritizeBrain(brain)` enqueues (FIFO, de-duplicated). Callers: `ChoreDriver` `EndChore` when `ChoreConsumer.prioritizeBrainIfNoChore` is set (RationalAi sets it for dupes), `EatStates`, `ThreatMonitor`, `Trappable`, `RanchStation`, `EntityTemplates`. Because `SetChore` stops the old chore first, every chore switch also re-queues the dupe. [code: AC/ChoreDriver.cs EndChore; reports/phase3-brains-build.md sec. 1.1]
4. **Sensors.** `Brain.UpdateBrain` invokes `onPreUpdate`; `Sensors.OnSpawn` subscribed `UpdateSensors`, which calls `Update()` on each enabled `Sensor`. Dupe sensors are added in `BaseMinionConfig.BaseOnSpawn`: `PathProberSensor` (no-op for async navigators), `SafeCellSensor`, `IdleCellSensor`, `PickupableSensor`, `ClosestEdibleSensor`, `AssignableReachabilitySensor`, `MingleCellSensor`, optional `BalloonStandCellSensor`; `MinionConfig` adds `ToiletSensor`; Bionic dupes add electrobank/oxygen/lubricant sensors. [code: AC/BaseMinionConfig.cs BaseOnSpawn]
5. **Fetch preparation.** `PickupableSensor.Update` calls `GlobalChoreProvider.Instance.UpdateFetches(navigator)` (navigation cost from this dupe to every unclaimed fetch destination on its parent world, sorted, de-duplicated by tag set, then `ClearableManager.CollectAndSortClearables`) and `Game.Instance.fetchManager.UpdatePickups(navigator, worker)` (reachable pickupables per prefab). These results are scratch for this one brain update. [code: AC/PickupableSensor.cs; AC/GlobalChoreProvider.cs UpdateFetches]
6. **Gate.** `Brain.UpdateChores` returns early if the dupe has `GameTags.PreventChoreInterruption`. [code: AC/Brain.cs UpdateChores]
7. **Collect.** `ChoreConsumer.FindNextChore` clears its `PreconditionSnapshot`, calls `consumerState.Refresh()` (re-reads the current `ScheduleBlock`), then for each provider in `providers` calls `CollectChores(consumerState, succeeded, failed)`. Sweepers (`SolidTransferArm`) instead visit `fetchChoreLayer` partitioner entries within reach. [code: AC/ChoreConsumer.cs FindNextChore]
   - `ChoreProvider.CollectChores` first cancels and removes chores whose `provider` is null, then, if the world's list has **more than 48** chores, splits it into blocks of 16 and runs `GlobalJobManager.Run`; otherwise it loops serially. [code: AC/ChoreProvider.cs CollectChores]
   - `GlobalChoreProvider.CollectChores` = base list + `ClearableManager.CollectChores` + the fetch list (parallel above 48 fetches, same scheme). [code: AC/GlobalChoreProvider.cs CollectChores]
   - Each chore builds a `Chore.Precondition.Context` (copies master priority, personal priority, chore type priority) and runs its sorted preconditions. The first failing precondition records `failedPreconditionId`. Preconditions add path cost to `context.cost` (`CanMoveTo` etc.). [code: AC/StandardChoreBase.cs CollectChores; AC/ChorePreconditions.cs CanMoveTo]
8. **Sort and choose.** Succeeded contexts are sorted ascending with `Chore.Precondition.Comparer`; `ChooseChore` scans from the end (best first). With no current chore it takes the best success. With a current chore it takes the best success whose interrupt priority is strictly greater than the current chore's and whose type's `tags` do not overlap the current type's `interruptExclusion`. A chore of class `topPriority` (current or candidate) counts with `ChoreTypes.TopPriority.interruptPriority` instead of its own type's value. [code: AC/ChoreConsumer.cs ChooseChore]
9. **Start.** `Brain` calls `choreConsumer.choreDriver.SetChore(context)` (or triggers event 1485595942 if the dupe has `GameTags.PerformingWorkRequest`). `SetChore` stops the current chore, calls `chore.PrepareChore(ref context)` and sets the driver state machine's `nextChore`; the driver then calls `chore.Begin(context)`, which sets `driver`, starts the chore's SMI and sets the main status item. [code: AC/ChoreDriver.cs SetChore, BeginChore; AC/StandardChoreBase.cs Begin]
10. **End.** The chore SMI stopping with `Status.Success` calls `Succeed` (removes from provider, `onComplete`, `End`, `Cleanup`); any other stop calls `Fail`, which cancels if `runUntilComplete` is false and otherwise only ends it (it stays in the provider for someone else). [code: AC/StandardChoreBase.cs OnStateMachineStop, Fail]

Measured on U60 [measured: reports/test10-panels-jet.md, brains-stage1.md §3.2-3.3, build11-jet-brains.md §3, U60]:
brain updates equal rendered frames exactly (1,929 updates in 1,929 frames), so a dupe decides every N_dupes / fps
seconds: 0.88 s mean at 40 dupes and 45 fps; 6.8-7.8 s mean, p90 13.6-15.4 s, max 16.8 s at 122 dupes and 15-18 fps.
One dupe brain step costs 1.16-1.23 ms (40 dupes) and 1.58-1.99 ms (122 dupes, hooks off), mostly `JobManager`
fork-joins, `CollectChores`, `FetchManager.UpdatePickups` (~0.8 ms: a fork-join over every prefab's offset table,
then `GetOffsets` on the main thread for failures, then the pickup job) and `UpdateFetches`. Extra brain steps cost
more than their own time (see "Brain cadence trade-off" below). `PickupComparerNoPriority` is not a total order and `FindFetchTarget` takes the first in
list order, so any re-ordering changes which item is fetched [code: AC/FetchManager.cs]. See PITFALLS.md #71 for the
offset-tracker cache hole and #80 for cadence.

Measured cost (744825): one dupe brain update ~1.0 ms inclusive on McBench, of which `FetchManager.UpdatePickups` 0.57 ms, `GlobalChoreProvider.UpdateFetches` 0.12 ms, collect + choose ~0.23 ms; `BrainScheduler` 1.3-1.58 ms/frame including 5 critter brains. [measured: reports/phase3-brains-build.md sec. 1.2, 744825; FINDINGS.md sec. 4, 744825]

On the jet colony (U60): sensors 1.22 ms per step, of which `FetchManager.UpdatePickups` 0.96 (two fork-joins, 0.59 of
it waiting); `FindNextChore` ~0.8 (`CollectChores` ~0.6); `SetChore` 0.29. Brain cost grows with colony size: ~1.0 ms
at 40 dupes, 1.4-1.6 at 85-93, 2.36 per step at 122; a budget that admits a step only if `1.25 x step <= budget` never
runs at 1.5 ms. Exact savings found: share `UpdateOffsetTables` across all brain steps of one frame; swap the two
precondition-snapshot buffers instead of `CopyTo`; pick the best chore linearly instead of sorting (the chore comparer
ends in chore id, a total order). Not exact: one batched pickup gather per frame (brain k+1 must see brain k's
`SetChore` reservations); a k-way merge of per-prefab pickup lists (`PickupComparerNoPriority` ties are common and
`FindFetchTarget` takes the first in list order). [measured: reports/structural-options.md §B.1, test5-builds-5-6.md §6,
test10-panels-jet.md; report: reports/brains-stage1.md §1.3]

Who reads the precondition snapshots (U60, both assemblies; matters to any mod that defers the sort or the
`CopyTo`): `preconditionSnapshot` only via `GetLastPreconditionSnapshot` (errands side screen, building errands panel,
dev chore debugger) and `SelectToolHoverTextCard.ShowHoverTextOnHoveredItem` (reads the field directly);
`lastSuccessfulPreconditionSnapshot` only via its three getters. `FindNextChore` callers: `Brain.UpdateChores` and
`SolidTransferArm.Sim` (from `SolidTransferArmBatchUpdater.Finish`, main thread). Swapping the two snapshot objects
instead of `CopyTo` then setting `doFailedContextsNeedSorting = true` gives the same content; only object identity
changes. Measured with such a mod (linear pick, deferred copy, offset-refresh skip): 0 mismatches in 12,203 verified
steps, but the frame's first brain step did not get measurably cheaper (1.75 vs 1.79 ms, 122 dupes) [measured: U60-763325].

Gas/liquid exposure (`GasLiquidExposureMonitor`, ~30 Hz per dupe): `UpdateExposure` reads the cell above the dupe,
`Effects.HasImmunityTo`, the tags `HasSuitTank`/`InTransitTube` and `SuitEquipper.IsWearingAirtightSuit()`. Sealed =
`HasSuitTank` plus an equipped airtight suit, or in a transit tube; exposure then decays at -0.25/s (minor irritation at 8,
major at 15). **An empty suit tank or worn-out suit still counts as sealed**: only the `AirtightSuit` tag and `isEquipped`
are tested. `IsWearingAirtightSuit` walks the equipment slots with one `GetComponent` per slot (~1.8 µs per call) and has
many callers (`OxygenBreather`, `GunkMonitor`, `PeeChore`, `VomitChore`, `Flatulence`, ...); 100 suited dupes cost ~6 ms
per game-second in this monitor alone. A slot's `assignable` changes only through `AssignableSlotInstance.Assign/Unassign`,
so a cache keyed on (proxy, slots list, each slot's assignable by reference) is exact. [code: AC/GasLiquidExposureMonitor.cs
:258, AC/SuitEquipper.cs, 763796; measured: reports/packA-exact-fixes.md §2-3, U60-763325]

### Brain cadence trade-off

Running more dupe brain steps per frame (calling the dupe group's `RenderEveryTick` again, longest-waiting first)
does shorten decision intervals, but faster decisions make dupes busier, and the extra activity costs frame time
elsewhere [measured: reports/brains-stage1.md §3.2-4, build11-jet-brains.md §3, U60]:

| 122 dupes (jet colony), hooks off | fps | F ms/frame | decision interval mean / p90 |
|---|---|---|---|
| one brain per frame (vanilla cadence) | 24.3 | 17.8 | 5.2 / 8.6 s |
| + extra steps, 3 ms/frame cap, 2 s target | 18.4 (-20 %) | 23.3 | 1.9 / 2.75 s |

- 2.8 ms/frame of extra steps raised F by 4.7 ms: about 1.7x the step time, from more `SetChore`, chore starts,
  animation and path work. The fps cost follows the frame model, X / (F + X) with X ≈ 1.7 x extra step time: 15-29 %
  (mean 20 %) in the windows measured. An earlier admission rule reached 2.0 s (from 7.1 s) for -14.6 % fps.
- An extra step costs ~1.0 ms after skipping the per-frame offset refresh that the frame's first step already ran
  (~1.3 ms with vanilla code); the first step costs 1.6-2.0 ms at 122 dupes.
- At 40 dupes the vanilla interval is already ~0.9 s, so there is nothing to gain.
- To keep the cost to 3-4 % fps, only ~0.4 ms of extra steps per frame fit, which shortens the interval at 122 dupes
  from ~5.2 s to ~3.8 s [derived, not measured: reports/brains-stage1.md §4]. Measured once (one 30 s window, jet colony,
  U60-763325): a 0.4 ms/frame cap hit every frame (1.33 steps per frame) cost **−13.8 % fps** (F +2.0 ms for 0.41 ms of
  steps, about 5x, worse than the 1.7x factor) for a mean interval of 4.85 → 4.17 s, p90 unchanged at 8.8 s.
- Consequence for mods: a slow decision interval on big colonies is not free to fix by scheduling alone; the brain
  step and what busier dupes trigger both have to get cheaper. See also PITFALLS.md #80.

## Priorities

### Fields that feed the sort (`Chore.Precondition.Context`)

| Field | Source | Notes |
|---|---|---|
| `masterPriority.priority_class` | `Chore.masterPriority` (from `Prioritizable` if the chore called `SetPrioritizable`) | enum `PriorityScreen.PriorityClass`: `idle=-1, basic, high, personalNeeds, topPriority, compulsory`. Player "red alert" priority (the `!!` button) is `topPriority`. |
| `personalPriority` | `ChoreConsumer.GetPersonalPriority(choreType)` | 0-5, default 3; max over every chore group that contains the type. Set only in the `Context` constructor, not in `Set()`. |
| `masterPriority.priority_value` | player 1-9 | `StandardChoreBase` logs an error outside 1-9; `int.MaxValue` is turned into `topPriority, 2`. |
| `priority` | `ChoreType.priority` (implicit) or `ChoreType.explicitPriority` when `Game.Instance.advancedPersonalPriorities` | implicit priorities start at 10000 and drop by 50 per `Add` unless `skip_implicit_priority_change`; most work errands pass `explicit_priority = 5000`, so with advanced mode on they tie and cost decides [inferred: this is the Priorities screen "proximity" option]. |
| `priorityMod` | `Chore.priorityMod` (`SetPriorityMod`) | e.g. `FetchList2.SetPriorityMod` |
| `consumerPriority` | set by some preconditions | |
| `cost` | added by `CanMoveTo*` preconditions | lower wins |

[code: AC/Chore.cs Context ctor, SetPriority, CompareTo; AC/Database/ChoreTypes.cs Add]

### Personal priorities and permissions

- `ChoreConsumer.SetPersonalPriority(ChoreGroup, int)` clamps to 0-5, stores in the `[Serialize]` `choreGroupPriorities`, recomputes per-type priorities, and `SetPermittedByUser(group, value != 0)`. Constants: `PRIORITY_DISABLED = 0` ... `PRIORITY_VERYHIGH = 5`, `DEFAULT_PERSONAL_CHORE_PRIORITY = 3`. [code: AC/ChoreConsumer.cs]
- `IsPermittedOrEnabled(choreType, chore)`: a type with no groups is always allowed; otherwise at least one group must be user-permitted and no group may be trait-disabled. Traits disable groups through `Trait.disabledChoreGroups` -> `SetPermittedByTraits`. This is the `IsPermitted` precondition. [code: AC/ChoreConsumer.cs IsPermittedOrEnabled; AC/Klei.AI/Trait.cs AddTo]
- Chore groups (`Db.Get().ChoreGroups`): Combat, LifeSupport, Toggle, MedicalAid, Rocketry (only if `DlcManager.FeatureClusterSpaceEnabled()`), Basekeeping, Cook, Art, Research, MachineOperating, Farming, Ranching, Build, Dig, Hauling, Storage, Recreation (not user prioritizable). Each has an associated attribute used for the skill column. Do not assume `Rocketry` is non-null in the base game. [code: AC/Database/ChoreGroups.cs]

### Interrupt priority

`ChoreTypes` ends its constructor by walking a jagged array of 37 rows from most to least urgent and assigning `interruptPriority = 100000, 99900, ...` (one value per row). Row order: Die; Entombed; HealCritical; BeIncapacitated/GeneShuffle/Migrate; BeOffline; DebugGoTo; StressVomit; MoveTo/RocketEnterExit; RecoverBreath (+bionic oxygen critical); ReturnSuitUrgent; UglyCry; BingeEat/BansheeWail/StressShock; WaterDamageZap; ExpellGunk; EmoteHighPriority group (Pee, Vomit, Cough...); MoveToQuarantine; **TopPriority**; RocketControl; Attack; Flee; LearnSkill/UnlearnSkill/Eat/...; oxygen items; TakeMedicine; Heal group; Sleep group; Doctor; Emote/Hug/Fart; Mourn; StressHeal; JoyReaction; Party; RelaxingArt/Relax; Equip group; **one row of 73 work and fetch types**; RecoverWarmth/RecoverFromHeat; ReturnSuitIdle/EmoteIdle; Idle. Any type left at 0 is reported with `Debug.LogError("Interrupt priority missing for: ...")`. [code: AC/Database/ChoreTypes.cs ctor]

Consequences: a dupe on any work errand is never interrupted by another work errand (same row), but is interrupted by eating, sleeping, needs, or anything marked top priority (a top-priority chore uses `TopPriority`'s interrupt value, which outranks the work row). Separately, the `IsMoreSatisfyingEarly` precondition (sortOrder -2) rejects candidates that are not better than the current chore by class, then personal priority, then 1-9 value, then type priority; it is bypassed when the dupe is selected in the UI or the building chore panel is open (then `IsMoreSatisfyingLate`, sortOrder 10000, does the same check last so the hover text shows the full list). [code: AC/ChorePreconditions.cs IsMoreSatisfyingEarly/Late]

## Preconditions

Every `StandardChoreBase` adds: `IsValid` (sortOrder -4, main only), `IsPermitted`, `IsPreemptable` (main only), `HasUrge`, `IsMoreSatisfyingEarly`, `IsMoreSatisfyingLate`, `IsOverrideTargetNullOrMe`. Preconditions are sorted by `sortOrder` lazily (`GetPreconditions`, under a lock). [code: AC/StandardChoreBase.cs ctor, GetPreconditions]

Main-thread-only (`canExecuteOnAnyThread = false`) shared preconditions include: `IsValid`, `IsPreemptable`, `IsAssignedtoMe`, `IsInMyRoom`, `IsChattable`, `IsNotRedAlert`, `IsScheduledTime`, `CanMoveTo`, `CanMoveToDynamicCell(UntilBegun)`, `CanPickup`, `IsAwake`, `NotChoreCreator`, `IsGettingMoreStressed`, `CheckBehaviourPrecondition`, `CanDoWorkerPrioritizable`, `IsBladderFull/NotFull`, `IsRocketTravelling`. Any-thread: `HasUrge`, `IsPermitted`, `IsPreferredAssignable`, `HasSkillPerk`, `IsMinion`, `IsMoreSatisfying*`, `CanMoveToCell`, `IsStanding`, `IsMoving`, `IsOffLadder`, `NotInTube`, `ConsumerHasTrait`, `IsOperational`, `IsFunctional`, `IsNotMarkedFor*`, `IsAllowedByAutomation`, `HasTag`, `DoesntHaveTag`, `IsExclusivelyAvailableWithOtherChores`, `IsNotARobot`, `IsBionic`, ... [code: AC/ChorePreconditions.cs]

How the parallel path works: on a worker thread `DoPreconditions` runs only any-thread preconditions and marks the context `skippedPreconditions` if it met a main-only one; `MultithreadedCollectChoreContext.Finish` then runs the main-only ones serially on the main thread (`FinishPreconditions`). The expensive ones (`IsValid`, `CanMoveTo`, `CanPickup`, `IsScheduledTime`, fetch target availability) are main-only, so parallelism is only a pre-filter. [code: AC/Chore.cs DoPreconditions; AC/MultithreadedCollectChoreContext.cs Finish; FINDINGS.md sec. 5 "Duplicant AI pipeline", 744825]

Writing your own:

```csharp
public static readonly Chore.Precondition HasEnoughJoules = new Chore.Precondition {
    id = "MyMod_HasEnoughJoules",
    description = "Needs power",            // shown in hover text; {Selected}/{Assignee} are substituted
    sortOrder = 0,                           // lower runs earlier; IsValid is -4
    canExecuteOnAnyThread = false,           // touches a component -> main thread
    fn = (ref Chore.Precondition.Context ctx, object data) => ((MyBattery)data).Joules > 100f
};
// in the chore owner, after creating the chore:
chore.AddPrecondition(HasEnoughJoules, myBattery);
```

`ChoreConsumer.AddBehaviourPrecondition(tag, fn, arg)` plus the shared `CheckBehaviourPrecondition` is the hook for consumer-side conditions. [code: AC/ChoreConsumer.cs AddBehaviourPrecondition]

## Adding a chore type

`ChoreType` ctor: `ChoreType(string id, ResourceSet parent, string[] chore_groups, string urge, string name, string status_message, string tooltip, IEnumerable<Tag> interrupt_exclusion, int implicit_priority, int explicit_priority)`. It registers itself with `parent` (via `Resource`), adds itself to each named `ChoreGroup.choreTypes`, creates a `StatusItem` and adds it to `Db.Get().DuplicantStatusItems`. `priority`/`explicitPriority` have private setters; `interruptPriority` has a public setter. [code: AC/ChoreType.cs; FP/Resource.cs ctor]

```csharp
[HarmonyPatch(typeof(Database.ChoreTypes), MethodType.Constructor, typeof(ResourceSet))]
static class ChoreTypes_Ctor_Patch {
    public static ChoreType Polish;
    static void Postfix(Database.ChoreTypes __instance) {
        var peer = __instance.Art;                       // behave like Art for ordering
        Polish = new ChoreType("MyMod_Polish", __instance, new[] { "Basekeeping" }, "",
            "Polish", "Polishing", "This Duplicant is polishing", new Tag[0],
            peer.priority, peer.explicitPriority);
        Polish.interruptPriority = peer.interruptPriority; // REQUIRED: else 0 = can never interrupt, anything interrupts it
    }
}
```

- Use `__instance`, not `Db.Get().ChoreTypes`: the `Db.ChoreTypes` field is assigned only after the constructor returns. `ChoreGroups`, `Urges` and `DuplicantStatusItems` already exist at that point (`Db.Initialize` order). [code: AC/Db.cs Initialize; AC/EntityModifierSet.cs]
- Group ids are strings matching `ChoreGroup.Id` ("Basekeeping", "Hauling", ...); unknown ids are silently ignored (`TryGet`). An empty group list means always permitted and no personal-priority column. [code: AC/ChoreType.cs ctor]
- Urge: pass "" unless the chore satisfies a need (`Db.Get().Urges`); with a non-null urge the `HasUrge` precondition requires the consumer to have it. [code: AC/ChorePreconditions.cs HasUrge]
- Use strings registered with `Strings.Add` / LocString (strings-and-localisation.md).

## Making a Workable and its chore

`Workable` (`AC/Workable.cs`) is the target of `WorkChore<T>`. Lifecycle hooks (all called on the main thread by `StandardWorker`): `OnStartWork(WorkerBase)`, `OnWorkTick(WorkerBase, float dt) -> bool` (return true to finish early), `OnStopWork`, `OnCompleteWork`, `OnAbortWork`, `OnPendingCompleteWork`. [code: AC/Workable.cs; AC/StandardWorker.cs Work]

Work time and speed:
- `workTimeRemaining -= dt` each tick; done when `OnWorkTick` returns true or remaining < 0. Set the duration with `SetWorkTime(seconds)` (sets both `workTime` and `workTimeRemaining`); `OnPrefabInit` copies `GetWorkTime()` into `workTime`. `CompleteWork` resets `workTimeRemaining`; `resetProgressOnStop` resets on stop. [code: AC/Workable.cs WorkTick, SetWorkTime, CompleteWork]
- `StandardWorker.Work(dt)` multiplies dt by `GetEfficiencyMultiplier(worker)` = 1 + attribute converter value (`attributeConverter`, e.g. `Db.Get().AttributeConverters.TidyingSpeed`) + light bonus (`lightEfficiencyBonus`, cell lit above `NO_LIGHT`) + 0.1 in a laboratory room (tag `RoomConstraints.ConstraintTags.ScienceBuilding`) + U60 efficiency boosts, floored at `minimumAttributeMultiplier` (0.5). [code: AC/Workable.cs GetEfficiencyMultiplier]
- Experience: the **unscaled** dt goes to `AttributeLevels.AddExperience(workAttribute.Id, dt, attributeExperienceMultiplier)` if the converter's attribute `IsTrainable`, and to `AddExperienceWithAptitude(skillExperienceSkillGroup, dt, skillExperienceMultiplier)` when `skillExperienceSkillGroup` is set. [code: AC/StandardWorker.cs Work]
- `requiredSkillPerk` (perk id string) makes `WorkChore` add `HasSkillPerk`; `requireMinionToWork` adds `IsMinion`. [code: AC/WorkChore.cs ctor]
- `WorkChore<T>` keeps the target GameObject and resolves `GetComponent<T>()` when needed, so `WorkChore<Workable>`
  works on the **first** Workable of the object (on a building, usually `Deconstructable` or `Repairable`; PITFALLS
  #224). While a Duplicant works, its Main status is the Workable's worker status, set in `OnStartWork` over the chore
  type's status from `Begin` (which shows only on the walk there; PITFALLS #229).
- `StandardChoreBase` with `run_until_complete: true`: an interrupted errand only `End`s (stays offered, `on_end`
  called); completion goes `Succeed` -> removed from the provider -> `onComplete` -> `End` -> `on_end`. Re-create a
  finished errand after `Succeed` has returned, e.g. with `GameScheduler.Instance.ScheduleNextGameTick`
  (`ScheduleNextFrame` is obsolete in U60). Two errands on one Workable do not exclude each other: add
  `ChorePreconditions.IsExclusivelyAvailableWithOtherChores` (with a `List<Chore>`) or a precondition that checks the
  other errand's `driver` and `workable.worker`. [code: AC/StandardChoreBase.cs, AC/GameScheduler.cs, AC/ChorePreconditions.cs]
- Offsets (where the dupe may stand): default `OffsetGroups.Use`; `SetOffsets(CellOffset[])` or `SetOffsetTable(CellOffset[][])`. In U60 `GetOffsets` returns `IReadOnlyList<CellOffset>`. [code: AC/Workable.cs GetOffsets]

`WorkChore<T>` constructor (selected parameters): `chore_type, target, chore_provider = null, run_until_complete = true, on_complete, on_begin, on_end, allow_in_red_alert = true, schedule_block = null, ignore_schedule_block = false, only_when_operational = true, override_anims, is_preemptable = false, allow_in_context_menu = true, allow_prioritization = true, priority_class = basic, priority_class_value = 5, ignore_building_assignment = false, add_to_daily_report = true`. It adds `IsNotTransferArm`, `IsScheduledTime(Work)` unless told otherwise, `CanMoveTo(workable)`, `IsOperational` if the target has `Operational`, `IsNotMarkedForDeconstruction`, `IsNotMarkedForDisable`, `IsAssignedtoMe` if `Assignable`, `IsNotARobot` if override anims are given. A null provider means `GlobalChoreProvider.Instance`. [code: AC/WorkChore.cs; AC/StandardChoreBase.cs ctor]

```csharp
public class PolishWorkable : Workable {
    private Chore chore;
    protected override void OnPrefabInit() {
        base.OnPrefabInit();
        attributeConverter = Db.Get().AttributeConverters.TidyingSpeed;
        attributeExperienceMultiplier = TUNING.DUPLICANTSTATS.ATTRIBUTE_LEVELING.PART_DAY_EXPERIENCE;
        skillExperienceSkillGroup = Db.Get().SkillGroups.Basekeeping.Id;
        skillExperienceMultiplier = TUNING.SKILLS.PART_DAY_EXPERIENCE;
        SetWorkTime(20f);
    }
    protected override void OnSpawn() { base.OnSpawn(); CreateChore(); }
    private void CreateChore() {
        if (chore != null) return;
        chore = new WorkChore<PolishWorkable>(ChoreTypes_Ctor_Patch.Polish, this,
            on_complete: _ => { chore = null; /* reschedule later if needed */ });
    }
    protected override void OnCompleteWork(WorkerBase worker) { /* apply result */ }
    protected override void OnCleanUp() { chore?.Cancel("cleanup"); chore = null; base.OnCleanUp(); }
}
```

For the player's 1-9 priority to apply, the prefab needs a `Prioritizable` with a reference: `go.AddOrGet<Prioritizable>(); Prioritizable.AddRef(go);` (`SetPrioritizable` ignores a `Prioritizable` whose ref count is 0). [code: AC/StandardChoreBase.cs SetPrioritizable; AC/Prioritizable.cs IsPrioritizable]

## Fetching and sweeping

- `FetchChore(choreType, Storage destination, float amount, HashSet<Tag> tags, MatchCriteria criteria, Tag required_tag, Tag[] forbidden_tags = null, ChoreProvider chore_provider = null, ...)`; normally created through `FetchList2(destination, choreType)` + `Add(tag, ...)` + `Submit(on_complete, check_storage_contents)`. [code: AC/FetchChore.cs ctor; AC/FetchList2.cs]
- Fetch chores are not collected like other chores: `GlobalChoreProvider.UpdateFetches` keeps, per tag set, only the best destination for this dupe (priority then cost, `Fetch.IsBetterThan`), then each fetch's `CollectChoresFromGlobalChoreProvider` runs preconditions including target availability against `FetchManager`'s per-update pickup list. [code: AC/GlobalChoreProvider.cs UpdateFetches, CollectChores]
- `FetchManager` (component on the Game object, `Game.Instance.fetchManager`) indexes pickupables per prefab (`FetchablesByPrefabId`), refreshes in `Sim1000ms`, and `UpdatePickups(navigator, worker)` builds the reachable list for one dupe with two JobManager fork-joins. Static helpers: `FetchManager.IsFetchablePickup`, `FindFetchTarget`, `FindEdibleFetchTarget`. [code: AC/FetchManager.cs; reports/phase3-brains-build.md sec. 1.2, 744825]
- Sweep (`Clearable`) chores are generated on the fly by `ClearableManager.CollectChores` from `GlobalChoreProvider.fetches`, registered through `GlobalChoreProvider.RegisterClearable`. [code: AC/ClearableManager.cs] Changed in U60-763612: the sweep sort (`SortedClearable.comparison`) compares `priority_class` first, then `priority_value`, then cost; 763325 compared only `priority_value`, then cost [code: AC/ClearableManager.cs SortedClearable.comparison, same in 763796].
- Every `FetchChore` lives in `GlobalChoreProvider.Instance.fetchMap` (`Dictionary<int, List<FetchChore>>`, key = `chore.gameObject.GetMyParentWorldId()`), not in a provider's ordinary chore lists. [code: AC/GlobalChoreProvider.cs AddChore]
- Pinning a fetch to one item: `FetchChore.IsFetchTargetAvailable` uses `context.data` when it is already set; with a `Pickupable` there it only checks `FetchManager.IsFetchablePickup(that, chore, storage)` plus navigation cost. `FetchChore.PrepareChore` swaps in `new FetchAreaChore(context)`, whose `StatesInstance.Begin` takes `context.data as Pickupable` as the root fetchable, and `FetchAreaChore` calls `Chore.SetOverrideTarget(ChoreConsumer)` on every `FetchChore` it takes (reserving it through the `IsOverrideTargetNullOrMe` precondition). [code: AC/FetchChore.cs, AC/FetchAreaChore.cs, AC/StandardChoreBase.cs]
  `FetchManager.IsFetchablePickup(pickup, chore, destination)` checks amount, mass per unit, chore type, tags, forbidden tags, `MarkedForMove` and source/destination storage priority only. The checks in `FetchableMonitor.Instance.IsFetchable()` (forced unfetchable, entombed, `IsReachable()`, equipped, `StoredPrivate`, `ReservedByCreature`, a creature without `Deliverable`) are normally applied because only items in the fetchable state are in `FetchManager`'s lists; a pickupable passed in `context.data` bypasses them, so check them yourself before pinning (PITFALLS.md #115). [code: AC/FetchManager.cs IsFetchablePickup, AC/FetchableMonitor.cs]
- Building a context by hand: `new Chore.Precondition.Context(chore, consumer.consumerState, false, data)`, then `RunPreconditions()` (on the main thread it runs all of them, main-only ones included), then `IsSuccess()`; rank candidates with `CompareTo` (higher is better; `ChooseChore` walks the sorted list from the end). [code: AC/Chore.cs]

### How a delivery trip is decided (FetchAreaChore)

Read in U60-763325 (IL shape confirmed in 763612) for the test mod's EfficientSupply; the trip sizes below were measured in game
on U60-763612 (batch 6) [code: AC/FetchAreaChore.cs StatesInstance.Begin (~181-310), AC/GlobalChoreProvider.cs,
AC/FetchManager.cs, AC/FetchOrder2.cs].
- One brain update does it all: sensors (`UpdateFetches`, `UpdatePickups`) -> `FindNextChore` -> `SetChore` ->
  `FetchChore.PrepareChore` makes a `FetchAreaChore` -> `StatesInstance.Begin`.
- `UpdateFetches` keeps **one** fetch chore per (destination fetch category, tags hash, chore type): best priority,
  then lowest path cost to its destination. `UpdatePickups` keeps **one** stack per (prefab, tags hash, storage master
  priority): the nearest. So a bigger stack of the same material elsewhere is invisible to `FindFetchTarget`, which takes
  the first passing stack of the merged list. Walking costs 10 path-cost units per floor tile [reported].
- `Begin` fixes the whole trip. If `allowMultifetch`, other fetch chores within radius 3 of the root chore's
  **destination** are grouped (`GatherNearbyFetchChores`). Carry limit = `CarryAmount` (at least 1 kg; whole units for
  `MinTakeAmount` items). Extra stacks come from a **9x9 box whose corner is (root stack x-3, y-3)**, i.e. x-3..x+5,
  y-3..y+5 (asymmetric), loose layer then stored layer, same `PrefabTag` only; it stops at 10 stacks or once the total
  exceeds the carry limit. Loose extras are tag-checked but not passed through `IsFetchablePickup` (stored ones are).
- Measured (vanilla): five 20 kg stacks 6 tiles apart in a line, request 300 kg: 5 trips of 20 kg each; the box missed
  the stacks 6 tiles away.
- Root delivery = min(root `originalAmount`, gathered); grouped chores with the same tags get the rest (max 10
  deliveries). The `Delivery` constructor calls `FetchChore.FetchAreaBegin(amount)` -> `FetchOrder2.OnFetchChoreBegin`,
  which re-issues `originalAmount - amount` **at once** as a new FetchChore: a short trip always leaves a remainder
  errand. `ReservePickupables` reserves in list order and takes the last stack partially (crumbs stay behind).
- Patching it: the visitor is a compiler closure (`<>c__DisplayClass18_0.<Begin>b__0`, fields
  `fetch_amount_available`, `max_carry_weight`, `root_fetchable`, ...); `ReadonlyVisitEntries` is generic, so do not
  patch it, transpile `Begin` [reported: EfficientSupply findings; closure names are compiler-generated and change
  between builds].
- Requesters: `ManualDeliveryKG` requests `capacity - stored` when stored < `refillMass` (`MinimumMass` only feeds the
  "materials unavailable" status); `FilteredStorage` re-requests up to capacity once stored drops 0.5 kg below it
  (storage-deliveries-and-requesters.md "FilteredStorage requests").
- **Conveyor Loaders are automation-only by default** (settled 2026-11-19): `Automatable.automationOnly` is
  `[Serialize] private bool automationOnly = true`, so every new Conveyor Loader (`SolidConduitInbox`) and Conveyor
  Receptacle (`SolidConduitOutbox`) refuses Duplicants until the player ticks **Allow Manual Use**. `FetchChore` adds
  `ChorePreconditions.IsAllowedByAutomation` (`AllowedByAutomation(is_arm)` = `!automationOnly || is_arm`), and
  `GlobalChoreProvider.UpdateFetches` drops automation-only fetches before any precondition runs, which is why the
  loader's request showed neither a failed nor a succeeded context; `Pickupable.CouldBePickedUpByMinion` likewise keeps
  Duplicants from taking items out of an automation-only receptacle. Measured: a spawned loader reports
  `GetAutomationOnly() == true`; unticked, an idle permitted Duplicant made 0 trips in 40 game s; after
  `SetAutomationOnly(false)` it delivered at once (no the test mod, no the performance mod involved). [code: AC/Automatable.cs,
  AC/ChorePreconditions.cs:673, AC/FetchChore.cs:397-401, AC/Pickupable.cs:349; measured: batch 8] (PITFALLS #204)
- Measured with Allow Manual Use on and the loader drained through its rail at 5 kg/s: one Duplicant 26 tiles away
  kept it supplied for 150 game s; with the test mod's EfficientSupply's bin top-up 100 kg, 9 trips of 100 kg (request closes
  at 980 kg, reopens at 900 kg); with the vanilla rule, 29 trips of 20-40 kg. Neither ran dry. [measured: batch 8]
- More FetchAreaChore facts [code: AC/ChoreDriver.cs SetChore, AC/FetchAreaChore.cs, AC/FetchChore.cs, AC/FetchManager.cs,
  AC/GlobalChoreProvider.cs; read for the test mod's NoDrop, not run]:
  - `ChoreDriver.SetChore` stops the current chore synchronously (`StopChore` -> `EndChore` -> `Fail`); a
    `FetchAreaChore` is `run_until_complete: false`, so it is cancelled and `End` -> `smi.End()` calls `Delivery.Cleanup`
    -> `FetchChore.FetchAreaEnd(null, null, false)`, which clears `overrideTarget` and fails the FetchChore (reopened if
    run-until-complete). In a `SetChore` prefix, `GetCurrentChore()` and `fac.smi.deliveries[0].chore` are still the
    interrupted errand.
  - With `fetchables` empty after `StatesInstance.Begin`, `ReservePickupables` reserves nothing, `SetupFetch` goes
    straight to `delivering.next`, and `SetupDeliverables` takes every item already in the fetcher's storage: a clean
    way to make a FetchAreaChore deliver what is in hand.
  - A FetchChore context whose `data` is an item in the Duplicant's own storage passes `IsFetchTargetAvailable`
    (`IsFetchablePickup` has no "stored in a minion" test); its cost uses the item's `cachedCell`, which for a carried
    item is still the pickup cell until `Pickupable.UpdateCachedCellFromStoragePosition()`.
  - A FetchChore with `overrideTarget` set but no `driver` still enters `UpdateFetches` and can win its tag-set
    de-duplication, hiding equivalent errands from other Duplicants: do not park an `overrideTarget` on an idle fetch as a
    "reservation" (PITFALLS #222).
- Test traps: a Bionic Duplicant out of power runs `BeOffline` and does no errands; use a standard Duplicant
  (`Amounts.Calories.Lookup(m) != null`) for delivery tests [measured].

### Robots

Rovers, Biobots, Flydos, Remote Workers and Bionic boosters (chore groups, skill perks, the `IsMinion` rule for
advanced construction sites, `EquipmentFetch` between robots): robots-bionics-and-remote-work.md.

### Food choice

Read in U60-763325 (same in 763612) for the test mod's WasteNot, which ran in game on 2026-11-18 [code: AC/ClosestEdibleSensor.cs,
AC/FetchManager.cs FindEdibleFetchTarget, UpdatePickups, AC/RationMonitor.cs, AC/EatChore.cs].
- `ClosestEdibleSensor.Update` -> `FetchManager.FindEdibleFetchTarget(Storage eaterStorage, HashSet<Tag> forbiddenTagSet,
  Tag[] {GameTags.Edible})`; `RationMonitor.GetEdible` reads the sensor, and `EatChore` fetches
  `(maxCalories - calories) / CaloriesPerUnit` units from that one item.
- It scans `FetchManager.pickups`, the per-Duplicant list rebuilt by `UpdatePickups(navigator, worker)` (called by
  `PickupableSensor`). `UpdatePickups` keeps **one** item per (prefab id, `KPrefabID.GetTagsHash()`, storage master
  priority), sorted by `PickupComparerIncludingPriority` = tags, priority desc, path cost asc, food quality desc,
  **freshness desc**; the merged list is sorted by `PickupComparerNoPriority` = path cost, quality desc, freshness desc.
- Score = `PathCost + (5 - foodQuality) * 50` with a strict `<`, so on a tie the first (freshest) wins; one quality
  tier is worth 50 path cost. Food Rehydrators score `navCost + (5 - Q + 1) * 50 + 5`.
- Result: among stacks in one fridge (same cell, same cost) vanilla eats the **freshest** and lets the oldest rot.
  The same list and comparers serve every fetch of that Duplicant (PITFALLS #171); freshness units and tags:
  storage-deliveries-and-requesters.md "Food storages and freshness filtering".

### Dig errands and falling material

[code: AC/Diggable.cs, AC/DigTool.cs, AC/UnstableGroundManager.cs; read for the test mod's FallingSand, which ran in game on
2026-11-18; the falling mechanism itself: native-sim-grid-elements.md "Falling solids"]
- `Diggable.DoDigTick` (private) is the only place a dig errand damages the cell (`WorldDamage.ApplyDamage(...,
  DamageType Absolute/BackwallOnly)`); Robo-Miners and others call `WorldDamage` directly, so a hook there sees
  Duplicant digs only.
- A `Diggable` whose cell is emptied stays alive while `GetUnstableCellAbove` finds unstable solid or falling material
  directly above (rechecked after 2 s), so material falling *into* a marked cell is dug again in vanilla; material that
  falls *through* it and lands lower is not.
- Placing a dig from code: `DigTool.PlaceDig` depends on the Dig tool's filters (PITFALLS #172); the "DigPlacer" prefab
  route is independent of them. The priority is the caller's job: the tool uses
  `Prioritizable.SetMasterPriority(PriorityScreen.GetLastSelectedPriority())` (`MarkCellDigAction`).

### Suit docks and checkpoints (moved)
Suit docks and checkpoints (the dock's one-shot suit request, return chores, Clearance, re-requesting suits) moved on 2026-11-19 to
(storage-deliveries-and-requesters.md "Suit docks and checkpoints").

### Carried items: every chore start empties the carry storage

[code: AC/MinionModifiers.cs:62,112, AC/ChoreDriver.cs BeginChore, AC/RobotAi.cs, AC/RoverModifiers.cs, AC/RationalAi.cs:52,
AC/DropUnusedInventoryMonitor.cs, AC/FetchAreaChore.cs; read for the test mod's NoDrop, which ran in game (batches 10-11a)]
- `MinionModifiers` subscribes to `GameHashes.BeginChore` (-1988963660); its private `OnBeginChore(object data)` (`data`
  = the chore that begins) calls `GetComponent<Storage>().DropAll()`. So **every chore start drops whatever a Duplicant
  carries, wherever it stands.** Robots do the same in `RobotAi.Instance.OnBeginChore`, Rovers in
  `RoverModifiers.OnBeginChore`; `RationalAi.dead` drops on death.
- `DropUnusedInventoryMonitor` exists but nothing instantiates it in U60, so the `DropUnusedInventory` chore never
  runs for Duplicants (PITFALLS #201).
- Order in `ChoreDriver.StatesInstance.BeginChore`: `chore.Begin(context)` first (the chore's SM starts and runs its first
  Enter actions), then `Trigger(BeginChore, chore)`. A chore that reads the carry storage in its first states
  (`FetchAreaChore`'s `SetupDeliverables`) still sees the items; they are dropped right after unless the handler is
  suppressed.
- Consequence: an interrupted delivery drops its load at the start of the interrupting chore (e.g. `RecoverBreath` on a
  ladder), not when the Duplicant is next idle. A prefix on `MinionModifiers.OnBeginChore` returning false keeps it.
- `ChoreDriver.SetChore` does it all inside the call: `StopChore()` ends the current chore synchronously, then
  `nextChore.Set` enters `haschore` -> `BeginChore` -> `chore.Begin` -> `BeginChore` event (the drop). If stopping the
  current chore invalidated the new one, nothing begins (LogWarning) and nothing is dropped then. [code; seen: batch 10
  stack traces]
- When the interruption comes: `RecoverBreath` (breath forced low) interrupted a delivery mid-walk, but a queued
  `EmoteHighPriority` emote was taken only when the walk ended at the bin (7 of 7 runs) and then ended the
  `FetchAreaChore` during `delivering.storing`; the emote's start dropped the load, which was hauled again later. A test
  that needs a mid-walk interruption must force it with `ChoreDriver.SetChore` [seen: batches 10-11a].
- Reading a delivery's teardown in the log: `FetchAreaChore.End` calls `smi.End()` first (cleans up and **clears**
  `deliveries`), then stops the SM; leaving `storing` routes to `delivering.deliverfail` -> `DeliverFail` (nothing to
  remove) -> `delivering.next` -> `SetupDelivery` with 0 deliveries -> `StopSM("FetchAreaChoreComplete")`. So
  "deliverfail, then SetupDelivery with no deliveries" means the chore was **ended from outside** while storing
  (`SetChore`/`StopChore`, or the bin's FetchChore cancelled: `OnFetchChoreCancelled` with one delivery ->
  `StopSM("AllDelivericesCancelled")`), not that the bin refused the load. With NoDrop off, 4 of 7 queued-emote runs
  ended so at the bin and the bin's `FetchList2` stayed the same object: vanilla timing, not a mod effect (PITFALLS
  #226). [code: AC/FetchAreaChore.cs; seen: batch 11a]
- A delivery resumed after a forced interruption went through a different `FetchChore` object than the interrupted one
  (6 of 6): do not track a delivery by its FetchChore across an interruption [seen: batch 10]. Keeping the load through
  the interrupting chore (the test mod's NoDrop) protects only loads interrupted mid-walk; "ended at the bin" is vanilla [seen:
  batch 11a]. A wrangled Hatch on its way to a Critter Drop-Off (`CreatureFetch`) is dropped where a forced emote begins
  (not re-fetched in 60 s), or kept with NoDrop; Flydo and Rover prefabs have no `MinionModifiers` [seen: batch 13].
- `RecoverBreathChore` plays `ladder_breathe_*` on ladders and approaches `BreathMonitor.GetRecoverCell()`; the station
  variant is a `WorkChore` of the same type; Bionic analogue `BionicMassOxygenAbsorbChore`
  (`BionicAbsorbOxygen_Critical`) [code: AC/RecoverBreathChore.cs, AC/BreathMonitor.cs].

## Patching chore selection safely

- Good hook points: postfix `ChoreConsumer.FindNextChore` (read `GetLastPreconditionSnapshot()`), prefix/postfix `ChoreConsumer.ChooseChore` (private), a custom precondition, or `Brain.UpdateBrain` for whole-update decisions. All main thread.
- A postfix on `ChoreConsumer.FindNextChore(ref Chore.Precondition.Context out_context)` can substitute the choice: `Brain.UpdateChores` passes whatever comes back with `true` to `ChoreDriver.SetChore`. It runs on every brain update of every Duplicant and of Auto-Sweepers, so return on the first line when your mod has nothing pending. [code: AC/Brain.cs UpdateChores; technique used by the test mod (WrangleAndCarry), ran in game 2026-11-18]
- Making a Duplicant "wait" by having `FindNextChore` return false (PITFALLS.md #114): `Brain.UpdateChores` then does nothing at all; the current chore keeps running, or the Duplicant stays choreless. Nothing re-queues it: in ordinary play a Duplicant brain enters the priority queue only through `ChoreDriver.EndChore` -> `Game.BrainScheduler.PrioritizeBrain` (because RationalAi sets `prioritizeBrainIfNoChore`), plus `ThreatMonitor.OnAttacked`. Otherwise it waits for its round-robin turn: `DupeBrainGroup` updates about one running Duplicant brain per rendered frame and serves its priority queue only on alternate frames (`usePriorityBrain` toggles in `BeginBrainGroupUpdate`); in each frame the Duplicant group runs before the critter group (`BrainScheduler.RenderEveryTick` walks `brainGroups` in creation order). So call `Game.BrainScheduler.PrioritizeBrain(brain)` yourself when the awaited condition becomes true, and bound the wait in rendered frames (e.g. `Time.frameCount`), not `GameClock` seconds: brain turns come per frame, so a game-seconds limit covers fewer brain updates at higher speed and on big colonies [inferred]. [code: AC/Brain.cs UpdateChores, AC/BrainScheduler.cs, AC/ChoreDriver.cs EndChore, AC/RationalAi.cs, AC/ThreatMonitor.cs]
- Reading `choreConsumer.choreDriver.smi` (or any `StateMachineComponent<T>.smi`) constructs the state-machine instance if it does not exist yet; `GetSMI()` returns null instead. Use `GetSMI()` in code that may run before the driver has started (state-machines.md). [code: AC/StateMachineComponent.cs]
- Toggle errands (switches, Disable Building, valves) are covered in power-and-automation.md "Switches and toggle errands".
- Do not cache a `Chore.Precondition.Context` across updates: it holds `consumerState` and costs from that moment.
- Shared static/singleton scratch (reused by every brain update): `ChoreProvider.batch_context/batch_work_items`, `GlobalChoreProvider.fetches`, `FetchManager.pickups`, `ClearableManager.sortedClearables`, `PathFinderQueries.*`. Never run two brain updates concurrently. [FINDINGS.md sec. 5, 744825; reports/phase3-brains-build.md sec. 1.3, 744825]
- `ChoreProvider.CollectChores` mutates lists while "reading" (removes provider-less chores). [FINDINGS.md sec. 6, 744825; code: AC/ChoreProvider.cs CollectChores]
- Updating several dupe brains per frame is possible by calling the group's own `RenderEveryTick` more than once (the project's BrainBudget feature does this); it preserves brain order but changes re-plan timing, and costs fps beyond the steps themselves (see "Brain cadence trade-off"). [reports/phase3-brains-build.md sec. 1.4, sec. 2, 744825]

## Main-thread-only facts

- `BrainScheduler`, `Brain.UpdateBrain`, sensors, `FindNextChore`, `ChooseChore`, `ChoreDriver.SetChore`, `Chore.Begin/End/Cancel`, all provider list mutations.
- Preconditions with `canExecuteOnAnyThread = false`; `Navigator.GetNavigationCost(IApproachable)` asserts `Game.IsOnMainThread()` in this development build. [code: AC/Navigator.cs GetNavigationCost]
- Off-thread in vanilla: only any-thread preconditions inside `GlobalJobManager.Run` blocks (providers with >48 chores or fetches) and `FetchManager.UpdatePickups` per-prefab work.

## Changed in U60

Compared `Brain`, `MinionBrain`, `CreatureBrain`, `BrainScheduler`, `Sensors`, `PickupableSensor`, `ChoreConsumer`, `Chore`, `ChorePreconditions`, `MultithreadedCollectChoreContext`, `ChoreProvider`, `GlobalChoreProvider`, `ChoreDriver`, `ChoreType`, `ChoreTypes`, `ChoreGroups`, `StandardChoreBase`, `WorkChore`, `Workable`, `FetchManager`, `FetchChore`, `FetchList2`, `ClearableManager`, `Prioritizable` against `AC@744825/`.
- Logic of brain scheduling and chore choice: unchanged (only decompiler/debug-codegen differences and removed `SuperluminalPerf` markers in `Brain.UpdateBrain`). [measured: reports/u60-port-1.md Task 2, U60; code@744825 compare]
- New chore type `RelaxingArt` (groups Art, explicit 5000), in the interrupt row with `Relax`. [code: AC/Database/ChoreTypes.cs]
- `Workable.GetDescriptors(GameObject) -> List<Descriptor>` replaced by `CollectDescriptors(GameObject, List<Descriptor>)`; `GetOffsets` returns `IReadOnlyList<CellOffset>` instead of `CellOffset[]`; new `AddEfficiencyBoost(int providerID, string name, float value)` / `RemoveEfficiencyBoost` / `GetTotalEfficiencyBoost`. Mods overriding these must be updated. [code: AC/Workable.cs]
- Event subscription idiom changed: `EventSystem.IntraObjectHandler<T>` statics became `Action<object, object>` + `Subscribe(hash, handler, this)`; the old `Unsubscribe(int, Action<object>)` is now `Unsubscribe_obsolete`. See entity-model.md. [code: AC/MinionBrain.cs, AC/Chore.cs Chore<T>.Unsubscribe_obsolete]
- `ChoreConsumer.FindNextChore` sorts with `Chore.Precondition.Comparer` (new `ContextComparer`) instead of the default comparer; same ordering. `ChoreDriver` caches chore names for reports. `FetchManager.IsFetchablePickup` changed its mass-per-unit rule (`massPerUnit != 1` and amount checks). [code: AC/ChoreConsumer.cs, AC/ChoreDriver.cs, AC/FetchManager.cs]

## Not investigated

- `ChoreTable` and critter chore selection beyond the brain group (see rooms-plants-critters.md).
- `RationalAi` state machine contents, `Urge` list details, `consumerPriority` writers, `ChoreGroupManager` default permissions.
- The UI side of priorities (`PriorityScreen`, `JobsTableScreen`), sweep chore internals, `FetchAreaChore`'s states after `Begin` (pickup order, partial takes beyond `ReservePickupables`).
- Whether patching `ChoreTypes` ctor is compatible with every other chore mod (two mods both copying a peer's priority is fine; reordering rows is not covered).

## Sources

- Decompile U60: `AC/Brain.cs`, `AC/MinionBrain.cs`, `AC/CreatureBrain.cs`, `AC/BrainScheduler.cs`, `AC/Sensors.cs`, `AC/Sensor.cs`, `AC/PickupableSensor.cs`, `AC/PathProberSensor.cs`, `AC/BaseMinionConfig.cs`, `AC/ChoreConsumer.cs`, `AC/ChoreConsumerState.cs`, `AC/Chore.cs`, `AC/StandardChoreBase.cs`, `AC/ChorePreconditions.cs`, `AC/MultithreadedCollectChoreContext.cs`, `AC/ChoreProvider.cs`, `AC/GlobalChoreProvider.cs`, `AC/ChoreDriver.cs`, `AC/ChoreType.cs`, `AC/Database/ChoreTypes.cs`, `AC/Database/ChoreGroups.cs`, `AC/PrioritySetting.cs`, `AC/Prioritizable.cs`, `AC/PriorityScreen.cs`, `AC/WorkChore.cs`, `AC/Workable.cs`, `AC/StandardWorker.cs`, `AC/CompostWorkable.cs`, `AC/SplatWorkable.cs`, `AC/FetchChore.cs`, `AC/FetchList2.cs`, `AC/FetchManager.cs`, `AC/ClearableManager.cs`, `AC/Db.cs`, `AC/EntityModifierSet.cs`, `FP/Resource.cs`.
- The test mod findings 2026-11-17: `AC/FetchAreaChore.cs`, `AC/SuitLocker.cs`, `AC/SuitMarker.cs`, `AC/SuitLockerSideScreen.cs`; review fixes: `AC/FetchableMonitor.cs`, `AC/DropUnusedInventoryMonitor.cs`, `AC/RationalAi.cs`, `AC/ThreatMonitor.cs`, `AC/StateMachineComponent.cs`; 2026-11-18 evening (EfficientSupply): `AC/FetchAreaChore.cs` Begin, `AC/FetchOrder2.cs`, `AC/ManualDeliveryKG.cs`, `AC/FilteredStorage.cs`; test batches 6-7 (in game); 2026-11-19: batch 8 (`AC/Automatable.cs`, loader deliveries measured), NoDrop findings (`AC/MinionModifiers.cs`, `AC/ChoreDriver.cs`, `AC/FetchAreaChore.cs`, `AC/RecoverBreathChore.cs`).
- Old build: same files under `AC@744825/` for the diff.
- Reports: `FINDINGS.md` sec. 4-6; `reports/phase3-brains-build.md` sec. 1-2; `reports/u60-port-1.md` Task 2; `reports/fasttrack-triage.md` (Duplicants table).
