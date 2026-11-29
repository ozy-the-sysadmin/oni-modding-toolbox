# Running the whole simulation on another thread

Build: U60-763325 for stage 1b, U60-763612 for everything after (logic identical apart from 3 unrelated methods,
decompiling.md). Written 2026-11-18: §1 moved here from unity-api-and-threads.md §11 (written 2026-11-17 late night
from the stage 1b/1c reports); §2-6 new from threaded-sim-route7-counting.md, threaded-sim-route7-results.md,
threaded-sim-stage2.md and threaded-sim-stage2-results.md, plus non-workshop-routes.md §3. §5b added 2026-11-19 from
overlap-rework-study.md (offline, 2026-11-18).
Confidence: high for what was measured (one machine, Ryzen 7800X3D, development player, 40-dupe McBenchU60, speed 3);
low for the projections, which are labelled estimates. The threaded launch ran for 289 frames in total, so its fps
comparison is one pair.
Read this when: you are tempted to put Klei's own simulation code on a worker thread, you want to know what a "sim
thread" would really cost in ONI, or you need the caching, write-through, census or fall-back techniques the attempt
produced.
Related: unity-api-and-threads.md (Unity call surface, exact caches §3, marshal costs §9, proxies §10),
designing-heavy-features.md (§4-6: the pattern that does work, sync-window budgets), main-thread-time.md (frame
phases), state-machines.md (`GoTo`, parameters), PITFALLS-performance-and-threads.md #85, #119, #122, #130, #131.

2026-11-26: made self-contained (the research project is retired; its reports, tools and the McThread prototype are
not kept); the prototype's frame skeleton is now in §3; the overlap study's tool is described in §5b.

Report names in evidence tags refer to the retired project's reports, which are not kept; the numbers are in this
note. Abbreviations: 1B = threaded-sim-stage1b.md,
1BR = threaded-sim-stage1b-results.md, 1C = threaded-sim-stage1c.md, 1CR = threaded-sim-stage1c-results.md,
DES = threaded-sim-stage1-design.md, NWR = non-workshop-routes.md, R7C = threaded-sim-route7-counting.md,
R7R = threaded-sim-route7-results.md, S2 = threaded-sim-stage2.md, S2R = threaded-sim-stage2-results.md.

## Summary

- **Status: parked (2026-11-18).** A real sim thread was built and ran in game (stage 2b) for 289 frames. It was
  exact (0 differences in every check) but **slower**: one adjacent pair gave threaded 38.4 fps vs serial 50.3 fps
  (−23.8 %), with 455 main-thread hand-offs per frame and the sim thread itself running 31 % slower than the same chunk
  on the main thread. [measured: S2R §0, §4]
- **The window it can overlap is too small.** Released after the frame's game code and parked at the next
  `EarlyUpdate`, the sim can only hide behind ~2.4 ms of engine work per frame. Even with zero hand-offs that design is
  worth about **+1 %** at the measured thread speed, **+14 %** at serial speed. [measured: S2R §5]
- **The prize is elsewhere:** 11.2 ms per frame of main-thread **game code** (Update, LateUpdate) runs between park and
  release. Overlapping the sim with it could take the frame from ~19.9 to ~13.2 ms (≈ +50 %), but at least four of
  those systems write sim-owned state and the readers need a frame-N snapshot: a large design that was never started.
  [measured/estimate: S2R §5.3] **Superseded by the overlap study (§5b, 2026-11-18):** only about 5.5 of the 11.2 ms can
  be overlapped without changing gameplay timing; the best exact design is worth about +10 % after halving (range −27 to
  +35 %), and nothing once the lost JIT settings are counted. Animation completion events drive gameplay, so animation
  cannot simply move beside the sim.
- **History in one line:** serial residual 7,908 → 746-1,040 calls per frame (stage 1b/1c, "failed"); with transitions
  run in place the decision numbers fell to ~4 + ~4 per frame (route 7, "reopened"); but those numbers excluded cache
  misses and uncached reads, which on a real thread are round trips too (several hundred to ~2,000 per frame expected,
  455 measured). Use the later reading. [measured: 1BR; 1CR; R7R; S2 §0; S2R]
