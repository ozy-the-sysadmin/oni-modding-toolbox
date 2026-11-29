# Designing compute-heavy features

Build: U60-763325 (public_testing, buildid 26714353); late-night results measured on U60-763612. Written: 2026-11-17.
Updated 2026-11-17 night from reports up to threaded-sim-stage1b.md and prior-art-unity-perf-mods.md; late night from
threaded-sim-stage1b/1c results, partial-threading-candidates.md and test15-combined-zoom.md; 2026-11-18 from the
route-7 and stage-2 threading reports (§4b, §6 status). Confidence: medium-high for the patterns and the in-game
measurements (one machine); the sync-window model in §6 was only partly tested: the sim thread that was finally built
overlapped a much smaller window than the model assumed.
Read this when: you plan a mod feature that does a lot of work every frame or every tick: alien invaders with their
own AI, multiplayer (state hashing, diffing, replay, lockstep), large new simulations, heavy pathing, analytics
overlays, or any attempt to run game code off the main thread.
Related: unity-api-and-threads.md (which Unity members are main-thread-only, `m_CachedPtr` caches, SimDLL threading,
`JobManager`, crash reporter, marshal costs), whole-sim-threading.md (the sim on another thread, all stages),
main-thread-time.md (where the main thread's time goes), performance-and-threading.md (numbers, threads, GC),
frame-loop-and-scheduler.md, navigation-and-pathing.md, state-machines.md, PITFALLS.md #4, #22, #49, #69-#80,
debugging-and-testing.md.

2026-11-26: made self-contained (the research project these notes came from is retired and its code and reports are
not kept); the worked example's essential code shapes are now in §3 and §8; added lane-parallel ticking (§2), install
hitches and removal validation (§1), the build-hotfix fingerprint fallback (§8), SimDLL run-to-run evidence (§10) and
the speed-3 amplification factor and count stability (§11).

Evidence tags name reports and source files of that retired project; they are not kept, and the numbers a mod author
needs are in this note. The worked example (critter path probes, "the performance mod") is that project's own code (not Klei's); short excerpts
below come from it.

## Summary

- **The main thread is the scarce resource.** It is 97-98 % busy on large colonies while 13 of 16 logical cores idle.
  Anything your feature adds to the main thread costs fps directly; work on other threads is almost free up to a
  point. [measured: reports/structural-options.md §1, U60]
- Budget: on a 122-dupe colony 1 ms/frame of main-thread work ≈ −1 fps (−5 %); on a 40-dupe colony ≈ −1.7 fps.
  Sim-rate work costs speed × ms per game-second per real second. [derived: performance-and-threading.md "Frame model"]
- Pattern that works in this game: **own your data, compute on your own threads, log what you read from the game,
  re-validate the log on the main thread, apply results in small pieces, fall back to vanilla on any doubt.** The
  critter path probes implement it (section 3).
- **Running unmodified game code on a worker is possible but expensive to make safe.** One family of critter
  buckets ran on a worker thread with proxies for Unity calls: 0 mismatches over 101,974 entries, but two
  `UnityException`s from delegates stored in `Def` fields, and the generic state-machine code cannot be patched per
  type on Mono (section 4). [measured: reports/threaded-sim-stage0-results.md §3, U60]
- **Moving the whole sim to another thread is parked** after the project built it: the serial prototype needed
  746-1,040 synchronous main-thread calls per frame; a real sim thread ran exactly but was 23.8 % slower in its one
  measured pair (455 hand-offs per frame, ~2.4 ms of engine work to overlap). The prize, overlapping the 11 ms of
  Update/LateUpdate game code, needs a frame snapshot of sim state (section 4b, whole-sim-threading.md). Do not plan a
  feature around "the sim will be threaded". Do not tick entities in parallel with locks either (RimThreaded, section 5).
- **No sim subsystem can be shifted into the render part of the frame exactly**; only ~0.3-0.85 ms of presentation
  work qualifies, worth +1 to +4 % fps (section 6b).
- Prove exactness instead of assuming it: verify modes, shipping self-checks, stand-down on foreign patches and on
  changed game code (fingerprints, assembly MVID), kill-on-exception back to vanilla, lockstep hashes (section 8).
- **Vanilla ONI is not deterministic, even run to run from the same save in one process:** two vanilla runs with fixed
  `deltaTime` and seeded RNG matched for 7 sim chunks and then diverged in the native grid (element, temperature,
  mass, disease). Lockstep testing, replays and multiplayer must start from that (section 10).
- Performance estimates in this project were usually 1.5-7× optimistic, sometimes wrong in sign (section 11).
- Benchmark with timing hooks off, alternating ON/OFF windows in one launch, on stress colonies built for the purpose.

## 1. Where the time goes, and what that means for a feature

- `fps ≈ (1000 − speed·M1) / F` (M1 = main-thread sim ms per game-second, F = other main-thread ms per frame).
  [measured: reports/main-thread-ranking.md §0; reports/m0-engine-time.md §1.3, U60]
- Reference colonies (vanilla, speed 3, hooks off):

  | Colony | fps | M1 (ms/gs) | F (ms) | −1 ms of F | +1 ms/gs of M1 |
  |---|---|---|---|---|---|
  | 40 dupes, 12 worlds, ~64k buildings (McBenchU60) | ~37 | ~164 | ~13-17 | +1.7 fps | −0.18 fps |
  | 122 dupes, 100 in jet suits (G0b-jet100) | 20.9 | 202 | 19.0 | +1.0 fps | −0.15 fps |

  [measured: reports/test12-packA.md §3.2; reports/m0-engine-time.md §1.2; reports/structural-options.md, U60]
- Small and mid colonies were not profiled. They run into the 60 fps vsync cap (vsync is always on), so they have
  headroom the player does not see; a feature that costs 3 ms/frame is invisible at 120 fps uncapped and costs
  ~12 % at 40 fps. [measured: reports/vsync-measurement.md, U60; inferred for small colonies]
- **Unity calls are ~15 % of F.** Counted Unity call sites on the main thread take about 15 % of F after correcting
  for timer overhead (frame side ~7 %); `Component.transform` alone is ~1.08 ms/frame, `Transform.position` 0.54,
  `gameObject` 0.41 [measured: reports/threaded-sim-stage0-results.md §2.4, U60]. Caching those getters (keyed by
  the native pointer; details in unity-api-and-threads.md) saved 0.62 ms/frame and 5.9 ms/gs, +8.2 % fps on
  McBenchU60 with 0 mismatches in 11.9 M checked hits [measured: reports/test14-caches-subtick.md §0, U60].
  A feature that calls `transform`/`GetComponent` per entity per tick pays this too.
