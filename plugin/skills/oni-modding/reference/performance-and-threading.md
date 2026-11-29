# Performance and threading

Build: U60-763325 (public_testing, buildid 26714353). Verified: 2026-11-17 (evening revision, U60 measurements).
Updated 2026-11-17 night from reports up to test14-caches-subtick.md and threaded-sim-stage1b.md; late night from
test15-combined-zoom.md and threaded-sim-stage1c-results.md (summary, baselines, "What paid" rows); 2026-11-18 from
the main-thread sampler, the JIT-settings sessions, the release-player swap, the GC host study and stage 2 of the
threading work (summary, GC, measurement pitfalls, "What paid"); 2026-11-19 from the released build 763796's sessions
M-O, the feature audit and the zoom-out study (summary, "Released build 763796", "What paid"; method lessons moved to
performance-measuring.md). 2026-11-26: hotfix 764025 sessions P-Y (non-incremental GC, features re-judged with the
speed-3 amplification, CPU placement, canvas split, per-instance `Update` cost, remaining skip candidates; summary,
frame model, GC, "What paid", "What is left"); pointers into the retired project removed.
Confidence: high for code facts; medium-high for numbers (measured on U60 by the retired performance project, one
machine: Ryzen 7800X3D, 8 cores / 16 threads, 32 GB; U60 public_testing is an unoptimised development build).
Read this when: your mod costs frame time, allocates in a tick, causes GC hitches, or you want to run work on another
thread. For designing a big feature (invaders, multiplayer, heavy AI) read designing-heavy-features.md as well.
Related: frame-loop-and-scheduler.md (phases, rates, sub-ticks, buckets), unity-api-and-threads.md (Unity call
surface, main-thread-only members, caches, SimDLL threading, marshal costs), kanim-and-rendering.md (rendering and zoom
cost), designing-heavy-features.md, navigation-and-pathing.md (AsyncPathProber), duplicants-brains-chores.md
(BrainScheduler), save-load-and-serialization.md (save freeze), debugging-and-testing.md (profiling setup),
project-setup-and-harmony.md (patching cost, inlining), main-thread-time.md (module shares, managed profile, frame
phases), mono-runtime-and-jit.md (JIT settings, pre-loader, Boehm facts, CoreCLR), whole-sim-threading.md.

