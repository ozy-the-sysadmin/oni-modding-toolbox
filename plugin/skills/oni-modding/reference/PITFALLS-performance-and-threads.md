# Pitfalls: performance, threading and patching (69-91, 119-132, 258-269, 285-292)

Build: U60-763325 (public_testing, buildid 26714353); entries 119-123 from U60-763612. Verified: 2026-11-17. Updated
2026-11-17 night from reports up to threaded-sim-stage1b.md and test14-caches-subtick.md; late night from
threaded-sim-stage1b/1c results, port-763612.md, test15-combined-zoom.md and partial-threading-candidates.md
(81, 86, 89, 90, 91 revised; 119-123 added); 2026-11-18 from the runtime, JIT-settings and sim-thread reports
(124-132 added, U60-763612; 132 from sessionG-s3-vs-s5.md); 2026-11-19 from the test mod's PerfMonitor (258 added; #120
points to the cause later seen for #230); later on 2026-11-19 from the released-build and measurement sessions (259-269
added, U60-763612 and U60-763796); 2026-11-26 from the hotfix 764025 sessions P-Y and a gap check of older reports
(285-292 added; 76, 259, 261 revised; code tags pointing into the retired project's source neutralised; report names
in tags refer to that project's reports, which are not kept). Confidence: high unless a line says otherwise.
Read this when: your mod does heavy per-tick or per-frame work, uses threads, caches game or Unity state, patches many
or generic methods, or you measure performance. Read PITFALLS.md first.
Related: PITFALLS.md (entries 1-68, 92-93; numbering shared), performance-and-threading.md, unity-api-and-threads.md,
project-setup-and-harmony.md, frame-loop-and-scheduler.md, designing-heavy-features.md.

Split out of PITFALLS.md on 2026-11-17 night to keep files small; entry numbers are stable ids.

## 6b. Found in the U60 performance work (2026-11-17)

69. **The state-machine error flag survives loads and gets saved into colonies.** `StateMachine.Instance.error` (#49)
    is `public static`; `Error()` sets it and nothing clears it, so it persists across save loads in the same process.
    While set, `GoTo`/`StopSM` return early and `GameEvent.InvokeCallback` drops events, but update actions keep
    running. Saves taken afterwards store frozen states (e.g. a sickness with `percentRecovered > 1` that never
    transitions); loading such a save can trip the flag again. Observed: dupes with 10-11 state machines instead of
    ~72, `RationalAi` never alive. Related: `PushState` evaluates transitions **before** enter actions, and
    `StateMachineSerializer.Entry.Restore` restores parameters then `GoTo(saved state)`, so a restored state's Enter
    can be skipped and data it initialises stays null (`Sickness.Cure` then throws). **Do:** check the flag before
    saving in tests, use one launch per save check, initialise SM data defensively.
    [code: AC/StateMachine.cs Instance.error, Error, GoTo, StopSM, PushState; AC/GameStateMachine.cs InvokeCallback;
    AC/Sickness.cs Cure] [measured: reports/g0b-design.md §1.1-1.2, g0b-results.md, U60]
70. **Asserts and `LogError` pause the game, not just log.** `KCrashReporter` reacts to `LogType.Error` and
    `Exception`; Klei's `Debug.Assert` logs `Assert failed: ...` as an error, and U60 public_testing compiles
    `DevOnly.Assert` in (#4). 129 `OffsetTracker::GetOffsets is not thread safe` asserts from a mod hole made the crash
    reporter pause the game mid-run. An exception at load ("Oops" screen) pauses too; closing the dialog quits unless
    `KCrashReporter.terminateOnError` is set false first. `GlobalJobManager` worker exceptions are logged as errors
    after the join. **Do:** treat a clean run as 0 `[ERROR]`, 0 exceptions, 0 `Assert` lines in Player.log.
    [code: AC/KCrashReporter.cs HandleLog; FP/Debug.cs Assert; FP/JobManager.cs] [measured: reports/brains-stage1.md
    §3.1, u60-port-2.md §6-7, U60; reports/g0-stress-colony.md, 744825]
71. **`OffsetTracker` has invalidation holes.** Validity is `cachedCell == previousCell && offsetsValid`;
    `offsetsValid` is cleared only by `InvalidateOffsets` (from `OffsetTableTracker` partitioner listeners). The base
    `OffsetTracker.UpdateCell` is an empty virtual, and `GetOffsets(cell)` with a cell other than the cached one (e.g.
    `Workable.GetOffsets()` uses the transform cell) moves `previousCell` through it. A cache keyed on the overrides
    misses that writer. `GetOffsets` also asserts main thread and `!isExecutingWithinJob` (it mutates).
    **Do:** if you cache anything derived from offsets, hook the base method too, or re-read instead of invalidating.
    [code: AC/OffsetTracker.cs, AC/OffsetTableTracker.cs, AC/FetchManager.cs] [measured: reports/brains-stage1.md
    §1.1, §3.1, U60]
72. **IL fingerprints of patched methods can lie.** (a) A 1-call body (`ContextComparer.Compare`) was matched by the
    fingerprint tool to `Context.Equals`/`op_Equality` and "approved" for the wrong method; single-call or empty
    bodies cannot be fingerprinted, watch them for foreign patches instead. (b) Debug vs release codegen: of 150
    compared methods, 44 differed only in `ldc.i4.0/1` patterns while unchanged; exact IL compare would kill features
    needlessly, while call-only lists missed 2 real changes (an arity, the written save version). (c) `const`s
    (`KleiVersion.ChangeList`, `SaveManager.SAVE_MINOR_VERSION`) are inlined into your DLL; read them by reflection.
    [measured: reports/brains-stage1.md §3, §6.8; u60-port-1.md §2.1; u60-port-2.md §1.1-1.2, U60]
73. **Constructors are not methods to a resolver.** A target lookup written for methods (`AccessTools.Method`-style)
    does not find `.ctor`s; the project's PlantAbsorberCache stood down with "Planner..ctor not found" until a
    constructor lookup (`AccessTools.Constructor(type, args)`) was added. Same for fingerprinting: key constructors by
    declaring type and parameter list. Open generic methods cannot be read by Harmony's IL reader
    (`NotSupportedException`); read a closed instantiation. [measured: reports/parallel-packs.md §1.6;
    packA-exact-fixes.md §1.5, U60]
74. **Reloading a save inside a running session leaks memory.** Each in-session load (`LoadScreen.DoLoad` from a
    running game) kept ~3 GB (free RAM 21.8 → 6.6 → 3.35 GB after two chained reloads), and the teardown frame threw
    `ArgumentOutOfRangeException` in `BackwallManager` because `Grid.CellCount = 0` while the scene rendered once more.
    Large colonies already use 14-16 GB. **Do:** one launch per save in tests and tools. [measured:
    reports/test8-soak.md, 744825; heap sizes: u60-port-1.md §4.2, test10-panels-jet.md, U60]
75. **Xbox Game Bar widget processes pile up across game launches** on the test machine when the game is started and
    stopped repeatedly by scripts, taking memory and CPU from later runs. Check for and close them between automated
    launches (or disable Game Bar for the test account). [owner observation 2026-11-17; not measured in a project
    report]
76. **Harmony on small methods and toggling.** Mono inlines small methods (~20 IL bytes) into callers JITed
    **before** your patch, which then never reach it: a canary reached the patch 0/1000 times from such a caller and
    1000/1000 from a caller JITed after the patch. Patch a larger caller, or also re-patch ("touch") every caller of
    a small patched method, and check entries vs calls with a counter (project-setup-and-harmony.md). Patching and
    unpatching are slow (1,432 methods: 3.6 s in, 3.7 s out; 308 methods 1.0-2.1 s): make features switchable with a
    flag checked inside the patch, not by unpatching. Patches applied in `OnLoad` (before gameplay code is JIT-compiled)
    cannot have stale inlined copies; the hazard is for later patches (on-demand monitors, live toggles): check small
    targets (< ~20 IL bytes on default Mono, < 100 with `MONO_INLINELIMIT=100`) or patch the caller [report:
    perfmon-port.md §4-5]. [code: the retired the performance mod's `ReprobeSkip.IlLargeEnough` (not kept);
    measured: reports/threaded-sim-stage0-results.md §1, §4.2; threaded-sim-feasibility.md; test14-caches-subtick.md
    §5, U60]
77. **Hook the overload the game actually calls.** U60 `Grid.RegisterRestriction` gained a 3-argument overload
    (with owner id); `AccessControl` calls it directly, so a hook on the 2-argument form misses every door.
    `Grid.FreeGridSpace` writes `Grid.Element` directly when a rocket interior is destroyed. Enumerate writers by IL
    scan before assuming a cache can be invalidated. [code: AC/Grid.cs RegisterRestriction, FreeGridSpace;
    reports/build11-jet-brains.md §2, U60]
78. **A mod whose patch fails at load is disabled and the game restarts to the main menu.** On U60, Better Info Cards
    failed to patch `SelectToolHoverTextCard.UpdateHoverElements` (HarmonyException); the game logged "Failed to load
    mod ... disabling", restarted, set `enabledForDlc: []` and incremented `crash_count` in mods.json. Resolve targets
    with null checks and patch inside try/catch so a missing target costs one feature, not the mod.
    [measured: reports/u60-port-1.md §4.1, §4.4, U60]
79. **Storage UI cost scales with items, every frame, and per event.** The details panel's storage section refreshes
    every frame and once more per `OnStorageChange`/`UpdateStorageInfo` event with no coalescing (a 700-item drain
    produced a 5,253 ms frame); U60 writes labels through `LocText.SetContent` → `TMP_Text.SetCharArray`, which has no
    equality check, so every label re-meshes and dirties layout each frame. 300 items: ~9 fps vs 20; 1,000 items:
    4.5 fps. Do not build features that put hundreds of items into one storage the player will select.
    [code: AC/SimpleInfoScreen.cs, AC/LocText.cs SetContent; measured: reports/u60-panels.md §1,
    test10-panels-jet.md "Session A", U60] (ui-screens-and-side-screens.md)
80. **Duplicant decisions get slow on big colonies.** `BrainScheduler` updates exactly one dupe brain per rendered
    frame (priority queue served every other frame), so each dupe decides every N_dupes / fps seconds: 0.9 s at 40 dupes
    and 45 fps, 7-8 s (p90 15 s) at 122 dupes and 15-18 fps. A mod that adds more brain work per step makes it worse;
    extra steps cost more than their own time (F +4.7 ms for 2.8 ms of steps). [code: AC/BrainScheduler.cs;
    measured: reports/test10-panels-jet.md, brains-stage1.md §3.3, build11-jet-brains.md §3, U60]

## 6c. Found in the threading, caching and sub-tick work (2026-11-17 night)

81. **A patch on a generic method hits every reference-type instantiation.** Mono shares one native body across
    reference-type `T` (`UpdateBucketWithUpdater<T>.Update`, `GetSMI<T>`, `Parameter<T>.Set`, `Ref<T>.Get`), so a
    prefix or transpiler written for one `T` runs for all of them and may dispatch wrongly. Swap the object (bucket
    swap, frame-loop-and-scheduler.md) or redirect call sites in non-generic callers to your own helper. Harmony also
    cannot read an open generic method's IL. **Seen in game:** postfixes on `GetSMI<T>(GameObject)` for two `T`,
    applied in `OnLoad` without JIT flags, made every `GetSMI<X>()` return the wrong type during the save load (1,042
    errors, 689 `InvalidCastException`s, then a hang); the same launch with `-O=-gshared,-inline` had 0 errors
    (project-setup-and-harmony.md). [measured: reports/threaded-sim-stage1c-results.md attempt 1;
    threaded-sim-stage1b-results.md §1, U60; report: reports/coarse-tick-engine.md §1.2, threaded-sim-stage0.md §0;
    code: FP/UpdateBucketWithUpdater.cs]
82. **Errors on non-main threads never reach the crash screen.** `KCrashReporter` subscribes only to
    `Application.logMessageReceived` (main-thread logs). A `LogError` or assert on your thread goes silently to
    Player.log, and an unhandled exception on a Mono thread ends the process. Catch at the thread body and re-log on
    the main thread. [code: AC/KCrashReporter.cs OnEnable, HandleLog; Unity behaviour per
    reports/threaded-sim-stage1-design.md §4.5]
83. **One `JobManager` work-item exception is re-logged forever.** Workers store exceptions in per-worker lists and set
    the static `errorOccured`; neither is ever cleared, so every later `GlobalJobManager.Run` calls `Debug.LogError`
    for all stored exceptions again (repeated crash-reporter events). Never let a work item throw. [code:
    FP/JobManager.cs WorkerThread.Run, PrintExceptions, Run]
84. **Game code behaves differently off the main thread, without an error.** Chore preconditions without
    `canExecuteOnAnyThread` are skipped, `FetchManager.UpdateOffsetTables` only validates, and `TuningSystem.Load`
    reads `Application.dataPath/Tuning.json` only on the main thread, so a `TuningData<T>` first loaded on a worker has
    different values. Touch lazy singletons (`TuningData<T>.Get()`, `Db.Get`, `Resources.Load` wrappers) on the main
    thread first. [code: AC/Chore.cs, AC/FetchManager.cs, FP/TuningSystem.cs Load]
85. **Static call graphs miss delegates stored in fields.** Config lambdas assigned to `Def` fields
    (`RanchStation.Def.IsCritterEligibleToBeRanchedCb`, `FixedCapturePoint.Def.isAmountStoredOverCapacity`) call
    `GetSMI<T>`/`GetComponent<T>`; running that code on a worker threw `UnityException` twice although the analysis
    said the code was Unity-free. Follow `ldftn`→`stfld` edges and `Subscribe` handlers too (reach grew 7,625 →
    11,855 methods). [code: AC/RanchStation.cs, AC/FixedCapturePoint.cs; measured: reports/threaded-sim-stage0-results.md
    §3.1; report: threaded-sim-stage1b.md §3, U60]
86. **`Dictionary` caches of Unity getters do not pay on Unity 6 Mono**: a hit costs about as much as `transform` or
    `gameObject`, and eager prefetch made code 1.42× slower. Only direct-mapped arrays indexed by `m_CachedPtr`,
    matched on the reference and invalidated by hooks on Unity's setters paid (+8.2 % fps). Never cache
    `RectTransform` positions. Null `GetComponent` results and child world positions need more than a slot clear:
    a per-object `AddComponent` generation for nulls, a versioned ancestor chain for child positions and rotations
    (both verified exact in game, 0 mismatches in 1.02 M reads); without those, do not cache them. Size direct-mapped
    tables to the population or they thrash (1,018 misses per frame at 2^11 slots per type). [measured:
    reports/threaded-sim-stage0-results.md §4.1; test14-caches-subtick.md §2; threaded-sim-stage1b-results.md §3;
    threaded-sim-stage1c-results.md; report: stage1a-unity-caches.md §3, threaded-sim-stage1c.md §2-4]
    (unity-api-and-threads.md §3)
87. **Most updaters ignore `dt`; calling them less often changes results.** `ElementConverter`'s `ConvertMass`
    converts exactly one second of mass per call whatever `dt` is, so halving its rate halves output. An IL scan put
    64.6 ms/gs of a 40-dupe colony's bucket time in dt-ignoring code vs 1.4 ms/gs dt-linear. [code:
    AC/ElementConverter.cs ConvertMass; report: reports/coarse-tick-engine.md §2.2, derived]
88. **Merging sub-ticks changes travel times.** `TransitionDriver` discards each transition's overshoot, so one call
    with k×dt makes movement 3.8-12 % slower; even a re-splitting integrator made critter walks finish one sub-tick
    early (−2.6 %) because one multiply does not reproduce the per-step float sum that lands exactly on the target.
    Offline random-speed harnesses missed it: test round speeds. [code: AC/TransitionDriver.cs UpdateTransition;
    measured: reports/subtick-30hz.md §7; test14-caches-subtick.md §3.3, U60] (frame-loop-and-scheduler.md)
89. **Probe and hook overhead distorts what you measure.** Timing hooks cost ~20 % of fps (~0.8 µs per timed call),
    counter-only call-site patches 3-9 ns per site; the first window after installing patches or leaving a verify mode
    carries JIT hitches (p99 51 vs ~37 ms); a verify mode that allocates triggers a collection every ~5 s. Take
    numbers of record with hooks off and discard the first window. Check that a "window" command actually waits: a
    probe call that returned the trailing 20 s at once made four "separate" 20 s windows overlap (the same 248 ms hitch
    appeared in all four), so each mode had really run ~2 s; sleep for the window length first. An in-game frame
    recorder (back-buffer copy and readback every frame) slowed the game from 33-38 to 18-26 fps. [measured:
    reports/m0-engine-time.md §0; threaded-sim-stage0-results.md §1; test14-caches-subtick.md §3.2, §5;
    test13-nav-and-baselines.md §2.2; threaded-sim-stage1b-results.md §0; test15-combined-zoom.md §5, U60]
90. **Estimates are not measurements.** Savings of large structural ideas came in 1.5-7× below estimate (coarse ticking
    −25 → −3.5 ms/gs re-estimated; a data-parallel pack M1 −7 → −2.0 ms/gs on McBench; a validation cache planned at 60-85 %
    hits got 26-39 %; sub-tick merging −6 → −3.5 ms/gs; an extra brain step 0.65 → 1.0 ms). Some missed by far more or
    in sign: exact kanim culling estimated −1.2 to −2.3 ms per frame, measured **+1.5 to +1.9 ms**; a threaded sim's
    main-thread residual estimated 4-12 calls per frame, measured 7,908, re-estimated 200-1,000 after fixes, measured
    746-1,040. Install costs missed both ways (3.7 s vs 7-14 s estimated; 11.4 s vs 6.3 s; 8.2 s vs 10-13 s). The
    project now halves estimates before deciding. Census the inputs, count the decision cost of a skip as well as what
    it skips, and measure the target hooks off before building (performance-and-threading.md "How to estimate
    honestly"). [measured: reports/parallel-packs.md §0; test13-nav-and-baselines.md §2; threaded-sim-stage0-results.md
    §1; test15-combined-zoom.md §4.3; threaded-sim-stage1b-results.md §2-3; threaded-sim-stage1c-results.md; report:
    coarse-tick-engine.md §0; partial-threading-candidates.md §3]
91. **Do not P/Invoke `mono_jit_parse_options` with unchecked option names, and set it before code is compiled.** An
    unknown `-O=` name makes Mono call exit(1), and the call resets every JIT flag to Mono's defaults (the game's
    `float32` flag was dropped and had to be restored). `-O=-gshared,-inline` works in game when called from `OnLoad`
    with generic patches applied right after; patched after the save had loaded, the patched instantiation received
    0 calls because callers JITted at load kept their own copies. It is process-wide and its fps cost is not
    established (one noisy pair: −13 %). [measured: reports/threaded-sim-stage1b-results.md §1;
    threaded-sim-stage1c-results.md attempt 1, U60] (project-setup-and-harmony.md)

## 6d. Found in the whole-sim threading, port and zoom work (2026-11-17 late night)

119. **Two mods that transpile the same method can break each other's site checks.** A transpiler that verifies call
     sites by ordinal failed closed on 262 sites in 81 methods because another mod had inserted counter calls (shifting
     ordinals) and replaced Unity calls with its own proxies. The other mod in turn stood down 15 features once the
     first had patched its methods, so both were exact but the user lost features silently. **Do:** run rewriting
     transpilers at `Priority.Last`, recognise known foreign insertions explicitly (keep failing closed on unknown
     ones), check `Harmony.GetPatchInfo` owners, and tell the user what stood down. [measured:
     reports/threaded-sim-stage1b-results.md §0, §2; threaded-sim-stage1c-results.md "Coexistence"; report:
     threaded-sim-stage1c.md §7, U60] (project-setup-and-harmony.md "Two mods that transpile the same methods")
120. **An in-session reload can loop forever on a destroyed save root.** `LoadScreen.DoLoad` sets `App.isLoading`;
     `App.LateUpdate` then calls `Game.StopBE` before `SceneManager.LoadScene`, and `StopBE` reads `item.gameObject` of
     every `SaveLoadRoot` registered in `SaveManager`. One destroyed root still registered throws there, `LoadScene` is
     never reached, and every frame repeats cleanup, `UnloadUnusedAssets`, `GC.Collect` and the throw: 0.7 fps, one
     collection per frame, 222 NREs in 5 minutes. A root can stay registered when `KMonoBehaviour.OnDestroy` skips
     `OnCleanUp` (it does while a scene is loading), throws before it, or its save tag changed between register and
     unregister; which one happened here was not proven. One cause was seen later (PITFALLS #230, test batch 12): a
     destroy requested in `Game.Update` runs after `App.LoadScene` set `isLoadingScene` when the load is started while
     the game runs, so that object's `OnCleanUp` is skipped. **Do:** pause, finish your own deferred work, wait for pending
     destroys, and drop destroyed roots from `SaveManager`'s lists before calling `DoLoad`; with that, three reloads
     completed in 38-47 s (stale roots counted: 0 of ~71,000 each time). [code: AC/Game.cs StopBE; FP/App.cs
     LoadScene, LateUpdate; FP/KMonoBehaviour.cs `isLoadingScene`; AC/SaveManager.cs GetLists, Unregister; report:
     reports/threaded-sim-stage1c.md §7 for the cause analysis; measured:
     threaded-sim-stage1b-results.md §0; threaded-sim-stage1c-results.md, U60] (see also #74)
121. **Backups restored by test scripts go stale when the game updates.** Two benchmark scripts restored a
     `boot.config` saved on build 744825 over U60's, silently removing `gc-max-time-slice=3` (incremental GC off) and
     the new build-guid. **Do:** keep one backup per build, refresh it from the live file after each update, and make
     scripts restore the copy taken right before the session. [measured: reports/port-763612.md §4, U60]
     (decompiling.md "Porting a mod across a game build")
122. **Vanilla is not deterministic from the same save, even with fixed `deltaTime` and seeded RNG.** Two vanilla runs
     matched in every hashed section for 7 sim chunks (about 7 frames), then the native grid (element, temperature,
     mass, disease) diverged and stayed different in 292 of 300 chunks, with an identical RNG call order. **Do:** run
     vanilla-vs-vanilla before any lockstep or A/B state comparison; do not build multiplayer or replays on
     input-only lockstep; plan authoritative state snapshots and resyncs. [measured:
     reports/threaded-sim-stage1c-results.md "Criteria", U60-763612] (designing-heavy-features.md §10)
123. **Exact culling and LOD can cost more than they save.** Per-controller and per-batch camera/extent tests made
     kanim frames 1.5-1.9 ms slower at maximum zoom-out while removing 26 % of draws and 72 % of off-view uploads; a
     reduced-rate animation LOD cost +1.0 ms alone. Feature-on windows also had frames over 100 ms in 5 of 10 cases
     vs 0 of 10 off (suspected allocation pulling GC forward). **Do:** measure the decision cost separately, cache
     per-batch bounds updated by events, early-out on chunk rectangles, and keep presentation code allocation-free.
     [measured: reports/test15-combined-zoom.md §3-4, U60] (kanim-and-rendering.md)

## 6e. Found in the runtime, JIT-settings and sim-thread work (2026-11-18)

124. **Mono JIT flags set by two mods overwrite each other, and every call resets `float32`.**
     `mono_jit_parse_options` starts from Mono's default mask (0x165169ff) on every call; Unity's start-up set is that
     default minus `float32`. A call without `-float32` switches float32 on, which changes float results; the last caller
     decides the whole mask. Seen: the performance mod's speed flags undid another mod's `-gshared,-inline` set until that mod
     re-applied its set in a postfix. **Do:** always append `-float32` and check a float32 canary after the call; look
     for other callers (and a pre-loader's handshake variable) before calling; make generic patches only after the final
     call; key your checks on the Mono runtime's hash and default mask, not on the game build. [measured:
     reports/sessionE-jitflags-confirm.md; preloader-jitflags.md §1, §4; threaded-sim-stage2-results.md §2, U60]
     (mono-runtime-and-jit.md §2.3)
125. **Not every Mono optimisation flag is faster, and two are unsafe.** On real game IL, `abcrem` and `ssa` made
     `AttributeInstance.GetTotalValue` 2.3× slower (float locals while floats are computed as doubles) and were −5 %
     each on their own; `float32` is faster but changes float results; `unsafe` removes bounds and null checks; removing
     default flags (`deadce`, `linears`, `inline`, `branch`) costs 5-13 %; `MONO_THREADS_SUSPEND=hybrid/coop` kills the
     runtime at start. Synthetic kernels predicted 1.21× for a flag set that gave 1.09× on real IL. **Do:** measure
     flags on the game's own IL with checksums, keep the defaults, never use `float32` or `unsafe` in an exact mod, and
     confirm in game. [measured: reports/global-managed-gains.md §3, §6; runtime-replacement-feasibility.md §1.4]
126. **Process-start Mono settings do not reach the game the way you expect.** `MONO_INLINELIMIT` must exist before
     Mono's first inlining decision (a mod's `OnLoad` is too late); `MONO_ENV_OPTIONS` is ignored (the player never
     parses it); `MONO_ARGUMENTS` is read by the development player only; `steam://` launches inherit Steam's
     environment, not your shell's; a user-level `setx` leaks into every Mono/Unity game started from Steam; programs
     the game starts inherit the variables. **Do:** set them in the game process only (a pre-loader's `DllMain`, or a
     direct launch from a child shell for tests), clear them at mod load, and check Player.log for `Using monoOptions`.
     [measured: reports/preloader-jitflags.md §1, §4; sessionA-release-player.md "L3"; report: non-workshop-routes.md
     §1.3, §6.2] (mono-runtime-and-jit.md §2.4, §4)
127. **The release Unity player does not make off-thread Unity calls safe; it only stops checking.** The "can only be
     called from the main thread" check is compiled into the development player only (28 main-thread strings vs 6), so on
     a release player a missed call races (torn reads, corrupted transform change dispatch, crashes) instead of throwing
     `UnityException`. **Do:** develop and test threading code on the development player; never ship threading whose
     only detector is that exception. [measured: reports/non-workshop-routes.md §1.1, §3.2] (unity-api-and-threads.md §2)
128. **`DebuggableAttribute(DisableOptimizations)` means nothing to Mono and everything to CoreCLR.** Mono decodes only
     the two-bool constructor, so the game's attribute is ignored (patching it measured 0.998×); the real cost of debug
     IL on Mono is method size against the 20-byte inline limit. CoreCLR obeys it: real game IL as shipped ran 1.0× vs
     Mono, 3.0× with the attribute stripped. **Do:** do not spend effort on the attribute for Mono; any CoreCLR experiment
     must strip it at load. [measured: reports/non-workshop-routes.md §1.2; global-managed-gains.md §4;
     runtime-replacement-feasibility.md §1.4] (mono-runtime-and-jit.md §1)
129. **`mods.json`: `"enabled": false` does not disable a mod, and a hand-written entry needs the game's `version`
     value.** The legacy field is read only when `enabledForDlc` is missing; `enabledForDlc: ["EXPANSION1_ID"]` loads the
     mod on Spaced Out. A Local entry's `label.version` must equal `directoryName.GetHashCode()`, or the game marks it
     `ReinstallPending` and asks for a restart. **Do:** disable with `enabledForDlc: []`; edit the file only with the game
     closed, from a backup. [report: reports/install-shipping.md §3; measured: threaded-sim-route7-results.md §1, U60]
     (mod-loading-and-packaging.md "mods.json")
130. **Static reach misses generic types closed at run time and virtual calls made from BCL code.** The real sim thread
     fell back on `StateMachine.GenericInstance.PushState` of `WorkChore<ComplexFabricatorWorkable>.States` (closed only
     at run time, so absent from the offline list of 653 closed types) and on `UnityEngine.Object.ToString()` called from
     `String.Format`; before that, `CPUBudget.coreCount` → `SystemInfo.processorCount` was missed because Cecil resolver
     copies of cross-assembly methods were never followed. **Do:** treat a static sweep as a lower bound, collect closed
     generic types from live instances at install, follow resolver copies, and keep a runtime detector with a fail-closed
     fall-back. [measured: reports/threaded-sim-stage2-results.md §1-3, U60] (see #85; whole-sim-threading.md §3)
131. **A decision count that leaves out a class is not a floor.** The route-7 counting run measured ~4 stale and ~4
     needs-immediate calls per frame and "reopened" threading; on a real thread every cache miss (~840/frame) and uncached
     read (~3,600/frame) is a round trip too, and 455 hand-offs per frame were measured. **Do:** define the decision
     number as the cost on the target design, and print every excluded class with its size next to it.
     [measured: reports/threaded-sim-route7-results.md; threaded-sim-stage2-results.md; report: threaded-sim-stage2.md
     §0, U60] (see #90; whole-sim-threading.md §2)
132. **Offline host workloads can get the sign of a JIT-flag change wrong; decide flag sets in game.** On 13 workloads
     of the game's own IL run on the game's Mono, dropping `abcrem,ssa` (S3 + il100) predicted +4.9 % over the deployed
     S5 + il100 (+2.3 to +6.1 %). In game it was **slower: fps −4.3 %, M1 +2.9 %** (2 S3 launches vs 1 control, masks
     logged per launch; sign solid, size rough). The workloads are engine-free, and the engine-touching code they leave
     out is most of the profile; there `abcrem`/`ssa` evidently help more than they hurt `GetTotalValue` [report's
     inference]. **Do:** use host runs only to shortlist flags and catch result changes (checksums); adopt a flag set
     only on an in-game A/B with a rule fixed beforehand, alternated launches and logged masks.
     [measured: reports/sessionG-s3-vs-s5.md; global-managed-gains.md §3, §4.1, U60-763612] (see #90, #125;
     mono-runtime-and-jit.md §3.2)

## 6f. Found measuring with the test mod's PerfMonitor (2026-11-19; the monitor has since moved into the performance mod)

258. **A timing or observing patch on another mod's methods changes what you measure and can switch that mod off.** A
     prefix from another owner may replace the method (your timer then times the replacement), a transpiler means it is
     no longer the game's code, and a mod that guards its methods (the performance mod: any patch by another owner, checked once per
     session and after each scene change) stands its feature down for the rest of the session once your patch appears
     (PITFALLS #232). **Do:** before patching, read `Harmony.GetPatchInfo(m)` and leave untimed any target another owner
     prefixes or transpiles, plus any target a known mod guards; report them as untimed rather than as zero. With that
     rule, opening the test mod's monitor produced no stand-down in two launches; with the performance mod loaded 17 entries stayed untimed.
     The monitor was then moved into the performance mod itself (removed from the test mod on 2026-11-19), whose guard exempts its own
     monitor's Harmony id, so the untimed list no longer applies to it (main-thread-time.md §7). [code: the test mod `PerfHooks.SkipReason`, the
     retired the performance mod's `PatchTargets` (not kept); seen: batches 11b-12, U60-763612] (main-thread-time.md §6)

## 6g. Found on the released build and in the measurement sessions (2026-11-19)

259. **Identical launches differ by up to ~18-22 % in fps.** Two baseline launches in one session gave 30.2 and 36.9
     fps; on an idle machine at full boost two identical launches gave 41.1 and 34.8; the absolute level drifts between
     sessions by as much as the effects measured. **Do:** alternate conditions within one session, ≥ 3 launches each,
     with a rule fixed in advance (≥ 5 % on the mean and launch separation); compare only with same-session baselines.
     Later found: the spread is a per-launch speed factor on all main-thread managed code (CPU placement and clock ruled
     out), amplified about 4× at speed 3 (#289), so a 1-2 % CPU difference shows as 4-8 % of frame. Prefer in-launch
     comparisons and work counts. [measured: sessionH, sessionJ; sessionV, sessionW, sessionX] (performance-measuring.md §1)
260. **Wall ms per game-second cannot rank variants that hold the game speed.** At speed 3 a game that keeps up reads
     1000/3 ≈ 333 ms/gs whatever it costs; three the performance mod sets read 333.0-333.5 while fps differed by 8-16 %. **Do:** read
     M1 and F (and fps) when the game holds speed; use W only when it cannot. [measured: sessionO §2]
261. **In-launch feature toggling and launch-level comparison disagreed.** A within-launch audit put every the performance mod
     feature at ≤ ~1.1 % on its own rows (whole-frame totals could not resolve any); launch-level comparison of the same
     features as groups gave +8.0 % and +7.3 % fps. **Cause (found later):** the audit read own-row savings 1:1, but at
     speed 3 each ms of main-thread saving shortens the frame by ~3.9 ms (#289); multiplied by that, rows and launch
     level agree. **Do:** convert row savings with K before judging; confirm big decisions at launch level with enough
     launches. [measured: feature-audit-results.md; sessionO §2; sessionX §3-§4] (performance-measuring.md §3, §9)
262. **Other work on the same machine skews a game session, and other agents' builds replace yours.** An offline
     harness using one core dragged a baseline from ~35 to 25 fps (16 fps in its last window); another agent rebuilt
     the approved dev DLL mid-session. **Do:** log other CPU load per window, run no harness or build during launches,
     copy each build to a private folder and check its hash before every launch. [measured: sessionM, sessionN Part 3]
263. **The release player ignores `MONO_ARGUMENTS` without a word.** No `Using monoOptions` line, no error; the string is
     absent from the release `UnityPlayer.dll`. `MONO_INLINELIMIT` still works (Mono reads it). **Do:** prove the JIT state
     another way (a code-size probe, the mod's own log line) and use pre-loader 1.1.0's import hook to apply `-O` before
     `mono_jit_init_version`. [measured: sessionM Q2; port-public-763796.md §4] (mono-runtime-and-jit.md §1b, §4b)
264. **`MONO_ARGUMENTS` holds exactly one option on the development player.** It is passed as one argv entry, so
     `"--llvm -O=…"` is one unknown option and Mono `exit(1)`s at boot. [measured: sessionI]
265. **A rebuilt Mono with the LLVM JIT can exit silently with code 1.** Release LLVM aborts on invalid IR instead of
     verifying it; Mono's `Math.Round/Floor/Ceiling` intrinsic produced such IR with `float32` off. No dump, no log,
     Player.log simply stops. Also: Mono's LLVM JIT keeps every module alive (~45 KB per method). **Do:** install a
     fatal-error log, walk-compile every assembly offline before launching, fall back to mini on a pre-codegen type check,
     dispose modules. [measured: sessionI; mono-rebuild-feasibility.md §12] (mono-rebuild-llvm.md §2-§3)
266. **A debug-to-release IL change breaks strict per-method fingerprints everywhere.** 1,639 of 97,370 methods still
     differed after strict normalisation; a relaxed level for Roslyn's debug-vs-release differences left 82, of which 6
     were real logic changes. A transpiler that matches on `nop`s or locals would break; ones that match call targets and
     fields survived. **Do:** add a relaxed comparison, read the residue by hand, keep review approvals per build.
     [measured: port-public-763796.md §2-§3] (decompiling.md)
267. **Installing an in-game monitor in one frame freezes the game**, and a live panel's layout cost lands outside its own
     timer. 37 Harmony patches, a calibration and ~1,070 bucket wrappers in one frame froze 748 ms; staged over frames
     with a 6 ms budget the open took 24 frames, worst 15 ms. The panel's layout and TMP meshes were rebuilt later in the
     canvas pass and booked under Interface (+4.6 % live while the monitor row said 0.04 ms). **Do:** stage install and
     removal on a ticker; force layout inside the fill call; re-order rows only on change. [measured: sessionJ;
     feature-audit-results.md; report: perfmon-port.md §12] (main-thread-time.md §7)
268. **A presentation skip decided per object costs more than it saves.** Kanim upload cost is per dirty batch (8.7 µs),
     so deferring 72 % of sprites removed 27 % of the cost while the per-controller test ran ~790 times per frame; a
     per-object cull added 0.79 ms to save less. **Do:** decide per batch set once per frame and skip whole batch
     uploads; even then measure (the batch-set upload throttle measured no gain). [measured: test15 via
     zoomout-presentation.md §1; sessionO §5] (compromise-speedups.md §4)
269. **Benchmarking only fully zoomed out misleads.** The game loads at ortho 10, not 20; F was 10.0 vs 12.1-12.9 ms in the
     same launch, the owner's targets were met at ortho 10 and missed at 20, and zoom-out features do nothing at play
     zoom. **Do:** measure at the zoom players use as well as the worst case. [measured: sessionO §3, §5]

## 6h. Found on the hotfix build 764025 and in a gap check of older reports (2026-11-26)

285. **`ConversationManager.Sim200ms` is O(dupes²) over the whole cluster, and grouping by world is not exact.** Each
     free Duplicant scans all `Components.LiveMinionIdentities` for the first partner in range: 0.69 → 13.3 ms/gs from
     40 to 138 dupes. Distance ignores worlds (one grid; adjacent asteroids and rocket interiors can pair). **Do:** an
     exact replacement keeps the lowest passing index, the `Random.Range` draws in order and NaN positions passing; use a
     uniform grid of cells slightly larger than `maxDistance` (7) and check the 3 × 3 neighbourhood. [code:
     AC/ConversationManager.cs Sim200ms, 763796; measured: phase3-brains-build.md §3; g0b-results.md §3]
     (performance-and-threading.md "Ranked costs")
286. **Never read the core count in a constructor or field initialiser.** On Unity 6000.3.5f2, `SystemInfo.processorCount`
     (so `CPUBudget.coreCount`) read from a MonoBehaviour constructor throws "GetProcessorCount is not allowed to be
     called from a MonoBehaviour constructor"; a Workshop mod then ran at ~0.1 fps. **Do:** read it once at mod load on
     the main thread and cache it. [report: perf-mod-techniques.md §4 item 13]
287. **Incremental GC cannot be switched off from managed code, and the switch is one-way.** Mono compiles write
     barriers into each method at JIT time when incremental mode is on; Unity's `GarbageCollector` has no setter;
     `gc-max-time-slice=0` in `boot.config` does not disable it (Boehm's parser enables incremental for any number);
     switching back on after barrier-free code was compiled is unsafe. **Do:** turn it off before game code compiles
     (pre-loader calling Mono's exported `mono_gc_set_incremental(0)` right after `mono_jit_init_version`, or remove the
     `boot.config` line), and never re-enable it in the same process. [source: Unity's Mono fork `mini-gc.c`,
     `boehm-gc.c`; report: gc-trade-prep.md §1] (mono-runtime-and-jit.md §6b)
288. **The first full collection after a load is 2-4 s, not the usual ~1.9 s.** Reload leftovers and the mod's after-load
     work pile up: 4.06 s in the first autosave after a reload, 4.04 s for a budget collection during it, 2.9 s at load
     end on a fresh start (~6 GB heap, non-incremental). **Do:** if your mod holds collections off, collect once at load
     end while the game is still paused after loading. [measured: sessionT, sessionU] (mono-runtime-and-jit.md §6b)
289. **At speed 3 a main-thread saving moves the frame ~4× its own size, so own-row shares undervalue features.** A
     shorter frame carries less game time and so less sim and anim work: K = 1/(1 − (S+E)·speed/1000) ≈ 3.9 on
     McBenchU60 (1.13 ms of rows → 4.45 ms of frame); ~1.35 at speed 1. **Do:** convert row savings with K for the
     speed you care about; read sim rows per game-second and per-frame rows per frame. [measured: sessionX §3]
     (performance-measuring.md §9)
290. **A mod with one fingerprint table per game build stands everything down on every hotfix, and token-list
     fingerprints miss operator-only edits.** On 764025 (one logic change elsewhere) the performance mod 0.13.0 found no table and
     dropped every feature; a synthetic `brfalse` → `brtrue` flip passed the token list unchanged. **Do:** on an unknown
     build, verify each list against the live method with Harmony, adding an opcode-shape hash (FNV-1a over canonical
     opcode names); keep review approvals tied to the approved code; fail closed per feature. [measured:
     sessionP-bisect.md; port-764025.md §3] (decompiling.md "Porting a release hotfix")
291. **Pinning the main thread to "the best core" makes the game slower.** `SetThreadSelectedCpuSets` on the preferred
     core's two logical CPUs, with every other thread kept off them: worse in 4 of 4 pairs (F +0.16 to +1.04 ms, fps −3
     to −10 %); Windows already keeps the main thread on the two preferred cores. [measured: sessionV Part 1]
292. **Benchmark sessions are broken silently by the desktop and by Steam.** A game window behind another window ran
     capped at ~30 fps; loading a save made with another mod list opens the modal "MOD DIFFERENCES" dialog, which
     swallows key presses (the game never unpaused); Steam installed a game update between two launches of a batch.
     **Do:** check the Steam build id, the foreground window and the mod list before every launch, and verify per launch
     that the game actually ran at speed (proof lines in the log). [measured: sessionY §4-5; sessionP]
     (performance-measuring.md §5)

## Sources

- 69-80: reports g0b-design, g0b-results, brains-stage1, u60-port-1, u60-port-2, parallel-packs, packA-exact-fixes,
  test8-soak, threaded-sim-feasibility, build11-jet-brains, u60-panels, test10-panels-jet.
- 81-91: threaded-sim-stage0, threaded-sim-stage0-results, threaded-sim-stage1-design, threaded-sim-stage1b,
  stage1a-unity-caches, coarse-tick-engine, subtick-30hz, test13-nav-and-baselines, test14-caches-subtick,
  m0-engine-time, parallel-packs. Decompile classes as cited per entry.
- 119-123 and the late-night revisions: threaded-sim-stage1b-results, threaded-sim-stage1c, threaded-sim-stage1c-results,
  port-763612, test15-combined-zoom, partial-threading-candidates; decompile `AC/Game.cs StopBE`.
- 258: the test mod's PerfMonitor findings and batches 11b-12 (`tools\tests\B11bPerf.cs`, `B12Owners.cs`).
- 259-269: sessionH-boot-settings, sessionI-rebuilt-mono, sessionJ-perfmon-and-preloader, sessionM-release-build-first-look,
  sessionN-release-build-stack, sessionO-variants-zoom, feature-audit-results, port-public-763796, perfmon-port,
  mono-rebuild-feasibility, zoomout-presentation.
- 285-292: sessionP-bisect, port-764025, gc-trade-prep, sessionT-gc-option-b, sessionU-gc-load-end,
  sessionV-placement-canvas, sessionX-rejudge, sessionY-0.16.0, phase3-brains-build, g0b-results, perf-mod-techniques,
  perfmon-port; decompile `AC/ConversationManager.cs` (763796).
- 124-132: sessionG-s3-vs-s5, non-workshop-routes, sessionA-release-player, runtime-replacement-feasibility, sessionE-jitflags-confirm,
  preloader-jitflags, global-managed-gains, install-shipping, threaded-sim-route7-results, threaded-sim-stage2,
  threaded-sim-stage2-results.
