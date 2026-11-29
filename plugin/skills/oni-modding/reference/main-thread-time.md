# Where the main thread's time goes

Build: U60-763612 (public_testing), development player, Mono. Written 2026-11-18 from sessionD-sampler-jitflags.md,
threaded-sim-stage2-results.md, sessionA-release-player.md and runtime-replacement-feasibility.md, with the frame model
and older budgets from performance-and-threading.md. 2026-11-19: §6, measuring from inside the game (the test mod
PerfMonitor findings and batches 11b-12). 2026-11-26: §8, a full frame partition on the release player from
player-loop marks (764025, sessions W-X); how to rebuild the sampler and its resolver mod, whose source is not kept
(§1); pointers into the retired project removed.
Confidence: high for the module shares (90,000 samples, ±0.3 % across windows) and the phase timings of the measured
launch; medium for how they generalise (one machine, Ryzen 7800X3D; one colony, McBenchU60 with the performance mod, zoomed out at
speed 3).
Read this when: you are deciding what kind of optimisation can pay in this game (a hot spot, a global runtime lever, the
engine, threading), you want to profile the game from outside without patching it, or you measure from inside it
(ProfilerRecorder, frame boundary, timing patches, §6).
Related: performance-and-threading.md (frame model, budgets, ranked sections, GC), mono-runtime-and-jit.md (JIT
settings, CoreCLR), frame-loop-and-scheduler.md (phases and the render window), whole-sim-threading.md (what overlapping
the sim would need), unity-api-and-threads.md (Unity call costs and caches).

Report names in evidence tags refer to the retired project's reports, which are not kept; the numbers are given here.
SD = sessionD-sampler-jitflags.md, S2R = threaded-sim-stage2-results.md, SW = sessionW-perfmon-v2.md,
SX = sessionX-rejudge.md.

## Summary

- **About three quarters of the main thread is managed code.** An external sampler (1 kHz, no injection) found JIT code
  67.4 % + the Mono runtime 6.6 % = **74.0 %** of non-wait samples (windows 73.7 / 74.1 / 74.2 %), `UnityPlayer.dll`
  23.4 %, OS 2.1 %, SimDLL 0.4 %; the main thread waits only 2.7 % of the time. [measured: SD L1]
- **The managed profile is flat:** the top method is 3.8 %, the top 50 add up to ~29 %, and each window has ~6,400
  distinct code addresses. No single method is worth a project; global levers that speed up all managed code (JIT
  settings, runtime) act on the 74 %. [measured: SD]
- **The biggest single item is Unity's `==` null check:** `UnityEngine.Object.IsNativeObjectAlive` 3.75 % +
  `CompareBaseObjects` 0.63 % = 4.4 %, because Unity's own CoreModule is debug-compiled and just too big to inline
  (mono-runtime-and-jit.md §5). Write barriers of the incremental GC are 2.2 %. [measured: SD]
- **After the JIT settings** (inline limit 100 + `-O` S5) the managed share fell to 71.4 % and the frame from 29.1 to
  25.4 ms: managed code ran ~1.2× faster. [measured: SD L2]
- **Frame model:** `fps ≈ (1000 − speed·M1)/F` still fits (performance-and-threading.md). On the measured colony a frame
  is roughly: main-thread game code before the sim 3-3.5 ms (Update), sim chunk 7-14 ms (depending on mod set and
  window), LateUpdate game code ~7.5 ms, then ~2.3-3 ms of engine work after LateUpdate. [measured: S2R §4-5]
- **Engine work is small but untouchable from managed code:** about 3.1 ms per frame (canvas batching ~1.1, 15 cameras
  ~1.2, GC slices 0-0.8); render thread 2.2 ms; GPU 9.2-9.9 ms per frame. [measured: m0-engine-time.md via
  non-workshop-routes.md §1.4; SA]

## 1. The external sampler (method, reusable)

Built by the retired project (MtSampler, a .NET 8 x64 console exe of about 300 lines with `AllowUnsafeBlocks`; its
source is not kept); worth rebuilding for any Unity Mono game from the description below. Command line: `--pid N`
[`--tid N` | `--thread cpu|window`] `--hz 1000 --seconds 30 --out file --label L --stack 0|1`
`--resolve 127.0.0.1:8766 --tidfrom 127.0.0.1:8766 --symdir dir`; one report per window (module table, wait share,
top-60 methods), merged by a small script into per-window shares and a summed top-N table. [measured: SD
Part 1]