- **Suggested budgets** [inferred from the numbers above; not a player study]:
  - Steady per-frame cost on the main thread: aim for ≤0.5 ms/frame on a large colony (≈2-3 % fps); 1-2 ms/frame is
    a visible 5-10 % loss.
  - Sim-rate cost: 10 ms per game-second at speed 3 = 30 ms per real second ≈ 0.6-1.4 ms/frame equivalent.
  - Spikes: the vanilla p99 frame is 65-85 ms on these colonies and frames over 100 ms count as hitches; keep any
    single-frame burst well under ~30 ms and spread periodic work (`simRenderLoadBalance = true` or your own
    slicing). [measured: reports/u60-port-1.md §4.3; reports/test10-panels-jet.md, U60] For scale, each completed
    collection of the incremental GC already costs one 236-336 ms frame every few minutes at 6-7 GB heap
    [measured: reports/test14-caches-subtick.md §5, U60]; allocation-heavy features make those more frequent.
  - Background threads: at most ~3 sustained busy threads on an 8-core CPU, fewer on smaller CPUs; more slows the
    main thread by 7-15 % through shared cores and cache. [measured: reports/m0-engine-time.md §2.4, U60] The
    project's rule: sustained threads `clamp(physical cores − 4, 1, 3)`; in-frame fork-join width `physical − 1 −
    busy sustained threads`, at least 2, at most `GlobalJobManager.ThreadCount`; logical cores never used for sizing.
  - Install and remove in slices. Each `Harmony.Patch` call was a 6-8 ms main-thread step under Moono (13 ms worst
    on the first pass of a session); even a staged install of a monitor's patches left a worst frame of 56-60 ms on
    the original player (removal 46-51 ms; p99 of play 36 ms), mostly Harmony patching. Patch one target per frame,
    wrap buckets under a ~1 ms per-frame budget (1,000 buckets took 0.18-0.42 s), and take everything out the same way. The first build of a large result object cost a 15-20 ms
    frame (first-time JIT); later builds 0.2-2 ms. [measured: reports/mod-perf-port.md stage 3-4;
    sessionW-perfmon-v2.md, U60-764025]
- **Gameplay changes cascade.** Running extra duplicant brain steps (2.8 ms/frame of steps) raised the rest of the
  frame by 4.7 ms because busier dupes animate, path and switch chores more. Invaders that make dupes react will cost
  more than their own AI. [measured: reports/build11-jet-brains.md §3; reports/brains-stage1.md §3.2, U60]
- **Removing objects is not linear either** (McBenchU60 copy under Moono, vsync off, ~172 fps, frame ~5.8 ms;
  estimate = `1000 / (frame − group's own ms) − fps`): removing all ~500 critters gave +10 to +15 fps against +12
  estimated (within 30 %); removing half of them cut the critter group's time by only 22 %, because the brain
  scheduler's per-frame decision work (0.18 ms) stays the same; removing half the dupes gave +9 to +12 fps against +6.6
  estimated, because their pathing, animation and drawing fell too. Quote "if all gone" figures at most, never per
  object. [measured: reports/mod-perf-port.md stage 4, U60-764025 under Moono]

## 2. What must stay on the main thread

Short list; the full member-by-member table, with what Unity 6000.3 allows off-thread, is in
unity-api-and-threads.md and performance-and-threading.md.

- Creating, destroying, activating, parenting GameObjects; `AddComponent`; transform reads and writes;
  `GetComponent` (also the generic forms reached through `GetSMI<T>`); `name`; `Time`; `UnityEngine.Random`.
- `KMonoBehaviour.Trigger` and every event handler, state-machine `GoTo`, parameter `Set`, enter/exit actions,
  chores and brains, `Effects`, tags, status items, UI, sounds, anim calls.
- `Grid.Objects`, `ScenePartitioner`, `Components.*`, chore and fetch tables, nav grids as seen by brains and UI;
  `OffsetTracker.GetOffsets`, `ScenePartitioner.Insert/Remove/Withdraw` and `NavGrid` asserted
  `Game.IsOnMainThread()` on the development-IL test builds; the released build (763796+) has no such assert, so
  nothing stops you, which is worse, not better [code: AC/Game.cs Game.IsOnMainThread; callers per
  reports/threaded-sim-stage1-design.md §4.6].
- Klei's pathfinding scratch pools (`PathProber.ScratchPadPool`, `PotentialListPool`) and `GlobalJobManager`
  (`JobManager` keeps one `workItems`/`nextWorkIndex` per instance, so it is not re-entrant)
  [code: FP/JobManager.cs JobManager.workItems, nextWorkIndex].
- `SimMessages` (P/Invoke into SimDLL): a message sent from a managed worker **while the main thread was parked**
  was accepted and applied (+5.00 K, then reverted), and 19,436 `ModifyElementChunkEnergy` calls from a worker
  raised no error [measured: reports/threaded-sim-stage0-results.md §3.3, U60]. Concurrent calls from two threads
  are untested. Rule for a mod: send from the main thread, or from exactly one thread at a time while the main thread
  provably does not.
- Safe off-thread: `UnityEngine.Object ==` / bool / `GetInstanceID()` (managed in Unity 6000.3), pure computation on
  your own arrays, reading `Grid.*` cell arrays and `NavGrid.Links` if you tolerate tearing and re-validate.
  [IL census: reports/threaded-sim-feasibility.md §1.1]
- What changed since the first study: fine-grained parallelism of the game's sim and pipelining were rejected (only
  ~3.4 % of sim-bucket time provably isolated, 30,242 mutable statics) [report: reports/threaded-sim-feasibility.md
  §0; reports/lanes-u60.md §0]. A **single sim thread with serial semantics** was then prototyped, failed its
  residual criterion, was built anyway after a counting run, and lost fps (section 4b). Do not plan a feature around
  "the sim will be threaded".
- Lanes (one worker per asteroid or per shard of buckets) were also rejected. A static analysis of 882 bucket types
  against measured cost found 4.6 % of bucket time provably lane-safe, 32.3 % at the optimistic bound (only with
  deferred `GoTo`/parameter `Set`, chore create/cancel and `Effects`); 31.5 % is manager loops, 36.1 % main-thread-only.
  The blockers are a short list of shared structures, not the update code: GameComps vectors, colony report,
  `RoomProber`, `PathFinder`'s static queue, the path-prober pools, `NavigationReservations`,
  `GlobalChoreProvider.UpdateFetches`, `UnityEngine.Random`. 55 % of bucket time never touches another world, 30 %
  reads other worlds or cluster state, ~7 % writes across worlds. On a 122-dupe colony most cost sits on the focused
  asteroid; separable other-world work was ~70 of 210 ms/gs at best, 3-22 ms/gs likely after the safety ceiling.
  [report: trackS-s1-analysis.md; main-thread-ranking.md §4, offline static analysis × measured costs]
- Measured cost of one more built-up asteroid: two 58x122 copies of a 40-dupe colony's best window (+12.7k buildings,
  +20 %, few active dupes) raised M1 175.5 → 184.8 ms/gs (+5.3 %). Per copy ~6 ms/gs is attributable to its world and
  ~4 ms/gs more appears in the global managers (nav graph, pipes, power), so separable work grows only ~6 ms/gs per
  asteroid. [measured: g0b-results.md §4b, one launch per condition, U60-763325]

## 3. The off-main-thread pattern (worked example: critter path probes)

Vanilla critters probe synchronously in `CreatureBrain`'s `onPreUpdate`, 5 per frame, and the chore update reads the
result at once. The performance mod computes the same probe earlier on its own thread and proves at consume time that it is what
vanilla would have computed. Measured: 300 flyers, `Navigator.UpdateProbe` 2.12 → 0.21 ms/frame, fps 20.8 → 24.8;
8,022 cell-for-cell shadow comparisons, 0 mismatches; 99.9-100 % of prepared probes used. [measured:
reports/g0b-results.md §4; reports/test4-pathing.md §1, U60; code: the performance mod `CritterProbes`, `ProbeWorkers`,
`PathingFeature`, retired]

