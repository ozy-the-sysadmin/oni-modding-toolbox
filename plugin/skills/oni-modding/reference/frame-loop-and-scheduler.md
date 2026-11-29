# Frame loop and scheduler

Build: U60-763325 (public_testing, buildid 26714353). Verified: 2026-11-17. Updated 2026-11-17 night from reports up to test14-caches-subtick.md; render-window section added late night from partial-threading-candidates.md; its measured size added 2026-11-18 from threaded-sim-stage2-results.md. 2026-11-19: Unity 6 profiler frame start, bucket identification after `Clear`, `GameClock.GetTime` resolution (the test mod's PerfMonitor). 2026-11-26: line numbers re-checked in the 763796 decompile, teardown order (`StopBE`) settled, the original player's one-frame lag in frame-time readings and the cost of wrapping every bucket added; research-project pointers removed. Report names in evidence tags refer to the retired research project's reports (not kept); "744825" marks the old pre-U60 decompile and reports. Confidence: high (code paths), medium (timing numbers, U60 unless marked 744825).
Read this when: you need code to run every sim tick, every 200 ms, every frame, or while paused; you need to know what game speed and pause do to your update; or you want to intercept, coarsen or merge update buckets.
Related: state-machines.md (State.Update buckets), native-sim-grid-elements.md (StepTheSim), performance-and-threading.md (cost of each phase), entity-model.md (KMonoBehaviour lifecycle), navigation-and-pathing.md (TransitionDriver), debugging-and-testing.md.

## Summary

- One Unity `MonoBehaviour`, `Game` (`AC/Game.cs`), drives the simulation. `Game.Update` runs the sim; `Game.LateUpdate` runs render-rate buckets. Everything is on the Unity main thread. [code: AC/Game.cs Game.Update, Game.LateUpdate]
- Each frame runs a **whole number of sub-ticks of 1/60 game-s**: at most 12 (0.2 game-s), the fractional remainder carried to the next frame. Every 12th sub-tick first steps the native sim (`Game.UnsafeSim200ms(0.2)`), then runs the buckets. [code: AC/Game.cs Game.SimEveryTick]
- Per sub-tick, every sim bucket group runs **one slot**: the 1-slot every-tick group (60 Hz), one of the 2 slots of the 33 ms group (so 30 Hz per bucket), one of 12 / 60 / 240 slots of the 200 ms / 1 s / 4 s groups. [code: FP/StateMachineUpdater.cs AdvanceOneSimSubTick]
- To get a periodic callback, implement one of `ISimEveryTick`, `ISim33ms`, `ISim200ms`, `ISim1000ms`, `ISim4000ms` (game time, stop when paused) or `IRenderEveryTick`, `IRender200ms`, `IRender1000ms` (real time, keep running when paused) on a `KMonoBehaviour`. Registration is automatic at spawn. [code: FP/KMonoBehaviour.cs KMonoBehaviour.Spawn]
- Sim-rate callbacks receive their nominal period as `dt` (0.2 for `Sim200ms`) except on the first call after registration; game speed changes how many sub-ticks run per real second, not `dt`. Many updaters ignore `dt` altogether (e.g. `ConvertMass` converts exactly 1 s per call). [code: FP/UpdateBucketWithUpdater.cs Update; AC/ElementConverter.cs ConvertMass]
- Without load balancing, **all instances of one type run in the same sub-tick** (one spike every period). Set `simRenderLoadBalance = true` to spread them over the period's sub-ticks. [code: FP/SimAndRenderScheduler.cs ManifestEntry]
- If frames are slower than 66.7 ms at speed 3, the game runs below 3x (the 0.2 game-s cap). [code: Game.SimEveryTick `Mathf.Min(dt, 0.2f)`]
- Pause = `Time.timeScale = 0` via a pause **counter** in `SpeedControlScreen`. While paused: no sub-ticks, but `UnsafeSim200ms(0)` still runs every frame and render buckets and Unity `Update`s keep running. [code: AC/SpeedControlScreen.cs, AC/Game.cs]
- Do not Harmony-patch `UpdateBucketWithUpdater<T>.Update`: for reference-type `T` the code is shared, so the patch hits every bucket. Replace the bucket object in the slot list instead (§ Intercepting buckets).
- Game time comes from `GameClock` (`AC/GameClock.cs`), which advances in 2/60 s steps from its own `ISim33ms` callback. 600 s per cycle; night from 87.5%.

## The frame in Unity's PlayerLoop

Phases from Unity 6's default PlayerLoop (marker types in `UnityEngine.PlayerLoop`); the runtime list of this game was not dumped [report: reports/threaded-sim-stage1-design.md §1.1, not re-checked]. Event order per Unity docs [web: https://docs.unity3d.com/Manual/ExecutionOrder.html, unverified]. Game code per phase: [code] where named, else from the report.

| # | Phase | Game code that runs there | Evidence |
|---|---|---|---|
| 1 | `TimeUpdate` | incremental GC slice (Boehm, `gc-max-time-slice=3`), avg 0.3-0.4 ms/frame | [measured: reports/threaded-sim-stage1-design.md §1.1, U60] |
| 2 | `EarlyUpdate` | scene activation (Awake/OnEnable); `ScriptRunDelayedStartupFrame` = Unity `Start()`, which for every `KMonoBehaviour` is `Spawn()` → `OnSpawn` and scheduler registration; uGUI rect-transform callbacks; input | [code: FP/KMonoBehaviour.cs Start] for Start→Spawn; phase placement [web, unverified] |
| 3 | `FixedUpdate` (0..n times per frame, Unity's fixed step scaled by timeScale; none while paused) | `KComponentSpawn.FixedUpdate` calls `comps.Spawn()` (one-shot, guarded by a `spawned` flag); `KComponentCleanUp.FixedUpdate` only sets a flag. **No gameplay ticks here**: GameComps "FixedUpdate" managers (e.g. `GravityComponents`, falling items) are driven from `KComponentSpawn.Sim33ms`, i.e. the SIM_33ms bucket group | [code: FP/KComponentSpawn.cs, FP/KComponents.cs Sim33ms, FP/KComponentCleanUp.cs]; fixed-step semantics [web, unverified] |
| 4 | `Update.ScriptRunBehaviourUpdate` | `Game.Update` (whole sim, below); `Global.Update` (input, AnimEventManager); `GameScheduler.Update` (timed callbacks); `KComponentSpawn.Update` (`comps.RenderEveryTick(Time.deltaTime)`); `KComponentCleanUp.Update`; UI and per-object `Update`s | [code: AC/Game.cs, AC/Global.cs, AC/GameScheduler.cs, FP/KComponentSpawn.cs] |
| 5 | `Update.ScriptRunDelayedTasks` etc. | coroutines (`yield null`), `Invoke` | [report: threaded-sim-stage1-design.md §1.1] |
| 6 | `PreLateUpdate.ScriptRunBehaviourLateUpdate` | `Game.LateUpdate` (render buckets, `BrainScheduler`); `Global.LateUpdate` (`KBatchedAnimUpdater.LateUpdate`: anim advance and anim events); `World.LateUpdate` (ground and kanim batch render, falling water); `PropertyTextures.LateUpdate` | [code: AC/Global.cs LateUpdate, AC/World.cs LateUpdate]; rest [report] |
| 7 | `PostLateUpdate` | canvas rebuild/batching (`PlayerUpdateCanvases`, TMP/LocText), culling and 15 cameras with their `OnRenderImage`/`OnPostRender` callbacks, `WaitForEndOfFrame` coroutines, present. About 2.8 ms/frame of engine time | [measured: reports/threaded-sim-stage1-design.md §1.2, U60]; contents [report] |

- An entity spawned during a frame gets `OnSpawn` and its bucket registration in a later `EarlyUpdate` (not mid-sim) [inferred from Unity's delayed-Start rule].
- The script execution order between `Game`, `Global`, `World`, `PropertyTextures` and UI within one phase is set in the Unity project, not in code, and is still undetermined.
- `Time.deltaTime` is fixed for the whole frame, so code that defers the sim to later in the same frame still sees the same `dt` [report: threaded-sim-stage1-design.md §1.1].
- In Unity 6 the profiler frame starts at `Initialization.ProfilerStartFrame` (the old `TimeUpdate.ProfilerStartFrame`
  type is obsolete-as-error), i.e. after the next frame's `TimeUpdate`; a custom `PlayerLoopSystem` inserted there is a
  frame-boundary callback that lines up with ProfilerRecorder frames. The game never calls `PlayerLoop.SetPlayerLoop`.
  [code: shipped UnityEngine.CoreModule.dll; used by the in-game performance monitor, ran in game in the test mod before it
  moved to the performance mod] (main-thread-time.md §6)

### The render window: what runs after LateUpdate

"Render window" = from the end of `PreLateUpdate.ScriptRunBehaviourLateUpdate` to the start of the next frame's
`EarlyUpdate`, the part of the frame a background job could overlap without colliding with gameplay scripts. It is
**not** pure engine work. [report: reports/partial-threading-candidates.md §1; costs measured in m0-engine-time.md §1,
test15-combined-zoom.md §4.3, parallel-packs.md §4, U60]

| Phase | Main-thread cost (McBenchU60) | Game code there | Writes game state? |
|---|---|---|---|
| `PostLateUpdate.PlayerUpdateCanvases` | 1.1-1.5 ms engine batching + 0.24 ms C# | uGUI layout/graphic rebuild: TMP/`LocText`, 6 game layout classes | UI objects only |
| `PostLateUpdate.FinishFrameRendering` | ~1.2 ms (15 cameras; culling 0.37-0.38, drawing 0.22-0.25) | 12 `OnRenderImage` post effects, 2 `OnPreCull`, 6 `OnPostRender` visualisers (range, sky, scanner, rocket, impactor, `NavPathDrawer`) that **read** Grid and sim state; `OnBecameVisible/Invisible` (health and progress bars) | enable flags only |
| `TriggerEndOfFrameCallbacks` | small | `WaitForEndOfFrame` coroutines at 25 sites; `WarpPortal`, `AutoRocketUtility`, `CarePackageContainer`, `EntityCellVisualizer` are gameplay | yes, rarely |
| present, next `TimeUpdate` | GC slice 0.3-0.8 ms; vsync wait ~1.2 ms with the game's vsync | none | no |
| next `EarlyUpdate` | | scene activation, `Start()` → `OnSpawn` | yes |

- Total: **about 3.1-3.5 ms per frame** (+1.2 ms with vsync on). Work whose output is drawn this frame must be joined
  **before `FinishFrameRendering`**, which leaves only the canvas phase, **about 1.3-1.5 ms**.
- No sim subsystem can be time-shifted into this window exactly: between the window and any sim slot of the next frame
  run ~4.1 sim sub-ticks (McBench, speed 3), `OnSpawn`s, and `Game.Update`'s pre-sim managers, so a shifted system
  would see different inputs. Only presentation work that reads state final after LateUpdate qualifies
  (PropertyTextures texture jobs, kanim batch byte writes, conduit-flow mesh build): 0.3-0.85 ms estimated, 0.15-0.6 ms
  after derating, +1 to +4 % fps. The pure data-parallel sim kernels are better served by in-frame fork-joins on
  `GlobalJobManager`. [estimate: partial-threading-candidates.md §0, §3]
- **Measured in game (2026-11-18)** with a sim thread released after
  `PostLateUpdate.ScriptRunDelayedDynamicFrameRate` and parked first in `EarlyUpdate`: release to park ≈ 3.0 ms per
  frame on McBenchU60 zoomed out, of which ≈ 2.4 ms engine work (canvases, cameras, present, `TimeUpdate`,
  `Initialization`) and 0.6 ms poll service; the main thread's game code between park and release was 11.2 ms
  (EarlyUpdate..PreUpdate 0.44, Update 3.12, LateUpdate..release 7.65). The window confirms the estimate above and is
  too small to hide the sim behind (whole-sim-threading.md). [measured: reports/threaded-sim-stage2-results.md §5, U60]
- That report also places `GravityComponents` in `FixedUpdate`; in the U60 code it runs from `KComponentSpawn.Sim33ms`
  (row 3 of the table above). Its conclusion does not depend on this.

### Game.Update (AC/Game.cs:1389)

Skipped entirely while `Game.isLoading`. Otherwise, with `deltaTime = Time.deltaTime` (scaled by game speed), once per frame:

1. `gasConduitSystem.Update()`, `liquidConduitSystem.Update()`, `solidConduitSystem.Update()` (utility network rebuilds).
2. `circuitManager.RenderEveryTick(dt)`, `logicCircuitManager.RenderEveryTick(dt)`, `solidConduitFlow.RenderEveryTick(dt)`.
3. `Pathfinding.Instance.RenderEveryTick()`, `Singleton<CellChangeMonitor>.Instance.RenderEveryTick()`.
   `Pathfinding.RenderEveryTick` only calls `NavGrid.DebugUpdate` (debug drawing of nav cells); dirty nav cells are
   applied inside the sim (`UnsafeSim200ms` → `Pathfinding.UpdateNavGrids`). [code: Pathfinding.cs, 763796; report:
   overlap-rework-study.md §6]
4. `SimEveryTick(deltaTime)`: the whole sim for this frame (below).
5. `AsyncPathProber.Instance.TickFrame()`: collect finished path probes, queue up to 4 new ones (see navigation-and-pathing.md).

### Game.SimEveryTick (AC/Game.cs:1415), private

```
dt = min(dt, 0.2); simDt += dt
if simDt >= 1/60:
    repeat:
        simSubTick = (simSubTick + 1) % 12
        if simSubTick == 0: hasFirstSimTickRun = true; UnsafeSim200ms(0.2)   // native step + conduits + power
        if hasFirstSimTickRun: StateMachineUpdater.AdvanceOneSimSubTick()
        simDt -= 1/60
    while simDt >= 1/60
else:
    UnsafeSim200ms(0)                                                        // frame with no sub-tick
```
(paraphrase, not Klei's code) [code: AC/Game.cs SimEveryTick]

- **Whole sub-ticks only.** The remainder below 1/60 stays in `simDt`, so game time is exact over frames; the excess above 0.2 game-s per frame is dropped. Since `simDt < 1/60` after each frame, at most 12 sub-ticks run per frame.
- On the 200 ms sub-tick, `UnsafeSim200ms(0.2)` runs **before** that sub-tick's buckets. Buckets do not run until the first 200 ms step (`hasFirstSimTickRun`).
- A frame that runs no sub-tick still calls `UnsafeSim200ms(0)`, so sim results (element changes, callbacks, spawned ore) can be applied on any frame, including paused frames.
- Sub-ticks per frame = speed × 60 × real frame time, capped at 12:

| Speed | 60 fps | 44 fps | 26 fps | 22.5 fps |
|---|---|---|---|---|
| 1 | 1 | 1.4 | 2.3 | 2.7 |
| 2 | 2 | 2.7 | 4.6 | 5.3 |
| 3 | 3 | 4.1 | 6.9 | 8.0 |
| 10 (debug ultra) | 10 | 12 (cap) | 12 | 12 |

(arithmetic [inferred]). Measured at speed 3: 4.4-4.8 per frame at ~40 fps [measured: reports/test14-caches-subtick.md §3.1, U60]; 6.7 at 25.8 fps [measured: reports/subtick-30hz.md §2, U60]; debug ultra (timeScale 10) gave 12 per frame and only 4.6x real time on a 40-dupe colony [measured: reports/test14-caches-subtick.md §3.1/§3.4, U60].

**Once per frame, never per sub-tick:** the rest of `Game.Update` above, `Game.LateUpdate` (render buckets, one `BrainScheduler` pass, status items, conduit visualisers), anim advance (`KBatchedAnimUpdater`, from scaled `Time.deltaTime`, independent of sub-ticks), `Global.Update`, `GameScheduler.Update`, `KComponentSpawn.Update`, `PropertyTextures`. [code for the methods named in the PlayerLoop table; report: subtick-30hz.md §1.2 for the list]

### Game.UnsafeSim200ms (AC/Game.cs:1444)

1. Builds `simActiveRegions` from every **discovered** `WorldContainer` (offset, size, sunlight, cosmic radiation) and sends `SimMessages.NewGameFrame(dt, regions)`. Undiscovered worlds are not simulated by the native sim.
2. `StepTheSim(dt)` (AC/Game.cs:1078): `PrepareGameData` rendezvous with SimDLL, re-points the `Grid` native arrays, applies the event lists (element changes, solid changes, callbacks, falling liquid, dig, spawned ore, FX, unstable ground, world damage, mass consumed/emitted, disease, component state, radiation, melts, overheat, backwall). Then, **only if dt > 0**: `conduitTemperatureManager`, `conduitDiseaseManager`, gas/liquid/solid `ConduitFlow.Sim200ms`, `accumulators`, `plantElementAbsorbers`; then `circuitManager.Sim200msFirst`, `energySim.EnergySim200ms`, `circuitManager.Sim200msLast`. Details: native-sim-grid-elements.md.
3. `GeothermalVent.ProcessEmittedMass()` (new in U60).
4. If the native side processed frames: `World.UpdateCellInfo(...)`, then `Pathfinding.Instance.UpdateNavGrids()`.

Conduit flow itself steps once per game-second inside `ConduitFlow.Sim200ms` (it accumulates `dt` in `elapsedTime` and acts when it reaches 1 s) [measured: FINDINGS.md §5, 744825; code: AC/ConduitFlow.cs Sim200ms, 763796]. After a whole-game freeze, pipe packets therefore stay still about 0.3 s longer than everything else, waiting for their next once-per-game-second step: pipes that "stall while the rest runs" were, in a 2 × 3 min recording, always a GC freeze seen through the overlay [measured: retired project's pipe-watch recordings, 744825].

### Game.LateUpdate (AC/Game.cs:1536)

1. `OnSpawnComplete` one-shot; pause edge detection: when `Time.timeScale == 0` flips, sets `IsPaused` and triggers `GameHashes.PauseChanged` (-1788536802) on `Game`.
2. Conduit system updates again, overlay mode switching, `ConduitFlowVisualizer.Render` for gas/liquid/solid.
3. Status item and prioritizable renderers (`statusItemRenderer.RenderEveryTick()`), overlay icons.
4. `StateMachineUpdater.Render(Time.unscaledDeltaTime)` (RENDER_200ms and RENDER_1000ms groups), then `StateMachineUpdater.RenderEveryTick(Time.unscaledDeltaTime)` (RENDER_EVERY_TICK group; `BrainScheduler` runs here, see duplicants-brains-chores.md).
5. Selected navigator path drawing, `KFMOD.RenderEveryTick(Time.deltaTime)`.

## Buckets: StateMachineUpdater (FP/StateMachineUpdater.cs)

Storage, from the outside in [code: FP/StateMachineUpdater.cs, FP/UpdateBucketWithUpdater.cs]:
- `StateMachineUpdater` (singleton) holds one `BucketGroup` per `UpdateRate` (FP/UpdateRate.cs), in lists `simBucketGroups` (order EVERY_TICK, 33ms, 200ms, 1000ms, 4000ms) and `renderBucketGroups` / `renderEveryTickBucketGroups`.
- A `BucketGroup` has `bucketFrames: List<List<BaseUpdateBucket>>`, one inner list per slot, and a cursor `nextUpdateIndex`. `AdvanceOneSubTick(dt)` calls `Update(dt)` on every bucket in the current slot whose `count != 0`, then moves the cursor round-robin.
- A bucket is an `UpdateBucketWithUpdater<T>` (subclass of `BaseUpdateBucket`, with `name`, `frame` = its slot). It holds a `KCompactedVector<Entry>` with `Entry { T data; float lastUpdateTime; IUpdater updater; }`, a `pendingRemovals` list and an optional `batch_update_delegate`.

| `UpdateRate` (enum value) | Group slots | Advanced by | dt passed to callbacks | Runs when paused |
|---|---|---|---|---|
| `RENDER_EVERY_TICK` (0) | 1 | `Game.LateUpdate` every frame | `Time.unscaledDeltaTime` | yes |
| `RENDER_200ms` (1) | 1, no sub-ticks | `Game.LateUpdate`, when >= 0.2 s real time accumulated | accumulated real time (>= 0.2), then reset to 0 | yes |
| `RENDER_1000ms` (2) | 1, no sub-ticks | same, threshold 1.0 s | accumulated real time (>= 1.0) | yes |
| `SIM_EVERY_TICK` (3) | 1 | each sim sub-tick | 1/60 | no |
| `SIM_33ms` (4) | 2 | each sim sub-tick | 2/60 | no |
| `SIM_200ms` (5) | 12 | each sim sub-tick | 0.2 | no |
| `SIM_1000ms` (6) | 60 | each sim sub-tick | 1.0 | no |
| `SIM_4000ms` (7) | 240 | each sim sub-tick | 4.0 | no |

[code: FP/StateMachineUpdater.cs Initialize, AdvanceOneSimSubTick, Render, RenderEveryTick, BucketGroup.InternalAdvance]

- A sim group with N slots runs each slot once every N sub-ticks, so every bucket in it runs exactly once per period. The 33 ms group is therefore already a 30 Hz group; only `SIM_EVERY_TICK` runs at 60 Hz.
- A new bucket goes into the group's next slot round-robin (`BucketGroup.AddBucket`, which also sets `bucket.frame`), so different types land in different sub-ticks.
- `Update(dt)` returns at once while `KMonoBehaviour.isLoadingScene`; otherwise it frees pending removals, then either calls the batch delegate with the whole entry list, or loops entries with a non-null updater calling `updater.Update(data, dt - entry.lastUpdateTime)` and then sets `lastUpdateTime = 0`. The loop bound is taken before the loop, so entries added during it wait for the next visit.
- Removal is deferred: `Remove` nulls the entry's updater (it is skipped) and frees it at the start of the bucket's next run.
- **An exception in a bucket wedges the sim.** `BucketGroup.AdvanceOneSubTick` has no try/catch and moves
  `nextUpdateIndex` only after its loop, so the same slot throws again every frame; `Game.Update` is left after one
  sub-tick each frame. The colony then runs one sub-tick per frame (~1.3x at speed 3) and everything later in
  `Game.Update` never runs, including `AsyncPathProber.TickFrame` (reachability ages grow without bound). One NRE in an
  SMI update suffices (seen: `BreathabilityDiagnostic.CheckLowBionicOxygen`, `RecentThingConversation.NewTarget` on
  dupes missing monitors). Check Player.log for a repeated exception before trusting any measurement. [code:
  FP/StateMachineUpdater.cs AdvanceOneSubTick, 763796; measured: reports/test4-pathing.md §5, test5-builds-5-6.md §2, 744825]

### dt per entry: Entry.lastUpdateTime

- At registration (`SimAndRenderScheduler.Schedule`, and the state-machine path in `StateMachine.cs` ~855) `lastUpdateTime = StateMachineUpdater.GetFrameTime(rate, bucket.frame)`: the part of the period already gone since the bucket's slot last ran. The first call therefore gets `period - lastUpdateTime` ≈ the time since registration; every later call gets the full period. [code: FP/StateMachineUpdater.cs BucketGroup.GetFrameTime; FP/SimAndRenderScheduler.cs Schedule]
- Edge case (from reading `GetFrameTime`): an entry registered between sub-ticks into the slot that ran last gets first-call dt **0** after waiting a full period, except when that slot is the group's last one (then it gets the full period). In the 2-slot 33 ms group this is half of all registrations. Harmless for dt-ignoring updaters; dt-integrating ones lose up to one period. [code: FP/StateMachineUpdater.cs GetFrameTime; consequence inferred]
- An entry removed (state exit, despawn) loses the unrun part of its period. [code: UpdateBucketWithUpdater.Remove]
- Because the game passes `dt - lastUpdateTime`, a wrapper can make an entry **skip** a call and owe the time by doing `lastUpdateTime -= dt`; the next call that runs (the wrapper's, the game's own `Update` after unwrapping, or a flush) delivers all of it. Used by the coarse-tick design [report: reports/coarse-tick-engine.md §1.3, not run in game].

### Many updaters ignore dt

- `ElementConverter`'s `ConvertMass` (`SIM_1000ms`, load balanced) discards `dt` and converts `1 s × speed multiplier` of mass per call, so calling it half as often halves every electrolyser, diffuser etc. [code: AC/ElementConverter.cs States (Update "ConvertMass"), ConvertMass]
- `Transition(...)` buckets are condition checks that ignore dt [report: coarse-tick-engine.md §1.1, not re-checked].
- A static IL taint scan of `dt` from each bucket's root updaters, weighted by measured per-bucket cost on a 40-dupe colony (386 buckets): 64.6 ms/gs ignores dt, 31.3 threshold, 10.9 nonlinear, 11.7 unknown, **1.4 ms/gs linear candidate**; hand review found almost no truly dt-linear non-dupe type [report: reports/coarse-tick-engine.md §2.2, derived (scan × measured costs), not a measurement].
- What running a 200 ms / 1000 ms updater only every K periods does (code read) [code: AC/Reactor.cs, 763796; report:
  coarse-tick-engine.md §2.3-2.4, subtick-30hz.md §2]:
  - `Reactor`: never coarsen. `React(dt)` is linear but `Cool` is `GameUtil.ForceConduction(fuel, coolant, dt * 5f)`,
    which saturates, and the vent (coolant > 673.15 K) and meltdown (fuel ≥ 3000 K) thresholds can be crossed.
  - `Exhaust` moves one item per call (lumpy); `Sublimates` off-gasses in K× puffs against its pressure cap
    (corrosion halves at K = 2); `Effects` durations overrun by up to K − 1 s.
  - The `Rot` bucket only refreshes status (spoilage is integrated by the `AmountInstance` batch); refresh-only buckets
    (status items, tags, `Transition(...)`, `RequireInputs`, `UpdateReachability`) are merely late.
  - `Work(*)` (33 ms) cannot be merged: overshoot past the work time is dropped. `GasLiquidExposureMonitor` is the one
    33 ms candidate (linear in dt).
- `SolidConduitDropper.Update` calls `storage.DropAll()` every frame, paused or not (a `root.Update` state callback).
  [code: AC/SolidConduitDropper.cs, 763796]
- Consequence: you cannot slow a bucket down and hand it a bigger dt and expect the same result. Classify first: dt-linear, threshold/eventful (events late, lumps bigger), dt-ignoring refresh (just late), dt-ignoring rate-dependent (throughput changes: never coarsen) [report: coarse-tick-engine.md §2.1].

### Who fills the buckets

| Source | How it registers | Bucket name |
|---|---|---|
| `KMonoBehaviour` implementing `ISim*`/`IRender*` | `KMonoBehaviour.Spawn` calls `SimAndRenderScheduler.instance.Add(this, simRenderLoadBalance)` when `autoRegisterSimRender` is true (default); `OnDestroy` calls `Remove(this)` | `"<Type.Name> <RATE>"`, e.g. `"Pump SIM_1000ms"` |
| Any other object (managers) | explicit `SimAndRenderScheduler.instance.Add(obj, load_balance)` / `Remove(obj)`; e.g. `Game` adds `roomProber`, `spaceScannerNetworkManager`, `KComponentSpawn.instance` (its `Sim33ms`/`Sim200ms` drive the GameComps managers) | same |
| Batch types | `SimAndRenderScheduler.instance.RegisterBatchUpdate<ISim200ms, AmountInstance>(AmountInstance.BatchUpdate)` and `<ISim1000ms, SolidTransferArm>` in `Game` (AC/Game.cs:984-985) | per-entry calls replaced by one delegate call |
| State machines | `State.Update(callback, UpdateRate rate = SIM_200ms, bool load_balance = false)`, `UpdateTransition`, `Transition(state, condition, rate = SIM_200ms)`, `BatchUpdate`, `FastUpdate` (AC/GameStateMachine.cs:347-422, 2155) | `smName.statePath`, `Transition(<target>)`, `Work(<T>)` (see state-machines.md) |

[code: FP/SimAndRenderScheduler.cs Add, Schedule, ManifestEntry, RegisterBatchUpdate; FP/KMonoBehaviour.cs Spawn, OnDestroy; FP/KComponentSpawn.cs]

- `SimAndRenderScheduler.Add` registers the object once **per interface it implements** (`GetImplementedInterfaces`), so one class can implement both `ISim200ms` and `IRender1000ms`. Its buckets are `UpdateBucketWithUpdater<ISim200ms>` etc. (T = the interface); `bucketTable` maps name → bucket array.
- State-machine buckets are created when a state machine's first instance needs them; `Game.OnDestroy`/`DestroyInstances` clear the updater, so they are rebuilt on every load [report: coarse-tick-engine.md §1.1; teardown: code below].
- The per-rate dispatch methods `SimAndRenderScheduler.Sim200msUpdater.Update(ISim200ms, float)` etc. (FP/SimAndRenderScheduler.cs:86-188) are small non-generic methods: good Harmony targets if you must intercept every call of one rate.
- Not buckets: GameComps managers' loops (inside `KComponentSpawn`'s entry), `ScenePartitioner`, conduits, `EnergySim`, `PlantElementAbsorbers`.

### Load balancing

- `load_balance = false` (default for components): every instance of a type shares **one** bucket in **one** slot. With 500 instances, all 500 run on the same sub-tick, once per period.
- `load_balance = true`: the type gets N buckets (N = slots of that rate: 2 for 33 ms, 12 for 200 ms, 60 for 1000 ms, 240 for 4000 ms) spread over consecutive slots; instances are assigned round-robin (`Entry.nextBucketIdx`), so each sub-tick handles about 1/N of them. Same period, same dt, smoother frame times.
- In 1-slot groups (render groups, `SIM_EVERY_TICK`) load balancing does nothing.
- The flag must be the same for every registration of a bucket name; a mismatch trips a `DevAssertArgs` (active on this development build). Because the name uses only `Type.Name`, a mod type that shares a short name with a vanilla type and rate shares (and must agree with) its bucket. [code: FP/SimAndRenderScheduler.cs ManifestEntry, MakeBucketId]
- Batch delegates cannot be load balanced (asserted in `RegisterBatchUpdate`).
- Measured consequence of unbalanced types: the `ScenePartitioner SIM_1000ms` sweep is 9-10 ms in one frame per game-second on the test colonies (mechanism: entity-model.md "GameScenePartitioner") [measured: reports/m0-engine-time.md §2.2, test12-packA.md, U60]. Frame model and budgets: performance-and-threading.md.

### Intercepting buckets: do not patch the generic Update

- **Unsafe:** a Harmony patch on `UpdateBucketWithUpdater<T>.Update`. Mono compiles one shared body for all reference-type `T` (state-machine instances, `ISim*` interfaces), so the patch applies to every bucket in the game, and a patch written against one `T` dispatches through the wrong interface for the others [report: reports/coarse-tick-engine.md §1.2, not re-checked; Mono generic sharing].
- **Bucket swap (used by the coarse-tick, sub-tick-merge and threaded-family designs):** replace the bucket object **only inside `BucketGroup.bucketFrames`** (private; reach it by reflection or a publicizer) with your own `BaseUpdateBucket` subclass that wraps the original.
  - SMIs and `SimAndRenderScheduler` handles keep pointing at the original bucket, so `Add`/`Remove` keep working untouched; only `AdvanceOneSubTick`'s `bucket.Update(dt)` reaches the wrapper.
  - Keep the same `name` and forward `count` and `Remove`, so profilers keyed on bucket name still work.
  - Wrap new buckets with a postfix on `BucketGroup.AddBucket`; wrap existing ones once in a running game; put the originals back on disable (the list size never changes). `StateMachineUpdater.Clear` on scene change drops wrappers with the groups.
  - If two mods wrap, the second must detect a foreign wrapper type and leave it alone or chain through an inner reference.
  - `StateMachineUpdater.Clear()` keeps the singleton but replaces `bucketGroups` (and every `BucketGroup`): key "the
    buckets I wrapped" on the `bucketGroups` list reference, not on the updater.
  - Telling buckets apart: a state-machine bucket created with an explicit name (`State.Update("UpdateNavigator",
    ...)`) carries only that name; the closed type `UpdateBucketWithUpdater<T>` (T = the SMI type, nested in its
    component or state-machine class) names the owner reliably. ISim/IRender buckets have T = the interface and the name
    "<Type.Name> <RATE>". Entries: field `entries` (`KCompactedVector<Entry>`) -> `GetDataList()` -> `Entry.data`. Chore
    SMI types are nested in `Chore` subclasses (`FetchAreaChore.StatesInstance`, `WorkChore<T>.StatesInstance`: test
    `IsSubclassOf(typeof(Chore))` on the declaring type, the open generic for `WorkChore`1`); `ChoreDriver` buckets mix
    Duplicants, critters and robots. [code: FP/StateMachineUpdater.cs; seen: the test mod's PerfMonitor (since moved to the performance mod), batch 12]
  - A wrapper that re-implements the loop must replicate it exactly (pending removals, batch delegate, `dt - lastUpdateTime`, zeroing); fingerprint the game's IL so a game update stands the feature down.
  - Identify a bucket by name **and** rate **and** the data type's outermost declaring type, never by name alone
    (`Transition(root.entombed)` exists for both `BurrowMonitor` and `FallWhenDeadMonitor`). Batch buckets
    (`AmountInstance`, `SolidTransferArm`) must keep the game's path. [report: coarse-tick-engine.md §1.2]
  - If a wrapper makes entries owe time, pay it before a save: a prefix on `KSerialization.Manager.Clear()` (the first
    statement of `SaveLoader.Save(string)`) plus one on `SaveLoader.Save(BinaryWriter)` runs the game's own updater
    once with the pending dt; guard it (main thread, not mid-bucket, not loading) and make it idempotent. An entry
    removed by a state exit loses up to K periods of owed time: prefer updaters on root states. [report:
    coarse-tick-engine.md §1.3-1.4, §4, built, not run in game]
  - `BucketGroup` has `AddBucket` but no remove: a slot list only grows (until `Clear`), so a wrapper put in place
    stays at its index. Scale and cost of wrapping every non-empty bucket for timing: 1,003-1,035 buckets on the
    40-dupe colony, 307-312 on a cycle-1 colony; 0.18-0.42 s to wrap at a 1 ms per-frame budget; 37.5-43.7 ns per
    wrapped call under Moono (about 17 ns of it inside the timed span); frame rate during the 20 s pass unchanged.
    Classify a bucket once, at wrap time, by sampling up to 32 evenly spread entries for their owner (tag
    `BaseMinion`, `Creature`, `Robot`, `Plant`, a `Pickupable` in or out of storage). [measured:
    reports/mod-perf-port.md stage 4, U60-764025 under Moono; code: FP/StateMachineUpdater.cs]
  [report: coarse-tick-engine.md §1.2, subtick-30hz.md §3.2, threaded-sim-stage0.md; the sub-tick variant ran in game with 0 errors: measured: reports/test14-caches-subtick.md §3.1, U60]

## What merging and coarsening experiments showed

| Experiment | Mechanism | Result |
|---|---|---|
| Sub-tick merge: every-tick allow-list (`UpdateNavigator`, SegmentedCreature body, Dreamer bubbles) run k = ceil(n/2) (max 4) sub-ticks at once, always on the frame's last sub-tick, so nothing is owed between frames | bucket swap + prefix on `Game.SimEveryTick` predicting n with the game's own float arithmetic | M1 151.2 → 147.7 ms/gs (−3.5), ~+1 fps at speed 3 (estimate was −6); nothing at speed 2 (−0.2); 0 mispredictions [measured: reports/test14-caches-subtick.md §3.1-3.2, U60] |
| Coarse tick: allow-listed per-entity buckets on unviewed worlds skip calls and owe time via `lastUpdateTime` | bucket swap, per-entry slot | not run in game; estimate only +0.8 fps, because most other-world time is on worlds with dupes and most expensive types touch dupes, chores or networks [report: coarse-tick-engine.md §0, estimate] |

The every-tick group costs about 20-24 ms/gs at speed 3 (probe hooks on), `UpdateNavigator` 12.4-16.7 of it; the 33 ms group 11-20 ms/gs, `Work(*)` 6.4-9.1 [measured: reports/subtick-30hz.md §2, U60].

Movement quantisation (durable fact about `TransitionDriver.UpdateTransition`) [code: AC/TransitionDriver.cs UpdateTransition]:
- A looping transition adds `dt * speed` per call and completes only when the position strictly **passes** the target; the overshoot is discarded and the next transition starts moving on the next call. A transition of length d takes `floor(d / (dt·speed)) + 1` calls, i.e. about dt/2 extra per transition.
- So a bigger dt is not equivalent: naive dt = k/60 makes travel 3.8 % (k=2), 10 % (k=3), 11.9 % (k=4) slower on random paths [measured: offline harness, reports/subtick-30hz.md §7, re-run in game test14 §3.1].
- Re-splitting the merged dt at each transition boundary matched vanilla on 5000/5000 random-speed paths, but in game **critters walked one sub-tick early**: at round speeds vanilla's repeated float additions land exactly on the target after 30 steps (so need a 31st, excess exactly 1.000 sub-tick), while one multiply `remaining·h` lands just past it. `WalkerNavGrid1x1` −2.6 %, dupes unchanged [measured: reports/test14-caches-subtick.md §3.3, U60; cause: report's estimate]. To merge steps exactly, reproduce the per-step float sum, and test round speeds.
- Other merge effects are bounded by one merged step: other buckets in a skipped sub-tick see a position up to (k−1)/60 s old; a dupe starting to walk in a skipped sub-tick starts up to 1/60 s early [report: subtick-30hz.md §3.3].
- Never merge: collision/tunnelling (`HighEnergyParticle`, missiles, `LogicHEPSensor`), flight/landing, logic timing, per-call counters (`Chatty`), `GameClock` [report: subtick-30hz.md §2].

## Game speed and pause

| Mechanism | Detail | Evidence |
|---|---|---|
| Speed buttons | `SpeedControlScreen.SetSpeed(0/1/2)` sets `Time.timeScale` to the serialized fields `normalSpeed` / `fastSpeed` / `ultraSpeed` | [code: AC/SpeedControlScreen.cs OnChanged] |
| Values | not in code (prefab data). `ToggleRidiculousSpeed` (debug) toggles `ultraSpeed` between 3 and 10, which implies the normal ultra value is 3 | [inferred] |
| Pause | `Pause()` increments `pauseCount`, `Unpause()` decrements (floor 0); `IsPaused => pauseCount > 0`; paused means `Time.timeScale = 0` | [code: AC/SpeedControlScreen.cs] |
| Frame delta | `Time.deltaTime = min(unscaled, Time.maximumDeltaTime = 0.3333) * timeScale` | [measured: reports/phase2c-g1-g8.md §A, 744825] |
| Sim cap | 0.2 game-s (12 sub-ticks) per frame; excess dropped, sub-1/60 remainder carried | [code: AC/Game.cs SimEveryTick] |
| Clock gap | after a long frame at speed 3, `Time.time` advances up to 1.0 s but the sim only 0.2 s; anything animated from `Time.time` (pipe packets) runs ahead of the sim | [measured: reports/phase2c-g1-g8.md §A, 744825] |
| Frame-time lag (original player) | a stall in frame N (300 ms sleep after `Update`) shows in a Stopwatch interval taken between two runs of a per-frame callback in frame N+1, and in `Time.unscaledDeltaTime` only in frame N+2. Under Moono both show in N+1. To attribute a hitch to an event (save, collection, world switch), match the event against this interval **and the one before** | [measured: reports/mod-perf-port.md "Original-game test", U60-764025] |

Consequences:
- Effective speed = min(timeScale, 0.2 / real frame seconds). At speed 3 the sim keeps up only while frames are under 66.7 ms (15 fps); at 10x, under 20 ms. [inferred from the clamp]
- Never call `Time.timeScale = 0` yourself to pause; use `SpeedControlScreen.Instance.Pause()` and always pair it with `Unpause()`, or the counter stays above 0 and the player cannot unpause. Modal screens use the same counter.
- Listen for pause changes with `Game.Instance.Subscribe((int)GameHashes.PauseChanged, ...)`; the payload is a boxed bool.

### Game clock (AC/GameClock.cs)

- `GameClock : KMonoBehaviour, ISim33ms, IRender1000ms`. `Sim33ms(dt)` adds `dt` (2/60) to `timeSinceStartOfCycle`; `Render1000ms` adds real time to `timePlayed`; `LateUpdate` increments `frame`.
- Cycle = 600 game-s. Crossing 600 triggers `GameHashes.NewDay` (631075836) on the clock and on every `WorldContainer`, and starts the autosave (`Game.StartDelayedSave`) if the cycle matches `SaveGame.Instance.AutoSaveCycleInterval`.
- `IsNighttime()` is `GetCurrentCycleAsPercentage() >= 0.875`; entering night triggers `GameHashes.Nighttime` (-722330267). Every 25 game-s block boundary triggers `GameHashes.NewBlock` (-1215042067) with a pooled payload whose `block` field is the block index (schedules use this).
- API: `GameClock.Instance.GetTime()` (float seconds), `GetTimeAsDouble()` (new in U60), `GetCycle()`, `GetTimeSinceStartOfCycle()`, `GetCurrentCycleAsPercentage()`, `GetTimeInCycles()`, `GetFrame()`.
- `GetTime()` is a float sum (`cycle * 600 + time in cycle`): at cycle 2182 it resolves only ~0.1 s, too coarse for
  per-frame differences; use `GetTimeAsDouble()` (the same sum in double). [code: AC/GameClock.cs:138-146]
- Game time has 1/30 s granularity and equals sub-ticks/60 within ±1/30 s. One in-game check found −65 ms over 22,116 sub-ticks with no reference run, cause unknown [measured: reports/test14-caches-subtick.md §3.4, U60].

## Which interface to implement

| You need | Implement / use | Rate and dt | Paused? | Notes |
|---|---|---|---|---|
| Physics-like per-tick logic on an entity | `ISimEveryTick` | 1/60 game-s | stops | runs 3-12 times per rendered frame at speed 3; keep it tiny |
| Movement, short timers | `ISim33ms` | 2/60 | stops | 30 Hz |
| Normal building/critter logic | `ISim200ms` | 0.2 | stops | the default choice; same cadence as the native sim step |
| Slow checks (inventory, room, alarms) | `ISim1000ms` | 1.0 | stops | consider `load_balance` |
| Very slow housekeeping | `ISim4000ms` | 4.0 | stops | |
| Visual updates tied to the frame | `IRenderEveryTick` | every frame, real dt | runs | runs in `Game.LateUpdate` |
| UI refresh a few times per second | `IRender200ms` / `IRender1000ms` | real time | runs | dt is accumulated real time |
| A state-machine state that polls | `State.Update(cb, UpdateRate.SIM_xxx, load_balance)` | as above | as above | see state-machines.md |
| React to a change instead of polling | `Subscribe` to a `GameHashes` event, `CellChangeMonitor`, partitioner | n/a | n/a | cheapest; see entity-model.md |

Integrate with `dt` (not "per call") if your rate might ever change, and accept that the first call's dt is short or 0.

### Run code every sim tick vs every frame (decision table)

| Question | Answer: use |
|---|---|
| Must it scale with game speed and stop when paused (gameplay)? | a sim-rate interface (`ISim*`) or a `State.Update` with a `SIM_*` rate |
| Must it stay in step with the native sim's 200 ms results (cell mass/temperature you just changed)? | `ISim200ms`, or a Harmony postfix on `Game.UnsafeSim200ms` (private) checking `dt > 0` |
| Once per sub-tick for the whole mod (not per entity)? | Harmony postfix on `StateMachineUpdater.AdvanceOneSimSubTick` (FP), or one manager object added with `SimAndRenderScheduler.instance.Add(mgr)` implementing `ISimEveryTick` |
| Must it run while paused (UI, camera, input, overlays)? | `IRenderEveryTick` / `IRender200ms`, or a plain Unity `Update`/`LateUpdate` |
| Visual smoothing of something the sim moves? | `IRenderEveryTick` (or `LateUpdate`), interpolating from the last sim values |
| Heavy work that need not be exact every tick? | `ISim1000ms`/`ISim4000ms` with `simRenderLoadBalance = true` |
| Do not use | `FixedUpdate` for gameplay (Unity's fixed step, not tied to sim sub-ticks; the game uses it only for a spawn flag), `Time.time` for gameplay timing (runs ahead of the sim after long frames; use `GameClock`) |

### Minimal examples (mod code)

Per-entity, game-time, load balanced:

```csharp
public class HeaterTicker : KMonoBehaviour, ISim1000ms
{
    protected override void OnPrefabInit()
    {
        base.OnPrefabInit();
        simRenderLoadBalance = true;      // read in Spawn(); set before OnSpawn
    }

    public void Sim1000ms(float dt)       // dt == 1.0 except the first call
    {
        int cell = Grid.PosToCell(this);
        if (!Grid.IsValidCell(cell)) return;
        float t = Grid.Temperature[cell];  // Kelvin
        // ... gameplay logic; main thread, so Trigger/SimMessages are fine
    }
}
```

A mod-wide manager (not a component), registered once per game:

```csharp
public sealed class MyManager : ISim200ms
{
    public static MyManager Instance;
    public void Sim200ms(float dt) { /* once per 0.2 game-s */ }
}

[HarmonyPatch(typeof(Game), "OnPrefabInit")]
static class Game_OnPrefabInit_Patch
{
    static void Postfix()
    {
        MyManager.Instance = new MyManager();
        SimAndRenderScheduler.instance.Add(MyManager.Instance);
    }
}
[HarmonyPatch(typeof(Game), "DestroyInstances")]   // private void Game.DestroyInstances()
static class Game_Destroy_Patch
{
    static void Postfix() { MyManager.Instance = null; } // the scheduler itself is dropped here
}
```

`Game.OnPrefabInit` (AC/Game.cs:784) and the private `Game.DestroyInstances` (AC/Game.cs:2057) both exist. `Game.OnDestroy` (AC/Game.cs:1009) only calls `DestroyInstances`, which calls `SimAndRenderScheduler.DestroyInstance()` and `Singleton<StateMachineUpdater>.Instance.Clear()`. Earlier, when the player leaves the game, `Game.StopBE()` (AC/Game.cs:1973) destroys every `SaveLoadRoot` object, clears the sim-handle maps, calls `Sim.Shutdown()` and then `SimAndRenderScheduler.instance.Reset()`. So every registration is lost when a game is left and must be redone for each loaded game. [code: AC/Game.cs, 763796]

Global per-sub-tick hook:

```csharp
[HarmonyPatch(typeof(StateMachineUpdater), nameof(StateMachineUpdater.AdvanceOneSimSubTick))]
static class SubTick_Patch
{
    static void Postfix() { /* 60 times per game-second, main thread */ }
}
```

## Changed in U60

Compared `Game.cs`, `StateMachineUpdater.cs`, `SimAndRenderScheduler.cs`, `UpdateBucketWithUpdater.cs`, `GameClock.cs`, `SpeedControlScreen.cs`, `KMonoBehaviour.cs` against the pre-U60 744825 decompile (not kept).
- Scheduler, bucket and speed logic: no behavioural change (only decompiler/codegen differences). `UpdateBucketWithUpdater.cs` is byte-identical.
- `Game.UnsafeSim200ms` now calls `GeothermalVent.ProcessEmittedMass()` after `StepTheSim` [code; also reports/u60-port-1.md Task 2].
- Superluminal profiler markers removed from `Game.Update` / `Game.LateUpdate` (benign) [measured: reports/u60-port-1.md Task 2, U60].
- `GameClock.GetTimeAsDouble()` added.
- `ITurboModeControl` (AC/ITurboModeControl.cs) is **not** a game-speed mode: it is a per-building toggle (`SpaceHeater` liquid mode, `AstronautTrainingCenter`) with `TurboModeSideScreen`.
- `KMonoBehaviour` gained context-object `Subscribe` overloads and marked the old forms `_obsolete` (see entity-model.md).
- Line numbers move with every build: `Game.Update` / `SimEveryTick` / `LateUpdate` were at 1376/1404/1523 in 744825,
  1384/1410/1531 in 763325 and are at 1389/1415/1536 in 763796. Cite members, not lines, where you can.

## Not investigated

- Runtime PlayerLoop dump and Unity script execution order between `Game` and other MonoBehaviours (`Global`, `World`, `PropertyTextures`, UI); Unity's `Time.fixedDeltaTime` in this game.
- The prefab values of `normalSpeed` / `fastSpeed` / `ultraSpeed` (assumed 1/2/3).
- The exact call order of the teardown on load/quit beyond `StopBE` → `OnDestroy` → `DestroyInstances` (above).
- `UIScheduler` / `GameScheduler` one-shot delayed callbacks: only partly read. `GameScheduler` schedules against `GameClock` time, so its callbacks do not fire while paused; `ScheduleNextGameTick` is the next-tick call and `ScheduleNextFrame` its `[Obsolete]` alias. `UIScheduler` uses `Time.unscaledTime`, so its `ScheduleNextFrame` runs while paused [code: AC/GameScheduler.cs, AC/UIScheduler.cs] (PITFALLS.md #107). Ordering among callbacks and groups was not read.
- `LogicCircuitManager`'s internal 0.1 s clock (driven from `Game.Update`; see power-and-automation.md).
- The first-call dt = 0 edge case of `GetFrameTime` was read, not observed in game.

## Sources

- Decompile (U60): `AC/Game.cs` (Update, SimEveryTick, UnsafeSim200ms, StepTheSim, LateUpdate, OnPrefabInit), `FP/StateMachineUpdater.cs`, `FP/SimAndRenderScheduler.cs`, `FP/UpdateBucketWithUpdater.cs`, `FP/UpdateRate.cs`, `FP/ISim*.cs`, `FP/IRender*.cs`, `FP/KMonoBehaviour.cs`, `FP/KComponentSpawn.cs`, `FP/KComponents.cs`, `FP/KComponentCleanUp.cs`, `AC/StateMachine.cs`, `AC/GameStateMachine.cs`, `AC/ElementConverter.cs`, `AC/TransitionDriver.cs`, `AC/Global.cs`, `AC/World.cs`, `AC/GameScheduler.cs`, `AC/GameClock.cs`, `AC/SpeedControlScreen.cs`, `AC/GameHashes.cs`, `AC/ITurboModeControl.cs`, `AC/SpaceHeater.cs`.
- Decompile location: `<refs>\game-src-u60-763796\` (AC = Assembly-CSharp, FP =
  Assembly-CSharp-firstpass); line numbers above are from it. The 744825 decompile used for "Changed in U60" is not kept.
- Reports (retired research project, not kept; numbers are in this note): `coarse-tick-engine.md`, `subtick-30hz.md`, `test14-caches-subtick.md`, `threaded-sim-stage0.md`, `threaded-sim-stage1-design.md` §1, `threaded-sim-stage1b.md` §6 (U60); `FINDINGS.md` §4-5, `phase2c-g1-g8.md` §A (744825); `u60-port-1.md` Task 2.