Report names in evidence tags refer to the retired project's reports, which are not kept; the numbers are given here.
Abbreviations: MTR = main-thread-ranking.md, M0 = m0-engine-time.md, SO = structural-options.md, VS =
vsync-measurement.md. Code tags (`AC/…`, `FP/…`) were read in the U60 decompile; the kept copy is
`<refs>\game-src-u60-763796\`.

## Summary

- **2026-11-20, hotfix 764025:** **non-incremental GC** with one scheduled collection in saves gave **+13 to +17 % fps,
  M1 −6 to −7 %** over the shipped incremental collector, at the price of ~1.9 s more in about every third autosave and
  a 2-4 s collection at the end of each load (mono-runtime-and-jit.md §6b). At speed 3 every main-thread saving moves the
  frame **~3.9×** its own size (frame model below; performance-measuring.md §9), which is why small exact skips paid:
  re-judged that way, partitioner cleanup 6.7 % of frame, anim-event fast path 4.2 %, Unity-object caches 3.9 %,
  sim-texture upload skip 3.1 %, rot skip 2.9 % ("What paid"). Pinning the main thread, nested canvases and per-instance
  `Update` dispatch gave nothing measurable; the remaining exact-skip pool is thin ("What is left").
- **2026-11-19, released build 763796** (release player, release-compiled IL, same Mono code): vanilla 35.1 fps,
  the performance mod 39.9, the performance mod + pre-loader 44.0 on McBenchU60 zoomed out at speed 3 (session N; section "Released build
  763796"). At the default zoom (ortho 10) the leanplus the performance mod set reached 47 fps at speed 3 and 71 at speed 2. The
  numbers below this bullet are from the debug-IL test builds; compare only within one build and one session
  (performance-measuring.md: identical launches differ by up to ~18-22 %).
- The game is bound by **one core: the Unity main thread** (97-98 % busy while the whole process uses 2.8 of 16
  logical cores). [measured: SO §1; test10-panels-jet.md, U60]
- **Frame model:** `fps ≈ (1000 − speed·M1) / F`. M1 = main-thread sim ms per game-second, F = everything else on the
  main thread per frame. It fits every capture within ~1 %. [measured: MTR §0; M0 §1.3, U60]
- 40-dupe endgame colony (McBenchU60), vanilla, speed 3: 31.9 fps with the game's vsync, 35.0 capped at 60 without
  vsync, 29.4-29.5 zoomed out; at speed 1 every case sits at the 60 Hz ceiling (55-57 fps). M1 ~150-164, F ~13-17 ms.
  122-dupe colony (G0b-jet100): vanilla 20.9 fps, M1 202, F 19.0 ms. [measured: test13-nav-and-baselines.md §0;
  test12-packA.md §3.2; M0 §1.2, U60]
- Zooming out to the maximum (ortho 20) adds ~1.5-2.5 ms of F at speed 3, almost all in the KAnim pipeline. With
  every exact fix that passed, the project's mod reached 42.0 / 36.9 fps (ortho 10 / 20, capped) against vanilla's
  33.7 / 30.9; 60 fps at speed 3 zoomed out is out of reach while the sim is on the main thread (main-thread cap
  1000/F ≈ 65 fps even with no sim). [measured: zoomed-out-presentation.md §0; test15-combined-zoom.md §6; full table
  in kanim-and-rendering.md]
- The profile is **flat**: no item above ~7 ms/frame, most fixes worth 0.1-2 ms/frame. [measured: MTR §2; SO §6]
  An external sampler puts **74 % of the main thread in managed code** (JIT code 67.4 % + Mono runtime 6.6 %),
  23 % in `UnityPlayer.dll`, 2.7 % waiting; the top managed method is 3.8 %. [measured: sessionD-sampler-jitflags.md;
  details in main-thread-time.md]
- **The one global lever that paid: Mono JIT settings.** `MONO_INLINELIMIT=100` + `-O=abcrem,ssa,leaf,sched,
  aggressive-inlining` (float32 kept off): +14 % fps, −5.4 % M1, −1.2 ms F on McBench (2 launches vs 3); the `-O` part
  alone, settable from a mod, +4-6 % fps. The inline limit needs a pre-loader. Dropping `abcrem,ssa`, predicted faster
  offline, was 4.3 % slower in game: decide flag sets in game (PITFALLS #132). [measured: sessionE-jitflags-confirm.md;
  preloader-jitflags.md; mono-runtime-and-jit.md]
- **Incremental GC is on** (`gc-max-time-slice=3`): slices cost 0-0.8 ms/frame; each completed collection still costs
  one **236-336 ms frame**, every few minutes in steady speed-3 play; the autosave's own `GC.Collect()` is still a full
  stop. [measured: M0 §1.1-1.2; test14-caches-subtick.md §5; u60-port-1.md §4.3, U60]
- **Most estimates were optimistic.** Planned savings of the larger structural items came in 1.5-7× smaller than
  estimated; small exact fixes were closer. Measure the target before building (section "How to estimate honestly").
- **Autosave** freezes vanilla for 7.8-10.9 s in one frame on large colonies. [measured: u60-port-1.md §4.3;
  test10-panels-jet.md; g0b-results.md, U60]
- **vsync is always on** (no option), costs ~12 % fps only when the game runs between ~30 and 60 fps. [measured: VS]
- **Worker pool:** 15 `KWorker`s, ~4 % busy; a fork-join round trip costs 13-32 µs; split only passes of
  ≥150-200 µs. More than ~3 sustained background threads slow the main thread on an 8-core CPU. [measured: SO §A,
  §C.2; M0 §2.4]
- Off-thread: `Object ==`/`GetInstanceID` are safe; `transform`, `GetComponent`, `name`, `Time`, `Random` are
  main-thread only; `JobManager.Run` is not re-entrant. Details: unity-api-and-threads.md.
- Measure with timing hooks **off**: hooks cost ~20 % of fps. [measured: M0 §0]

## Frame model

[measured: MTR §0, M0 §1.3, VS §2, SO "baselines", U60; code: AC/Game.cs SimEveryTick]

- `fps ≈ (1000 − speed × M1) / F`, equivalently `frame_ms = F / (1 − speed·M1/1000)`.
  - **M1**: main-thread ms per game-second of `Game.SimEveryTick` inclusive (sub-tick buckets + `UnsafeSim200ms`).
  - **F**: main-thread ms per frame of everything else (engine phases, UI, animation, brains, GC slices).
  - **speed**: achieved speed (2.93-2.98x on the test colonies at nominal 3), not the nominal value.
- The sim costs `speed × M1` ms per real second whatever the fps; what is left is divided into frames of F each.
  Check: jet100 hooks off (1000 − 2.98 × 202.2) / 19.02 = 20.9 fps, measured 20.91.
- Consequences [inferred from the model, numbers from SO]:
  - Per-frame work is amplified by `1 / (1 − speed·M1/1000)`: ×1.85 on McBench, ×2.3 on jet100 at speed 3.
  - **This model understates the amplification.** Much "per-frame" work also grows with the game time a frame carries
    (animation advance, `World.LateUpdate`, `CellChangeMonitor`, `GameScheduler`: −10 to −46 % per frame at speed 2 vs
    3). Counting it, K = 1/(1 − (S+E)·speed/1000) with S+E ≈ 255 ms/gs on McBenchU60 (764025): **K ≈ 3.9 measured**
    (4.3 fitted) at speed 3, ≈ 1.6 at speed 2, ≈ 1.35 at speed 1, for any main-thread saving, sim or per-frame.
    [measured: sessionX-rejudge.md §3; performance-measuring.md §9]
  - jet100: −1 ms of F ≈ +1.0 fps; −1 ms/gs of M1 ≈ +0.15 fps. McBench: +1.7 fps and +0.18 fps.
  - 38-47 % of main-thread time is per-frame (F) work. [MTR §0]
- `SimEveryTick` clamps dt to 0.2 game-s per frame and runs one sub-tick per 1/60 game-s, `UnsafeSim200ms` every 12th.
  At speed 3, frames longer than ~67 ms lose game time (achieved speed < 3). [code: AC/Game.cs SimEveryTick]
- Every-tick buckets run 6-10 times per displayed frame at speed 3 (`UpdateNavigator` 9.7×). [measured: SO §E2]

## Measured frame budgets (U60, speed 3)

### 122 dupes (G0b-jet100: 100 jet-suit dupes, McBench base), vanilla, hooks off

The most accurate budget [measured: M0 §1.2]: wall 47.82 ms (20.91 fps, 2.98x); sim 28.80 ms (M1 202.2); F 19.02 =
script phases outside the sim 15.50 + engine phases 3.13 (UI canvas 1.47 + 0.16, rendering 1.22, other 0.33) + GC
slices 0.30 + outside the player loop 0.07.

F decomposed, ms/frame (hooks-on sections scaled to hooks off) [measured/derived: SO §1]: animation
(`KBatchedAnimUpdater`) ~3.6; engine 3.1 (canvas 1.5, render 1.2, other 0.3); dupe brain step ~2.0;
`CellChangeMonitor.RenderEveryTick` ~2.0; `AnimEventManager` (in `Global.Update`) 1.9; other `Game.LateUpdate` ~1.5;
UI scripts ~1.0; `PropertyTextures` 0.75; GameScheduler/UIScheduler 0.5; critter brains ~0.45; GC slices 0.3-0.8.

### 40 dupes (McBenchU60: Spaced Out, 12 worlds, ~64k buildings, cycle 2181)

- Census by the performance monitor (763612): 40 Duplicants, 501 critters and robots, 903 plants, 591 rooms, 5,074
  loose items, 12,432 pipe segments, 4,215 rail segments, 10,161 buildings by its own count (the ~64k above counts
  differently; which objects each includes was not checked). Managed heap ~6.4 GB.
  [measured: sessionJ-perfmon-and-preloader.md monitor report]

- Vanilla, hooks off, vsync off and uncapped: 36.8 fps, M1 163-164. [measured: test12-packA.md §3.2]
- Vanilla, hooks on (5 × 30 s): wall 37.20 ms (26.9 fps); sim 19.59 ms (M1 175.7: sub-tick buckets 14.41, 
  `UnsafeSim200ms` 5.17 of which `StepTheSim` exclusive 1.41); F 17.61 (animation 3.31, `Game.LateUpdate` 3.52 incl.
  brains 2.00, `CellChangeMonitor` 1.18, `Global.Update` 1.13, `PropertyTextures` 0.74, other callbacks/uGUI 2.32,
  uninstrumented 4.93). [measured: MTR §1.1]
- Frame times p50 / p90 / p99 34.6 / 50.3 / 64.9 ms (vanilla). [measured: u60-port-1.md §4.3]

Baselines by speed, zoom and pacing (hooks off, one 22 s window per cell, separate launches; "with exact fixes" = the
project's mod with its exact fixes, to show what mod-side fixes reached) [measured: test13-nav-and-baselines.md §0, §4]:

| Speed | Zoom (anim controllers in visible chunks) | Pacing | Vanilla fps (p50 / p99 ms) | With exact fixes |
|---|---|---|---|---|
| 1 | default, ortho 10 (~1,240) | game vsync | 55.1 (16.4 / 46.7) | 57.5 (16.6 / 32.8) |
| 1 | default | cap 60, vsync off | 57.1 (16.7 / 39.4) | 58.1 |
| 1 | zoomed out, ortho 20 (~3,240) | game vsync | 56.8 (16.4 / 45.3) | 57.9 |
| 1 | zoomed out | cap 60 | 55.6 (16.7 / 42.5) | 57.4 |
| 3 | default | game vsync | 31.9 (29.3 / 61.2) | 37.4 (25.6 / 48.2) |
| 3 | default | cap 60 | 35.0 (27.2 / 49.9) | 42.1 (23.3 / 35.0) |
| 3 | zoomed out | game vsync | 29.5 (32.0 / 58.5) | 32.1 |
| 3 | zoomed out | cap 60 | 29.4 (32.4 / 55.7) | 35.0 (28.4 / 40.3) |

- Speed 1 is capped at the display rate either way; mod work there shows only in the p99. Speed 3 is where frame
  cost shows. Replacing vsync with a 60 fps cap gains ~10 % in the 30-60 fps band and nothing below it (zoomed-out
  vanilla 29.5 vs 29.4). Zooming out costs 7-17 % at speed 3 (test 15 with 2 mods: 8 % capped, 24 % with the game's
  vsync, where vsync itself cost 16 %). Single windows: allow ±5-10 %. [test15-combined-zoom.md §2]
- `CameraController.maxOrthographicSize` = 20 is the player's maximum zoom-out [report: test13 §4, not re-checked].
  Why zoom costs F (chunk-based visibility, unculled batch draws, off-screen frame uploads): kanim-and-rendering.md.

### Released build 763796 (2026-11-19): release player, release IL

The numbers above are from the debug-IL test builds. On 763796 (performance-measuring.md for method and noise):
- **Layers** (session N, 8 alternated launches, McBenchU60, ortho 20, speed 3, vsync off / 60 cap): vanilla 35.1 fps
  (M1 157, F 15.1); the performance mod 0.12.1 39.9 (M1 147, F 14.0); the performance mod + pre-loader 1.1.0 **44.0** (M1 140, F 13.2). P vs V
  +25 %, P vs M +10 %, M vs V +14 %, every launch separated on fps. The performance mod is undervalued there (9 features stood down
  for the probe). Table: mono-runtime-and-jit.md §3.1. [measured: sessionN-release-build-stack.md]
- **The performance mod 0.13.0 sets** (session O, after an in-session reload so nothing stood down, pre-loader on, ortho 20, speed
  3, uncapped): lean (save stack, conveyor index, JIT flags, quit-stall fix, tools) 38.5 fps, M1 147.6, F 14.5;
  leanplus (+8 borderline features) **41.6**, M1 138.2, F 14.1; full (+15 features the audit dropped) 44.6, M1 136.1,
  F 13.3 (3 / 3 / 2 launches). Leanplus vs lean +8.0 % fps, M1 −6.4 %, every launch separated; full vs leanplus +7.3 %
  (2 launches). Absolute levels came from a second load in one process and may sit below a fresh load [inference].
  The in-launch feature audit had put every one of these features under ~1 %; see performance-measuring.md §3.
  [measured: sessionO-variants-zoom.md §2]
- **Zoom and speed** (one 20 s window per cell, so ±25 % single-run noise applies; uncapped; owner's targets 45 fps
  at speed 3, 60 at speed 2):

  | Zoom | Speed | lean fps | leanplus fps |
  |---|---|---|---|
  | ortho 20 (max zoom-out) | 3 | 38.1 (3 windows) | 40.9 (3 windows) |
  | ortho 10 (= the default zoom on load) | 3 | 43.4 | **47.1** |
  | ortho 10 | 2 | 53.5 (game reached only 1.96×) | **71.2** |
  | ortho 20 | 2 | 53.4 | 58.3 |

  At the default zoom leanplus met both targets and lean neither; zoomed out neither set met either. A dev build from a
  fresh load ran ortho 10 speed 3 at 60.6 / 59.6 fps (different build and load path; not comparable cell for cell).
  [measured: sessionO-variants-zoom.md §3]
- **Frame pacing** (same launch, ortho 20, speed 3): the game's vsync 42.1 fps, p99 37.7 ms; vsync off with a cap at
  the 59.95 Hz refresh 45.5 fps, p99 30.8 ms (3 of 3 pairs; M1 unchanged; tearing not checked; adaptive sync not
  detectable from inside the game). [measured: sessionO-variants-zoom.md §6]
- **Unity start-up settings** (worker count, D3D12, render thread; test build): no gain found, inside a 22 % baseline
  spread (mono-runtime-and-jit.md §7). [measured: sessionH-boot-settings.md]

### Ranked costs (jet100, vanilla, hooks on)

[measured: MTR §2; ms/frame, ms per game-second where sim-rate]

| # | Item | ms/frame | ms/gs |
|---|---|---|---|
| 1 | Dupe needs/suit monitors (`GasLiquidExposureMonitor`, `JetSuitMonitor`, `OxygenBreather`...) | 7.10 | 42.6 (McBench 14.9) |
| 2 | Engine remainder | 4.91 | |
| 3 | Animation | 4.33 | |
| 4 | Building buckets | 4.31 | 25.8 |
| 5 | Movement (`UpdateNavigator`, `AdvancePath`) | 3.48 | 20.9 |
| 6 | Pipes / power / logic | 3.42 | 20.5 |
| 7 | Critter monitors | 3.06 | 18.4 |
| 8 | Brain step | 2.68 | |
| 9 | `CellChangeMonitor` | 2.12 | |
| 10 | `JobManager.Run` waits | 2.11 | |
| 11 | `AnimEventManager` | 2.04 | |
| 12 | UI and per-object `Update` polling | 2.09 | |
| 13 | `ScenePartitioner` SIM_1000ms (1-10 ms spike once per game-second) | 1.58 | 9.5 |
| 14 | `Rottable` | 1.35 | |
| 15 | `PlantElementAbsorbers` | 1.31 | |
| 16 | Native sim wait | 1.22 | |
| 17 | `UpdateReachability` | 1.17 | ~7 |

**A quadratic hot spot: `ConversationManager.Sim200ms`.** For each free, valid Duplicant not on cooldown it scans all
`Components.LiveMinionIdentities` in order and stops at the first one that is in a conversation with fewer than
`maxDupesPerConvo` members whose centroid is within `maxDistance × 0.5` (3.5 cells), or free and within `maxDistance`
(7); a new conversation draws one `Random.Range`. O(dupes²) over the whole cluster: 0.69 → 13.3 ms per game-second
from 40 to 138 dupes (2.7 ms per call); +3.1 ms/gs at 122 dupes. On a 3.45× dupe stress colony every monitor grew
linearly and only this grew faster. An exact replacement must pick the lowest passing index, keep the random draws in
order, and let NaN positions pass (`NaN >= 7` is false). Distance ignores worlds (worlds are rectangles in one grid, so
adjacent asteroids and rocket interiors can pair): grouping by world is **not** exact; a uniform grid of cells slightly
larger than 7, checking the 3 × 3 neighbourhood, is. [code: AC/ConversationManager.cs Sim200ms, 763796; measured:
phase3-brains-build.md §3, g0-stress-colony.md §3-4 (744825), g0b-results.md §3 (U60-763325)]

Scaling (single runs, ±20 %) [measured: MTR §1.3, §4]: per dupe (jet-suited) +0.41 ms/gs of M1 and +0.049 ms/frame
of F; per critter +0.024 ms/gs (+0.015 ms/frame of F in vanilla from synchronous probes); per 1,000 buildings
+0.74 ms/gs; per extra built-up asteroid ~6 ms/gs. Per-instance Unity `Update`s add up: ~3,100 per frame
(`KBatchedAnimHeatPostProcessingEffect` ×1,252, `MultiToggle` ×692, a hidden chart's `LineLayer` ×334), mostly
dispatch cost. 538 of 1,673 `UpdateAnim` calls per frame are for off-screen objects. [measured: M0 §2.2-2.3]

## Garbage collection (U60: incremental)

- Collector: Unity Mono Boehm (`mono-2.0-bdwgc.dll`), conservative, non-moving. U60 ships `gc-max-time-slice=3` in
  `OxygenNotIncluded_Data\boot.config`, so `GarbageCollector.isIncremental` is true and marking runs in ~3 ms slices.
  No game code changes `GCMode` or calls `CollectIncremental`. [code/install; measured: u60-port-1.md Task 1, §2.3]
- Slices run inside `TimeUpdate.WaitForLastPresentationAndUpdateTime` and cost 0.00 / 0.84 / 0.30 ms/frame in three
  windows (~0.4 average), depending on whether a cycle is running. [measured: M0 §1.1, §3]
- Every completed incremental cycle still ends in one long frame (the final stop-the-world step [inferred]):
  **236-336 ms** in 10 collections over 12.4 min of play at 5.6-6.6 GB in use / 6.5-7.1 GB heap; in steady speed-3
  play one every few minutes (3 in 9.6 min of windows) [measured: test14-caches-subtick.md §0, §5]. Earlier U60
  sessions: 376 ms and 195 ms frames, ~0.2 per minute, frozen time without saves 0.12 s per real minute (old build:
  1,333-1,408 ms every 16-22 s, ~2.2 s/min) [measured: u60-port-1.md §4.3; M0 §1.2].
- One session saw full collections of ~3.7 s at a 5.5-6.1 GB heap, with and without an experimental threaded-sim
  prototype installed; a later session at a similar or larger heap did not reproduce them. Treat multi-second
  collections on U60 as possible but unexplained. [measured: threaded-sim-stage0-results.md §3.3; test14 §5]
- Game code calls `GC.Collect` 3 times per load (2 from `App.LateUpdate`, 1 from `SaveLoader.Load`) and not at all
  during play (outside saves). Frames of 1-1.5 s right after load are patching/compare work, not collections.
  [measured: test14-caches-subtick.md §5]
- Allocating code raises collection frequency directly: a dev verify mode that allocated per comparison brought a
  collection every 5 s. [measured: test14-caches-subtick.md §5]
- `GC.Collect()` is still called at the end of `SaveLoader.Save` (and after load, at quit, from the debug handler);
  that collection is a full stop-the-world inside the autosave frame. [code: AC/SaveLoader.cs Save]
- **Removing the save's forced collection has a price** (non-incremental Boehm, 744825; not re-measured on U60): vanilla's
  save allocates ~256 MB and ends with `GC.Collect()`; without it each save grows the heap ~0.5 GB and ordinary
  collections become ~6× rarer. A reused presized buffer without the forced collect keeps the heap tight (normal speed:
  1.7-2.4 s/min frozen vs 3.9-4.2), but in a 30-cycle fast-forward soak gave 3 → 10-16 collections per cycle at 1.5-3.0 s
  each, while vanilla's heap climbed 5.1 → 12.4 GB. A collection held back during a save lands within 3 s of release.
  Headroom fixed it: growing the heap once by 50 % of in-use (allocate ~1.2 M arrays of 1,984 bytes, under Boehm's 2 KB
  small-object limit, inside `GCMode.Disabled`, then drop them) gave 0 collections in 10 min for ~2.4 GB more committed;
  dropped large blocks (256 MB) do not help, because Boehm keeps free large blocks in reserve once a collection is due
  (`GC_enough_large_bytes_left`). [measured: test8-soak.md §C; test9-builds-9-10.md Part 4, 744825]
- On U60's release player `GC.MaxGeneration` is 0, `GC.GetTotalPauseDuration` does not exist (find it by reflection;
  .NET runtimes such as Moono have it), and `GC.CollectionCount(0)` did not change in 733 frames (15 s) of play; 0 of
  ~174 stutters seen then were collections. [measured: mod-perf-port.md, U60-764025]
- Heap: McBench after load 5.2 GB in use, 6.3 GB Boehm heap; each save grows the Boehm heap by ~307 MB; the heap never
  shrinks. Process 14.1 GB private; 122-dupe colony 14.6 GB. [measured: u60-port-1.md §4.2; test10-panels-jet.md]
- Allocation on jet100: 55-71 KB and 715-870 allocations per frame. The Boehm allocator takes a global lock, so
  allocation-heavy code scales badly across threads. [measured: M0 §3; inferred: lanes-u60.md §2.3]
- Tuning the slice size only moves the marking work; there is no per-frame gain to find. [inferred: SO §C.2; confirmed
  offline: 1/3/5/10 ms slices show no throughput difference, global-managed-gains.md §5]
- **Boehm facts (this build):** no `GC_*` environment tunables are compiled in, no parallel marking; a full collection
  costs **~270 ms per GB**, single-threaded (CPU = wall); incremental mode costs 15-22 % of managed throughput in write
  barriers (2.2 % of main-thread samples in game are barrier wrappers). Only incremental on/off, the slice and a
  `max-heap-size` cap are reachable. [measured: global-managed-gains.md §2, §5; sessionD-sampler-jitflags.md; details in
  mono-runtime-and-jit.md §6]
- Mods: never call `GC.Collect()`, never set `GCMode` (Disabled also stops incremental slices), do not ship
  `boot.config` edits; avoid finalizers (on the old non-incremental build, >500 new finalizable objects forced
  collect-instead-of-expand, reports/phase2-p20.md §2, 744825). Collector-policy mods written for 744825 should stand
  down when `GarbageCollector.isIncremental` is true. [u60-port-2.md "SaveCollection"]
  **The one exception that measured well** (764025): a process started non-incremental (pre-loader calling
  `mono_gc_set_incremental(0)` before any game code is compiled) plus a mod that sets `GCMode = Disabled` in play and
  collects only at load end, in saves with ≥ 700 MB growth and on safety valves: +13 to +17 % fps, M1 −6 to −7 %, 0
  frames over 250 ms in play. The incremental mode's cost is the write barriers compiled into every method, not the
  slices. Design, numbers and traps: mono-runtime-and-jit.md §6b. [measured: sessionS-gc-trade.md;
  sessionT-gc-option-b.md; sessionU-gc-load-end.md]
- Allocation rate in play, U60 (McBenchU60, speed 3, collector off): **1.7 MB per real second** (2.2-2.5 MB/s read over
  30 s with incremental on), about 340 MB per 200 s autosave interval; about 800 allocations per frame. A full
  collection on the 764025 heap (~6.4 GB live) took 1.92-1.95 s, ≈ 300 ms per GB. [measured: sessionS-gc-trade.md;
  unexplored-levers.md §3]

Allocation hygiene: Klei pools `ListPool<T, Owner>` / `HashSetPool` (lock-protected), `KleiStringBuilder`,
`BoxedBools.Box`. `UnityEngine.Pool.ObjectPool` is not thread-safe. Avoid LINQ, closures and boxing in per-tick code.
`ProfilerRecorder` "GC Allocated In Frame" was not valid in the 744825 release player [FINDINGS.md §6, §8, 744825];
on U60's development player it reports (55-71 KB per frame; main-thread-time.md §6).

## Autosave: anatomy and what holds the game

[code: AC/SaveLoader.cs Save, AC/Game.cs StartDelayedSave, AC/Timelapser.cs; measured as cited, U60]

- Vanilla: `GameClock` starts `Game.StartDelayedSave` at the cycle change; after the indicator anim,
  `SaveLoader.Save` serialises **every object on the main thread inside one frame**, compresses, writes, writes
  `RetiredColonies` data, requests the colony preview, then calls a full `GC.Collect()`. Nothing else runs during it.
- Measured freezes (single frame, collection included): McBench 7.78 / 7.82 / 8.39 s (old build 8.3-9.0 s); jet100
  8.5 s (8.8 s frozen); G0b-3x (84k objects) 10.85 s. A vanilla autosave needs ~0.8 GB transient memory.
  [measured: u60-port-1.md §4.3; test10-panels-jet.md "Session B"; g0b-results.md §3]
- U60 moved the preview PNG encode/write to `Task.Run` after `AsyncGPUReadback` (`Timelapser.CapturePng`); the
  main-thread serialisation and the collection remain, so the autosave is now essentially the only multi-second
  freeze. [code: AC/Timelapser.cs; measured: u60-port-1.md §4.3]
- A "held" save (sim stopped, frames still rendered, object walk in ~4 ms slices through compiled writers, file written
  on a background thread) held McBench for **2.05 s** (walk 1,605 ms) plus a 1.7-1.8 s background write; ~22 µs per
  object; the first save of a session costs +0.7-0.9 s unless objects were touched once before.
  [measured: test10-panels-jet.md "Session C"; build11-jet-brains.md §4]
- **Moono's breakdown of the main-thread save** (its late-game colony, 707 MB body, CoreCLR, before its compiled writers):
  2,032 ms save; the ~85,000 ordinary saved objects 600-840 ms, of it the per-object loop (`GetComponents`, type checks,
  names) 356-408 ms and `StateMachineController.Serialize` (state names written as strings) 182-220 ms; `Storage.Serialize`
  15 % of samples; `ReportManager`'s one object 733-846 ms (148-159 after packing). After its changes later saves took
  1,064-1,099 ms and the first of a launch 1,700 ms (writer plans compiled). **It rejected serialising on a worker:**
  Unity calls per object, `[OnSerializing]` callbacks that mutate, KSerialization's static caches, ~48 mods on the save
  path, and "the paused game is not still" (`Game.Update` still runs `UnsafeSim200ms(0)`, render-rate updaters, tools and
  side screens; new registrations break the walk's `foreach`). A held, sliced save answers the last two by skipping those
  writers while held and checking per slice (still paused, game time unchanged, no sub-tick, no register/unregister,
  KSerialization directory unchanged), falling back to a one-frame save on any change. [read: Moono
  docs/research/perceived-smoothness.md, 2026-11-20; the performance mod HeldSave design]
- Warming compiled save writers costs per object, not per type: warming 3 objects per type took the first held
  autosave from 3.82 to 3.41 s; touching all 71k objects (4 ms slices over 30 s, read-only) brought it to 2.56 s. In
  a save under oni-moono (CoreCLR) the body `MemoryStream` was 78 % of everything the save allocates. [measured:
  build11-jet-brains.md §4, U60; report: perf-mod-techniques.md §2.2]

## vsync

[measured: VS, U60; code confirmed in VS]

- The game runs `QualitySettings.vSyncCount = 1` (quality level 1) with `targetFrameRate = -1`. **There is no player
  option, PlayerPrefs key or command-line switch.** The only assignments are in `PerformanceCaptureMonitor` (Klei's
  scripted profiling: vsync off, uncapped). "Fullscreen" is borderless `FullScreenWindow`; exclusive fullscreen is
  not selectable. [code: AC/PerformanceCaptureMonitor.cs, AC/GraphicsOptionsScreen.cs]
- Cost on a 59.95 Hz display: jet100 speed 3 23.98 vs 23.97 fps (none); McBench speed 3 36.99 vs 41.87 (−11.7 %);
  McBench speed 1 58.2 (capped) vs 79.2; paused 59.8 vs 121.9. No quantisation to 30/20/15 fps.
- The wait shows as `WaitForTargetFPS` on the main thread (1.17 ms/frame on McBench); the rest of the +3.15 ms is
  extra sim per longer frame (1.4) and 0.6 unexplained. Rule of thumb: vsync costs fps only between ~30 and 60 fps.
- Switching `vSyncCount` at runtime worked ~20 times without a hitch over 100 ms. If your mod sets it, the last writer
  wins: re-apply only on load, resolution change or option change. Tearing under borderless/DWM was not checked.
- **No quantisation below 60 fps:** frame times do not snap to 16.7 ms multiples (14-18 % within ±1.5 ms of a vblank
  multiple vs 18 % for a uniform spread); Unity waits for the previous present at the start of a frame, so vsync shifts
  frame starts, not lengths; intervals widen (p99 37 → 48 ms on McBench at speed 3). [measured: VS §1-2]
- **The reported refresh rate can be wrong:** engine and compositor both reported 59.000 Hz on a display whose
  vsync-held frames were 16.68 ms (59.95 Hz). Take it from the median frame interval over ~2 s while vsync holds frames,
  and call a frame "held by the screen" only if the median is at screen pace **and** fps ≥ 90 % of refresh /
  `vSyncCount` (a 44-46 fps game under vsync also shows a 16.68 ms median). [measured: mod-perf-port.md stages 2,
  4b, U60-764025]

## Threads in the process and the game's worker pool

[code: FP/JobManager.cs, FP/GlobalJobManager.cs, FP/CPUBudget.cs; measured: SO §1, §A, §C.2; M0 §2.1, §2.4]

| Thread | Load (jet100 vanilla) | Notes |
|---|---|---|
| Unity main | 98 % | all game C# |
| `AsyncPathProber` (1 thread) | 95-96 % (saturated at 100 jet dupes) | dupe/rover/drone probes |
| SimDLL threads | 36 % + 5 % | native sim |
| Render thread | ~6 % | render ~1.5 ms/frame; GPU ~12 ms, not limiting |
| 15 × `KWorker` | 1.5-2.1 % each | ~4 % busy overall |
| 15 × Unity `Job.Worker` | idle | unused by game code |

- `GlobalJobManager`: `CPUBudget.coreCount − 1` `KWorker` threads (coreCount = logical processors), AboveNormal
  priority, 128 KB stacks. `Run(IWorkItemCollection)` is a blocking fork-join: it releases **every** worker even for one
  item, the main thread works as index 0, items are claimed with `Interlocked.Increment`, then the main thread waits
  on a `ManualResetEvent`. [code]
- **Not re-entrant**: one shared `workItems` / `nextWorkIndex` / event per instance; a nested `Run` from a work item,
  or concurrent `Run`s from two threads, corrupt state or deadlock. [code: FP/JobManager.cs Run]
- Work item types: `IWorkItemCollection { int Count; void InternalDoWorkItem(int idx, int threadIndex); }`,
  `WorkItemCollection<TItem, TShared>` (items implement `IWorkItem<TShared>.Run(TShared, int threadIndex)`),
  `WorkItemCollectionWithThreadContext<...>` (per-thread scratch). Mod usage, from a main-thread callback, on private
  data only:

  ```csharp
  struct SumItem : IWorkItem<float[]> {
      public int start, end; public float sum;
      public void Run(float[] data, int threadIndex) { for (int i = start; i < end; i++) sum += data[i]; }
  }
  static readonly WorkItemCollection<SumItem, float[]> job = new WorkItemCollection<SumItem, float[]>();
  // job.Reset(snapshot); job.Add(new SumItem{...}) per chunk of >=150 us; GlobalJobManager.Run(job);
  // then read job.GetWorkItem(i).sum. Never call Run from inside a work item.
  ```
- Worker exceptions are caught, `Debugger.Break()`, logged with `Debug.LogError` after the join (a crash-reporter
  event), not rethrown; the static `errorOccured` flag is never reset. [code]
- Usage: ~13.4 fork-joins per frame doing 2.2 ms of work in total, main-thread waits 1.41-1.43 ms/frame
  (`FetchManager` pickups 0.40 + offset tables 0.20 inside the brain step, `AmountInstance` 0.24,
  `PropertyTextures` 0.23, `ConduitFlow` 0.20). [measured: M0 §2.1; SO §C.2]
- **Round trip** (synthetic .NET benchmark on this CPU): empty fork-join 13 µs p50 waking 1 worker, 22 µs waking 7,
  32 µs waking 15; 400 µs of work splits to 72 µs on 8 threads; 100 µs is only worth splitting 3 ways (33-43 µs).
  **Split only passes of ≥150-200 µs**, and wake only as many workers as pieces. Memory-bound game loops scale worse.
  [measured: SO §A.1; inferred for game loops]
- **`Run` wakes every worker for every job** (`semaphore.Release(threads.Count)`, 15 on 16 logical cores) whatever the
  item count, and waits for every woken worker to check in, so the main thread waits for the slowest wake. Most callers
  submit 1-16 items (`ConduitFlow` EndFrame/UpdateFlowDirection 1, BeginFrame 2, Clear 3, `ChoreProvider` batches of
  16, `PropertyTextures` ~7). Waking `min(threads, items − 1)` is exact (items are claimed from the same counter):
  McBench, 58 % of vanilla's wakes, `Run` exclusive 8.0 → 6.5 ms/gs (744825); re-judged on 764025 at ~3 % of frame
  ("What paid"). [code: FP/JobManager.cs Run, 763796; measured: build7-fixes.md §1, test7-fixes.md §1-2, 744825]
- Vanilla users of `GlobalJobManager.Run`: `ConduitFlow`, `AmountInstance` batch update, chore collection
  (`ChoreProvider`, `GlobalChoreProvider`), `FetchManager`, `NavGridUpdater`, `PropertyTextures`, `SolidTransferArm`,
  `SimDebugView`, `ConduitFlowVisualizer`, loading. [code: grep]
- **Background threads contend with the main thread.** the performance mod's dupe-prober threads, hooks off [measured: M0 §2.4]:

  | Prober threads | fps | F (ms) | Path age (jet) |
  |---|---|---|---|
  | vanilla (1) | 20.91 | 19.02 | 1.39 s |
  | 2 | 18.51 | 21.33 | 0.63 s (saturated) |
  | 3 | 19.43 | 20.56 | 0.47 s |
  | 5 | 16.46 | 23.98 | 0.49 s |

  At 5 threads even the engine's render and canvas phases slowed 7-10 % (cores, SMT siblings, L3 and memory
  bandwidth), not extra main-thread work. Size sustained threads by **physical** cores: the project uses
  `clamp(P − 4, 1, 3)` (later `clamp(P − 3, 1, 3)`); fork-join workers do not contend because the main thread waits.
  [measured: M0 §2.4; test12-packA.md §1.1; inferred rule, one CPU]
- `AsyncPathProber`: one thread created by `Game.OnPrefabInit`, at most 4 work orders per frame (literal 4 in
  `TickFrame`), results swapped in at the end of `Game.Update`. Vanilla jet probes take 21.8-24 ms each over 22-26k
  cells; at 100 jet dupes the thread is 95.6 % busy (40 probes/s) and reachability is 1.4 s old on average, 5.6 s max.
  [code: AC/AsyncPathProber.cs; measured: test10-panels-jet.md]
  With walking dupes the order cap, not the thread, limits freshness: at 138 walking dupes the thread was only 31-36 %
  busy while reachability age tripled (0.23 → 0.65 s mean, max 3.1 s) against 40 dupes. [measured: g0-stress-colony.md
  §3.1, §4.1, 744825]
- Unity's job system offers nothing over `JobManager` to a mod (no Burst, NativeArray-only kernels); do not add a
  third pool. [inferred: SO §C.1]

### Exact data-parallel recipes

In-frame on `GlobalJobManager`, serial parts kept in vanilla order, 0 mismatches against the serial code. [measured:
parallel-packs.md §1-2, U60-763612; report: lanes-u60.md §2.2]
- **`SolidConduitFlow` step:** rail networks are independent. Union-find over connections, cache the grouping while
  `pathList` is unchanged, run networks in parallel with paths in vanilla order inside each; BeginFrame, the updater
  sort, EndFrame and callbacks stay serial: 0.44 → 0.06 ms/frame.
- **`StructureTemperatureComponents.Sim200ms`:** workers classify entries and buffer (cell, kJ, max temperature) for
  pure ones; the main thread walks in index order, runs serial entries in full and sends the buffered
  `SimMessages.ModifyEnergy` in the same order: 0.66 → 0.30 ms.
- **`AnimEventManager`:** a pre-pass computes frame, clock and "any event fires" from a snapshot; the serial commit uses
  them only if the inputs are unchanged after earlier callbacks, else runs vanilla code: 1.60 → 0.22 ms.
- **Dropped:** `KBatchedAnimUpdater` (`transform.hasChanged` is main-thread only); `CellChangeMonitor` through a
  `TransformAccessArray` (rebuilding it costs about what it saves); `KAnimBatch.UpdateDirty` (0.19 ms, under the
  150-200 µs split rule); disease containers (a size gate keeps most calls serial). `NavGridUpdater` link creation
  splits exactly per dirty cell (`CreateLinks` writes only that cell's slots; `NavTable.SetValid` fires callbacks and
  stays serial; tube cells call `GetComponent` and stay on main; the game itself runs `CreateLinks` on jobs for full
  rebuilds), but `NavGrid.UpdateGraph` is ~30 small calls per frame (~30 µs of link work each), so only 25-59 updates
  per session were worth forking: gain ≈ 0 in steady play. Harmony lookup by method name does
  not find constructors; resolve `.ctor` separately (PITFALLS.md #73).
- **Per-world splits:** gas, liquid, conveyor and logic networks never span worlds; power can span a rocket interior
  and its world (`WireUtilitySemiVirtualNetworkLink`), so a per-world `CircuitManager` split must group an interior with
  its parent. `ConduitDiseaseManager.Sim200ms` (1.6 ms/gs) is splittable by index range; `CircuitManager.Sim200msLast`
  is not exactly splittable (transformers link circuits, events fire mid-loop, `Random`).

## Main thread only vs safe off-thread (Unity 6000.3.17f1)

Unity members (main-thread only vs managed, marshal costs, caches): unity-api-and-threads.md. Safe off-thread:
`UnityEngine.Object ==`/implicit bool/`GetInstanceID()`, your own copied data, `Chore.Precondition`s with
`canExecuteOnAnyThread = true` [code: AC/Chore.cs]. Game wrappers hide Unity calls (`Grid.PosToCell(GameObject)`,
`TransformExtensions.GetPosition`, `KMonoBehaviour.Trigger`, `Grid.CellToPos(int, CellAlignment, SceneLayer)` uses
`Random.Range`) [report: threaded-sim-feasibility.md §1.2].
- Game-level main-thread-only: `ScenePartitioner.Insert/Remove/Withdraw`, `NavGrid.UpdateGraph`,
  `OffsetTracker.GetOffsets`, `Navigator.GetNavigationCost(IApproachable)` (live `DevOnly.Assert(Game.IsOnMainThread())`
  on this dev build) [code: AC/ScenePartitioner.cs, AC/NavGrid.cs, AC/OffsetTracker.cs, AC/Navigator.cs]; mutating
  "reads" (`KPrefabID.GetTagsHash`, `Navigator.GetCurrentAbilities`, `ChoreProvider.CollectChores`); `SimMessages.*`,
  state-machine `GoTo`/parameter `Set`, chores, `Effects`, `SimAndRenderScheduler.Add/Remove`; Klei's pools built on Unity
  `ObjectPool`; nested `JobManager.Run`. [FINDINGS.md §5-6; phase3-pathing-build.md §1.2; code: FP/JobManager.cs]
- Tolerated race: reading `Grid.*` cell arrays and `NavGrid.Links` from a thread (the vanilla prober does; may tear).
  [phase3-pathing-build.md §1.3]

Rules: copy inputs on the main thread (or log what you read and re-check it, designing-heavy-features.md), compute on
private data, apply every side effect on the main thread. Wrap thread bodies in try/catch and hand errors to the main
thread. `Game.IsOnMainThread()` tells you where you are.

## Measurement pitfalls

The 2026-11-19 method lessons (launch noise up to ~18-22 %, M1 vs fps vs W, in-launch toggling vs launch-level
comparison, probe stand-downs, harness interference, offline predictions, zoom) are in **performance-measuring.md**.
Where an item below says "alternate ON/OFF windows inside one launch", read it with that file's §3 and §9: in-launch
toggling and launch-level comparison of the same the performance mod features seemed to disagree (under 1 % per feature vs +8 % and
+7 % for groups) until session X showed that own-row savings must be multiplied by the speed-3 amplification (K ≈ 3.9)
to give the frame effect; then they agree.

- **Profiling hooks cost ~20 % of fps.** Same launch, back to back: 17.47 → 20.91 fps when 308 timing patches were
  removed; ~0.8 µs per timed call × 3,822 calls/frame; F fell 3.2 ms, M1 3.3 %. Many-call sections (per-instance
  callbacks) are inflated much more than one-call sections. Never compare hooks-on with hooks-off numbers; take the
  numbers of record with hooks off and a single timer on `Game.SimEveryTick` for M1. [measured: M0 §0, §1.3]
- **Single-run noise**: fps differs ±25 % between identical runs and across launches (jet 24.0 vs 24.9, McBench 41.9
  vs 45.2). Alternate ON/OFF windows inside one launch (30 s windows, 3 each, settle 2-4 s after a switch, 60 s after
  load); M1 differences of 1-2 % are noise. [measured: VS; test12-packA.md; g0b-results.md §6]
- **Development build**: U60 public_testing ships Unity's development player (byte-identical to Unity's own variant)
  and debug-compiled game IL with `DEVELOPMENT_BUILD` asserts. M1 +4-10 % vs the old optimised build; some glue
  +20-30 %; native sim, engine and GPU unaffected. Swapping in the release player gained nothing beyond the spread
  (fps +3 %, F −0.6 ms, M1 +0.8 %, one launch each) and loses `FrameTimingManager` data. Dev asserts log `Assert failed:`
  lines and can trigger the crash reporter (PITFALLS.md #4, #70). Compare ratios against the same build. [measured: MTR
  §1.5; non-workshop-routes.md §1; sessionA-release-player.md]
- **Launch-to-launch drift:** the same condition measured in different sessions moved by ~6 % (JIT-settings baselines
  34.9 vs 32.7 fps), and one launch's baseline windows moved by 85 % within four minutes. Compare against baselines from
  the same session, alternate conditions, and quote absolute values next to percentages. [measured:
  preloader-jitflags.md §5; threaded-sim-stage2-results.md §4]
- **A probe's own patches can switch off what you test.** the performance mod stood down 12 features whenever the measuring probe
  patched the same methods, and its after-load correctness check could not run while the probe patched
  `SaveLoader.Save`; correctness checks need a launch without the probe. [measured: sessionA-release-player.md;
  sessionD-sampler-jitflags.md "Correctness"]
- `FrameTimingManager` CPU numbers are wrong in this player (50.4 vs 47.8 ms wall); Unity per-script `[Invoke]`
  markers do not exist. `ProfilerRecorder` read every 30 frames with reset drops the in-progress frame (correct by
  29/30). [measured: M0 method]
- Never fast-forward while measuring frame times; the probe forced vsync off during most measurements; leftover
  `VBCSCompiler` servers hold ~0.6 GB and steal CPU. Test scenarios leave side effects (1,400 dropped items cost
  4 fps afterwards). [measured: CLAUDE.md; VS; test10-panels-jet.md]
- The first window after installing Harmony patches (JIT of new bodies) or after leaving a verify mode can carry
  hitches (p99 51 ms vs ~37, or 5 frames over 100 ms); discard it. [measured: test14-caches-subtick.md §3.2;
  test13-nav-and-baselines.md §2.2]

## What paid and what did not (measured examples)

Same-launch ON/OFF pairs, hooks off, speed 3, unless noted. "Exact" = identical game results, verified by comparing
against the game's own code. These show which kinds of change move the numbers on this game.

| Change (kind) | Colony | Measured saving | Estimate before building | Source |
|---|---|---|---|---|
| Direct-mapped caches of `gameObject`/`transform`/`GetComponent<T>`/position, invalidated by hooks on Unity setters (exact) | McBench | M1 −5.9 ms/gs, F −0.62 ms, fps +8.2 % | −4 ms/gs, −0.25 ms, +4 % | test14-caches-subtick.md §2 |
| Same idea with `Dictionary` caches refilled per sync point | family test | no gain: dictionary hits cost about as much as the Unity getters on Unity 6 Mono | assumed cheaper | threaded-sim-stage0-results.md §4.1 |
| Pack A: skip provably unchanged monitor work (suit, exposure, rot), partitioner cleanup (exact) | jet100 | M1 −13.2 ms/gs (−6.5 %) | −14 to −20 | test12-packA.md §2.3 |
| Event-driven reachability dirty set (exact; skips 98 % of slots) | McBench | `UpdateReachability` 6.9 → 2.9 ms/gs | −3 to −5 | test13-nav-and-baselines.md §2.1 |
| Incremental path validation (exact; hit rate 26-39 %) | both | not measurable | −1 to −2.5 McBench, −3 to −6 jet; hit rate 60-85 % | test13 §2.1-2.2 |
| Data-parallel sim pack on `GlobalJobManager` + AnimEventManager pre-pass (exact) | jet100 / McBench | M1 −5.1 / −2.0 ms/gs, F −0.6 / −0.13 ms, fps +7.3 % / +2.3 % | M1 −8 / −7, F −2.0 / −1.5 (4 of the 5 per-frame pre-passes were dropped as unsafe or not worth it) | parallel-packs.md §0; structural-options.md §6.1 |
| Every-tick buckets merged to ~2 runs per frame (concession; critter walks ended 1 sub-tick early from float rounding) | McBench | M1 −3.5 ms/gs speed 3 (~+1 fps); speed 2: −0.2 | −5 to −6 | test14-caches-subtick.md §3; subtick-30hz.md §0 |
| Coarse ticking of buckets on unviewed worlds (concession) | McBench | not measured; code-based re-estimate −3.5 ms/gs (+0.8 fps) | −25 ms/gs | coarse-tick-engine.md §0 |
| Partitioner cleanup, first design | test 7 | worse: 8.5 → 18.3 ms per call, M1 +10 ms/gs | −7 to −9 ms/gs | packA-exact-fixes.md §1.4 (citing test 7) |
| Exact kanim culling / off-view upload deferral / atlas bind-once | McBench ortho 20 | worse: F +1.5 to +1.9 ms, fps −11 % | F −1.2 to −2.3 ms | test15-combined-zoom.md §4.3 |
| Whole sim on one serial worker (residual main-thread calls/frame) | McBench | 746-1,040 (failed; target 3) | 4-12, then 200-1,000 | threaded-sim-stage1c-results.md (whole-sim-threading.md) |
| Real sim thread overlapping the engine work after LateUpdate (exact) | McBench | −23.8 % fps in the one adjacent pair; 455 hand-offs/frame; thread +31 % slower than serial | +8 % ceiling; earlier +15-35 % | threaded-sim-stage2-results.md (whole-sim-threading.md) |
| Mono JIT settings: `MONO_INLINELIMIT=100` + `-O` S5 (global, exact by the save comparison) | McBench | fps +14.2 % (+11.3 to +17.5), M1 −5.4 %, F −1.23 ms (2 launches vs 3) | 0 to −5 % M1 guessed; 1.21× on kernels | sessionE-jitflags-confirm.md (mono-runtime-and-jit.md §3) |
| Same `-O` flags only, from a mod's `OnLoad` | McBench | fps +3.8 to +5.8 %, M1 −2.1 to −2.8 % (one launch in each of two sessions) | | sessionE; preloader-jitflags.md |
| JIT set S3 (S5 without `abcrem,ssa`) + inline 100, vs S5 + inline 100 | McBench | fps −4.3 %, M1 +2.9 % (2 S3 launches vs 1 control): slower, kept S5 | +4.9 % on host workloads (wrong sign) | sessionG-s3-vs-s5.md |
| Release `UnityPlayer.dll` swap | McBench | fps +3 %, F −0.6 ms, M1 +0.8 %: inside the spread | M1 0 to −5 %, F 0 to −1.2 ms | sessionA-release-player.md |
| `MONO_INLINELIMIT=30` alone | McBench | none visible in one launch (drift larger) | M1 0 to −4 % | sessionA-release-player.md |
| Pre-loader (inline 100 + `-O` at boot) vs `-O` at mod load, test build | McBench | fps +17.2 % (3 vs 3; +10.9 % without the fastest launch), M1 −7.6 % | | sessionJ-perfmon-and-preloader.md |
| Same layer on the released build 763796 (pre-loader 1.1.0) | McBench | fps +10.2 % (3 vs 2), M1 −4.6 %, F −0.84 ms | "should gain less on release IL" | sessionN-release-build-stack.md |
| Rebuilt Mono with the LLVM JIT (global, exact by the save comparison) | McBench | test build: fps +11.2 %, M1 −5.5 %, **boot +108 s**, first-minute stutter; release build: inside noise | 1.28-1.30× on host workloads | sessionK/M (mono-rebuild-llvm.md) |
| Unity start-up settings: 4 job workers, D3D12, classic render thread | McBench | none beyond a 22 % baseline spread | 1-3 % | sessionH-boot-settings.md |
| The performance mod borderline group (8 features) on 763796, launch level | McBench | fps +8.0 %, M1 −6.4 % (3 vs 3); in-launch rows each ≤ ~1.1 % | | sessionO / feature-audit-results.md (performance-measuring.md §3) |
| Zoom-out batch-set upload throttle (presentation) | McBench ortho 20 | F +0.08-0.09 ms (worse, 2 pairs) | F −0.25 ms | sessionO §5 (compromise-speedups.md) |
| Zoom-out shading textures every 2nd frame (presentation) | McBench ortho 20 | F −0.3 to −0.8 ms (4 pairs); nothing at default zoom | F −0.08 ms | sessionO §5 |
| Cap at refresh instead of vsync | McBench ortho 20, 763796 | fps +8.1 %, p99 37.7 → 30.8 ms (3 pairs) | | sessionO §6 |
| Non-incremental Boehm (set before any game code is JIT-compiled) + collections only at load end and in some saves | McBench, 764025 | fps **+13.3 %** (3 vs 3), **+17.3 %** (2 vs 2), M1 −7.0 / −6.3 %; no frame > 250 ms in play | +2 to +10 % | sessionS, sessionT (mono-runtime-and-jit.md §6b) |
| Main thread pinned (`SetThreadSelectedCpuSets` on the preferred core's two logical CPUs, every other thread kept off them with `SetProcessDefaultCpuSets`); `ABOVE_NORMAL` main priority | McBench, 764025 | **worse** in 4 of 4 pairs: F +0.16 to +1.04 ms, M1 +3 to +12 ms/gs, fps −3 to −10 %; priority: inside the range | 0 to +4 % | sessionV Part 1 |
| Nested `Canvas` + `GraphicRaycaster` on the dirty subtrees of `ScreenSpaceOverlayCanvas` (notification panel, diagnostics sparkline charts) | McBench, 764025 | canvas phase −0.03 to −0.10 ms in 3 of 3 pairs, F higher in 2 of 3: no gain | +1 to +3 % | sessionV Part 2 |
| Animal-probe part of a pathing feature (critter path probes off the main thread, exact) | McBench, 764025 | critter brain group −0.082 ms, prober tick +0.025 ms; frame +0.59 ± 1.56 %: not resolved | | sessionY §2 |

**Re-judged with the speed-3 amplification** (McBenchU60, 764025, the performance mod 0.15.1; frame effect = 3.9 × own-row saving
per frame, % of a 21.06 ms frame; "direct" = in-launch frame coefficient off − on) [measured: sessionX-rejudge.md §4]:

| Kind of change (the performance mod feature) | Counts per game-s | Own rows, ms/frame | Frame effect |
|---|---|---|---|
| `ScenePartitioner` Sim1000ms cleanup of dirty nodes (PartitionerCleanup) | 1 call; 631 dirty nodes, 2,777 removed | 0.360 | **6.7 %** (direct 4.8 ± 1.9 %) |
| `AnimEventManager.Update` fast path (AnimEventFast) with its anim-clock pre-pass (AnimEventPrepass) | 26.7 k entries, 11.6 k fast | 0.229 + 0.107 | **4.2 % + 2.0 %**; each alone about half or nothing: they need each other |
| Direct-mapped caches of Unity object and position reads, 43 methods (UnityCache) | 8.8 k hits per frame | global | **direct 3.9 ± 1.2 %** |
| Skip `PropertyTextures` uploads whose source did not change (SimTextureSkip) | 79 uploads asked, 54 skipped | 0.165 | **3.1 %** |
| Skip `Rottable` updates whose inputs and outputs are unchanged (RotSkip) | 1,216 calls, 1,017 skipped | 0.155 | **2.9 %** |
| Wake only as many `JobManager` workers as there are items (JobWake) | – | ≥ 0.161, spread over waiting rows | **direct 3.5 ± 1.7 %** |
| Structure-temperature pass on workers (StructTempPar) | 5 calls, all parallel | 0.094 | 1.7 % |
| Event-driven reachability dirty set (ReachSkip) | 10,955 slots, 98.4 % skipped | 0.047 | 0.86 % |
| Conversation index; plant absorber plan cache; suit check cache | – / 4,574 hits / 774 hits | 0.037 / 0.036 / 0.033 | 0.68 / 0.66 / 0.60 % |
| Smart-reservoir signal skip; conduit disease, disease containers and solid flow on workers; exposure skip | – | 0.025 down to 0.008 | 0.46 % down to 0.14 % (dropped; the disease-container pass never forked on this colony) |

- Sum of the recommended set ≈ 6.5 ms ≈ 30 % of the frame by rows (linear sum; approximate); measured directly, 20
  local features off vs on: 25.51 vs 21.06 ms, **+21 % fps**.
- At launch level, adding the four smallest restored features (≈ 5 % predicted) gave −1.1 ± 3.9 % frame (3 vs 2
  launches): not resolvable against the launch spread, while their rows reproduced within 0.004 ms. [measured:
  sessionY-0.16.0.md §4]
- Not judgeable on a benchmark save that never exercises them: nav-link updates in parallel (no dirty nav cells during
  play: 0 calls), side-screen sleep and storage-panel options (screens never open), suit-marker cache (`SuitMarker.Update`
  is an untimed MonoBehaviour `Update`). A benchmark must contain the situation a feature targets.
- **RotSkip's vanilla share varies per launch** (17-29 %): every fall-back is a stored food item whose
  PreservationAtmosphere status item does not match, because the atmosphere test reads the gas in the item's cell and
  the cell above, which mixes at storage boundaries and does not replay between launches. Half the fall-backs find no
  status entry where one is expected; 40-50 % repeat on the next call. [measured: sessionX-rejudge.md §5]

Why the big ideas shrank:
- **Data-parallel packs**: the profile is flat; each candidate loop is 0.2-0.7 ms/frame, a fork-join only pays above
  ~150 µs of work per call, and gates kept most calls serial (DiseaseContainers 0.305 → 0.274 ms). The rest of the
  frame is object-graph code with Unity calls and events that cannot leave the main thread.
  [measured: parallel-packs.md §0-1]
- **Coarse ticking**: it only helps updaters whose result scales linearly with dt; an IL scan found 64.6 ms/gs of
  McBench bucket time ignores dt and 1.4 ms/gs is linear-candidate. The other worlds of an endgame colony have dupes
  (58.9 of 121 ms/gs on unviewed worlds with dupes, 4.0 on dupe-free worlds), and their expensive buckets touch
  dupes, chores, pathing or utility networks, where delay changes behaviour. [report: coarse-tick-engine.md §0]
  Same picture on 744825 (McBench, `ISim*`/`IRender*` component time attributed by the component's world): main base
  49.8 % (18 dupes), manager singletons 25.3 %, the next two asteroids 7.9 % and 6.2 %, the asteroid on screen 3.3 %,
  all dupe-free worlds ~1 %; of world-attributable time the main base is 67 %. Throttling unviewed worlds is weak and
  one thread per asteroid is capped near 1.5× by the biggest one. [measured: retired project's worlds-offthread run, 744825]
- **Sub-tick merging**: the saving scales with sub-ticks per frame (`3 × 60 × frame time` at speed 3), so it vanishes
  as fps rises or speed drops; it is ~1 fps where the player is. [measured: test14 §3.2; code: AC/Game.cs SimEveryTick]
- Under the frame model, 1 ms/gs of M1 is worth only ~0.15-0.18 fps; 1 ms of F is worth ~1-1.7 fps. Per-frame work
  pays more per millisecond than sim work.

## How to estimate honestly

Estimates in this project were wrong in both directions, mostly optimistic for large structural items (factors of
1.5 to 7 above), and pessimistic for some costs (Harmony install 3.7 s vs 7-14 s estimated,
project-setup-and-harmony.md; UnityCache load 157 ms vs 0.6 s) [measured: threaded-sim-stage0-results.md §1;
test14 §2]. What made them wrong:
- **Assumed properties not checked in code**: dt-linearity, dupe-free worlds, which navigators a cache can record
  (60 % of path validations came from critter/robot navigators the design excluded). Read the code or scan the IL for
  the property before quoting a saving.
- **Section costs taken from hooks-on profiles**: timing hooks inflate many-call sections most (~0.8 µs per call), so
  "what we can remove" looks bigger than it is. [measured: M0 §0]
- **Assumed hit/skip rates and parallel widths** instead of counted ones; gates and minimum work sizes keep much work
  serial.
- **Summing items that overlap** (two features cutting the same section) and converting ms to fps without the frame
  model.
- **Window noise**: ±25 % across launches, ±1.5 fps between windows on jet; a single good window is not a result.
- **Forgetting the cost of deciding**: a skip or cull that tests every item each frame can cost more than the work it
  removes (the kanim culling above). Since these misses the project halves estimates before deciding.
  [measured: test15-combined-zoom.md §4.3; report: partial-threading-candidates.md §3]

Before building:
1. Measure the target section hooks off (one timer on the enclosing call) and its call count at your play speed.
2. Census the inputs that decide the saving with a counter-only patch (cheap: ~3-9 ns per site, project-setup-and-
   harmony.md): hit rates, entries per call, how often the "skip" condition holds.
3. Bound the gain: the best case is "the section's hooks-off cost × the counted skip fraction"; convert with
   `fps ≈ (1000 − speed·M1) / F` at speed 1 and 3, default and zoomed out.
4. Build the cheapest version that tests the bound (often skip-only or counter-only) and measure 3 alternating
   same-launch pairs. Label every pre-measurement number as an estimate.
5. Convert the own-row saving to frame time with the amplification K (≈ 3.9 at speed 3, ≈ 1.35 at speed 1), not 1:1.

## What is left (survey on 764025, 2026-11-20)

Offline surveys after the features above; estimates are derated (halved or more). [report: skip-candidates.md;
unexplored-levers.md; measured where tagged]
- **The exact-skip pattern that paid:** a periodic per-object update whose vanilla call has no effect when its inputs
  are unchanged, plus either a complete set of hooked writers of those inputs (reachability: dirty stamps from the
  prober writers, cell changes, tracker writers) or a cheap direct check that the outputs already equal what vanilla
  would write (rot). Time accumulators still run; ship a verify mode and a sampled self-check.
- **Remaining candidates** (monitor rows at 48 fps, 2.9×, McBenchU60; none confidently above 0.5 % of M1, together
  perhaps 0.5-4 % of M1; before K):
  - `RequireInputs.Sim200ms` (0.31 ms/frame, 1,585 instances, ~0.65 µs each): for power-only instances
    (`conduitConsumer` null, `energy` exactly `EnergyConsumer`), skip while no `Operational` flag changed (event
    187661686, fired by `SetFlag` only on a change) and no electrical network rebuild happened in the last full 200 ms
    cycle (`CircuitID` is refreshed by `EnergyConsumer.EnergySim200ms`). With equal inputs vanilla's six
    `ToggleStatusItem` calls return their argument guid and `requirementsMet` is rewritten with the same value.
  - `RanchStation` eligible-critter scan (0.27 ms/frame, 40 stations, ~22 µs and ~100 critters per call): memoise
    `GetSMI<T>` per `StateMachineController`, invalidated on any `stateMachines` change (`GetSMI` returns the first
    assignable entry, so a memo keyed by list version is exact).
  - `NameDisplayScreen.GetEntry` (0.12 ms/frame while Duplicants dream; `Dreamer` calls it every tick): a linear scan of
    every name entry; memoise by GameObject instance id while `entries._version` is unchanged.
  - `ClusterTraveler.Sim200ms` (0.11 ms/frame, 265 travellers, 253 on one world, probably landed rail-gun payloads):
    returns without writing when `CanTravel` is false and the cached path is current.
- **Rejected as skips:** Navigator (movement changes every tick), segmented creatures (already early-out), KComponents
  initializer (spawn-time), Amounts (already batched on workers; the residue is `AttributeInstance.GetTotalValue`
  re-summing modifiers, which would need every writer of shared `AttributeModifier` values hooked), critter temperature
  and gas exposure monitors (inputs change every sim step), `KCircleCollider2D` (registered only while moving),
  Sublimates, Overcrowding (Klei already skips on dirty flags).
- **Engine phases are small and spread** (development player, 122 dupes): all engine phases 3.1 ms/frame, of which uGUI
  batching 1.34, `Camera.Render` over 15 cameras 1.05, culling 0.37; physics, particles, audio, input and transform
  sync together under 0.3 ms (`Physics2DFixedUpdate` 0.008, particles 0.06, `SendMouseEvents` 0.02, TMP ~0.1,
  coroutines 0.27, `LoopingSoundManager` 0.04, `WaitForPresentOnGfxThread` 0.002). GPU 8-12 ms and render thread
  1.4-2.3 ms per frame never limit. [measured: M0; sessionD; monitor report]
- **Per-instance `Update` dispatch is cheap.** ~3,000 MonoBehaviour callbacks per frame on McBenchU60
  (`KBatchedAnimHeatPostProcessingEffect` 1,161 active, `MultiToggle` 1,216, `LineLayer` 343 (all sparkline charts),
  `AlternateSiblingColor` 283). 5,000 extra empty `Update`s changed F by −0.09 ms (−18 ns per call, inside noise;
  bounded at ~70 ns), so all of them cost ≤ 0.2 ms. Disabling those components is not exact anyway: the heat effect
  reads `enabled`, and a disabled `MultiToggle` stops receiving clicks. [measured: sessionV Part 3]
- **The overlay canvas:** `ScreenSpaceOverlayCanvas` holds ~5,000 graphics and is re-dirtied in 30-45 % of frames
  (notifications 30 %, sparklines 9 %). Popup text (`PopFXManager`) sits under `ScreenSpaceCameraCanvas`, not the overlay
  canvas. Splitting the dirty parts into nested canvases at run time works (no prefab change; nested canvases without
  override sorting keep the draw order) but did not lower F (table above). Time the canvas phase from
  `Canvas.preWillRenderCanvases` to the first camera's `onPreCull`. [measured: sessionV Part 2; packB-per-frame.md §2.4]
- **Not tried:** persistent `MeshRenderer`s for kanim batches (`KAnimBatchGroup` draws with `Graphics.DrawMesh` on meshes
  with `float.MaxValue` bounds, so Unity never culls them; managed culling lost before, and 15 cameras would each cull
  every renderer); large pages for the Boehm heap (the runtime's Boehm is built with `USE_MUNMAP` and aborts if
  `VirtualFree(MEM_DECOMMIT)` fails, which it does on large pages, so a hook must also no-op decommits; needs
  `SeLockMemoryPrivilege`; on a 96 MB-L3 CPU page walks are already cheap); power-plan effect on fork-join worker
  wake-up. Unity's Boehm is non-generational, so a "bigger nursery" does not exist. [code: `FP/KAnimBatchGroup.cs`
  (mesh bounds), 763796;
  report: unexplored-levers.md §1, §3]

## Changed in U60

- Incremental GC on (`gc-max-time-slice=3`); new boot.config lines `player-connection-*`, `gfx-enable-gfx-jobs=1`,
  `gfx-threading-mode=6`. Mode 6 is `NativeGraphicsJobsSplitThreading`, which D3D11 (the default API) cannot run: the
  log shows `kGfxThreadingModeClientWorkerJobs` (legacy graphics jobs); only `-force-d3d12` gives `SplitJobs`. Unity
  takes these settings from `boot.config` or the command line (Steam launch options), never from the environment.
  [measured: sessionH-boot-settings.md, 763612]
- Development build: main-thread `DevOnly.Assert`s live in `ScenePartitioner`, `NavGrid.UpdateGraph`,
  `OffsetTracker.GetOffsets`, `Navigator.GetNavigationCost(IApproachable)`. [code; u60-port-2.md §4]
- `JobManager`, `AsyncPathProber`, `BrainScheduler`, `PathProber`, `PathFinder`: codegen-only changes.
- `Timelapser` encodes/writes on `Task.Run` after `AsyncGPUReadback`. `ScenePartitionerEntry` is pooled.
- The test branch ships Unity's development player and debug IL (the live branch ships a release player); details and
  what it costs in mono-runtime-and-jit.md §1.
- Do not mix old-build (744825) numbers (FINDINGS.md, phase2-p20.md) with the U60 figures above.

## Workshop performance-mod techniques (survey, 744825)

[reports/perf-mod-techniques.md §1-2, §6] Still valuable on U60: background/compiled save writers with self-checks
(BetterSave, Fast Save, MIT); waking only as many `JobManager` workers as items (5.1 → 2.5 ms/frame); event-driven
reachability (Fast Track, MIT). Obsolete: `boot.config` incremental GC and collector-policy mods. oni-moono is All
Rights Reserved (ideas only; what its docs say it is: mono-runtime-and-jit.md §9); no-licence projects may be
described, not copied.
- **Fast Track measured** (Peter Han, MIT; 40-dupe colony, 744825, main-thread ms/gs, two windows each): it did not
  lower total sim cost: 168 without, 171 with the owner's options, 164 with its threaded options off. Pickup
  optimisations ~+4 and parallel inventory ~+0.8 (losses); conduit options not measurable; background room rebuild ~0;
  the only clear gain was its tile-update reduction, −4 to −7 (runs `PropertyTextures` strip jobs on its own pool
  between a `Game.Update` postfix and `PropertyTextures.LateUpdate`, reading the grid one frame late, and moves the
  dig-amount and solid/liquid/gas-mass textures to a round-robin ~every 10 frames, visibly lagging dig progress and
  shading). Its jobs share one serial queue, so each join waits behind unrelated jobs: `Game.Update` exclusive 0.6 →
  5.3 ms, `World.LateUpdate` 1.6 → 5.8, `OverlayScreen.LateUpdate` +8.4, more collections, 100-275 ms frames.
  **Lesson:** a per-frame fork-join to your own pool costs about what it saves unless the moved work is several ms.
  [measured: phase2c-g1-g8.md §B; fasttrack-triage.md §1, 744825]
- **oni-moono's ideas not tried here** (from its docs; ideas only): skip the partitioner walk on layers without
  callbacks; remove stored items from `SaveLoadRoot` by reference; skip sublimation in full gas cells; cache
  `OffsetTracker` work spots. Known stutter source it names: items stuck falling below a world. [report:
  perf-mod-techniques.md §2.3-2.5, §3b]
- **More of Moono's tweaks, with the gains its docs claim** (its machine and colonies, CoreCLR; ideas only, never tried on
  Mono) [read: Moono TWEAKS.md / PERFORMANCE.md at commit f1a23c66, 2026-11-20]:
  - Exact work-skips: item-layer partitioner writes skip the node walk (−86 % of those walks on a late colony, +2-5 % fps
    together with replaying the pipe/rail updater's last sort permutation); one handler per rebuilt pipe kind on U60
    instead of every pipe (rebuild 57 → 32 ms on 27k pipes); unchanged kanim symbol-override blocks not re-uploaded
    (100-dupe colony 35 → 62 fps); kanim batch data written on workers; global `GetSMI` answers cached until the
    controller's state-machine list changes; `SaveManager.Unregister` by reference; radbolt collision gather skipped
    with no radbolt near; tables update only visible rows; `JobManager` waking only as many workers as items (+11 %).
  - Heap size (relevant to Boehm, whose full collection traces everything; the performance mod never attacked it): past days' report
    entries in flat arrays (−4.2 M objects, −7.9 M references traced per full GC), report notes packed (−0.9 GB),
    nav links packed per cell (−0.6 to −2.3 GB), duplicate strings/tables shared (−0.3 GB), anim list capacity trimmed
    (−65 MB).
  - Bug fixes: items stuck falling below a world (17,500 items stepped forever on one colony, 18.6 → 25.1 fps there);
    FMOD use-after-free on stolen sounds; released sound handles never forgotten (hours-long crash); more than 3 identical
    sounds per tile per frame; automation one-tick signals lost at low fps; table scroll jumping back.
  - Engine-side but in managed uGUI/TMP code (so Harmony-patchable on the original player, unchecked there): UI raycasts
    skip graphics under closed screens; raycast results reused while the pointer is still; rect masks under closed
    screens skip clipping; TMP's scale check only for texts whose transform changed (2,000+ → 10-40 calls a frame).
  - Behaviour-changing and declined by this project's rule: brain updates capped at 30 dupe / 150 critter a second (+40 %
    at ~140 fps, small at 45); fetch checks per pile not per item (fetch update ~8× shorter on pile-heavy colonies, ties
    differ); off-screen rail items placed lazily.
- **Tried and dropped by others (their measurements, not reproduced; 744825-era):** skipping inactive children in
  `CellChangeMonitor` saved nothing; taking inactive anim controllers off the update list is not exact (swap-removal
  changes event order); nav-link rebuild on jobs is ~40 µs per update, too small to fork; spinning `Parallel.For`
  workers cost 18 % on a busy machine; a sleeping helper thread takes 0.6-0.9 ms to wake; an async timelapse readback
  only moved the `ReadPixels` wait into the next frame's present (PNG encode ~18 ms, U59). A `GCMode = Manual` policy
  with a fixed ceiling below the live heap collects every frame (Manual does not stop Boehm's own triggers).
- **Overlay render-target leak (fixed in U60, builds ≥ 761015):** `MultipleRenderTargetProxy.CreateRenderTarget` dropped
  the old `TexturesCopies` on every temperature/germ overlay toggle without destroying them: +18-127 MB of VRAM/commit
  per toggle depending on resolution. Native memory, not managed heap. Gate any such fix to older builds.
- **Native SimDLL replacements** (a Rust port, a C++ one; unlicensed, ideas only): a `UserMod2` `LoadLibrary`s the
  replacement (a non-`.dll` extension stops KMod loading it as an assembly), finds the loaded `SimDLL.dll` and
  overwrites its 16 exports (`SIM_Initialize`, `SIM_HandleMessage(s)`, save hooks, `SYSINFO_*`,
  `ConduitTemperatureManager_*`) with a 12-byte `mov rax, imm64; jmp rax`, because Harmony cannot patch the game's
  extern P/Invoke stubs; layouts (62 message ids, `FrameSync` double buffer, MSVC `std::vector`) are mirrored by hand.
  It parallelises only across worlds (one-cell halo each), and per-region random streams make multi-world results
  differ from vanilla. Its author's own profile (~20 fps, multi-world): managed sub-ticks ~28 % of wall, `StepTheSim`
  ~7 ms (9 %): the C# main thread is the ceiling. [read: third-party code and docs, 2026-11, 744825]

## Not investigated

- Other CPUs (all thread numbers are from one 8-core SMT CPU).
- `SimMessages` from two threads at once (from one worker while the main thread is parked they worked:
  unity-api-and-threads.md §7); structural Unity calls off-thread beyond those listed.
- U60 release build (optimised, no dev asserts) numbers beyond McBenchU60 at ortho 10/20 (sections "Released build
  763796" and "What paid").
- Why identical launches differ (placement and clock ruled out: performance-measuring.md §1).

## Sources

- Decompile (U60): `FP/JobManager.cs`, `FP/GlobalJobManager.cs`, `FP/CPUBudget.cs`, `FP/WorkItemCollection*.cs`,
  `AC/Game.cs`, `AC/AsyncPathProber.cs`, `AC/SaveLoader.cs`, `AC/Timelapser.cs`, `AC/ScenePartitioner.cs`,
  `AC/NavGrid.cs`, `AC/OffsetTracker.cs`, `AC/Navigator.cs`, `AC/PerformanceCaptureMonitor.cs`,
  `AC/GraphicsOptionsScreen.cs`.
- Reports (U60): main-thread-ranking, m0-engine-time, structural-options, vsync-measurement, lanes-u60,
  threaded-sim-feasibility, parallel-packs, test10-panels-jet, test12-packA, g0b-results, u60-port-1, u60-port-2,
  build11-jet-brains, test13-nav-and-baselines, test14-caches-subtick, zoomed-out-presentation, coarse-tick-engine,
  subtick-30hz, packA-exact-fixes, threaded-sim-stage0-results; 2026-11-18: sessionD-sampler-jitflags,
  sessionE-jitflags-confirm, preloader-jitflags, sessionA-release-player, non-workshop-routes, global-managed-gains,
  threaded-sim-stage2-results. Older: FINDINGS.md, phase2-p20, phase3-pathing-build, perf-mod-techniques (744825).
  2026-11-26 (764025): sessionS-gc-trade, sessionT-gc-option-b, sessionU-gc-load-end, sessionV-placement-canvas,
  sessionX-rejudge, sessionY-0.16.0, skip-candidates, unexplored-levers. All reports belong to the retired project and
  are not kept.