1. **Own threads, registered with the game's lifecycle.** `ProbeWorkers` creates plain `System.Threading.Thread`s
   lazily from the main thread and adds them to `AsyncPathProber.Manager.agents` before `Start()`, so the game's own
   shutdown joins them. Each lane owns its scratch (`PathFinder.PotentialList`, `PotentialScratchPad`); it never
   touches Klei's pools. Work queue: a lock plus `SemaphoreSlim` with a 5 ms timeout. Lane count comes from a CPU
   budget (0-2 lanes). It does **not** use `GlobalJobManager`: that is a fork-join pool for the main thread's passes.
2. **Predict, then dispatch with copied inputs (main thread).** At the end of `Game.Update`
   (`AsyncPathProber.Manager.TickFrame` postfix) `CritterProbes.Predict` replays the critter brain group's selection
   without side effects, and `Dispatch` fills a pooled task with everything the probe needs that lives on game
   objects: origin cell, nav type, flags, the `NavGrid`, a spare `PathGrid`, the serial number, `Time.frameCount`,
   its own abilities object. The state field is published last (`Volatile.Write`).
3. **Compute on the lane with a read log, not a world copy.** `RunRecorded` / `AddPotentialsRecorded` are copies of
   `PathProber.Run` / `PathFinder.AddPotentials` that record every external value read (link slots, `IsSubmerged`,
   sentinels). A second read that disagrees marks the task `Unstable`. The copies are fingerprinted (section 8).
4. **Validate the log on the main thread at the moment vanilla would compute.** A prefix on `Navigator.UpdateProbe`
   discards tasks not from this frame (a queued one is cancelled by CAS, a running one is spun on, a failed one kills
   the feature); calls the game's own `nav.GetCurrentAbilities()` so vanilla's side effects happen at the vanilla
   moment; requires the same inputs as dispatched; re-reads every logged value. Only then does it swap
   `nav.PathGrid`; otherwise vanilla's synchronous probe runs. Equal reads give an equal result because the probe is
   deterministic in its inputs, even if a value changed and changed back meanwhile.
5. **Lifetime.** Mispredicted tasks are dropped each frame; running ones become orphans released when the lane
   finishes; all game references are dropped on exit; pooled grids are cleared whole before their serial can wrap.

The shapes that carry the pattern (owner's code, trimmed):

```csharp
// One task, handed between the main thread and one lane. State is the only shared word.
sealed class CritterTask {
    internal const int Queued = 0, Running = 1, Done = 2, Cancelled = 3, Failed = 4;
    internal int State;                       // published last with Volatile.Write
    internal int Origin, Frame; internal NavType StartType; internal PathFinder.PotentialPath.Flags Flags;
    internal NavGrid NavGrid; internal PathGrid Grid;            // inputs copied on the main thread
    internal readonly CreaturePathFinderAbilities Abilities = new CreaturePathFinderAbilities(null);
    // Read log: links of every expanded cell, and IsSubmerged answers once per cell.
    internal NavGrid.Link[] Links; internal int LinkCount;
    internal int[] SubCell; internal bool[] SubVal; internal int SubCount;
    internal int[] SubStamp; internal int StampValue;   // per-probe stamp: no clearing between probes
    internal bool Unstable;                             // a second read disagreed with the first

    internal bool IsSubmerged(int cell, PathGrid pg) {   // called by the copied prober on the lane
        bool v = PathFinder.IsSubmerged(cell);
        int local = /* cell's index inside pg's window */;
        int s = SubStamp[local];
        if ((s >> 1) == StampValue) { if (((s & 1) != 0) != v) Unstable = true; return v; }
        SubStamp[local] = (StampValue << 1) | (v ? 1 : 0);
        /* append (cell, v) to SubCell/SubVal */
        return v;
    }
}

// Lane: claim, run, publish.
if (Interlocked.CompareExchange(ref t.State, Running, Queued) != Queued) continue;   // cancelled meanwhile
try { RunRecorded(t, scratch, potentials); Volatile.Write(ref t.State, Done); }
catch (Exception e) { t.Error = e; Volatile.Write(ref t.State, Failed); }

// Main thread, prefix on Navigator.UpdateProbe: use the task only if everything still holds.
if (t.Frame != Time.frameCount) return RunVanilla();
if (Interlocked.CompareExchange(ref t.State, Cancelled, Queued) == Queued) return RunVanilla();
var spin = new SpinWait(); while (Volatile.Read(ref t.State) == Running) spin.SpinOnce(); // nearly done: wait
if (t.State != Done) return RunVanillaAndReport();
var ab = nav.GetCurrentAbilities();                 // the game's own call, its side effects at the vanilla moment
if (nav.cachedCell != t.Origin || nav.CurrentNavType != t.StartType || nav.flags != t.Flags ||
    !ReferenceEquals(nav.NavGrid, t.NavGrid) || t.Unstable || !ReadsStillHold(t)) return RunVanilla();
SwapIn(nav, t.Grid);                                // skip the game's probe
```

Lanes are plain `Thread`s (`IsBackground = true`), started lazily from the main thread only when a task is queued
and the running lanes are more than one task behind, and appended to `AsyncPathProber.Manager.agents` **before**
`Start()` so the game's own shutdown halts and joins them. A lane body catches everything: an exception that escapes a
Mono thread ends the process. Duplicant prober threads that join the game's single one ran at
`ThreadPriority.BelowNormal` so they yield to the main and render threads; the critter lane kept normal priority
because the main thread may wait for it in the same frame.

Variant "skip work whose inputs did not change" (`ReprobeSkip`, off by default): every writer of the probe's
inputs increments a global counter and stamps its 8×8 chunk; the main thread skips a re-probe only if no touched
chunk's stamp is newer. Writers under ~20 IL bytes are refused because Mono may inline them past a Harmony hook, and
every writer is found by an IL scan of the build. It was exact but skipped only 3.5 % of probes while jet-suit dupes
ran (a jet probe touches ~20 % of the map's chunks). [code: the performance mod `ReprobeSkip`, retired; measured:
build11-jet-brains.md]

In-frame fork-joins on the game's own pool (`GlobalJobManager.Run(IWorkItemCollection)`, main thread only, never
nested): split into exactly the chosen width so only that many workers have work; catch each piece's exception and
return the first after the join (the game's `JobManager` would `Debug.LogError` it, which the crash reporter treats as
a crash); fork only when the call carries enough work. The project's gate learned the cost per item from its own
timings and forked at ≥150 µs (round trip 13-32 µs here):

```csharp
sealed class WorkGate {                          // one per call site, main thread only
    public static double ThresholdUs = 150;
    double usPerItem = -1;                       // unknown: fork the first big call to learn
    readonly int minItems;
    public bool ShouldFork(int items) =>
        items >= minItems && width >= 2 && (usPerItem < 0 || items * usPerItem >= ThresholdUs);
    public void Record(int items, long workTicks) {   // summed piece time, or the serial time
        double us = workTicks * 1e6 / Stopwatch.Frequency / items;
        usPerItem = usPerItem < 0 ? us : usPerItem * 0.9 + us * 0.1;
    }
}
```

How this maps to an invader or multiplayer feature [inferred]:
- Keep the feature's state in your own arrays (positions, goals, a mirror of the cells you need). Update the mirror on
  the main thread from events or a cheap per-tick diff; never read game objects from a worker.
