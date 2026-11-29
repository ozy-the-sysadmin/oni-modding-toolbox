# Navigation and pathing

Build: U60-763325 (public_testing, buildid 26714353). Verified: 2026-11-17. Updated 2026-11-17 night from reports up to test14-caches-subtick.md; ladders and tubes in one cell added 2026-11-18 (code read and seen in game for the test mod's TubeCrossings, U60-763612); ladder replacement in a crossing and the tube-network lookup measured 2026-11-18 evening (leftovers batch). 2026-11-19: nav grids built at run time and transitions (the test mod's RemoteWork, code read; the grid ran in game, batches 10-11a). 2026-11-26: research-project pointers neutralised; facts cited from 744825 and line numbers re-checked in the 763796 decompile (`<refs>\game-src-u60-763796\`; AC = Assembly-CSharp, FP = Assembly-CSharp-firstpass); "744825" marks the old pre-U60 decompile and reports, which are not kept. Report names in evidence tags refer to the retired research project's reports (not kept). Confidence: high (code paths), medium (thread-safety statements marked inferred).
Read this when: you need reachability or path cost from a mod, move an entity, add a nav ability, a nav grid or a nav grid change, or touch pathing for performance.
Related: duplicants-brains-chores.md, performance-and-threading.md, frame-loop-and-scheduler.md, native-sim-grid-elements.md, rooms-plants-critters.md, worlds-clusters-dlc.md.

## Summary

- Reachability questions: use `Navigator.CanReach(int cell)`, `CanReach(int cell, IReadOnlyList<CellOffset>)`, `CanReach(IApproachable)` and `GetNavigationCost(...)` (-1 = unreachable). They read the navigator's **cached probe result** (`Navigator.PathGrid`), not a fresh search. [code: AC/Navigator.cs CanReach, GetNavigationCost]
- "Can any duplicant reach this?": `MinionGroupProber.Get().IsReachable(cell)` / `IsReachable(cell, offsets)` / `IsReachable(Workable)`. It is a per-cell counter over all occupation-reporting navigators, all worlds. [code: AC/MinionGroupProber.cs]
- Duplicants, rovers and flying fetch drones probe **asynchronously** on one `AsyncPathProber` thread; at most **4** work orders are issued per frame and results are swapped in on the main thread in `TickFrame` at the end of `Game.Update`. A dupe's reachability is typically ~0.2 s old (measured on 744825, 41 dupes). [code: AC/AsyncPathProber.cs; AC/Game.cs:848,1411 (763796); measured: reports/phase3-pathing-and-panels.md sec. A.2, 744825]
- Critters probe **synchronously on the main thread** in `CreatureBrain`'s `onPreUpdate`, 5 critter brains per frame, into a 65x65 grid (radius 32 by default). On U60, 300 free flyers cost 2.12 ms/frame of main-thread probing (a performance mod moved it to a worker with exact validation; the pattern and code shape are in designing-heavy-features.md §3) [measured: reports/g0b-results.md §4, U60]. [code: AC/CreatureBrain.cs OnSpawn; AC/EntityTemplates.cs ExtendEntityToBasicCreature; measured: reports/phase3-pathing-and-panels.md sec. A.3, 744825]
- Moving: `Navigator.GoTo(int cell, IReadOnlyList<CellOffset> offsets = null)` or `GoTo(KMonoBehaviour target, offsets, NavTactic)`; listen for `GameHashes.PathAdvanced` / `NavigationFailed`, or use the navigator state machine (`normal.moving/arrived/failed`). Usually you let a chore state machine call `MoveTo` instead. [code: AC/Navigator.cs GoTo, AdvancePath]
- Nav grid changes go through `Pathfinding.Instance.AddDirtyNavGridCell(cell)`; dirty cells are rebuilt in `Pathfinding.UpdateNavGrids` after each sim step. `NavGrid.UpdateGraph` is main-thread only (a development-build assert; absent from the released build). [code: AC/Pathfinding.cs; AC/NavGrid.cs UpdateGraph; AC/Game.cs UnsafeSim200ms]
- A custom `PathFinderAbilities` used by a duplicant runs `TraversePath` and `Clone()`d state on the prober thread: keep it pure. [code: AC/AsyncPathProber.cs makeWorkOrder, WorkOrder.Execute]
- Workable reachability (`ReachabilityMonitor`, once a second per monitor) is a pure function of a small, enumerable
  input set (cell, offset tracker, `MinionGroupProber` 0/>0 flips at the cells read). An event-driven skip built on that
  set compared 5.1 M skips with the game's own answer and found 0 differences; 98 % of slots need no recompute.
  [measured: reports/test13-nav-and-baselines.md §2, U60] (see "How workable reachability is maintained")
- Klei did not change pathing logic in U60 (codegen-only differences in `AsyncPathProber`, `PathProber`, `PathFinder`, `MinionPathFinderAbilities.TraversePath`, `PathGrid`); the offset parameters became `IReadOnlyList<CellOffset>`. [measured: reports/u60-port-1.md Task 2, U60; code: AC/Navigator.cs]

## Where things live

| Type | File | Role |
|---|---|---|
| `Navigator` | `AC/Navigator.cs` | per-entity mover and probe owner; `StateMachineComponent<Navigator.StatesInstance>` |
| `NavType` | `AC/NavType.cs` | `Floor, LeftWall, RightWall, Ceiling, Ladder, Hover, Swim, Pole, Tube, Solid, Teleport, NumNavTypes` (byte) |
| `NavGrid`, `NavGridUpdater`, `NavTable`, `NavTableValidator` | `AC/NavGrid.cs`, `AC/NavGridUpdater.cs`, `AC/NavTable.cs` | per-movement-class graph of cells x nav types and transitions (`Links`, `transitions`) |
| `GameNavGrids` | `AC/GameNavGrids.cs` | builds all grids at game start (`MinionNavGrid`, `RobotNavGrid`, `DreckoNavGrid`, `DiggerNavGrid`, `FloaterNavGrid`, `SquirrelNavGrid`, walker/flyer/swimmer grids by size such as `WalkerNavGrid1x1`, `FlyerNavGrid1x1`) |
| `Pathfinding` | `AC/Pathfinding.cs` | singleton list of nav grids, `GetNavGrid(id)`, `AddDirtyNavGridCell`, `UpdateNavGrids`, `RefreshNavCell` |
| `PathGrid` | `AC/PathGrid.cs` | probe result: cost per cell x nav type plus a per-cell best (`ProberCell`); validity by serial number |
| `PathProber` | `AC/PathProber.cs` | static flood fill (Dijkstra) from the navigator's cell |
| `AsyncPathProber` | `AC/AsyncPathProber.cs` | `Manager` with worker thread(s), work orders, pooled grids |
| `PathFinder`, `PathFinderQuery`, `PathFinderQueries` | `AC/PathFinder.cs`, `AC/PathFinderQuery.cs`, `AC/PathFinderQueries.cs` | targeted searches (main thread), path validation, shared static query objects |
| `PathFinderAbilities` + `MinionPathFinderAbilities`, `CreaturePathFinderAbilities`, `RobotPathFinderAbilities` | `AC/PathFinderAbilities.cs` etc. | per-entity rules: doors, suits, tubes, submerged penalty |
| `MinionGroupProber` | `AC/MinionGroupProber.cs` | global "reachable by some dupe" counters |
| `ReachabilityMonitor` | `AC/ReachabilityMonitor.cs` | per-Workable SM, polls `MinionGroupProber` every 1000 ms, toggles `GameTags.Reachable` |
| `CellChangeMonitor` | `FP/CellChangeMonitor.cs` | transform -> cell change notifications (`Singleton<CellChangeMonitor>.Instance`) |
| `NavigationReservations`, `NavTactic`, `NavigationTactics` | `AC/NavigationReservations.cs`, `AC/NavTactic.cs` | which target cell to stand in, reservations |

## Frame order (main thread)

`Game.Update`: conduit systems, circuits, logic, `solidConduitFlow.RenderEveryTick`, `Pathfinding.Instance.RenderEveryTick()` (debug draw only), `Singleton<CellChangeMonitor>.Instance.RenderEveryTick()`, `SimEveryTick(dt)` (sim sub-ticks; every 12th sub-tick `UnsafeSim200ms` = `StepTheSim`, `World.UpdateCellInfo`, then `Pathfinding.Instance.UpdateNavGrids()` when sim frames were processed), then **`AsyncPathProber.Instance.TickFrame()`** last. `Game.LateUpdate` later runs `BrainScheduler` (brains, critter probes). [code: AC/Game.cs Update, SimEveryTick, UnsafeSim200ms]

`Navigator` movement: `SimEveryTick` advances `TransitionDriver` while moving; arriving at a node calls `AdvancePath`. Measured on 744825: `UpdateNavigator` 1.22 ms/frame, `Navigator.AdvancePath` 0.59 ms/frame, `UpdateReachability` 0.58 ms/frame on McBench. [measured: reports/phase3-pathing-and-panels.md sec. A.2, 744825]

Travel time is quantised to sub-ticks and sensitive to float rounding: on U60, `WalkerNavGrid1x1` critter transitions
with an ideal of 30 sub-ticks take exactly 31 (excess 1.000 sub-tick, sd 0) because the per-sub-tick float sum lands
exactly on the target and the "passed the target" test needs one more step; dupes average 1.12x ideal. Any change that
batches several sub-ticks of movement into one multiply instead of repeated additions shortens such walks by up to
3 % and is not exact. [measured: reports/test14-caches-subtick.md §3.3, U60; cause is the report's estimate]

## Probing: what a reachability result is

- `PathProber.Run(root_cell, abilities, nav_grid, starting_nav_type, path_grid, serialNo, scratchPad, potentials, flags, found_cells)` floods the nav grid from the root, writing `PathFinder.Cell` entries (cost, parent, nav type) into `path_grid` with the given serial number. `PathGrid.GetCost(cell)` returns the best cost over nav types if the cell's serial equals the grid's current serial, else -1. Cells reached only as `NavType.Tube` are not recorded as prober cells, so `CanReach` is false for them. [code: AC/PathProber.cs Run; AC/PathGrid.cs SetCell, GetCost]
- Duplicant grids cover the whole map (`maxProbeRadiusX/Y == 0` -> `PathGrid(Grid.WidthInCells, Grid.HeightInCells, apply_offset: false, ...)`); critters with a radius get a `(2r+1)^2` grid centred on the root (`apply_offset: true`). [code: AC/Navigator.cs OnPrefabInit]
- Memory: a dupe grid on a 638x304 map is ~17.8 MB (7 nav types); 41 dupes + pool ~0.8 GB of managed arrays [measured/inferred: reports/phase3-pathing-and-panels.md sec. A.1-A.2, 744825].
- Measured probe cost (744825): walking dupe ~3.5 ms avg for ~5,000 cells; jet-suit dupe ~23 ms for ~28,000 cells (0.70-0.83 us per cell); critter probes 0.005-0.25 ms, ~0.1 ms/frame total for ~500 critters. [measured: reports/phase3-pathing-and-panels.md sec. A.2-A.3, 744825]

### Who probes, and how

| Entity | Flag set in config | Probe path | Grid size |
|---|---|---|---|
| Duplicant | `navigator.executePathProbeTaskAsync = true` (`BaseMinionConfig`), `reportOccupation = true` (`MinionIdentity`) | `AsyncPathProber` thread | whole map |
| Rover | `updateProber`, `executePathProbeTaskAsync`, `reportOccupation` (`BaseRoverConfig`) | async | whole map |
| Fetch drone | same three (`FetchDroneConfig`) | async | whole map |
| Critters | `updateProber = true`, `maxProbeRadiusX/Y = max_probing_radius` (default 32, `EntityTemplates.ExtendEntityToBasicCreature`) | `Navigator.UpdateProbe()` -> `PathProber.Run(this)` on the main thread, from `CreatureBrain.onPreUpdate` | 65x65 |

[code: AC/BaseMinionConfig.cs; AC/MinionIdentity.cs; AC/BaseRoverConfig.cs; AC/FetchDroneConfig.cs; AC/EntityTemplates.cs; AC/CreatureBrain.cs]

`Navigator.UpdateProbe(bool forceUpdate = false)` probes synchronously unless the navigator is async (then it is a no-op unless forced). With `reportOccupation` it also updates `MinionGroupProber` counters. `PathProberSensor` calls it for dupes (no-op). [code: AC/Navigator.cs UpdateProbe; AC/PathProberSensor.cs]

`BrainScheduler`'s critter group marks the nav cell of the next 5 critters dirty each frame (`NavGrid.AddDirtyCell(navigator.cachedCell)`). [code: AC/BrainScheduler.cs CreatureBrainGroup.PostRenderEveryTick]

### AsyncPathProber details

- Created with **1** worker thread: `AsyncPathProber.CreateInstance(1)` in `Game`. `Manager.Start(count)` spawns raw `Thread`s running `AsyncPathProbeWorker.main` (loop: `NextTask` -> `WorkOrder.Execute` -> `WorkCompleted`, `Thread.Sleep(1)` when idle). [code: AC/Game.cs:848 (763796); AC/AsyncPathProber.cs]
- `TickFrame()` (main thread, under `lock(manager)`): rethrows a captured worker exception; increments `activeSerialNo`; applies finished results via `Navigator.TakeResult` (swaps in the new `PathGrid`, applies `MinionGroupProber.OccupyST/VacateST` diffs); ages every idle navigator by +1; sorts by age; discards last frame's unstarted orders; issues up to `kMaxProbersPerFrame = 4` new orders, oldest first. New navigators start at 10000 (`kNovelProberPenalty`); `ApplyNavigationFailedPenalty` adds 10. [code: AC/AsyncPathProber.cs Manager.TickFrame, Register]
- A work order snapshots the navigator on the main thread: `cachedCell`, `CurrentNavType`, `flags`, `NavGrid`, and `GetCurrentAbilities().Clone()`. The worker reads only the order, its pooled grid and `navigator.occupiedCells`. [code: AC/AsyncPathProber.cs makeWorkOrder, Execute]
- Measured on 744825: results consumed were exactly 4.00/frame at baseline with the worker 35% busy, so the per-frame cap, not the thread, limits freshness at ~25 fps; at 82 fps (paused) the single thread saturated (93%). Reachability age ~ navigators / (4 x fps). [measured: reports/phase3-pathing-and-panels.md sec. A.2, A.4, 744825]
- Vanilla does not lock the nav grid against probes: `NavGrid.Links`, `Grid.Element`/`Solid`, door/suit/tube lookup tables can change while the worker reads them. Safety comes from bounded per-cell link slots and from re-validating paths on the main thread before use (`Navigator.ValidatePath` -> `PathFinder.ValidatePath`, otherwise synchronous `PathFinder.UpdatePath`). [reports/phase3-pathing-build.md sec. 1.3, 744825; code: AC/Navigator.cs AdvancePath]
- **Validation runs at every step and walks the whole remaining path.** `Navigator.AdvancePath` (every node reached, and `GoTo`) calls `ValidatePath`: cheap checks (current cell, `CanReach(reservedCell)`, offsets), `GetCurrentAbilities()` (a mutating refresh), then `PathFinder.ValidatePath` scans the from-cell's links for every remaining node pair and calls `TraversePath` (permissions, swim/hover rules, suit markers, reservations). A trip of L nodes therefore costs O(L²) link checks. Probe results are advisory: a stale probe at worst makes a dupe pick a chore it then fails to reach (`kFailedNavigationPenalty`). Movement (`UpdateNavigator` + `AdvancePath`) measured ~20.9 ms per game-second on the 122-dupe jet colony, `UpdateNavigator` called 9.7× per frame at speed 3. [code: AC/Navigator.cs AdvancePath/ValidatePath, AC/PathFinder.cs ValidatePath; measured: reports/main-thread-ranking.md §2, structural-options.md §E2, U60; reports/nav-reachability.md §1.1]
- **Who calls `ValidatePath`.** Critters and robots go through the same `AdvancePath` -> `ValidatePath` per step.
  Measured share of calls whose abilities are not `MinionPathFinderAbilities` (critter/robot navigators): **60 %** on
  McBenchU60 (45,043 of 74,770) and **41 %** on the 122-dupe jet colony; a further 10 % / 16 % have a suit marker on the
  remaining path. A cache of recorded dupe walks (re-validated by per-chunk writer stamps on `NavGrid.Links`,
  `Grid.NavMasks` and restrictions) was exact (34k hits compared, 0 mismatches) but hit only 26 % / 39 % of calls and
  avoided 44-48 % of node walks, with no measurable change in `Navigator.AdvancePath` (6.5 -> 6.7 ms/gs, noise). A
  validation cache that skips critters and suit-marker paths leaves most of the work in place.
  [measured: reports/test13-nav-and-baselines.md §2.1-2.2, U60]
- What a validation step reads, and its writers [code: AC/Grid.cs UpdateNavMask, RegisterRestriction, FreeGridSpace;
  AC/NavGrid.cs UpdateGraph; reports/nav-reachability.md §2.2-2.3]: `NavGrid.Links` (written only by `NavGrid.UpdateGraph`
  for listed cells via `NavGridUpdater`, and `InitializeGraph`), `Grid.NavMasks` (only the private `Grid.UpdateNavMask`;
  `ResetNavMasksAndDetails` nulls it), `Grid.restrictions` (`RegisterRestriction` / `UnregisterRestriction` /
  `SetRestriction` / `ClearRestriction`), the static transition table, five ability fields and the path flags. Suit
  marker contents and reservations, tube entrances and `PreventIdleTraversal` are extra inputs on paths that cross them.
- U60 numbers (122 dupes, 100 jet suits): vanilla jet probes 21.8-24 ms over 22-26k cells, 39-40 probes/s, the single prober thread 95-96 % busy; reachability age mean / p90 / max 1.39 / 2.69 / 5.6 s (walking dupes 1.55 / 5.5 s). A jet probe touches ~20 % of the map's 8x8 chunks, so almost every re-probe sees a change. [measured: reports/test10-panels-jet.md; build11-jet-brains.md §5, U60]
- Yet most re-probes produce the same answer: with extra prober threads, 59-77 % of results running (74.5-75.6 % on the jet colonies) and 98-100 % paused had the same start cell and an identical hash of reached cells and costs as the navigator's previous result (an upper bound on what an exact skip could save). An exact input-stamp skip still saved nothing while running on 100 jet dupes (thread busy 4.57 → 4.56): the cheap walking probes were skipped, the jet probes' masks were invalidated by any dig, build, door or liquid change. Its gain was paused CPU (threads 4.7 → 0 busy, paused fps 68 → 78). [measured: 744825 and U60, 7800X3D, the performance mod prober threads]
- Fresher reachability changes play, which costs main-thread time that is not pathing: at 100 jet dupes, 0.22 s instead of 1.2 s path age made dupes fly more (`JetSuitMonitor` flying 8.6 vs 3.8 ms per game-second) and take more errands (88-92 vs 73 working). Compare a pathing change against the same colony with it off, not against an idle reference. [measured: 744825 and U60, 122-dupe jet colony]
- An unhandled exception on the worker is captured with `ExceptionDispatchInfo` and rethrown on the main thread in the next `TickFrame`; the worker thread then exits. [code: AC/AsyncPathProber.cs AsyncPathProbeWorker.main, TickFrame]
- **More prober threads than the brains can use cost the main thread.** At 122 dupes / 100 jet suits, 5 extra threads 94 % busy kept path data 0.25 s old while each dupe re-planned only every 7-8 s. Pacing to a mean age of 0.5 s (a credit of `navigators / (2 × age) × gain` orders per real second, gain corrected from the measured mean age every 0.5 s, workers at below-normal priority): probes/s 221 → 125, busy per thread 0.94 → 0.51, dropped orders 1.5 → 0 per frame, busy cores 6.6 → 4.5, same decisions. [measured: reports/build11-jet-brains.md §1, U60]
- Vanilla prober properties that matter if you add threads or compare results [code: AC/AsyncPathProber.cs, AC/PathFinder.cs, AC/Grid.cs HasSuit; report: phase3-pathing-build.md §1, §5]:
  - the worker never clears its `PotentialList`, so the HOT queue thresholds carry over between probes: costs and reachability depend only on the inputs, but the order among equal costs (parents, suit flags) depends on the previous probe. Compare costs, not parents.
  - `Grid.HasSuit` reads `suitMarkers[cell]` after `HasSuitMarker`: a concurrent `UnregisterSuitMarker` can throw `KeyNotFoundException`, rethrown in `TickFrame`. A vanilla race; N threads give about N times the exposure.
  - The Manager is already written for N agents (every shared structure under `lock(manager)`, per-thread `PotentialList`/scratch pad, per-probe grid, lists and abilities clone); what limits it is the literal order cap 4, the pool size, and one worker exception ending the thread. Ordering the main thread relies on: results applied only in `TickFrame` under the lock (also the memory barrier for grid contents); at most one probe per navigator in flight (`Execute` diffs against the `occupiedCells` that `TakeResult` replaces); a grid returns to the pool only after `activeSerialNo` increments, so a reused grid holds no valid-looking stale cells, except at the 65,536-frame serial wrap (a latent vanilla issue; the game resets only `ProberCells` on wrap). Abilities clones come from a non-thread-safe Unity `ObjectPool` touched only on main inside the lock; `PathProber`'s own static pools (`ScratchPadPool`, `PotentialListPool`) serve only the synchronous critter probe and must not be used off the main thread.
  - Grid memory: a dupe grid is width × height × (7 nav types × 12 B + 8 B), 17.8 MB on a 638 × 304 map; a critter grid is 65 × 65 (84 KB with 1 nav type, 236 KB with 4). 41 dupe grids plus the pool ≈ 0.8 GB of pointer-free arrays on the managed heap.
  - The `PathGrid` pool is sized `4 + agents.Length`: raising the per-frame order cap without enlarging it allocates whole-map grids (17.8 MB each) every frame. If you move idle grids into a resized Unity `ObjectPool`, its `CountAll` goes negative (it decrements on releasing an element it did not create); count creations yourself. Trimming the idle pool while quiet and letting it refill on demand re-allocated 19 grids (~340 MB) on every unpause of a jet colony.
  - Connected-region labels cannot replace probes: the graph is directed, edges differ per dupe, and brains need costs.

### What invalidates a duplicant probe

Inputs read by a dupe probe (from the project's audit, 744825; Klei did not change these in U60): start cell, nav type, path flags (`PotentialPath.Flags`: `HasAtmoSuit`, `HasJetPack`, `HasOxygenMask`, `PerformSuitChecks`, `HasLeadSuit`), ability fields (prefab instance id, door access proxy, jet fuel, swim skill, idle nav mask), `NavGrid.Links`, `Grid.Element[...].IsLiquid` for the submerged penalty, `Grid.Solid`, door restrictions (`Grid.RegisterRestriction/SetRestriction/...`), suit markers and their reservations, tube entrances, `Grid.NavMasks` (`PreventIdleTraversal`), teleporter links. Nothing time- or random-based. Dupes re-probe on the age schedule regardless of changes. [reports/phase3-reprobe-skip.md sec. 1, 744825; code: AC/PathFinder.cs flags enum]

Traps when deciding a probe is unchanged [code: AC/NavTeleporter.cs OnCleanUp, AC/AccessControl.cs; report: build11-jet-brains.md §2, test8-soak.md §A]:
- Teleport links are stored at their source cell and read only when a probe expands that cell. `NavTeleporter.OnCleanUp` clears `Grid.HasNavTeleporter` before the link is rebuilt, and the link survives until the next `NavGrid.UpdateGraph` (which does not run while paused): "the probe never reached a `HasNavTeleporter` cell" is not a safe test.
- A landed crewed rocket puts `NavTeleporter` pairs into `MinionNavGrid.teleportTransitions`, shared by all worlds, so a rule "reject every skip while teleport links exist" never skips in Spaced Out.
- Door access goes through the 3-argument `Grid.RegisterRestriction(cell, orientation, ownerInstanceID)`, called by `AccessControl`.
- Many writers fire constantly with no net change, so stamping every call never skips anything: `SuitMarker.Update`
  calls `Grid.UpdateSuitMarker` every frame for every checkpoint (paused too); `SuitWearer.OnPathAdvanced` unreserves
  and re-reserves suits/lockers on every path step of a dupe with a checkpoint ahead; `SetTubeEntranceReservationCapacity`
  runs every 200 ms while an entrance charges; `NavGrid.UpdateGraph` rewrites the links of every dirty cell even when
  unchanged (the critter brain group alone dirties 5 cells per frame). Compare content before stamping. `Grid.SetSolid`
  is 11 IL bytes (inlinable): hook `UpdateBuildMask`; `Solid[x]` is read only by `IsSubmerged(below x)` when `below x`
  is liquid, and `Grid.Element` has one runtime store (in `StepTheSim`), relevant only on a liquid↔non-liquid change.
  Upper bound measured with 100 jet dupes: 59-77 % of consecutive results per navigator were identical while running,
  98-100 % paused; the rest had moved. [code: AC/SuitMarker.cs, AC/SuitWearer.cs, AC/TravelTubeEntrance.cs,
  AC/PathFinder.cs IsSubmerged, AC/NavGrid.cs; measured: 744825]
- An exact skip of unchanged re-probes had 0 mismatches in ~16,770 decisions but did not lower the running load (a jet probe's chunk mask covers 523-593 of 3,040 chunks); paused it skipped 97-99 % (fps 68 → 78).

## Nav grid updates

- Writers of nav-grid dirt: `World` (cell changes after `StepTheSim`), `SimCellOccupier`, `Door` (x5), `NavTeleporter`, `FakeFloorAdder`, `UtilityNetworkTubesManager`, `ClusterManager`, `BrainScheduler` (critter cells), dev tools. [code: grep of AddDirtyNavGridCell/AddDirtyCell in AC/]
- `NavGrid.UpdateGraph()` expands each dirty cell by `updateRangeX/Y`, swaps the dirty list into a **static** `dirtyCellsSwapBuffer` and rebuilds links through `NavGridUpdater`; `Pathfinding.UpdateNavGrids` forces `update_all = true`, so every grid updates every sim step with frames. `Pathfinding.RefreshNavCell(cell)` rebuilds one cell immediately in all grids. [code: AC/NavGrid.cs UpdateGraph; AC/Pathfinding.cs UpdateNavGrids, RefreshNavCell]
- To make a building change walkability, mark its cells dirty with `Pathfinding.Instance.AddDirtyNavGridCell(cell)` after changing the underlying `Grid` data (`Grid.Solid`, `Grid.FakeFloor`, restrictions, ...), on the main thread. [inferred from the callers above]

## Reachability APIs for mods

| Question | API | Notes |
|---|---|---|
| Can this navigator reach a cell? | `navigator.CanReach(cell)` | `GetNavigationCost(cell) != -1` |
| ... any of a set of stand cells | `CanReach(cell, offsets)`, `CanReach(IApproachable)` | Workables implement `IApproachable` (`GetCell`, `GetOffsets`) |
| Cost to reach | `GetNavigationCost(cell)`, `GetNavigationCost(cell, offsets)` (min over offsets), `GetNavigationCost(IApproachable)` | the `IApproachable` overload asserts main thread (dev build). `GetNavigationCostIgnoreProberOffset` indexes `ProberCells` by raw cell, so it is only meaningful for whole-map (dupe/rover/drone) grids [inferred from AC/PathGrid.cs GetCostIgnoreProberOffset] |
| Through `ChoreConsumer` | `consumer.CanReach(IApproachable)`, `GetNavigationCost(IApproachable/ cell, out int cost)` | also handles sweepers (`SolidTransferArm` range) |
| Any dupe can reach | `MinionGroupProber.Get().IsReachable(cell[, offsets])`, `IsReachable(Workable)` | counters from all dupes, rovers, drones on all worlds; `IsAllReachable(cell, offsets)` despite its name returns true if the cell **or any** offset is reachable |
| Workable reachable flag | `GameTags.Reachable`, event `GameHashes.ReachableChanged` from `ReachabilityMonitor` | updated every 1000 ms (load balanced) |
| Find a cell matching a predicate | subclass `PathFinderQuery`, override `IsMatch(cell, parent_cell, cost)` (U60 also has a `flags` overload), then `navigator.RunQuery(query)` and `query.GetResultCell()` | synchronous, main thread, uses static `PathFinder` scratch |

[code: AC/Navigator.cs; AC/ChoreConsumer.cs; AC/MinionGroupProber.cs; AC/ReachabilityMonitor.cs; AC/PathFinderQuery.cs]

How workable reachability is maintained (U60) [code: AC/ReachabilityMonitor.cs, AC/MinionGroupProber.cs,
AC/OffsetTracker.cs, AC/SolidTransferArm.cs; reports/nav-reachability.md §1.2, packA-exact-fixes.md §5]:
- Each monitor polls in a load-balanced SIM_1000ms `UpdateReachability`: `cell = master.GetCell()`,
  `isReachable.Set(MinionGroupProber.IsAllReachable(cell, master.GetOffsets(cell)))`; setting an equal value is a
  no-op. Monitors sit on Pickupables (most of them), Storages with `showUnreachableStatus`, Constructables,
  Diggables, Moppables and the rocket passenger module.
- `MinionGroupProber.cells` holds per-cell counts written by `Navigator.TakeResult` and `UpdateProbe`/`OnQueueDestroy`
  (main thread) and by `SolidTransferArm.AsyncUpdate` on `JobManager` workers (the only off-main writer; the counters
  are commutative). A monitor's answer also depends on the movable workable cell and on ~20 offset-tracker types, so
  an event-driven replacement must hook all of them (PITFALLS.md #71).
- Cost: `UpdateReachability` ~7 ms per game-second on both test colonies (1.17 ms/frame at 122 dupes; 6.9 ms/gs
  exclusive on McBenchU60). [measured: reports/main-thread-ranking.md §2, test13-nav-and-baselines.md §2.1, U60]
- `MinionGroupProber.cells` has exactly six writers: `Occupy(List<int>)`, `Occupy(int)`, `Vacate(List<int>)`,
  `Vacate(int)` (all `Interlocked`), and `OccupyST`/`VacateST` (single-threaded, used by `TakeResult`). Only a count
  crossing 0 <-> >0 can change an `IsReachable` answer. [code: AC/MinionGroupProber.cs]
- The cell input: `Pickupable.GetCell` returns `cachedCell`, written only by `UpdateCachedCell`; `Diggable`'s cached
  cell is set once at spawn; `Workable.GetCell` types (Storage, Constructable, Moppable, rocket modules) read the
  transform. [code: AC/Pickupable.cs cachedCell; report: reports/nav-reachability.md §3.2 (IL scans)]

What a verified skip proves (ReachSkip, an event-driven dirty set: re-run a monitor only after its cell changed, its
offset tracker was replaced, re-anchored or invalidated, or a prober count flipped 0 <-> >0 in the 8x8 chunk of its
cell or of an offset cell; Workable.GetCell types re-read the cell at the slot) [measured: reports/test13-nav-and-baselines.md
§2.1-2.3, U60; design: reports/nav-reachability.md §3]:
- **The input list above is complete for vanilla's monitored types**: 2,727,968 (McBench, 40 dupes) + 2,379,690 (jet,
  122 dupes) skipped slots were each recomputed with the game's code and matched, including forced events (6 doors
  locked/restored, 4 path cells turned solid and dug out, 3 dupes unsuited/re-suited, 3 teleported, 20 loose items
  moved, 20 stored items dropped). A sampled shipping self-check also found 0 differences.
- **Reachability changes rarely**: 97.6 % (McBench) and 98.0 % (jet) of slots needed no recompute; reruns were dirty
  entries (50k), new entries (22k) and prober flips (5.5k) out of 3.33 M slots.
- **The census is almost all pickupables**: 10,936 monitors on McBench = 10,916 Pickupable (486 Standard, 10,430
  OffsetTable trackers), 9 Constructable, 7 Diggable, 3 Deconstructable, 1 Storage; transform-cell types 0.1 %.
- Saving: `UpdateReachability` 6.9 -> 2.9 ms/gs (-4.0, -58 %); with the path-validation cache on as well, M1 146.5 ->
  143.3 ms/gs and fps +2 to +4 % after allowing for drift. Not resolved on jet (window noise ±3 ms/gs).
- Limits: it shows completeness on these two colonies under these events, not a proof for modded workables (a type
  overriding `GetCell`/`GetOffsets`, or code writing `cachedCell`, tracker fields or prober counts directly, needs its
  own events), and the prober-flip stamp is an over-approximation by chunk.

```csharp
// Main thread only. Cheap: reads the cached probe.
static bool DupeCanUse(Navigator nav, Workable w) => nav.CanReach(w);   // IApproachable overload
static int  CostTo(Navigator nav, int cell) => nav.GetNavigationCost(cell); // -1 if unreachable

// Custom search (expensive, synchronous):
class FirstLitFloorQuery : PathFinderQuery {
    public override bool IsMatch(int cell, int parent_cell, int cost) {
        if (Grid.LightIntensity[cell] <= 0) return false;
        SetResult(cell, cost, NavType.Floor);
        return true;   // stops at first match in cost order
    }
}
```

Built-in shared query objects (`PathFinderQueries.cellQuery`, `cellCostQuery`, `safeCellQuery`, `idleCellQuery`, `mineableCellQuery`, `floorCellQuery`, ...) are static singletons: do not keep references across frames or use them off the main thread. [code: AC/PathFinderQueries.cs]

## Moving an entity

- `GoTo(cell, offsets)` places the private `targetLocator` object at the cell and calls `GoTo(target, offsets, NavigationTactics.ReduceTravelDistance)`; that enters `normal.moving`, copies offsets into `targetOffsetsBuffer`, clears the reserved cell and calls `AdvancePath()`. Returns `IsMoving()`. [code: AC/Navigator.cs GoTo]
- `AdvancePath`: arrival -> `Stop(arrived_at_destination: true)` (state `normal.arrived`); otherwise validate the current path, else pick a stand cell with `tactic.GetCellPreferences(...)`, build a path from the cached probe grid (`PathGrid.BuildPath`), else run a synchronous `PathFinder.UpdatePath` (and, for async navigators, `ApplyNavigationFailedPenalty`). No path -> `Stop()` (state `normal.failed`, event `NavigationFailed` when there was no target). Each step triggers `GameHashes.PathAdvanced`. [code: AC/Navigator.cs AdvancePath, Stop]
- In chore state machines use the existing `MoveTo` helpers of `GameStateMachine` rather than calling `GoTo` directly (state-machines.md).

## Nav grids by id

[code: AC/GameNavGrids.cs, AC/Navigator.cs OnPrefabInit, AC/Pathfinding.cs; read for the test mod's RemoteWork, reported]
- "RobotNavGrid" (`BaseRoverConfig`) = the Duplicant transitions (set A, 133 before mirroring) plus a 2-tile climb up
  and down, with Duplicant 1x2 bounds and only `FloorValidator(is_dupe: true)` + `LadderValidator`, so only Floor and
  Ladder cells are valid. Anim names of transitions: kanim-data-and-loading-screen.md "Useful Duplicant animations".
- `Navigator.OnPrefabInit` reads `NavGridName` and builds the `PathGrid` from `maxProbeRadiusX/Y`, so a prefix there
  changes grid and reach per instance (no prefab postfix needed).
- `Pathfinding.GetNavGrid(id)` calls `Debug.LogError` for an unknown id (crash screen, PITFALLS #218): look it up in
  `Pathfinding.Instance.NavGrids` instead.
- **A grid can be added at run time** [code: AC/NavGrid.cs, AC/NavGridUpdater.cs, AC/Pathfinding.cs, AC/Navigator.cs;
  built and assigned in game by the test mod's RemoteWork, batches 10-11a]: `new NavGrid(id, transitions, navTypeData,
  boundingOffsets, validators, updateRangeX, updateRangeY, maxLinks)` builds the whole graph in its constructor
  (`InitializeGraph`), and `Pathfinding.Instance.AddNavGrid` makes `GetNavGrid(id)` find it; `UpdateNavGrids` updates
  every grid every sim step, so a late grid stays current. The constructor numbers the transitions **in the array it is
  given** (`transitions[i].id = i`) and sets `maxLinksPerCell = maxLinks + 1`: pass the source grid's
  `maxLinksPerCell - 1` to copy it. `NavGridUpdater.CreateLinks` has no cap: overflowing `maxLinksPerCell` is a
  `Debug.LogError` (crash screen, PITFALLS #257). `ValidNavTypes` = the nav types its transitions use; a navigator's
  PathGrid is sized from them in `Navigator.OnPrefabInit` (a prefix there switches one object to the grid).
- Validators can be shared: each grid only adds its own `AddDirtyCell` to `validator.onDirty`, and `NavGrid.Clear()`
  (which would unhook them) is never called by the game. `LadderValidator`: Ladder valid = `Grid.HasLadder[cell]` and
  bounds clear; `FloorValidator(is_dupe)` also counts the cell just above a ladder or pole top as a floor.
- `Navigator.Deserialize` keeps the saved nav type only if the current grid has it, so an object saved on a ladder and
  loaded with a floor-only grid falls back to Floor.
- **Giving ladders to an entity without `Health` makes it fall on every ladder cell.** A `Pickupable` keeps the item
  faller unless the object has `Health` (`Pickupable.OnSpawn`), and `FallerComponents` adds gravity on each cell change
  where the cell under the feet is not `Grid.Solid`: every ladder cell. Duplicants and Rovers have `Health`; the Remote
  Worker does not. Set `handleFallerComponents = false` before `Pickupable.OnSpawn` (e.g. in the `Navigator.OnPrefabInit`
  prefix that switches the grid) and handle falling yourself; `NavGrid.OnNavGridUpdateComplete` (every frame from
  `Pathfinding.UpdateNavGrids`, with the dirty cells) is a cheap place to check. PITFALLS #227,
  robots-bionics-and-remote-work.md "Remote work". [code: AC/Pickupable.cs, AC/FallerComponents.cs; seen: test batch 14]

## Transitions: names, validity, how a move ends

[code: AC/TransitionDriver.cs, AC/NavGrid.cs Transition, AC/GameNavGrids.cs; read for the test mod's RemoteWork]
- Anim names: default `"<start>_<end>_<x>_<y>"` in lower case, `_pre` (preAnim) and `_loop` when looping with a pre
  anim. A transition plays only `anim` and `preAnim` (plus each nav type's idle): that is all a grid needs from the
  walker's anim files. `MirrorTransitions` copies a move with x negated and the **same** anim name (Facing flips it).
  RobotNavGrid = `MirrorTransitions(CombineTransitions(setA, setB2))`: set A has a Floor->Floor 2,1 `floor_floor_2_1`,
  set B2 adds a second 2,1 step named `climb_up_2_1` and `climb_down_2_-1`; the Duplicant grid's 2,1 step uses the
  default name, so Duplicants never play `climb_up_2_1` either.
- `Transition.IsValid`: `validNavOffsets` must be valid and `invalidNavOffsets` must not, both relative to the start
  cell. Ladder->Floor 1,0 has an invalid Floor(0,0), so stepping sideways off a ladder happens only where the ladder
  cell is not itself a floor; where it is, the exit is Ladder->Floor 0,0 then a walk.
- **A non-looping transition ends only when its animation ends**: `BeginTransition` plays `transition.anim` once and
  subscribes to AnimQueueComplete (-1061186183); `isComplete` is set in `OnAnimComplete`. A looping one (Floor->Floor
  1,0, Ladder->Ladder 0,±1) ends by position (moves at `transition.speed`). A controller that cannot play a non-looping
  move's anim stays in that move for good: position unchanged, `CurrentNavType` still the start type
  (`SetCurrentNavType(end)` runs only at completion) (PITFALLS #255).
- `TransitionDriver.UpdateTransition` calls every override layer's `UpdateTransition` **before** testing `isComplete`, so
  a layer that sets `navigator.transitionDriver.isComplete = true` (private; publicized) ends the move in the same tick
  (placed at the target, nav type set, `AdvancePath`). Layers are per navigator (`transitionDriver.overrideLayers`), so a
  watchdog layer costs nothing for others. Without layers a navigator moves at `Navigator.defaultSpeed` everywhere.
- **Observing each completed step** [code: AC/TransitionDriver.cs 254-354, U60-763796; read for the test mod's StuckRecovery]:
  `GameHashes.NavigationCellChanged` (915392638) fires only from looping transitions (walk, ladder/pole climb) when the
  position crosses a cell boundary; jumps, mounts and other non-looping moves never raise it. A layer's
  `EndTransition(navigator, transition)` runs **once per move** (`TransitionDriver.EndTransition` returns at once when
  no move is running): after a completed move it runs once `SetCurrentNavType(end)` and the final `SetPosition` are
  done, before `AdvancePath`; it also runs when a move is cut short (`Navigator.Stop`, a new `BeginTransition`), with
  the position mid-move and the nav type still the start type, so filter with `NavTable.IsValid(cell, navType)`.
  Duplicant layers are added in `BaseMinionConfig.BaseOnSpawn` (both models call it from their `OnSpawn`); a postfix
  there is the per-Duplicant hook. `OverrideLayer` keeps no navigator reference: store your own.
- `Navigator.SetCurrentNavType` recomputes `AnchorCell` from the current position: move the object first.

## Falling and entombment (FallMonitor)

[code: AC/FallMonitor.cs, AC/EntombedChore.cs, AC/GameNavGrids.cs 780-944, U60-763796; read for the test mod's StuckRecovery]
- Owners: every Duplicant (both models, `BaseMinionConfig` RationalAi list) and robots through `RobotAi` (Rovers,
  Biobots; `shouldPlayEmotes: false`). Critters use `CreatureFallMonitor`.
- `UpdateFalling` runs every 33 ms (load-balanced, every state) when the navigator is not moving and not in a tube.
  Entombed = `(cell not valid for the nav type && Solid && !DupePassable)` or the head cell `Solid && !DupePassable`,
  or `DupeImpassable` on either. Falling = not valid and not entombed. Out of its world -> `WorldContainer.GetSafeCell()`.
- Losing the floor: `falling_pre` stops the navigator; if any `isEscape` transition starting in the current nav type
  is valid (`AttemptInitialRecovery`, skipped when incapacitated) -> `recoverinitialfall`, whose `Recover()` plays the
  **first valid one in array order** (animated step or hop; downward moves are not escapes), then a 1-in-9
  `CloseCall_Fall` emote. Otherwise `falling` (gravity; grabs a Ladder, Pole or Swim cell on the way).
- Entombed: `entombed.recovering` -> `TryEntombedEscape()`, an **instant** move (`MoveToCell`: SetPosition,
  `Navigator.Stop`, Floor only if incapacitated or forced, re-test, `standing` or `stuck`). Order: cell behind (Facing),
  above-behind, below-behind; 7 fixed neighbours (0,1) (1,0) (-1,0) (1,1) (-1,1) (1,-1) (-1,-1); the monitor's own last
  3 cells; the neighbours again as forced Floor; else `entombed.stuck` (EntombedChore, status `EntombedChore`, anims
  `entombed_floor`/`entombed_ceiling`; never retries, waits for isEntombed to clear). Every test but the forced one uses
  the **current** nav type, and neighbours come before history: a gap across a wall corner beats the corridor the
  Duplicant came from. No status or emote on a successful escape.
- The monitor's history (`safeCells`, 3 entries) is fed by NavigationCellChanged, ObjectMovementWakeUp and
  DestinationReached, unfiltered (it often holds the entombed cell itself). A mod wanting a better choice keeps its
  own history (the test mod's StuckRecovery: ring of 8 standing spots in an override layer, prefixes on `TryEntombedEscape` and
  `Recover`; built 2026-11-20, not yet run in game).

## Abilities

`PathFinderAbilities` (abstract): `Refresh(Navigator)` (called by `GetCurrentAbilities()`, which also rewrites `navigator.cachedCell`), `Clone()` / `RecycleClone()`, `TraversePath(ref PotentialPath, from_cell, from_nav_type, cost, transition_id, submerged) -> bool`, `GetSubmergedPathCostPenalty`. `MinionBrain.OnPrefabInit` sets `MinionPathFinderAbilities`; `CreatureBrain` sets `CreaturePathFinderAbilities` or `RobotPathFinderAbilities` (tag `GameTags.Robots.Behaviours.HasDoorPermissions`). Replace with `navigator.SetAbilities(...)`. [code: AC/PathFinderAbilities.cs; AC/MinionBrain.cs; AC/CreatureBrain.cs]

For async navigators, `Clone()` runs on the main thread inside `TickFrame` (its pool is a non-thread-safe Unity `ObjectPool`), `TraversePath` on the prober thread. Your override must copy every field it needs in `Clone()` and must not touch Unity objects or mutable game state in `TraversePath`. [code: AC/AsyncPathProber.cs; reports/phase3-pathing-build.md sec. 1.2, 744825]

## CellChangeMonitor

`Singleton<CellChangeMonitor>.Instance` (FP): `RegisterCellChangedHandler(Transform, Action<object> callback, object context = null, string debug_name = null) -> ulong`, `UnregisterCellChangedHandler(ref ulong)`, `RegisterMovementStateChanged(Transform, Action<Transform,bool,object>, object) -> ulong`, `UnregisterMovementStateChanged(ref ulong)`, `IsMoving(Transform)`, `MarkDirty(Transform)`. It is drained once per frame in `RenderEveryTick` from `Game.Update` (0.79 ms/frame on McBench, 744825). Handlers may modify the handler list while being invoked; main thread only. [code: FP/CellChangeMonitor.cs; FINDINGS.md sec. 4, sec. 6, 744825]

"Moving" (`IsMoving`, movement-state callbacks) means "marked dirty this frame", not "position changed". Listeners are `KCollider2D`, `KBatchedAnimController` and `KBatchedAnimUpdater`, so skipping `MarkDirty` for a same-spot `SetPosition` flips them to not moving. About 833 dirty transforms per frame at 122 dupes cost 2.1-2.6 ms/frame. The only exact speed-up found: after the loop, `movingTransforms` equals the dirty set in order, so swap it in instead of re-adding the ids (`movingTransforms` / `previouslyMovingTransforms` are `HybridListHashSet<int>` swapped each frame). [code: FP/CellChangeMonitor.cs, 763796; measured: reports/packB-per-frame.md §2.2, U60]

## Ladders and transit tubes in one cell

Read in U60-763325 (checked against the installed 763612) for the test mod's TubeCrossings, which ran in game on 2026-11-18
[code: AC/Ladder.cs, AC/NavGrid.cs Transition.IsValid, AC/Navigator.cs, AC/TravelTubeEntrance.cs, AC/BipedTransitionLayer.cs].
- Navigation sees ladders and tubes only through grid flags: `Grid.HasLadder` / `HasPole` (set in `Ladder.OnPrefabInit`,
  cleared in `OnCleanUp` only when `Grid.Objects[cell, LadderTile]` is empty) and `Grid.HasTube`. Which buildings
  occupy which object layers: buildings-placement-and-build-menu.md "Object layers and replacement".
- Tube exits (`Tube -> Floor/Ladder/Pole`) are valid only from a tube cell whose connections point one way (a tube
  end); entry (`Floor -> Tube`) only where `Grid.HasUsableTubeEntrance`. No transition has offset (0,0), so a ladder in
  a mid-line tube cell adds no transitions: riders pass straight through and climbers pass by.
- A `Navigator` in `NavType.Tube` listens to the partitioner's `objectLayers[1]` (Building) and drops to Floor when its
  cell gets a null there; that is how a Duplicant waiting in a removed tube falls out (PITFALLS #164, #182). Seen in
  game: a rider whose next cell is removed drops to the nearest Floor/Ladder, also at a ladder crossing.
- A Transit Tube Access's charge counts for navigation only after `UpdateCharge()` (it calls
  `Grid.SetTubeEntranceReservationCapacity`) and a nav-grid refresh of its cell; entry is `Floor -> Tube` at offset
  (0, 2) from the access's origin cell (PITFALLS #163) [measured: 2026-11-18].
- Ladder speed comes from `BipedTransitionLayer` (Ladder up/down multipliers, looked up on the Building layer). Climbs
  alternate between about 0.4 s and 0.8 s per cell within one climb on a plain ladder (PITFALLS #166) [measured:
  2026-11-18].
- After painting cells or changing a tube access's charge while paused, `Navigator.CanReach` stays stale until the
  game runs a moment [measured: the test mod's harness, 2026-11-18].
- Replacing the ladder inside a tube crossing (Ladder -> Plastic Ladder, Fire Pole -> Ladder) by Duplicants works and
  leaves the tube, its connections and `NavType.Tube` validity unchanged [measured: leftovers batch, U60-763612;
  mechanism: buildings-placement-and-build-menu.md "Replacement construction and construction sites"].
- "Is this tube cell still connected": `Game.Instance.travelTubeSystem.GetNetworkForCell(cell)` returned null for every
  tube cell, plain ones too; use `GetConnections(cell, false)` and `NavTable.IsValid(cell, NavType.Tube)` (PITFALLS
  #200) [measured: leftovers batch].

## Main-thread-only facts

- `NavGrid.UpdateGraph` (`DevOnly.Assert(Game.IsOnMainThread())` on the development-IL test builds; compiled out of the released 763796+, so nothing warns you), `Pathfinding.*`, `CellChangeMonitor`.
- `PathProber.Run(Navigator)` (static `ScratchPadPool`/`PotentialListPool` are Unity `ObjectPool`s, not thread-safe), `PathFinder.Run/UpdatePath` (static `PathFinder.PathGrid`, `Temp.Potentials`), `PathFinderQueries.*`, `NavigationReservations`, `Navigator.GoTo/AdvancePath/Stop`.
- `Navigator.GetCurrentAbilities()` mutates (`Refresh` writes `cachedCell`). [FINDINGS.md sec. 6, 744825; code: AC/PathFinderAbilities.cs Refresh]
- Safe off-thread in vanilla: only the async prober's own `WorkOrder.Execute` on its private grid.

## Changed in U60

Compared `Navigator`, `NavGrid`, `NavGridUpdater`, `PathFinder`, `PathProber`, `AsyncPathProber`, `PathGrid`, `MinionGroupProber`, `PathFinderAbilities`, `PathFinderQuery`, `FP/CellChangeMonitor` against the pre-U60 744825 decompile (not kept).
- Pathing algorithms unchanged (codegen only). [measured: reports/u60-port-1.md Task 2, U60]
- Offset parameters changed from `CellOffset[]` to `IReadOnlyList<CellOffset>`: `Navigator.GoTo`, `CanReach`, `GetNavigationCost`, `GetNavigationCostIgnoreProberOffset`, `targetOffsets` (now a property over an internal buffer), `PathGrid.GetCostIgnoreProberOffset`, `MinionGroupProber.IsReachable/IsAllReachable`, `Workable.GetOffsets`. Default offsets are `OffsetGroups.Use` instead of `new CellOffset[1]`. Recompile mods that call these. [code: AC/Navigator.cs, AC/MinionGroupProber.cs, AC/PathGrid.cs]
- `PathFinderQuery.IsMatch(cell, parent, cost, PotentialPath.Flags)` overload added (defaults to the old one); `PathFinder.Run` calls the new one. Old overrides still work. [code: AC/PathFinderQuery.cs; AC/PathFinder.cs]
- `NavGrid.UpdateGraph` gained a main-thread development assert; `Grid.RegisterRestriction` delegates to a new overload. [measured: reports/u60-port-1.md Task 2, U60; code: AC/NavGrid.cs]
- `Navigator.AdvancePath` resets a stuck `NavType.Tube` to `Floor` when the path fails and the cell has no tube; `Navigator.OnForcedCleanUp` now nulls `PathGrid`/`NavGrid`. [code: AC/Navigator.cs AdvancePath, OnForcedCleanUp]
- `CellChangeMonitor` gained `RegisterKObject/UnregisterKObject`, `MarkDirty(Transform, Vector3)`, `TryGetCellForPosition` (part of Klei's cell-change rework). [code: FP/CellChangeMonitor.cs]

## Not investigated

- Transition cost tables per nav grid, `NavTableValidator` rules, how suit/door checks are encoded in `MinionPathFinderAbilities.TraversePath` in detail.
- `NavTactic` scoring, `NavigationReservations` semantics.
- Rocket interiors and per-world probing differences beyond the facts above (grids and `MinionGroupProber` are global; see worlds-clusters-dlc.md).

## Sources

- Decompile U60: `AC/Navigator.cs`, `AC/NavType.cs`, `AC/NavGrid.cs`, `AC/NavGridUpdater.cs`, `AC/Pathfinding.cs`, `AC/GameNavGrids.cs`, `AC/PathGrid.cs`, `AC/PathProber.cs`, `AC/AsyncPathProber.cs`, `AC/PathFinder.cs`, `AC/PathFinderQuery.cs`, `AC/PathFinderQueries.cs`, `AC/PathFinderAbilities.cs`, `AC/MinionGroupProber.cs`, `AC/ReachabilityMonitor.cs`, `AC/CreatureBrain.cs`, `AC/MinionBrain.cs`, `AC/BrainScheduler.cs`, `AC/PathProberSensor.cs`, `AC/BaseMinionConfig.cs`, `AC/BaseRoverConfig.cs`, `AC/FetchDroneConfig.cs`, `AC/EntityTemplates.cs`, `AC/MinionIdentity.cs`, `AC/Game.cs`, `AC/GameHashes.cs`, `FP/CellChangeMonitor.cs`.
- Decompile location: `<refs>\game-src-u60-763796\`. The old 744825 decompile is not kept.
- Reports (retired research project, not kept): `FINDINGS.md` sec. 4-6; `reports/phase3-pathing-build.md` sec. 1; `reports/phase3-pathing-and-panels.md` sec. A; `reports/phase3-reprobe-skip.md` sec. 1; `reports/u60-port-1.md` Task 2; `reports/fasttrack-triage.md` rows 14, 15, 19;
  `reports/nav-reachability.md` §1-3; `reports/test13-nav-and-baselines.md` §2.