- **Access:** `OpenProcess(PROCESS_QUERY_INFORMATION | PROCESS_VM_READ)` and, on the main thread,
  `THREAD_SUSPEND_RESUME | THREAD_GET_CONTEXT | THREAD_QUERY_INFORMATION`. Nothing is injected and no game file changes.
- **Finding the main thread:** the id a dev mod logs with `GetCurrentThreadId()` in `OnLoad` (which runs on Unity's main
  thread), the thread owning the main window, or the thread with the most CPU time; all three agreed.
- **Loop:** a high-resolution waitable timer plus a short spin gives 1,000.0 Hz. The sampler thread runs at
  `TIME_CRITICAL` so it is not preempted while the game thread is suspended. Per sample: `SuspendThread`,
  `GetThreadContext(CONTEXT_CONTROL)` for RIP/RSP, copy 1 KB of stack and keep the first 4 values that point into a
  module (heuristic return addresses, used only to name the caller of a wait), `ResumeThread`.
- **Attribution after each window:** RIP against the module list; **no module = JIT code** (trampolines and
  Harmony/MonoMod dynamic methods count there too); dbghelp export symbols plus `SimDLL.pdb` name OS functions; a RIP in
  `Nt*WaitFor*`, `NtDelayExecution`, `NtRemoveIoCompletion`, `NtUserMsgWaitForMultipleObjectsEx`, `NtGdiDdDDIWaitFor*`
  counts as a wait.
- **Managed method names:** the sampler sends unique JIT addresses to a small dev mod over loopback; the mod answers with
  `mono_jit_info_table_find` → `mono_jit_info_get_method` → `mono_method_full_name` (game domain first, then the root
  domain). 97.8 % of JIT samples resolved; the rest are trampolines and stubs. Mono's perf-map option is Linux-only.
  The resolver mod (not kept): in `OnLoad` it stores `mono_domain_get()` (the game domain) and starts a `TcpListener` on
  127.0.0.1:8766 on a background thread; protocol, one request per connection: `tid` → the main thread id
  (`GetCurrentThreadId()` recorded in `OnLoad`); `resolve`, hex addresses one per line, `end` → per address
  `addr TAB code_start TAB code_size TAB full name` or `addr TAB -`. P/Invokes into `mono-2.0-bdwgc.dll`, all cdecl:
  `mono_domain_get`, `mono_get_root_domain`, `mono_jit_info_table_find(domain, addr)`, `mono_jit_info_get_method`,
  `mono_jit_info_get_code_start`, `mono_jit_info_get_code_size`, `mono_method_full_name(method, 1)` and `mono_free` on
  its result. Dev use only: an open port in a player's game is not acceptable.
- **Cost:** suspend-to-resume 21 µs mean (p99 44 µs) in game, so the thread is stopped ~2.1 % of the time; one hold over
  1 ms (10.7 ms) in 4 windows. In-game fps cost about 3-11 %, mostly in F (which, if anything, inflates engine time, so
  the managed share is not overstated). Offline: a pure JIT kernel read 100.0 % JIT; an allocation kernel 75.9 %
  `mono-2.0-bdwgc.dll`.
- **Limits:** `UnityPlayer.dll` and the Mono runtime export almost no symbols, so UnityPlayer's 23 % cannot be split into
  icalls made from scripts vs the player loop; the sampler cannot separate M1 from F time; each window keeps only its
  top 60 methods.

## 2. Module shares (McBenchU60 with the performance mod, speed 3, ortho 20, 3 × 30 s, 90,000 samples)

| Category | % of all samples | % excluding waits |
|---|---|---|
| **JIT code** (no module) | 65.5 | **67.4** |
| **`mono-2.0-bdwgc.dll`** (runtime, GC, allocation) | 6.4 | **6.6** |
| `UnityPlayer.dll` | 22.7 | 23.4 |
| `SimDLL.dll` | 0.3 | 0.4 |
| graphics (d3d11 / dxgi / driver) | 0.0 | 0.0 |
| OS, not waiting | 2.1 | 2.1 |
| other (`fmodstudioL`, `bcryptPrimitives`) | 0.1 | 0.1 |
| waits (`NtWaitForSingleObject`) | 2.7 | - |