- **What the work proved that is reusable:** exact Unity-read caches with write-through and verify (1.08 M proxied reads,
  0 mismatches); a census of every Unity entry point; transitions running in place through proxies; a fail-closed
  sim thread with timeouts, an ownership detector and automatic fall-back; and a measured list of everything ONI's
  frame code shares with the sim.

## 1. Stage 1b/1c: the serial proxied sim and its residual

Setup: every sim sub-tick (`Game.SimEveryTick` with all buckets and `UnsafeSim200ms`) run as game code with ~3,000
methods transpiled so that Unity reads hit exact caches, void Unity writes are deferred and replayed in order, and
anything else is marshalled synchronously to the main thread (serial semantics: never two threads in game code). The
go/no-go criterion was the **residual**: synchronous main-thread calls the sim still needs per frame. Each one stalls
the sim thread until the main thread services it (estimated ~0.25 ms each), so a real sim thread needs ≤ 3 per frame.
[report: 1B; 1C; DES §1.3]

| Round (McBenchU60, speed 3) | Residual per frame | Main sources |
|---|---|---|
| Stage 0 arithmetic (one critter family, extrapolated) | 4-12 (estimate) | |
| 1b, whole sim (U60-763325, 6.3 sub-ticks/frame) | **7,908** | `Parameter<T>.Set` ≈ 2,400 (top: `ReachabilityMonitor.UpdateReachability` 1,146); child-position misses 1,674; `GetTransformMatrix` rotation + localScale 709 + 709; `GetComponent` misses 1,018; synchronous `set_position` 1,005 |
| 1c estimate after fixes | 200-1,000 (central ~470) | |
| 1c, measured (U60-763612) | **1,040** (window 1, 36 fps), **746** (window 2, 44 fps, nearer steady state) | position reads 200; rotation/scale 162; `GetComponent` 86; parameter writes 65; other (`GoTo`, GameObject/active/transform misses, untreated sites) 232 |

[measured: 1BR §3; 1CR "K1: totals and sources"; estimates: stage0-results §2, 1C §6]

What the fixes were (all verified exact; useful to anyone caching Unity state):
- `Parameter<T>.Set` only needs the main thread when a transition can fire. Do the managed part on the sim side
  (equal value: nothing; changed value with no listeners: assign), evaluate `ParamTransition` callbacks that are
  provably pure there, and marshal the original `Set` only if one returns true or is not provably pure. See
  state-machines.md for the `onDirty` mechanism. Remaining slow path: 62 per frame, 56 of them one site,
  `TemperatureVulnerable.SlicedSim1000ms` (every plant writes `internalTemp` each 1000 ms slice; its transition
  callbacks call `AttributeInstance.GetTotalValue()`, a list loop the purity check rejected). [report: 1C §1; measured:
  1CR row 6; code: AC/StateMachine.cs Parameter<T>.Context.Set, Transition.Evaluate; AC/TemperatureVulnerable.cs]
- Child positions, rotation, scale: versioned ancestor chains (unity-api-and-threads.md §3.4b). Null `GetComponent`
  results: per-object generations; table growth (§3.3 there).
- Position writes: deferred with root write-through (§3.4b there). Void Unity writes in sim context are deferred by
  default; `SendMessage`/`BroadcastMessage` never are.
- `timeinstate` (`Time.time - stateEnterTime`) computed from a verified per-frame `Time` snapshot.