- Run planning, pathing and decision making on 1-3 own threads; tag each job with the frame or a version stamp.
- On the main thread, apply a few results per frame with a time budget, re-checking each against current state;
  discard what is stale. Tolerate being a frame or two late rather than blocking the main thread.

## 4. Running the game's own code on a worker: what was proved in game

The project transpiled one bucket family (critter temperature/calorie monitors, sim temperature transfer, the ranch
and capture-point scanners: 8 buckets) so Unity reads hit proxies and other Unity calls were marshalled to the
parked main thread, then ran those buckets on a worker. [measured: reports/threaded-sim-stage0-results.md, U60]

| Result | Number | Source |
|---|---|---|
| Transpile at load | 1,432 methods, 0 failures, 3.6 s with the game paused (2.5 ms/method) | stage0-results §1 |
| Per-site counter on Mono | 8.9 ns counting, 2.8 ns idle | §1 |
| Worker verify | 300 bucket calls, 101,974 entries, every proxy answer compared with live Unity: 0 mismatches | §3.3 |
| Hand-off per bucket call | in 9-12 µs, out 0.6-10.7 µs; ~0.06 ms/frame at speed 3 | §3.2 |
| Marshal round trip | 2.28 µs seen from the worker, 0.42 µs of main-thread service time (10-30 µs had been expected) | §3.2 |
| `UnityException`s | 2, both caught, both buckets fell back to the main thread, game continued | §3.1 |

**What threw.** Both exceptions came from **delegates stored in `Def` fields** that config lambdas fill in and the
state machine calls: `RanchStation.Def.IsCritterEligibleToBeRanchedCb` (lambdas in `*StationConfig` calling
`GetSMI<IShearable>()` etc.) and `FixedCapturePoint.Def.isAmountStoredOverCapacity` (lambdas in
`CritterPickUpConfig`, `FishPickUpConfig`, `CreatureDeliveryPointConfig`) [code: AC/RanchStation.cs,
AC/ShearingStationConfig.cs, AC/FixedCapturePoint.cs, AC/CritterPickUpConfig.cs]. A static call graph does not see
these edges: it must follow `ldftn` → `stfld` into delegate fields (6,681 such stores in 5,917 fields) and `Subscribe`
handlers, which grew the reachable sim set from 7,625 to 11,855 methods [report:
reports/threaded-sim-stage1b.md §3, offline]. Unity's own `UnityException` is the free detector for anything still
missed; catch it at the bucket boundary, never mid-method.

**Generic code is the hard part.** On Mono, reference-type instantiations of a generic method share one native body,
so a Harmony transpiler written for one instantiation replaces the code of all of them (`GoTo`, `Parameter<T>.Set`,
`GetSMI<T>`, `Ref<T>.Get`) [report: reports/threaded-sim-stage0.md §0, not re-checked]. The scanner buckets made
~1,100 calls into generic code per `FindRanachable` call, ~500 per frame; marshalled whole at 2.3 µs that would add
~1.1 ms/frame. 98 % of those calls were reads (`IStateMachineTarget.get_gameObject` 74 %, `GetSMI<T>` 21 %); real
transitions were 0.3 %. [measured: stage0-results §3.4] The workable answer is call-site redirection: in non-generic
callers, swap `GetSMI<T>`/`GetComponent<T>` for your own generic helpers with the same signature, and guard interface
calls with a runtime type test [report: reports/threaded-sim-stage1b.md §2, offline]. Disabling generic sharing with
Mono's `-O=-gshared,-inline` from `OnLoad` works if set before gameplay code is JITted; patching a generic method
without it broke a save load (project-setup-and-harmony.md "Turning generic sharing and inlining off").

**Cost lessons.**
- Inlining: Mono had inlined a small patched callee into a caller JITted before the patch (self canary 0/1000 calls
  reached the patch; 1000/1000 after re-JITting the caller). Re-JIT ("touch") callers of small patched methods.
  [measured: stage0-results §4.2]
- An eager per-sync prefetch of `gameObject`/`transform`/`position`/active flags for every entry made the proxied
  code 1.42× slower; without it the proxy path was 1.006×. Dictionary-cache hits cost about as much as the Unity
  getters they replace on Unity 6 Mono. Use persistent pointer-indexed slots invalidated by hooks on Unity's setters.
  [measured: stage0-results §4.1]
- One uncached volatile property (`Behaviour.enabled`) caused 43 round trips per call and doubled a bucket's
  main-thread time (116 → 235 µs). [measured: stage0-results §3.2]
- Sim-side main-only calls per frame (raw): 150.7 on McBenchU60, 181.1 on jet100; 83 % came from three sites needing
  no Unity at all (`Application.isPlaying` snapshot, `DreamBubble`'s `rectTransform` getter, `FallingWater`'s
  `UnityEngine.Random`), leaving an estimated 5-12 after treatment. Static counts miss delegate and virtual reach, so
  these are lower bounds. [measured: stage0-results §2] The whole-sim measurement (4b) found three orders of
  magnitude more.

## 4b. The whole sim on another thread: the result

The project transpiled the whole sim (~3,000 methods) for a serial sim thread, counted what still needed the main
thread, then built the thread. Details, sources and techniques: whole-sim-threading.md.
[measured: reports/threaded-sim-stage1b-results.md, threaded-sim-stage1c-results.md, threaded-sim-route7-results.md,
threaded-sim-stage2-results.md, U60]

- Serial residual per frame (McBenchU60, speed 3): estimated 4-12 from one bucket family; measured **7,908** on the
  whole sim; **746-1,040** after five classes of exact fixes.
- Running state-machine transitions **in place** through the proxies instead of marshalling them left only ~4
  stale-by-frame-code reads and ~4 needs-immediate calls per frame (ore-chunk `Instantiate` is the floor). That count
  excluded cache misses and uncached reads, which on a real thread are round trips as well.
- **The real thread** (released after the frame's game code, parked at the next `EarlyUpdate`): exact (0 differences in
  every check, no race reads), but **455 hand-offs per frame**, the sim overlapped only 0.88 ms per frame before
  blocking, the thread ran the chunk 31 % slower than the main thread did, and the one adjacent pair was **−23.8 %**.
  Even with zero hand-offs this window (~2.4 ms of engine work) is worth +1 % to +14 %.
- **What would pay:** overlapping the sim with Update/LateUpdate game code (11.2 ms per frame, ceiling ≈ +50 %), which
  needs conduit, nav-grid, cell-change and brain code moved into the chunk or double-buffered and a frame-N snapshot for
  every reader. Not attempted.
- Reusable results: exact caches with write-through and verify (over 1 M reads, 0 mismatches), proxy overhead ~0
  (M1 ratio 1.004), ~3,000 methods installed in 8-11 s, a Unity entry-point census, a fail-closed thread with
  timeouts and fall-back, and a coexistence rule for two mods rewriting the same methods.
- For a feature author: "more cores" in this game means your own data on your own threads (section 3) plus in-frame
  fork-joins for pure kernels; running Klei's object code elsewhere costs more in hand-offs than it saves.

## 5. One sim thread, serial order, deferred Unity calls

Two ways to use more cores for an existing single-threaded sim:

| | One sim thread, serial semantics | Fine-grained parallel ticks |
|---|---|---|
| Who runs game code | exactly one thread at a time (sim thread during its chunk, main otherwise) | N workers at once |
| Statics, scratch, `IsOnMainThread` | untouched; checks answer true honestly via an ownership word | each needs `[ThreadStatic]`, locks or copies |
| Unity calls from sim code | proxied reads, deferred writes replayed in order, rare synchronous hand-offs | marshalled or locked, order lost |
| Exactness | provable against vanilla by lockstep (section 8) | not exact by construction |
| Gain | capped by the sync window (section 6) | scales with cores until locks dominate |

Prior art:
- **Captain of Industry** runs its sim on its own thread; the render side pauses after each step to fetch data, and
  that sync capped fps and game speed. Preparing render data on the sim thread, swapping in a short sync and
  uploading in parallel with the next tick cut sync from ~5-10 ms to <0.5 ms on large saves, +5-20 % fps
  [web: https://coigame.com/Blog/cd-55, https://coigame.com/post/cd-56, unverified].
- **Cities: Skylines 1** runs `SimulationManager.SimulationThread`; tool actions are queued to it and the renderer
  reads sim arrays directly, tolerating tearing (not exact) [web:
  https://steamcommunity.com/workshop/filedetails/discussion/2105755179/3193619419620196233, unverified; rest from
  memory per reports/prior-art-unity-perf-mods.md §A2].
- **RimThreaded** (RimWorld), the only shipped retrofit: a load-time JSON-driven transpiler (MVID-keyed cache),
  `[ThreadStatic]` copies of statics, locks inserted in IL around collection `Add`, try/catch that **swallows
  `ArgumentOutOfRangeException`**, `Thread.Abort()` on workers over a timeout (which also shrank its pool), a "safe
  function request" channel to the main thread. Large TPS claims (700 pawns 1-2 → 20-40 TPS, author's, no method),
  124 open issues ("not called from main thread", collection modified, nulls mid-tick, broken saves), broke on
  RimWorld 1.3 and was abandoned; now on avoid lists [web: https://github.com/cseelhoff/RimThreaded,
  https://github.com/cseelhoff/RimThreaded/wiki/Q&A, unverified].
- The developers themselves (RimWorld 1.6, Dyson Sphere Program) chose batched parallel kernels and variable tick
  rates, not a sim thread [web: https://gpuopen.com/learn/dyson-sphere-program-new-multithreading/, unverified].

Rules that follow [inferred from the above and reports/threaded-sim-stage1-design.md §4]:
- Never swallow exceptions to hide races, never `Thread.Abort`; a slow chunk means wait and log.
- Long one-off work (world generation, world switch, load, save, quit) forces a park and runs serially.
- Errors on another thread do not reach the crash reporter, which listens on `Application.logMessageReceived`
  (main thread only) [code: AC/KCrashReporter.cs KCrashReporter.OnEnable]: capture and re-log on the main
  thread, then stand down. Details in unity-api-and-threads.md.
- Give the sim thread its own fork-join pool; game work items size scratch by `GlobalJobManager.ThreadCount`.
- A per-entity parallel feature of your own (section 3) is fine: the rule is about the game's code.

## 6. Budgeting the sync window

With a sim thread, each frame has a SYNC part (main thread runs game code while the sim is parked: input, UI,
brains, anim updater, deferred-queue drain) and an overlap part (presentation runs while the sim chunk runs). Model
[report: reports/threaded-sim-stage1-design.md §1.3, estimate]:

- `T = S + max(O, k·T)`, where S = SYNC ms, O = presentation ms, k = sim chunk time / T. When sim-bound,
  `fps = 1000·(1 − k) / S`.
- Estimated S 8.9 ms (McBenchU60) / 13.6 ms (jet100), k 0.50 / 0.61 → about 57 / 29 fps against 43.9 / 25.7 today;
  each 1 ms of S ≈ 6.4 / 2.1 fps. At k = 0.6, 60 fps needs S ≤ 6.7 ms, so jet-sized colonies cannot reach it by
  threading alone. All estimates; none measured yet.

What the hand-off costs, measured vs assumed:

| Item | Value | Label |
|---|---|---|
| Hand-off per worker batch (in + out) | ~20 µs; 0.06 ms/frame for ~6 batches per 200 ms game time | measured, stage0-results §3.2 |
| Marshal round trip | 2.3 µs (worker), 0.42 µs main-thread service | measured, stage0-results §3.2 |
| Fork-join round trip in game | 13-32 µs | measured, parallel-packs.md §1 |
| Spin-then-block park/release | ≤ 20 µs p99 (CoreCLR, not Mono) | offline, stage1-design §6 |
| Deferred replay + time snapshot + drain | ~0.3-0.8 ms/frame | estimate, stage1-design §1.2 |
| Sim stall per residual synchronous hand-off | ~0.25 ms (main services it only at poll points) ≈ 1.1 fps each on McBenchU60 | estimate, stage1-design §1.3 |

How to budget [inferred]:
1. Count SYNC work per frame, not hand-offs: the hand-off itself is microseconds; what costs is everything the main
   thread must do while the other side waits.
2. Measure the drain and sync point per chunk and report them as their own line.
3. Shrink SYNC the COI way: compute presentation inputs inside the sim chunk into a buffer the main thread does not
   read until the swap; upload during the next overlap.
4. Keep residual synchronous hand-offs to a few per frame; poll points bound their latency by the longest engine
   subsystem (~1.2-1.4 ms).
5. Watch GC: a second thread writing references during incremental marking can force full collections (Unity
   documents the fall-back) [web: https://docs.unity.com/en-us/engine/6000.0/manual/analysis/performance-memory/managed-memory/incremental-garbage-collection, unverified].
   Running the GC slice only while the sim thread is parked is the planned mitigation [report: stage1b §7.2].

Status (2026-11-18): the sim thread that was built (section 4b) overlapped only the engine work after LateUpdate, not
the presentation-plus-UI share this model assumed for O, so the model's 57 fps projection was never in reach. Measured
inputs: hand-off latency mean 6.8 µs (p90 ≤ 20 µs), main-thread service 1.04 ms per frame for 455 hand-offs, overlap
window ≈ 3.0 ms of which ≈ 2.4 ms engine work, sim thread +31 % slower than serial; on the serial prototype, proxy
overhead ~0 (M1 ratio 1.004). The "~0.25 ms per residual hand-off" estimate was far too high per call, but the count
was far higher than assumed. [measured: reports/threaded-sim-stage2-results.md §4-5; threaded-sim-stage1c-results.md, U60]

## 6b. Overlapping the render part of the frame (partial threading)

Running a subsystem on a worker while the main thread is in Unity's post-LateUpdate phases (canvases, 15 cameras,
end-of-frame coroutines, GC slice, vsync wait) [report: reports/partial-threading-candidates.md, offline analysis of
measured data; phase table in frame-loop-and-scheduler.md "The render window"]:
- The window is ~3.1-3.5 ms per frame, but it holds game UI code, camera callbacks that read sim state and a few
  gameplay coroutines; work drawn this frame must join before `FinishFrameRendering`, leaving ~1.3-1.5 ms.
- **No sim subsystem qualifies:** ~4.1 sub-ticks, spawns and pre-sim managers run between the window and the next sim
  slot, so a time-shifted system sees different inputs; brains, `CellChangeMonitor`, the anim updater and the native
  step fail on ordering or gameplay events. Only presentation reading state final after LateUpdate fits: 0.15-0.6 ms
  after derating, +1 to +4 % fps.
- 60 fps at speed 3 zoomed out on the 40-dupe colony needs F ≤ 9.5 ms with M1 unchanged (−5.8 ms); no examined mix of
  exact items and concessions gets there (model ~42 fps, realistically 39-41).

## 7. Running work less often: lessons

- **Most updaters ignore dt.** An IL scan found 64.6 ms/gs of McBenchU60 bucket time that never reads dt and only
  1.4 ms/gs that is linear in it; coarse ticking of "dt-linear" monitors is worth ~0.1 ms/gs [report:
  reports/coarse-tick-engine.md §0, offline, census-weighted]. Coarsening a bucket changes behaviour unless you
  read its body.
- **Merging sub-ticks loses overshoot.** Running `UpdateNavigator` once with k×dt makes movement 3.8 % (k = 2) to
  12 % (k = 4) slower because vanilla discards each transition's overshoot; a re-splitting integrator matched
  arrival on 5,000/5,000 offline paths [report: reports/subtick-30hz.md §0], yet in game critter travel was still
  not exact and the feature stayed off [measured: reports/test14-caches-subtick.md §0, §3.3, U60].
- Off-camera worlds of real colonies have dupes (58.9 of 121 ms/gs on McBenchU60), and their expensive buckets touch
  chores, pathing or networks [report: coarse-tick-engine.md §0]. "Only update what the player sees" saves little:
  only 4.0 ms/gs of bucket time was on dupe-free worlds.
- If you do build per-world level of detail [report: coarse-tick-engine.md §1.3-1.4, built, not run in game]:
  - an entry's world = its GameObject → `Grid.PosToCell` → `Grid.WorldIdx` (a stored item's: its storage's cell);
    cache per entry and clear the cache every ~20 s;
  - always full rate: unknown world, anything with `MinionIdentity`, the viewed world (`ClusterManager.activeWorldId`),
    a grounded rocket interior whose parent world is viewed, a launching or landing rocket together with its pad's world;
  - when a world comes into view, deliver its pending 1 s / 4 s time in that frame;
  - stagger: run an entry when `(callCount + objectHash % 60) % K == 0` or when it owes ≥ K − 1 periods.

## 8. Exactness by verification

[code: the performance mod `Feature`, `PatchTargets`, `FingerprintTable` (retired); reports as cited]

The feature shell behind all of this (owner's code, trimmed): every patch body checks `Active` and runs inside
`Guard`; `Kill` and `StandDown` both call `OnDisable`, which must restore vanilla completely.

```csharp
public abstract class Feature {
    public bool Enabled { get; private set; }            // the player's switch
    public bool Killed { get; private set; }
    public bool Active => Enabled && !Killed;
    protected virtual void OnEnable() { }
    protected virtual void OnDisable() { }               // the kill switch: undo everything
    public void Kill(string reason) {                    // a fault: off for the session, logged once
        if (Killed) return;
        bool was = Active; Killed = true; Log.Warn(Id + " disabled for this session: " + reason);
        if (was) try { OnDisable(); } catch (Exception e) { Log.Warn(e.ToString()); }
    }
    public void StandDown(string reason) { /* same, logged as "does not apply here" (build, foreign patch) */ }
    public void Guard(Action a, string what) { try { a(); } catch (Exception e) { Kill(what + " threw " + e); } }
}
```

- **Re-read, do not invalidate** where you can: re-read every input on every call and remember only component
  references. "Wiring invalidation events is where exactness usually breaks, because one writer gets missed."
  [reports/packA-exact-fixes.md] The offset-tracker skip broke exactly that way (PITFALLS.md #71). Where you must
  cache, hook the writers at the lowest common setter (Unity's own `set_position`, `SetParent`, `SetActive`,
  `set_enabled`) so every caller in the process is covered, and check the hooks are not small enough to inline.
- **Batching float accumulation is not save-exact.** E.g. stress reporting (`ReportStress` adds `value × dt` per
  modifier per tick into `ReportManager` entries and `NoteStorage`): summing locally and flushing every N s changes the
  float summation order, so saved report values differ in the last bits and the daily-report screen lags. Exact
  alternatives there are small (cache the context `KPrefabID` and entry). [code: U60-763325]
- **Cross-run save comparison cannot prove exactness**: two vanilla runs of one save already differ (native sim
  threads, per-frame `dt`, timing-dependent chore choices and `UnityEngine.Random`). Use verify mode; across runs compare
  only objects nothing touched in the window (e.g. untouched food: same modifier list, tags and status items; rot delta
  within float tolerance) and check the save loads without the mod.
- **Verify mode (dev builds):** on every n-th skipped/precomputed case run the original and compare; count
  mismatches, log the first. Combine with forced events so rare paths run. Results: 0 mismatches over 1.9M suit
  checks, 237k rot checks, 657k anim entries [measured: reports/test12-packA.md §2.2-2.4, U60].
- **Shipping self-check:** one recompute every ~10 s in release builds; a difference kills the feature.
  [reports/build11-jet-brains.md §5; reports/nav-reachability.md]
- **Stand down on foreign patches:** at load, for every method you rely on, check `Harmony.GetPatchInfo(m)` owners
  **by kind** (prefix, postfix, transpiler, finalizer): another mod's prefix/postfix bodies run inside your rewritten
  method but live in its DLL. Run your own rewriting transpiler at `Priority.Last`, so a foreign transpiler that
  changed the call sequence shows up as a site mismatch instead of being rewritten silently.
  [report: reports/threaded-sim-stage1b.md §7.3]
- **Fail closed on game updates.** Fingerprint every game method you patch or copy (ordered calls with arity,
  fields, strings, constants; codegen noise ignored), read the build from `KleiVersion.ChangeList` by reflection,
  and key rewrite tables by metadata token plus assembly MVID. Any difference, unresolved method or patch failure
  turns the feature off for the session. RimThreaded had no automatic re-certification and died at a game update.
  Lessons: 1-call bodies cannot be fingerprinted; constructors need their own lookup; debug codegen differs in
  `ldc.i4.0/1`. [reports/u60-port-2.md §1.1-1.2; reports/prior-art-unity-perf-mods.md §A1] (PITFALLS.md #72, #73)
- **Surviving a hotfix without a new table.** Klei hotfixes arrive between your releases (764025 changed only the
  build constant and one UI method relative to 763796). Rather than standing every feature down on an unknown build,
  take the newest embedded table and accept a method only if the live IL has (a) exactly that table's token list and
  (b) the same opcode-shape hash: FNV-1a 64 over the opcode names with encoding forms folded (`.s` dropped,
  `ldc.i4.N`→`ldc.i4`, `ldloc.N`/`stloc.N`/`ldarg.N`→base). (b) catches what a token list ignores: changed comparison
  or arithmetic operators, flipped branches, inserted or removed instructions. Any failing list stands that feature
  down; the rest run. Key tables by `KleiVersion.ChangeList` read with `GetField(...).GetRawConstantValue()` (it is a
  `const`). On 763796 → 764025 all 427 entries matched by list and shape. [code: the performance mod `FingerprintTable`, retired;
  measured: port-764025.md §1-3, offline]
- **Kill on exception:** any exception in a feature → `Feature.Kill` → vanilla for the session. Lane exceptions are
  queued and turned into a kill on the main thread.
- **Evidence a save is clean:** save with the feature on, load without the mod: 0 errors
  [measured: reports/test12-packA.md §3.2, U60]. Stronger: **save → load → hash** at a quiescent point (deferred
  queues and shadow state drained) and compare with the hash before saving; this finds state that is not persisted
  or is rebuilt differently on load (Factorio's "heavy mode" idea) [web: https://wiki.factorio.com/Desynchronization,
  unverified].
- **Lockstep A/B (from multiplayer mods)** [report: reports/threaded-sim-stage1-design.md §5; stage1b §6]: run the
  same reloaded save under fixed `Time.captureDeltaTime`, seeded RNG and synchronous path probes in three modes: V′
  (vanilla order, no proxies), P (proxied, serial), T (threaded). V′ = V′ shows the harness is deterministic, V′ = P
  proves the proxies, P = T proves the threading. Hash per frame in sections (grid, clock and RNG, managers, entities
  by prefab, state machines by type, navigation) so a mismatch names a section, then drill down to an entity and a
  bucket. **Run in game, it failed at the first step:** V′1 vs V′2 matched in every section for chunks 0-7, then the
  native grid differed from chunk 8 on, in 292 of 300 chunks; V′ vs P showed the same pattern, so P could not be
  judged. The RNG call order was identical over all 300 chunks in all three runs. [measured:
  reports/threaded-sim-stage1c-results.md "Criteria", "What did not run", U60] Section 10 has the consequences.
- Make the RNG the same in both arms: a proxied run that drew from its own generator while the vanilla run drew from
  `UnityEngine.Random` was guaranteed to diverge. [report: threaded-sim-stage1c.md §7]
- In-session reloads for lockstep runs need care: pause, drain deferred work, and remove destroyed `SaveLoadRoot`s
  still registered before `LoadScreen.DoLoad`, or the reload can loop forever (PITFALLS.md #120). With that, three
  reloads took 38-47 s each and did not hang.
- **RNG call trace:** RimWorld Multiplayer records a hash of the stack at every RNG and ID call and reports the first
  differing call on both sides [web: https://github.com/rwmt/Multiplayer/tree/dev/Source/Client/Desyncs,
  unverified]. If your transpiler owns every `UnityEngine.Random` site, store (site id, RNG state) per draw instead;
  no stack walk is needed.

## 9. Errors, the crash reporter and state machines

- **Never call `Debug.LogError`, and keep asserts from firing.** `KCrashReporter` treats `LogType.Error`/`Exception`
  as a crash: it pauses the game and shows the report dialog; closing it quits while `terminateOnError` is true
  [code: AC/KCrashReporter.cs KCrashReporter.HandleLog]. A dev-build assert (129 "OffsetTracker not thread safe"
  lines) paused the game mid-measurement [measured: reports/brains-stage1.md §3.1, U60]. Log with
  `Debug.LogWarning("[MyMod] ERROR: ...")`. (PITFALLS.md #1, #70) Errors on non-main threads bypass it entirely:
  section 5 and unity-api-and-threads.md.
- **One exception in any state-machine action freezes every state machine for the rest of the process**, and saves
  taken afterwards store the frozen states (PITFALLS.md #49, #69). Wrap every enter/exit/update callback in
  try/catch, check `StateMachine.Instance.error` before saving, and restart the game after a test that tripped it.
- Exceptions on your own threads: catch at the top of the thread body, store, rethrow or kill on the main thread. An
  unhandled exception on a Mono thread terminates the process.

## 10. If you ever build multiplayer or deterministic features

Nobody has made ONI's C# sim deterministic. onimp/oni_multiplayer assumed equal input gives equal results, drifted,
and hard-resyncs by loading a save every game morning [web: https://github.com/onimp/oni_multiplayer, unverified].
Obstacles found:

| Source of divergence | Evidence | Fix in a lockstep harness |
|---|---|---|
| `UnityEngine.Random` is never seeded or saved: no `Random.InitState` or `Random.state` anywhere in Assembly-CSharp or firstpass, so each launch draws a different sequence | [code: grep of AC/ and FP/ for `InitState`, `Random.state`: 0 hits] | `Random.InitState(seed)` at start, or replace draws with your own seeded stream (35+ sim sites incl. `Grid.CellToPos`, looped anim offsets, `FallingWater`) |
| World generation uses its own seeded generator (`myRandom.seed`), so it is reproducible from the world seed; gameplay is not | [code: AC/ProcGen/WorldLayout.cs] | none needed |
| Sub-ticks per frame follow `Time.deltaTime` (`Game.Update` passes it to `SimEveryTick`, capped at 0.2 s), so which buckets run before which per-frame code depends on frame timing | [code: AC/Game.cs Game.Update, Game.SimEveryTick] | `Time.captureDeltaTime = 1/60` fixes `deltaTime` for the sim, anims and render-rate buckets |
| Path probes complete on `AsyncPathProber`'s own threads and land at timing-dependent frames | [code: AC/AsyncPathProber.cs (creates `Thread`s)] | complete probes synchronously in `TickFrame` |
| Float order: parallel `JobManager` reductions and KWorker ordering; managed vs native matrix maths differ by a few ULPs | [report: reports/prior-art-unity-perf-mods.md §E3; stage1-design §2.2 T9] | fixed work split, serial reductions, or compare with tolerance |
| SimDLL steps on its own threads between `PrepareGameData` calls; outside managed control | [report: reports/threaded-sim-stage1-design.md §4.3] | hash its output per native step; keep a periodic authoritative resync |
| Real-time reads (`realtimeSinceStartup`, e.g. `WorldDamage.ApplyDamage`), paused-frame chunks | [report: stage1-design §4.7] | forbid or snapshot in lockstep mode |
| **Two vanilla runs from the same save diverge in the native grid** although `deltaTime` was fixed, the RNG seeded and the RNG call order identical over 300 chunks | [measured: reports/threaded-sim-stage1c-results.md, U60-763612: identical through chunk 7, first difference at chunk 8 in `grid.elementIdx`/temperature/mass/disease and pickupables, then 292 of 300 chunks] | not found. Candidates named by the reports: path probes on their own thread, paused zero-dt native steps before the run, the mods-differ dialog after a reload, SimDLL's own threads [report: threaded-sim-stage1c.md §9.6, unproven] |

A second, independent check pointed at SimDLL itself: from a fresh in-game reload of the same small save, paused, with
a fixed RNG seed, calling the game's `Game.SimEveryTick(1/60f)` 600 times inside one frame (50 native steps, every
bucket group) left game time (9.8165 s), every duplicant's cell and every item identical across runs, but the native
grid's totals (summed mass, mass × temperature, element hash) differed between **every** run, including two untouched
ones (mass 368,229,478.42 vs 477.92 kg). So the native sim is not bit-repeatable run to run even without frame timing
in the way; compare managed state exactly and native totals only within the vanilla run-to-run spread.
[measured: reports/mod-perf-port.md stage 3 "Exactness", U60-764025 under Moono]

Consequences [inferred from the measurements above]:
- **Lockstep testing:** a comparison of a modded run against vanilla is meaningless until two vanilla runs agree;
  run V′ = V′ first and treat its first divergent chunk as the horizon of any later comparison (here 8 chunks).
- **Multiplayer or replay:** input-only lockstep (send commands, simulate locally) will drift almost at once (here
  after 8 sim chunks, about one chunk per rendered frame) unless the native sim's nondeterminism is found and
  removed, which a C# mod may not be able to do if it is inside SimDLL or its thread scheduling. Plan for authoritative state: periodic snapshots or diffs of `Grid` arrays and
  entities from one host, hashes per section to detect drift, and a resync path (onimp/oni_multiplayer reloads a save
  every game morning).
- **Replays and A/B debugging** need the same: record state checkpoints, not only inputs.

Practical advice [inferred]: share inputs, not state, only after a V′ = V′ run is clean for thousands of frames; hash
your own mirrored arrays off-thread; take the mirror on the main thread in slices; keep a periodic resync anyway.

## 11. Benchmarking honestly

- **Distrust your own estimates.** Most structural savings in this project came in 1.5-7× below estimate; some were
  wrong in sign (exact kanim culling: −1.2 to −2.3 ms estimated, +1.5 to +1.9 ms measured) or by orders of magnitude
  (threaded-sim residual: 4-12 estimated, 7,908 measured). Halve estimates before deciding and measure the decision
  cost of a skip. Examples and sources: PITFALLS-performance-and-threads.md #90.
- **Count the quantity that will cost, not a convenient subset.** The route-7 counting run reported ~8 main-thread
  needs per frame and "reopened" threading; the real thread then needed 455 hand-offs per frame because cache misses and
  uncached reads, left out of the decision numbers, are round trips too (PITFALLS #131).
- **Launch drift can dwarf the effect.** In one launch two baseline windows four minutes apart read 23.9 and 44.3 fps
  (the colony's schedule changed); only adjacent same-launch pairs meant anything.
  [measured: reports/threaded-sim-stage2-results.md §4]
- **Timing hooks off for numbers of record.** Hooks cost ~20 % of fps; use one timer on `Game.SimEveryTick` for M1
  and frame times for F. [measured: reports/m0-engine-time.md §0, U60]
- **A main-thread saving moves the frame ~3.9× its own size at speed 3** (K = 3.9 ± 0.35 on McBenchU60, ~21 ms
  frames: 1.13 ms of row time → 4.45 ms of frame). A shorter frame carries less game time, hence less sim work, which
  shortens it again. Read sim rows in ms per game-second (0.6-1.0 % between launches), not per frame; a 1-2 % CPU
  speed difference between launches shows as 4-8 % in frame time. [measured: sessionX-rejudge.md, U60-764025]
- **Counts are steadier than milliseconds.** The same recording slot (same time after load) in different launches
  gave calls and objects per row equal within 0.0-0.5 % (1-4 % for rows driven by duplicant behaviour), while the
  same rows' ms moved 3-8 %. Judge small features by count × cost per call; normalise per-frame rows against
  untouched reference rows of the same recording. [measured: sessionW-perfmon-v2.md, U60-764025]
- **Alternate ON/OFF in one launch**, toggling the feature live: 30 s windows, 3 per condition, 2-4 s settle; speed
  3; never fast-forward while measuring. Single runs vary ±25 %. Heap growth and multi-second collections can
  exceed the effect between windows: an "after uninstall" window catches that drift.
  [reports/test12-packA.md; reports/threaded-sim-stage0-results.md §3]
- **Stress colonies on demand.** The project builds them through probe HTTP endpoints: stamp copies of a colony onto
  spare asteroids, add 100 jet-suit dupes or 300 flyers, keep them alive with dev life support, refuse to save unless
  every state machine is alive. Template stamping does not carry pipe contents, logic values, SM state or chores.
  [reports/g0b-design.md §2, §4-5; reports/g0b-results.md §4d]
  Building blocks, all game code: spawn dupes in the sandbox order (`SandboxSpawnerTool.SpawnMinion`: position before
  `SetActive`, safe on any world), plus `ForceAddSkillPoint` as the Telepad does if they should have skills; put jet suits
  on directly (`Equippable.Assign` + `Equipment.Equip`, the end of `SuitLocker.EquipTo`; `JetSuitTank.FillTank`): 100 jet
  dupes empty their tanks in ~3 real minutes at speed 3, so refill between windows (match the suit tank's `elementTag`
`Breathable`, not `Oxygen`). This direct path logged one `Assert failed: ... gas provider was already added`
(`OxygenBreather`) per suit in the building session (not after a reload; cause not found). `DevLifeSupport` (1x1, debug-only)
  emits 50 kg/s O2 up to 1.5 kg/cell, consumes CO2 in radius 10, and every 200 ms sends one `SimMessages.ModifyEnergy`
  per cell of its 15x15 area to pull it toward 21 °C: a non-player sim load to state with every number taken.
  `DevGenerator` on each circuit with consumers keeps stamped bases powered. [code: AC/DevLifeSupport.cs,
  AC/DevLifeSupportConfig.cs, AC/SandboxSpawnerTool.cs, U60-763325; measured: tank time, U60]
- Scale tests to the feature: 122 dupes exposed brain cadence (PITFALLS.md #80), 300 flyers exposed synchronous
  critter probing, 40 ranch stations exposed the generic-call volume of the scanners.
- Guard the owner's machine: free-RAM floor (large colonies use 10-16 GB), restore mods and `boot.config`, kill
  leftover build servers, ~10 minute sessions.

## Not investigated

- Concurrent SimDLL calls from two threads; GC behaviour with a mutating sim thread beyond one forced collection
  (completed, 1.66 s on 5.9 GB); a threaded sim that overlaps game code (S/O/k of the built one: whole-sim-threading.md); budgets on CPUs other than an 8-core SMT desktop; how players
  perceive fps changes; a working multiplayer sync; the source of vanilla's run-to-run divergence in the native grid.

## Sources

- Code: the retired project's the performance mod (`CritterProbes`, `ProbeWorkers`, `PathingFeature`, `ReprobeSkip`, `Feature`,
  `PatchTargets`, `FingerprintTable`, `ForkJoin`, `ThreadBudget`), not kept; the shapes that matter are excerpted in
  §3 and §8. Decompile classes cited: `<refs>\game-src-u60-763796\` (Assembly-CSharp,
  Assembly-CSharp-firstpass).
- Reports: structural-options, main-thread-ranking, m0-engine-time, threaded-sim-feasibility, threaded-sim-stage0,
  threaded-sim-stage0-results, threaded-sim-stage1-design, threaded-sim-stage1b, prior-art-unity-perf-mods,
  coarse-tick-engine, subtick-30hz, test14-caches-subtick, lanes-u60, parallel-packs, packA-exact-fixes, test12-packA,
  brains-stage1, build11-jet-brains, g0b-design, g0b-results, test10-panels-jet, nav-reachability, u60-port-1,
  u60-port-2, vsync-measurement, test4-pathing, threaded-sim-stage1b-results, threaded-sim-stage1c,
  threaded-sim-stage1c-results, partial-threading-candidates, test15-combined-zoom; 2026-11-18:
  non-workshop-routes §3, threaded-sim-route7-counting, threaded-sim-route7-results, threaded-sim-stage2,
  threaded-sim-stage2-results; 2026-11-26: trackS-s1-analysis, port-764025, sessionW-perfmon-v2, sessionX-rejudge,
  mod-perf-port.