[measured: SD L1]

- **Waits are rare:** the stack scan names `mono-2.0-bdwgc.dll` as the first non-OS caller of about two thirds of them
  (probably the P/Invoked SimDLL rendezvous) and UnityPlayer of one third (job/render sync). Together with SimDLL's own
  0.4 % that is about 0.9 ms per frame, ~10 ms/gs: the low end of earlier estimates. The `JobManager` fork-join "waits"
  are mostly spent doing work on the main thread (it is worker index 0), not blocked. [measured/derived: SD]
- **Inside the JIT share:** ~4 % is Mono's own JIT'd wrappers (write barriers `wbarrier_generic_nostore` 1.29 % +
  `wbarrier_conc` 0.32 %, `stelemref` 0.62 %, icall wrappers) and 1.5 % trampolines or stubs. [measured: SD]

## 3. The managed profile

Top methods, self samples, % of non-wait main-thread samples (L1, three windows merged; the full list was not kept).
"the performance mod" entries are the project's mod; "patched" means a Harmony replacement body. [measured: SD]

| # | Method | % | # | Method | % |
|---|---|---|---|---|---|
| 1 | `UnityEngine.Object:IsNativeObjectAlive` | 3.75 | 14 | `List<int>:get_Item` | 0.54 |
| 2 | `List<T_REF>:get_Item` | 1.53 | 15 | `Klei.AI.AttributeInstance:GetTotalValue` | 0.52 |
| 3 | (trampoline / stub) | 1.48 | 17 | `KPrefabID:HasTag` | 0.49 |
| 4 | `HashSet<Tag>:Contains` | 1.31 | 18 | `Dictionary<int,SBOVector4<EventSystem.Entry>>:FindEntry` | 0.48 |
| 5 | write barrier `wbarrier_generic_nostore` | 1.29 | 19 | `Parameter<bool>:Set` (ReachabilityMonitor) | 0.47 |
| 6 | The performance mod `UcProxy:CTransform` | 1.08 | 20 | `KBatchedAnimController.UpdateAnim` (patched) | 0.47 |
| 7 | `StateMachineController:GetSMI(Type)` | 0.74 | 21 | `Workable:GetOffsets` | 0.46 |
| 8 | `List<T_REF>.Enumerator:MoveNext` | 0.72 | 24 | `ScenePartitioner:TriggerEventInternal` | 0.43 |
| 9 | The performance mod `UcProxy:Pos` | 0.70 | 30 | `UpdateBucketWithUpdater<T_REF>:Update` | 0.36 |
| 10 | `Dictionary<Operational.Flag,bool>:FindEntry` | 0.68 | 35 | `TMPro.TMP_UpdateManager:DoRebuilds` | 0.34 |
| 11 | `UnityEngine.Object:CompareBaseObjects` | 0.63 | 46 | `TransitionDriver:UpdateTransition` | 0.27 |
| 12 | `stelemref` wrapper | 0.62 | 50 | `UnityEngine.Graphics:Internal_DrawMesh` | 0.24 |
| 13 | `KAnimBatchManager.Render` (patched) | 0.62 | | | |

What the shape says [inferred from the table]:
- Container plumbing (`List` indexers and enumerators, `Dictionary.FindEntry`, `HashSet<Tag>.Contains`) and Unity's
  `==` dominate the top. These are exactly the shapes the inline limit and `aggressive-inlining` help, which is why the
  JIT settings paid ~1.2× on managed code.
- Sim logic (`GetTotalValue`, `Parameter.Set`, `GetOffsets`, the partitioner) is spread thin. A mod that "fixes" one of
  these saves at most a few tenths of a percent of the frame unless it removes whole calls.
- `IsNativeObjectAlive` + `CompareBaseObjects` (4.4 %) are what every `obj == null` / `if (obj)` on a Unity object costs
  on this build. With `MONO_INLINELIMIT=100` both inline; in your own hot code, compare against cached non-Unity state
  or test `ReferenceEquals` where liveness is already known.

## 4. Frame phases (one launch, the performance mod defaults with a threading prototype installed, zoomed out)