The 1c classification of the 746 [measured: 1CR, the report's own classification]: structural ~110-150 per frame
(`GoTo` 67, because a transition runs exit/enter actions; cold lookups ~24; object creation and UI reached from the sim
~10-15; real parameter transitions ~6-10); removable in principle ~550-600 (evictions, stale root positions, rotation
write-through, wider purity rules, per-subtree active state). The "structural" verdict on `GoTo` was later shown to be
a coverage artefact (§2).

Other 1b/1c results:
- **Proxy overhead is not the problem:** proxied/serial M1 = 0.965 / 1.029 / 1.017 over three pairs of 20 s windows (mean
  1.004). **Verify:** 1,020,973 proxied reads compared, 0 mismatches; 663,727 written-through positions checked at
  landing, 0. [measured: 1CR; 1BR §4-5]
- **Install:** 3,057 methods + 19 writer hooks in 8.2 s, game paused (an earlier table: 3,044 in 11.4 s, uninstall
  7.1 s). 40 unsupported sites (36 generic-boundary calls such as `Chore<T>` base constructors, 4 Unity calls with spans
  or by-ref arguments). [measured: 1CR "Install"; 1BR §2]
- **Explicit interface implementations hide from static reach.** `KMonoBehaviour`'s explicit
  `IStateMachineTarget.get_gameObject` was never a virtual-call target once a site was megamorphic, so worker code threw
  `UnityException` there. Canonicalise types by assembly and full name: a generator holding two copies of every
  firstpass type never matched cross-assembly interface calls. [measured: 1BR §6; report: 1C §7]
- **Deferral is visible to code you did not transpile** (reach gaps, other mods' patches): a deferred write is not yet in
  Unity. Lockstep comparison would be the test, and it was blocked by the game's own nondeterminism
  (designing-heavy-features.md §10). [report: 1C §9]

## 2. Route 7: transitions in place, and the counting run

**Why transitions had been marshalled.** The generator's rule "marshal when the receiver's implementation is generic"
caught `GoTo` and every `Parameter.Set` whose `onDirty` list holds a trigger. The reason was a coverage limit, not a
measured engine need: enter/exit actions are delegates combined by `GameStateMachine` builders, so the static call graph
never saw them, and the 3,057-method table did not cover their ~5,600-method reach. [report: NWR §3.1]

**What the actions do** (static reach, depth 4, virtual calls to their declared target only, so an under-estimate):
custom `Enter` lambdas (1,266 roots, 5,618 methods reached) hold about **89 % cacheable reads** (`==`, `GetComponent`,
`gameObject`, `transform`), **9 % deferrable void writes** (`SetActive` 150, `set_enabled` 32, `SetParent` 15,
`Destroy` 14) and **~2 % needing an immediate engine result** (28 creations: `AddComponent` 17, `new GameObject` 7,
`Instantiate` 4; plus `Resources.Load`, `Find`, `StartCoroutine`, one camera ray). The core `GoTo`/`PushState`/`Exit`
reads `Time.time`. Sound in transitions goes through Klei's managed `SoundEvent`/KFMOD wrappers to FMOD, not Unity calls
(FMOD wrapper thread safety unchecked). [report: NWR §3.1, `smreach` tool]

**The counting run** (one launch, serial, everything still on the main thread, so safe) [measured: R7C §1; R7R]:
- `GoTo`, the parameter slow path and other generic-boundary calls ran **in place** with the proxies on, inside a
  "transition scope", instead of as one marshalled call.
- An **entry-point census** hooked every non-generic member with an IL body of 36 UnityEngine types (2,649 members +
  18 typed reads, installed in 2.8 s). In Unity 6 almost every instance API is a managed wrapper over a `*_Injected`
  icall, so it can be hooked; the generic entry points end in non-generic internals (`GetComponent<T>` →
  `GetComponentFastPath(Type, IntPtr)`, `Instantiate<T>` → `Internal_CloneSingle`, `AddComponent<T>` →
  `AddComponent(Type)`). Not hookable: 312 icalls without IL bodies (Transform 61, Physics2D 49, GameObject 45, Physics
  37, Application 29, Time 29, Object 28 …); `GetInstanceID`, `op_Equality` and `IsNativeObjectAlive` make no engine call.
- Every census hit was compared with the live value (602k-699k checks per window, **0 mismatches**); verify 1,078,292
  proxied reads, 0 mismatches. Rotation write-through (bit-exact landing check) and per-subtree active-state
  invalidation were added and verified.
- **Decision numbers (window 2): stale-by-frame-code 4.31/frame, needs-immediate 3.83/frame**; after removable causes
  ≈ 2.8 and ≈ 3.7. The needs-immediate floor is `Substance.SpawnResource` → `Instantiate` (3.1/frame, ore spawns from
  `Game.StepTheSim`, used at once); the stale floor is cell lookups (`Grid.PosToCell`), gravity registration and
  `Sublimates.Emit` reading positions written by frame code. Under the run's own rule ("≤ ~10/frame each") it was
  reported as **reopened**.
- **Frame-phase writers:** 479 writes per frame from code outside the sim, 345 of them `SolidConduitFlow.RenderEveryTick`
  moving conveyor items; they cause almost no stale sim reads.
- **Blind spots** the run listed itself: icalls (Time, Random statics) invisible; native writers (Animator, physics,
  UI layout) bypass hooks; callbacks of synchronous calls (OnSpawn from Instantiate, OnEnable from SetActive) not
  classified one by one; `Transform.childCount` 2,216 + `GetChild` 1,407 per frame uncached.

**Correction (stage 2, the next report):** the two decision numbers were not the hand-off count of a real thread. On a
thread, every **cache miss** (841/frame in that dump: evicted 353, stale-by-sim-write 439, cold 33) and every **uncached
read** (3,631/frame) is a main-thread round trip too. The expected load was "several hundred to ~2,000 hand-offs per
frame"; 455 were measured (§3). [report: S2 §0]

## 3. Stage 2/2b: a real sim thread

**What was built** (McThread dev mod, runtime-patched; never shipped) [report: S2 §1]:
- A third mode next to `off` and serial `proxied`: `Game.SimEveryTick` runs in vanilla order on one dedicated
  `System.Threading.Thread` (16 MB stack, invariant culture). **Release** after
  `PostLateUpdate.ScriptRunDelayedDynamicFrameRate` (all frame-N game code done, same `Time` values as the serial chunk);
  **poll points** between later engine subsystems service hand-offs (at most 0.5 ms per poll); **park** first thing in
  the next `EarlyUpdate`, before `Start()`/`OnSpawn`, input, `FixedUpdate` and `Update`. At the park: drain deferred
  writes in order, replay queued writer hooks, re-log sim-thread errors as warnings, run a verify sweep.
- An **entry router**: a head on every hookable member of the 36 census types, active only on the armed sim thread
  (elsewhere one static load and a branch): 15 cacheable reads and 3 `GetComponent` fast paths go to the caches,
  `childCount`/`GetChild` to a child-list cache, ~480 void writes are deferred, ~2,050 other members become synchronous
  hand-offs; 48 by-ref members are not routed.
- An **icall fix**: `Time`, `Random` and `Application.isPlaying` getters are externs with no IL body, so no head can sit
  on them, and the dev player throws when another thread calls them. Their **callers** were rewritten instead (1,756
  methods, including `PushState`/`timeinstate` of 653 closed state-machine types found offline, and the performance mod's own code).
- **Window guards:** park-first prefixes on `OnApplicationFocus/Pause/Quit`, `OnGUI`, every game coroutine that
  constructs `WaitForEndOfFrame`, `App.LoadScene`, `App.Quit`; `KAnimBatchManager.Register` and `KAnimBatch` membership
  changes handed off (post-processing iterates them).
- **Fail closed:** any exception or error log on the sim thread, a deferred-replay error, a verify difference, an
  invariant failure or a 2 s watchdog switches to serial for the rest of the launch; at 8 s the thread is abandoned so
  the game cannot freeze. Never `Debug.LogError`.

The frame skeleton (owner's code from the prototype, trimmed). Release and park are `PlayerLoopSystem`s inserted into
the current player loop; `Game.Update`'s `SimEveryTick` call is deferred to the release point:

```csharp
static readonly SemaphoreSlim go = new SemaphoreSlim(0);
static volatile bool done; static float jobDt; static Exception simError;

static void EnsureThread() {   // 16 MB stack; Mono attaches a System.Threading.Thread to the runtime and to Boehm
    th = new Thread(ThreadMain, 16 << 20) { IsBackground = true, Name = "SimChunk" };
    Util.ApplyInvariantCultureToThread(th); th.Start();
}
static void ThreadMain() {
    while (true) {
        try { go.Wait(); RunSimChunk(jobDt); }             // Game.SimEveryTick(dt) with the proxies on
        catch (Exception e) { simError = e; }              // nothing may escape a Mono thread: it ends the process
        done = true; WakeMain();
    }
}
// PostLateUpdate, after ScriptRunDelayedDynamicFrameRate: frame-N game code is done.
static void Release(float dt) { SnapshotTimeAndEpochs(); done = false; jobDt = dt; WindowOpen = true; go.Release(); }
// After each later engine subsystem: serve posted hand-offs, spin at most ~40 µs for a chained request, cap 0.5 ms.
static void Poll() { /* while (TryServeOne() || (spinning && !done && under cap)) ; */ }
// First system of EarlyUpdate (also called by every park-first guard prefix):
static void Park() {
    while (!done) { if (WaitMain(50)) { ServeOnePosted(); continue; }
                    if (elapsed > 2000) FallBack("watchdog"); if (elapsed > 8000) { Abandon(); return; } }
    WindowOpen = false;
    DrainDeferredWritesInOrder(); ReplayWriterHooksQueuedInWindow();
    RelogSimThreadErrorsAsWarnings(); if (simError != null) FallBack(...); VerifySweep();
}
```

**First session:** 0 threaded frames. Fall-back at the first park: `UnityException: GetProcessorCount can only be called
from the main thread`, via `GlobalJobManager.Run` → the private `JobManager` → `CPUBudget.coreCount` →
`SystemInfo.processorCount`. The performance mod's own parallel feature hit the same exception and switched itself off. The static
reach had missed it because firstpass methods reached through Assembly-CSharp were Cecil resolver copies whose own
calls were never followed. [measured: S2R §1-2]

**Stage 2b (fixed offline, one launch, 245 s)** [measured: S2R]:
- Threaded mode ran **289 frames** in two attempts, each ended by a fall-back at a new named gap:
  1. `Time.get_time` in `StateMachine.GenericInstance.PushState` of `WorkChore<ComplexFabricatorWorkable>.States`: a
     generic state machine closed only at run time, so the offline scan of 653 closed types did not contain it.
  2. With transitions marshalled again (runtime switch): `UnityEngine.Object.ToString()` called from `String.Format` in
     `ClusterGrid.OnClusterLocationChanged` (from `ClusterTraveler.Sim200ms`). A virtual call made by BCL code is
     invisible to a static sweep.
- **Paired number (one pair, adjacent):** threaded 38.35 fps (p99 36.1 ms) vs serial proxied 50.32 fps (p99 32.7 ms):
  **−23.8 %**. No second pair; the two `off` baselines of the launch were 23.9 and 44.3 fps (85 % drift).
- **Hand-offs: 455 per frame**, 87 % served at the park: cache-miss fills 332 (73 %), marshalled `GoTo` 58 (13 %, from
  the runtime switch), child-list misses 50 (11 %), `GetComponentInChildren` 4.5, `SpawnResource` 3.8 at **161 µs each**.
  Latency post-to-service: mean 6.8 µs, p90 ≤ 20 µs; 307 waited 0.5-2 ms because the sim posted inside a long engine
  subsystem.
- **Overlap achieved: 0.88 ms per frame** before the sim blocked at its first hand-off. The main thread then waited
  11.65 ms per frame at the park.
- **The thread was slower than the serial chunk:** 14.57 ms busy per frame, of which 5.21 ms blocked in hand-offs, so
  9.36 ms of sim work vs 7.14 ms serial (**+31 %**, not explained: candidates are router heads on a cold cache,
  cross-core traffic, 15 more private-pool workers, a different game moment).
- **Safety held:** serial verify 735,500 reads and threaded sweep 47,115 entries, 0 differences; race reads 0;
  invariant failures 0; deferred drain 1,038,720 items, 0 errors; no watchdog, abandon or crash. A forced `GC.Collect()`
  inside the window completed (1,659.5 ms on a 5.9 GB heap) with the sim thread running.
- **JIT state:** the launch ran with `-O=-gshared,-inline,-float32` (needed so inlined Unity wrappers do not bypass the
  router and the icall fix sees one body per instantiation); the performance mod's JitFlags call had to be overridden because the last
  `mono_jit_parse_options` caller sets the whole mask (mono-runtime-and-jit.md §2.3).
- Rule outcome: **FIX** (named `UnityException` gaps, loss from a few removable sources). The report itself notes that
  a further FIX round on this window "can at best confirm a single-digit gain"; the work was parked after it.

## 4. Why it is parked: the frame model with measured inputs

Serial frame next to the threaded one (S2R §4): 19.87 ms = 0.20 (EarlyUpdate..PreUpdate) + 2.92 (Update) + 14.47
(LateUpdate .. release, including the 7.14 ms chunk) + 2.28 (engine work after release).

| Design | What the sim can hide behind | Ceiling | Source |
|---|---|---|---|
| Release-to-park (built) | ~2.4 ms of engine work | ≈ +1 % at the measured thread speed; ≈ +14 % at serial speed; both with zero hand-offs | S2R §5.1 |
| Overlap with Update/LateUpdate game code (not built) | 12.7 ms of other main-thread work | frame ≈ max(12.73 + ~0.5 sync, 9.36) ≈ 13.2 ms, ≈ **+50 %** with zero hand-offs and a snapshot | S2R §5.3 |

Earlier projections and how they fared:
- Stage-1 design modelled McBench 43.9 → 56 fps; the routes study derated that to +15-35 %. Stage 2 recomputed the
  ceiling for the window actually available as +8 % (S2 §4), and the measurement says +1 % / +14 %. The earlier
  numbers assumed the overlap window held far more of the frame. [estimate: NWR §3.6; S2 §4; measured: S2R]
- Route 7's "≈ 5-30 hand-offs per frame with total rewriting" counted only needs-immediate and frame-stale calls (§2).

## 5. What a real win would require

From S2R §5.3 and S2 §2.3, read in `Game.cs` Update/LateUpdate [report; code: AC/Game.cs Update, LateUpdate]:
1. **Hand-offs near zero first.** Bigger or associative tables pre-sized at install (evictions are the largest class),
   per-transform child-list invalidation instead of a global epoch, deferring `set_enabled`, caching
   `Application.isEditor`, run-time-closed `PushState` types collected from live state machines, `ToString` handled, and
   an exactly-proven pool for ore chunks (`SpawnResource`, 161 µs per call). Stale-after-own-write for child transforms
   needs world-from-local arithmetic that is not bit-exact. Otherwise a wider window only gives the sim more time to stall.
2. **Explain and remove the +31 % thread slowdown.**
3. **Move or double-buffer the frame code that writes sim-owned state:** utility network rebuilds
   (`gas/liquid/solidConduitSystem.Update`, also in LateUpdate), ~~`Pathfinding.RenderEveryTick` (applies dirty nav
   cells)~~ **corrected 2026-11-18:** `Pathfinding.RenderEveryTick` only calls `NavGrid.DebugUpdate` (debug drawing);
   dirty nav cells are applied inside the sim chunk (`UnsafeSim200ms` → `Pathfinding.UpdateNavGrids`), while
   `BrainScheduler` does add dirty cells (`AddDirtyCell`) from frame code [code: Pathfinding.cs RenderEveryTick, checked
   in the 763796 decompile; report: overlap-rework-study.md §6], `CellChangeMonitor.RenderEveryTick` (cell-change callbacks into sim components),
   `StateMachineUpdater.Render`/`RenderEveryTick` including `BrainScheduler` (chore selection reads and writes chores,
   navigators and state machines).
4. **Give the readers a frame-N snapshot:** Grid arrays and SimDLL buffers (`PropertyTextures`, ground and tile
   renderers), conduit and conveyor contents, anim controller fields (`KBatchedAnimUpdater`), transforms of moving
   entities, state-machine and chore state for the UI, `AsyncPathProber` inputs.
5. **Keep the safety base:** park-first guards, the router, the icall fix, verify sweeps, an ownership detector, and a
   lockstep proof, which in turn needs vanilla's own nondeterminism found (designing-heavy-features.md §10).
6. **Hardware:** a free core next to the main, render, SimDLL, Unity job and prober threads. On 4-core/8-thread CPUs
   (Steam Deck) expect little; auto-disable below ~6 physical cores [estimate: NWR §6.2].

Unproven cross-thread accesses even in the built design (S2 §3): camera callbacks reading controller fields the sim
writes; visualisers enumerating `Components` lists the sim's enter actions may modify; TMP text set by uncovered sim code
during canvas rebuild; externs other than `Time`/`Random`/`isPlaying`; the performance mod cache hits from methods outside the table.
The **release player would turn every missed site into a silent race** instead of a `UnityException`.

## 5b. The overlap study: how much frame code could a sim thread run beside (2026-11-18, offline)

A static reachability study of the whole frame asked whether the "+50 %" of §4 is real. Method (own Mono.Cecil
tool, reproducible): (1) per method, the game fields it reads (`ldfld`/`ldsfld`/`ldflda`) and writes (`stfld`/`stsfld`,
`stelem`/`stind` after a field load, mutating calls on a container loaded from a field), Unity "pseudo-fields"
(transform pose, hierarchy, active, enabled, lifetime) from Unity API calls, and `Trigger(hash)` fires; (2) a call
graph of direct calls, `ldftn`, virtual/interface targets up to 8 per site, delegate-field edges (every method ever
stored into a field the caller loads) and event edges (`Trigger(h)` → every handler subscribed with the same constant);
(3) the sim side = reach of the sim buckets, state-machine enter/exit actions, every `ISim*` implementation, the sim
managers and `Game.SimEveryTick`; (4) per frame system (everything else the main thread runs per frame): class C if it
writes a field the sim reads or writes, B if it only reads a field the sim writes, A otherwise. That was combined with
the measured phase and per-system shares. Labels as in the report: [S] static analysis, [D] arithmetic on measured
numbers, [G] estimate. [report: overlap-rework-study.md §0-§6]

**Verdict: not realistic as a +50 % project; the rework was not started.**
- Of the 11.2 ms of per-frame game code, the sim can run beside only **about 5.5 ms** (likely; range 4.3-7.0) without
  changing gameplay timing, or about 8 ms if animation timing may shift by one frame [D]. The rest, about **5.7 ms**
  (range 4.5-7.0), is frame code that writes state the sim reads or writes, and must stay serial with it.

  | Class (per-row uncertainty ±30 %) | ms per frame | What it is |
  |---|---|---|
  | A: overlaps as is | 0.4 (0.2-0.8), plus 2.3-3.0 of engine work after release | UI-only scripts; the engine window stage 2 already used |
  | B: needs a snapshot or must run before release | 5.05 (3.5-6.0) | 2.6 ms render preparation reading post-sim state (batch writes, ground, PropertyTextures, conduit and status meshes); 2.45 ms animation advance and events |
  | C: writes sim state | 5.74 (4.5-7.0) | brains, cell-change monitor, render-rate buckets, networks and logic, `GameScheduler`, trackers, `SuitMarker.Update`, spawns, collider and partitioner updates, anim completion tails |

- **Gameplay runs inside the frame code** [S]: brain scheduling, cell-change events, network rebuilds, the logic clock,
  `GameScheduler` callbacks and spawns are all class C.
- **Animation completion drives gameplay** [S, code]: `KBatchedAnimController.TriggerStop` fires `AnimQueueComplete`
  (hash -1061186183), which state machines use for event transitions (`OnAnimQueueComplete`). Sim-side code reads 72
  and writes 61 animation-controller fields. Moving animation off the serial path either queues completions (gameplay
  one frame later) or keeps it serial.
- **The sim writes deep into presentation state** [S]: `KAnimBatch` membership and dirty sets, `AnimEventManager`
  entries, `StatusItemRenderer` entries, `KBatchedAnimUpdater` registrations. A snapshot therefore means deferring the
  sim's presentation writes and shadowing the reads that follow them.
- **About 140 hand-offs per frame have no known exact fix** [D]: child world positions and rotations read after the
  sim's own write (world-from-local is not bit-exact). Inside game code they can only be answered at coarse poll points,
  so each stalls longer than in stage 2's engine-only window.

**Designs and estimates** (frame model `fps = min(1000/(F+c+h), (1000 − speed·M1·(1+s)) / (F − W + c + h))`, F 14.1 ms,
M1 145 ms/gs; W overlapped ms, c sync ms, h hand-off service ms, s thread slowdown):

| Design | W likely | Zero-friction ceiling | Likely, then halved | Exact? |
|---|---|---|---|---|
| (i) reorder only: all B and C before release | 3.0 | +27 % | ≈ 0 % | yes (stage 1c's verified order) |
| (ii-lite) serial C phase, render prep overlapped on snapshots | 5.45 | +63 % | +19 % → **+10 % (44 fps), range 29-54 fps** | gameplay order yes; every missed presentation write is a silent race on the release player |
| (ii) full snapshot incl. animation | 7.9 | +77 % | +48 % → ≈ +24 % | **no**: anim-gated chores shift by ~1 frame |
| (iii) sim stays on main; presentation work fork-joined in phase | none (0.8 ms removed) | +6 % | +3-6 % | yes, if per-controller updates are independent and events replay in order |

- **Sensitivities:** each 0.1 of s costs 4-5 fps in ii-lite; each 1 ms of c about 10 %. Stage 2's measured s (0.31)
  alone turns the likely case into +6 % before derating, and its 455 hand-offs put the design below serial.
- **The JIT-flag trap:** the sim-thread prototype needed `-gshared,-inline,-float32` (its router and icall fix need
  non-inlined, non-shared bodies), which forfeits the ~+14 % of the JIT settings (mono-runtime-and-jit.md). Including
  that, ii-lite's likely 44 fps falls to about 39: **no gain over today**, unless the router is made to work with
  inlining and generic sharing.
- **Gate before building ii-lite (all three):** W ≥ 6 ms measured per system, a pinned threaded chunk within +10 % of
  serial cycles, and a way to keep the JIT gains. Otherwise take (iii) and exact per-system fixes on the class-C list
  (cell-change monitor, brains, collider buckets), which shorten F directly. The in-game tests (T1-T4) were built but,
  as far as the reports show, never run; the project moved to the released build and to compromise and pruning work
  instead.
- **Hypotheses for the +31 % thread slowdown** (all untested): drift between unpaired windows (strongest; the base
  windows of that launch were 85 % apart), per-hand-off overhead outside the blocked timer (≈ 4.9 µs per hand-off),
  descheduling, the SMT sibling of the main thread, 16 competing private pool threads, router heads (small).
- **Corrections from the study:** the "+50 % ceiling" of §4 mixed two frames (it held the sim at 9.36 ms while the frame
  shrank); in the frame model the ceilings are +27 / +63 / +77 % for (i) / ii-lite / (ii), and friction decides the
  outcome. `Pathfinding.RenderEveryTick` is debug drawing only (§5 item 3 corrected).

## 6. Reusable techniques and numbers

- Census of a third-party API by hooking its entry points: one counter per member, classify by name, verify cache hits
  against the live call, never serve the game from the census. Cost: the census cost ~40 % of fps (26.8 vs 43.8), so
  per-frame counts rise; report per game second as well. [measured: R7R §7; R7C §2 item 11]
- Sampled stacks for attribution: `Harmony.GetMethodFromStackframe` maps patched game methods back to their names.
  [report: R7C §1.2]
- Hand-off latency on Mono (single-slot channel, serviced at poll points and the park): mean 6.8 µs, p50 ≤ 5 µs; the main thread's service cost 1.04 ms per
  frame for 455 hand-offs. [measured: S2R §4]
- Static sweeps miss generic types closed at run time, virtual calls made from BCL code, megamorphic calls over 8
  targets, and Cecil resolver copies of cross-assembly methods (PITFALLS #130). A runtime fall-back is mandatory.
- Measure the thing you want, not a proxy count: per-frame classes that exclude misses or uncached reads are not a floor
  (PITFALLS #131).

## Not investigated

- A second threaded pair; the threaded-vs-serial result on a stable game moment.
- The +31 % thread slowdown's cause; Mono park/release latencies beyond the hand-off histogram.
- Concurrent SimDLL calls; the frame-phase ownership detector with threaded frames (it got none).
- Any snapshot design for overlapping Update/LateUpdate.

## Sources

- Reports (U60): threaded-sim-stage1b, threaded-sim-stage1b-results, threaded-sim-stage1c, threaded-sim-stage1c-results,
  threaded-sim-stage1-design, threaded-sim-stage0-results, non-workshop-routes §3, threaded-sim-route7-counting,
  threaded-sim-route7-results, threaded-sim-stage2, threaded-sim-stage2-results, overlap-rework-study (§5b; its
  Cecil tool and in-game probe were not kept; the method is in §5b).
- Decompile (`<refs>\game-src-u60-763796\`, AC = Assembly-CSharp, FP =
  Assembly-CSharp-firstpass): `AC/StateMachine.cs` (`Parameter<T>.Context.Set`, `Transition.Evaluate/Trigger`,
  `PushState`), `AC/TemperatureVulnerable.cs`, `AC/Game.cs` (Update, LateUpdate, StepTheSim), `FP/CPUBudget.cs`,
  `FP/JobManager.cs`.
- Code: the McThread dev prototype (never shipped; not kept). Its frame skeleton is excerpted in §3.