Measured with a main-thread phase timer at park (start of `EarlyUpdate`), `Update` start, `PreLateUpdate` start and the
end of the frame's game code (after `PostLateUpdate.ScriptRunDelayedDynamicFrameRate`). Serial window (sim on the main
thread, proxies installed), 50.3 fps. [measured: S2R §4-5, U60-763612]

| Phase | ms/frame |
|---|---|
| `EarlyUpdate` rest + `FixedUpdate` + `PreUpdate` | 0.20 |
| `Update` (game scripts before and around the sim; `Game.Update`'s pre-sim managers) | 2.92 |
| `LateUpdate` .. end of game code (includes the 7.14 ms sim chunk) | 14.47 |
| after game code: canvases, 15 cameras, present, next `TimeUpdate` and `Initialization` | 2.28 |
| **frame** | **19.87** |

- Main-thread game code outside the sim chunk was **12.7 ms of 19.9**; engine work after LateUpdate ~2.3-2.4 ms.
- LateUpdate game code is the large non-sim block (~7.5 ms: render buckets including `BrainScheduler`,
  `KBatchedAnimUpdater`, `PropertyTextures`, `World.LateUpdate`). See frame-loop-and-scheduler.md for what runs where.
- These absolute values come from a launch whose load drifted by 85 % between its first and last baseline window, and
  which ran with Mono's inlining and generic sharing turned off (`-O=-gshared,-inline`, needed by the prototype); use
  the proportions, not the fps. [measured: S2R §2 "JIT state", §4 "Comparisons and spread"]

## 5. What this means for a mod

- **Hot-spot hunting is mostly over** on this colony: the remaining managed time is a flat spread over thousands of
  methods. Per-feature wins come from removing whole calls (caching Unity reads, skipping provably unchanged work), not
  from micro-optimising one method. See performance-and-threading.md "What paid".
- **Global levers act on the 74 %.** JIT settings delivered ~1.2× on managed code (+14 % fps); a different runtime
  (CoreCLR, 3.0× on real IL with release IL) is the larger but research-grade lever (mono-runtime-and-jit.md §8).
- **The 23 % in UnityPlayer** (engine API calls from scripts plus the player loop, canvases and cameras) is out of reach of
  any runtime change; only fewer engine calls (caches) or less presentation work reduce it.
- **Threading the sim** can only hide the sim chunk behind other main-thread work; the window after LateUpdate is
  ~2.3-3 ms, too small to pay (whole-sim-threading.md).
- When you quote a share, say whether it is of all samples or of non-wait samples, and for which mod set: with fewer
  mods (or the probe's stand-downs) the shares shift.

## 6. Measuring from inside the game (ProfilerRecorder, timing patches)

From the test mod's PerfMonitor (an in-game monitor; code read in the decompile and the shipped CoreModule, run in game in
batches 11b-12 on U60-763612's development player; offline timings on .NET Framework 4.8 with the game's 0Harmony.dll).
The monitor and the frame-rate counter were removed from the test mod on 2026-11-19 and live on in the performance mod (§7); what
follows is about the game and stays true.
- **Frame boundary:** in Unity 6 `UnityEngine.PlayerLoop.TimeUpdate.ProfilerStartFrame` is `[Obsolete(error: true)]`
  ("moved to the Initialization category"); the live type is `Initialization.ProfilerStartFrame`, and `TimeUpdate` keeps
  `WaitForLastPresentationAndUpdateTime` (incremental GC slice and frame pacing). A `PlayerLoopSystem` inserted right
  after `Initialization.ProfilerStartFrame` (`UnityEngine.LowLevel.PlayerLoop.GetCurrentPlayerLoop` /
  `SetPlayerLoop`; the game never calls `SetPlayerLoop`) sees frames that line up with what ProfilerRecorders report.
  [code: shipped UnityEngine.CoreModule.dll]
- **`Unity.Profiling.ProfilerRecorder`** (CoreModule): constructors `(string statName, int capacity, options)` and
  `(ProfilerCategory, string, ...)`, `StartNew(...)`; `Valid`, `UnitType`, `LastValue`, `CurrentValue`, `Count`,
  `CopyTo(..., bool reset)`, `Dispose`; options `SumAllSamplesInFrame` 0x10 and `WrapAroundWhenCapacityReached` 8
  (Default 0x18), `CollectOnlyOnCurrentThread` 4, `GpuRecorder` 0x40. Reading with `CopyTo(reset: true)` once per frame
  returns only frames collected since the last read (a marker that did not run reads 0); reading mid-frame drops the
  frame in progress, so read right after `Initialization.ProfilerStartFrame`. The game itself uses ProfilerRecorder only
  in `PerformanceCaptureMonitor` (memory, draw and SetPass calls) and `KProfiler` (GC allocation count).
- **Markers on the development player** (all `Valid`, all report): `ScriptRunBehaviourUpdate`,
  `ScriptRunBehaviourLateUpdate`, `PlayerUpdateCanvases`, `FinishFrameRendering`,
  `TimeUpdate.WaitForLastPresentationAndUpdateTime`, `GarbageCollector.CollectIncremental`,
  `Gfx.WaitForPresentOnGfxThread`, `WaitForTargetFPS`, "CPU Render Thread Frame Time", "GPU Frame Time", "GC Allocated In
  Frame" (55-71 KB per frame; it is the release player where this one is not valid, PITFALLS #28). **Except
  "PlayerLoop", which reads 0 every frame** read this way (its sample straddles the profiler frame start): use the span
  between two frame boundaries as the frame total (PITFALLS #231). [seen: batch 11b]
- **vSync:** the owner's settings have `QualitySettings.vSyncCount = 1` on a 59.95 Hz display. Batch 11b read the
  ~27 fps frame times as snapping to 33/50 ms; the dedicated measurement found **no quantisation** below 60 fps (14-18 %
  of frames within ±1.5 ms of a vblank multiple vs 18 % for a uniform spread, no comb: Unity waits for the previous
  present at the start of a frame, so vsync shifts frame starts, not lengths), but intervals widen (p99 37 → 48 ms on
  McBench at speed 3) [measured: vsync-measurement.md §1-2, U60-763325]. For comparisons of a few percent set `vSyncCount = 0` in memory (it is not saved). ModTest.sav at
  speed 3, vSync off, camera fixed: ~19.2 ms per frame (52 fps), sim at 3.0x. Main-thread split (vSync on, 25.4 ms):
  scripts in timed systems ~18 ms, other scripts 2.7, rendering 2.2, interface 1.8, waiting 1.4, other engine 0.5; GPU
  11 ms, render thread 1.3 ms. [seen: batch 11b]
- **Timing patch shape:** prefix `static void Enter(out int __state)` plus finalizer `static void Exit(int __state)` in
  one class share `__state`; a void finalizer without `__exception` rethrows the original exception (same object, stack
  trace from the original throw); when another owner's prefix skips the original, the finalizer still runs;
  `Unpatch(method, HarmonyPatchType.All, id)` removes only that id. Cost offline: 40 ns per call over an empty method, of
  which two `Stopwatch.GetTimestamp()` = 2 x 19.6 ns [measured offline]. In game the monitor's recording mode measured
  within noise: +0.8 % against a ±1.9 % spread [measured in game, 2026-11-19, as reported by the test mod tests].
  On 764025 one timed call (prefix + postfix reading `Stopwatch`) cost 48-49 ns on the original player (22-24 ns
  inside the measured span) and 34-50 ns under Moono; the whole monitor cost 2-3× more on Mono than on Moono (closed
  ~7 µs vs 2.7-3.0 µs per frame). Calibrate at install: 1,000 calls of an empty patched method vs 1,000 unpatched,
  5 rounds, fastest of each, retry when the difference reads 0. Re-check foreign patch owners every time your hooks go
  in, not only at load. [measured: mod-perf-port.md, U60-764025]
- **Choosing targets:** patch the large callee, not a one-line wrapper an unpatched caller may have inlined
  (`CircuitManager.Sim200msFirst` and `RenderEveryTick` are both `Refresh(dt)`: patch `Refresh`). `Sim.HandleMessage`
  (44 IL bytes, the managed wrapper of `SIM_HandleMessage`, used in play only for `PrepareGameData` from
  `Game.StepTheSim`) seemed never called in batch 11b; later measurement found `Sim.HandleMessage(SimMessageHashes,
  int, byte[])` reached once per 0.2 game-s (0.10-0.13 calls per frame on the original player at ~46 fps, 0.20-0.28
  under Moono), not inlined on either runtime: it is where the main thread waits for SimDLL. Original player, McBench:
  < 0.01 ms/frame; Moono at ~170 fps: 14-17 % of the frame. [measured: mod-perf-port.md stages 3-4, U60-764025] `Game.StepTheSim` returns `Sim.GameDataUpdate*`; a patched
  pointer return worked offline on .NET, untried on the game's Mono. `FetchManager.UpdatePickups(Navigator,
  WorkerBase)` (from `PickupableSensor`) is a coarse "finding items to fetch" target; `BrainScheduler.BrainGroup.
  RenderEveryTick(float)` is one non-virtual method of the base class called once per group per frame, so one patch
  times both groups (tell them apart by `tag`: `GameTags.DupeBrain` / `CreatureBrain`). Scheduler buckets:
  frame-loop-and-scheduler.md "Intercepting buckets".
- **Other mods' patches:** leave untimed any method another owner prefixes (it may replace the method) or transpiles
  (it is no longer the game's code, and the owner may check it is alone there), and any method a mod is known to guard:
  the performance mod stands its feature down for the session when it finds a foreign patch (PITFALLS #232, #258). With the performance mod loaded
  the test mod's PerfMonitor left 17 entries untimed for that reason (their time stayed with the timed caller); inside the performance mod
  the monitor is exempt from that guard (§7). [code: the test mod
  `PerfHooks.SkipReason`; seen: batch 12]

## 7. A performance monitor inside a performance mod (the performance mod 0.12, 2026-11-19)

The test mod monitor of §6 was ported into the performance mod (0.12.0, then 0.12.1 for 763796). What the port and its two in-game
sessions taught, as design rules for any in-game monitor. [report: perfmon-port.md §3-§8, §12; measured:
sessionJ-perfmon-and-preloader.md Part 1 (test build), feature-audit-results.md "Performance monitor" (763796)]

- **Closed means zero.** The ticker `MonoBehaviour` is enabled only while something is pending (a UI action, an unpatch,
  a stop, the fps counter). Closed, nothing is patched, wrapped or recorded and no player-loop system exists; the only
  always-on additions are a null-field read per SubTick bucket run, a volatile read per path probe and an interlocked add
  per finished background save. Session J saw no visible cost while closed (closed windows themselves spread 3.6 %).
- **Patch and unpatch only from the ticker's `Update`**, never in a click handler or the player-loop callback.
- **The mod's own guard must know the monitor.** the performance mod's foreign-patch check (`PatchedByOthers`) treats the monitor's
  Harmony id as its own, so opening the monitor before or after a feature's once-per-session check stands nothing down
  (seen in session J). The monitor times the performance mod-patched methods too; re-patching re-runs the performance mod's transpilers, which is
  safe only because each is a pure instruction-list rewrite with an expected-count check. Another mod's prefix or
  transpiler is still a reason to leave a method untimed.
- **Do not wrap another feature's proxies.** the performance mod's SubTick replaces scheduler buckets with proxies it finds by exact
  type; the monitor never wraps them and times the proxy at its own seam instead.
- **Spread install and removal over frames.** The first open froze one frame for **748 ms** on the test build (second
  open 178 ms, close 131 ms): panel build, a calibration of ~2 × 244,000 calls, 37 Harmony patches (each regenerates and
  JIT-compiles the method), wrapping ~1,070 buckets with reflection, 18 recorders and the first JIT of ~4,000 lines all
  ran in one frame. Staged on the ticker with a 6 ms per-frame budget (panel; calibration in its own frame; hooks;
  bucket wrappers; boundary and recorders), the open on 763796 took **24 frames, worst frame 15 ms** (hooks 131.5 ms
  in 15 steps), and the close unpatched in 12 steps, worst 10.1 ms. One large method can still exceed the budget alone.
- **Count the panel's own layout in its row.** Live overhead measured +4.6 % (F +0.9 ms) while the monitor row said
  0.04 ms: the panel refresh's layout rebuild and TMP mesh generation ran later in the engine's canvas pass and were
  booked under Interface, and every refresh re-ordered rows (`SetSiblingIndex`), dirtying the whole layout. Fixed by
  forcing the layout and meshes inside the fill call and re-ordering only on change. Recording mode (panel hidden)
  measured +1.3 %. Suspected, not verified: a finalizer wraps the whole original body in an exception block, which may
  stop Mono applying SSA/abcrem to large hot methods; the calibration on an empty method cannot see it.
- **Release player (763796): no engine phases.** No profiler markers and no `FrameTimingManager`, so everything outside
  the mod's own timers is "Not attributed" (26 % of the frame, 5.34 ms, in the 763796 live report, which still listed 48
  fps, the slowest frame and per-category rows). Code must treat invalid recorders as normal. Player-loop marks of your
  own replace the markers and leave nothing unattributed (§8).
- **Tear down before the scene changes.** In the mod's first-in-line `App.LoadScene` prefix (before `isLoadingScene` is
  set) timing goes off, hooks become pass-throughs, bucket wrappers, the frame boundary and recorders come out; the
  Harmony patches come out on the following ticks. After the prefix no monitor code touches game objects.
- **Quitting unpaused can stall vanilla.** Session J's quit to the menu with the monitor live hit the `Game.StopBE` stall
  (save-load-and-serialization.md "Leaving a colony"); the monitor's `GameScheduler.Update` patch was cleared as a cause
  by reading the code. The guard is described there.

## 8. A full frame partition on the release player (monitor v2, 764025)

How the performance mod 0.15 split every frame without profiler markers, and what the split showed. Reusable for any in-game monitor.
[measured: SW §1, §5; SX §6; McBenchU60, release player 6000.3.17f1, speed 3, ortho 20, vsync off, uncapped]

**Method.**
- **Loop marks:** a `PlayerLoopSystem` of your own type inserted before every second-level system of every top-level
  phase (135 marks on this player). Each mark reads the clock and closes the segment the previous mark opened, so every
  tick of the frame lands in exactly one segment. Frame boundary: the mark after `Initialization.ProfilerStartFrame`.
  Map segments to categories by Unity's system name (scripts, canvases, rendering, waiting, other engine).
- **Self-calibration:** a block of 4 back-to-back marks at the end of `PostLateUpdate` measures one mark's cost every
  frame; subtract it from every segment and book it to the monitor's own row.
- **Nesting:** timed game methods (Harmony prefix/finalizer pairs) add their inclusive time to the running segment at
  depth 0; a segment's "self" is its untimed rest, so nothing is counted twice. Phases plus monitor sum to the frame;
  a phase's self plus its timed rows gives the phase.
- **Install and remove from `PlayerLoop.GetCurrentPlayerLoop()`**, adding or removing only systems of your own type, so
  another mod's loop changes survive. Neither the game nor any the performance mod feature calls `SetPlayerLoop` on 764025 (grep of
  the decompile).
- **Work counts at near-zero cost:** per scheduler bucket call, read the bucket's entry `count` once, only in counted
  frames, before the timed scope; read the mod's own work counters (plain fields incremented on the main thread) only at
  a recording's first and last counted frame. GC collections per frame from `GC.CollectionCount(0)`; the worst real
  frame during install and removal from `Time.unscaledDeltaTime`.
- **Output:** one JSON file per recording (~230 KB): build, Unity version, display and vsync state, camera, GC mode and
  collections, frame stats (ms per frame, fps, ms per game-second, p50/p90/p99/p99.9, frames over 50/100 ms, max),
  monitor cost, colony sizes at start and end, feature states, and rows (`cat/`, `phase/`, `loop/<Phase>.<System>`,
  `hook/<Type>.<Method>`, `bucket/<type>`) each with ms, calls and objects per frame and per game-second. A PowerShell
  compare script (A vs B: per-row mean ms per frame, difference in ms and %, count differences; or N recordings of one
  setup: mean and CV per row, within-group and between-group CV) did the analysis. Neither is kept; the schema above is
  enough to rebuild them.
- **Bench recordings without UI:** a spec in one environment variable of the game process (e.g.
  `delay=40;seconds=60;count=3;gap=2;speeds=3;label=W1;out=<dir>`; `delay` counts unpaused real seconds after the latest
  load, `speeds` sets the speed before each recording) arms back-to-back recordings in any build; each file is written
  during the next recording's warm-up or 4 frames after the stop, never in a measured frame.

**Results.**
- **Not attributed: 0.0000 ms per frame** in all 11 recordings (the marker-based monitor left 26 % on this player: mainly
  canvases 1.3 ms, `FinishFrameRendering` 1.1 ms and the untimed parts of the script phases 2.6 ms).
- **Phases at speed 3** (9 recordings, mean frame 23.06 ms, 43.4 fps), ms per frame: `TimeUpdate` 0.013;
  `Initialization` 0.005; `EarlyUpdate` 0.165 (of which `UpdateCanvasRectTransform` 0.158); `FixedUpdate` 0.044 (2.31
  runs per frame); `PreUpdate` 0.016; **`Update` 13.39** (`ScriptRunBehaviourUpdate` 13.14, coroutines
  `ScriptRunDelayedDynamicFrameRate` 0.25); **`PreLateUpdate` 6.81** (`ScriptRunBehaviourLateUpdate` 6.77);
  **`PostLateUpdate` 2.57** (`PlayerUpdateCanvases` 1.29, `FinishFrameRendering` 1.11, the rest 0.16); between frames
  0.002.
- **Categories:** rendering 3.16 ms, untimed MonoBehaviour updates 2.91, other game 2.42, animation 2.11, buildings 1.75,
  interface 1.70, pathfinding 1.70, duplicants 1.40, critters 1.36, items 1.21, duplicant decisions 1.10, plants 0.72,
  pipes 0.70, power 0.63, other engine 0.10, monitor 0.06, waiting 0.01.
- **Biggest timed rows:** `KBatchedAnimUpdater.LateUpdate` 1.67, `World.LateUpdate` 1.48, `Game.Update` 1.26 (pre-sim
  managers), Navigator bucket 0.75, `PlantElementAbsorbers.Sim200ms` 0.54, `PropertyTextures.LateUpdate` 0.51.
- **GC:** incremental slices did not show as time of their own anywhere; one completed collection in 11 recordings was
  one 496 ms frame (heap 7.9 → 6.4 GB).
- **Monitor cost by its own account:** 0.05-0.08 ms per frame (0.23-0.35 %); a mark costs 145-310 ns (2× between
  launches, not following fps); 228-248 timed calls per frame at ~50 ns. With the live panel open the footer read
  0.112 ms (0.52 %). From outside (probe windows) the overhead was not resolvable: 0 to ~2 %. [measured: SW §5c; SX §6]
- **Install and removal hitch:** worst frame 56-60 ms during the staged open (6 ms budget per step over 25-30 frames;
  one Harmony patch step 17-20 ms, because re-patching a method the mod already patched re-runs its transpilers; the
  colony census 16 ms) and 46-51 ms during the close (unpatch steps, worst 14 ms); p99 of play was 36 ms. The marks
  themselves took 1.9 ms to insert and 0.15 ms to remove. The JSON write costs 17-18 ms (52 ms the first time, JIT).
  [measured: SW §5e]

## Not investigated

- Shares on the 122-dupe colony, at default zoom, at speed 1, or on other CPUs.
- Splitting UnityPlayer time into script-called icalls vs the player loop (no symbols).
- Sampling the `JobManager` workers and the SimDLL threads (the sampler can, it was not done).

## Sources

- Reports: sessionD-sampler-jitflags (Part 1, L1, L2), threaded-sim-stage2-results (§4-5), sessionA-release-player
  (render/GPU times under the dev player), non-workshop-routes §1.4 and m0-engine-time (engine phases),
  runtime-replacement-feasibility §3 (gain model).
- Tools: the retired project's MtSampler and its loopback resolver mod (dev only); both described in §1, source not
  kept.
- §8: sessionW-perfmon-v2 (§1, §5), sessionX-rejudge (§6). All reports belong to the retired project and are not kept.
- §6: the test mod's PerfMonitor findings and harness batches 11b-12 (`<mod repo>\tools\tests\B11bPerf.cs`,
  `B12Owners.cs`), U60-763612; `reports/m0-data/m0b-output.txt` for the marker list.
- §7: perfmon-port.md, sessionJ-perfmon-and-preloader.md, feature-audit-results.md (763796 re-test),
  sessionL-check-and-perfmon-retest.md (the planned re-test that a Steam update stopped).
