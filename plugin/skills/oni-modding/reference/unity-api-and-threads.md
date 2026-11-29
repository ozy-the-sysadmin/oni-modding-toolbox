# Unity API calls and threads

Build: U60-763325 (public_testing, buildid 26714353), Unity 6000.3.17f1, Mono; the whole-sim results (now in whole-sim-threading.md) were
measured on U60-763612 (logic identical apart from 3 unrelated methods, decompiling.md). Written 2026-11-17 night from
reports up to threaded-sim-stage1b.md (and test14-caches-subtick.md); refreshed late night from
threaded-sim-stage1b-results.md, threaded-sim-stage1c.md and threaded-sim-stage1c-results.md. 2026-11-18: §11 moved to
whole-sim-threading.md; release-player facts in §2 from non-workshop-routes.md and sessionA-release-player.md.
Confidence: high for code facts; medium-high for numbers (measured on one machine, Ryzen 7800X3D, U60 development
player, 40-dupe McBenchU60 colony unless noted); Unity engine internals are not decompiled, so statements about them
are measured or taken from the reports' IL census and say so.
Read this when: your mod calls Unity members in hot code, you want to cache Unity reads exactly, or you want to run
game code (not just your own data) on another thread.
Related: performance-and-threading.md (worker pool, the main-thread-only table, GC, measurement pitfalls; not repeated
here), designing-heavy-features.md (the off-main-thread pattern, verification), whole-sim-threading.md (the sim on
another thread: stage 1b/1c, route 7, stage 2), mono-runtime-and-jit.md (dev vs release player), entity-model.md (components,
lifecycle), native-sim-grid-elements.md (SimMessages), state-machines.md, PITFALLS.md.

2026-11-26: research-project pointers removed (its reports are not kept); the dev asserts on
`Game.IsOnMainThread()` checked in the 763796 decompile: gone in the released build (§5, Summary).

Report names in evidence tags refer to the retired research project's reports, which are not kept; the numbers are in
this note. Decompile: `<refs>\game-src-u60-763796\` (AC = Assembly-CSharp, FP =
Assembly-CSharp-firstpass). Abbreviations: S0 = threaded-sim-stage0.md,
S0R = threaded-sim-stage0-results.md, 1A = stage1a-unity-caches.md, 1B = threaded-sim-stage1b.md,
1BR = threaded-sim-stage1b-results.md, 1C = threaded-sim-stage1c.md, 1CR = threaded-sim-stage1c-results.md,
DES = threaded-sim-stage1-design.md, T14 = test14-caches-subtick.md, FEAS = threaded-sim-feasibility.md.

## Summary

- Game code makes about **33,500 Unity calls per frame** on the 40-dupe colony (55 % on the frame side, 45 % in the
  sim), almost all of them reads (`gameObject`, `transform`, `GetComponent`, `position`). They cost **about 15 % of F**
  (the per-frame main-thread work). [measured: S0R §2.1, §2.4]
- In this Unity, `UnityEngine.Object ==`/bool/`GetInstanceID` are managed; `transform`, `gameObject`,
  `GetComponent`, `position`, `SetActive`, `name`, `Time`, `Random` reach natives not marked thread-safe, and the
  development player throws `UnityException` when they run off the main thread. [report: FEAS §1.1 IL census;
  measured: S0R §3.1]
- **Exact caches of Unity reads are possible**, keyed by the managed reference and indexed by `m_CachedPtr`:
  `gameObject`/`transform` never change, `GetComponent<T>` non-null results stay valid until destruction, root
  world positions change only through six hookable managed writers. Measured: 11.9 M hits compared with Unity,
  **0 mismatches**; M1 −5.9 ms/gs, F −0.62 ms/frame, **+8.2 % fps**. [measured: T14 §2]
- The calls that really need the main thread are writes with callbacks: `SetActive`, `enabled`, `Instantiate`,
  `Destroy`, `AddComponent`, `SetParent`, coroutines. They are rare: about 25 per frame in sim code. [measured: S0R §2]
- `Game.IsOnMainThread()` changes the behaviour of chore preconditions and `FetchManager.UpdateOffsetTables`; in the
  test builds (763325/763612, development IL) it also guarded 7 dev asserts, which the released build (763796 and
  later) no longer contains. `TuningSystem` reads a different file set off the main thread. [code]
- `KCrashReporter` listens to `Application.logMessageReceived` only: errors logged on another thread do not open the
  crash screen. [code: AC/KCrashReporter.cs OnEnable]
- SimDLL accepted `SimMessages` from a managed worker while the main thread was parked (19,436 messages, temperature
  change exact). Concurrent calls from two threads are untested. [measured: S0R §3.3]
- On Mono, a worker hand-off costs ~20 µs per round trip of a whole bucket; a synchronous marshal of one call to a
  parked main thread costs **2.3 µs** (0.42 µs of main-thread time). [measured: S0R §3.2]
- Game code ran on a worker with call-site proxies over 101,974 entries with 0 wrong values; what threw were calls the
  static reach missed: lambdas stored in `Def` fields calling generic `GetSMI<T>`/`GetComponent<T>`. [measured: S0R §3]
- **Running the whole simulation on another thread is parked.** The serial prototype still needed 746-1,040
  synchronous main-thread calls per frame; a real sim thread built later ran exactly but 23.8 % slower in its one
  measured pair, with 455 hand-offs per frame and only ~2.4 ms of engine work to overlap. The caches themselves were
  exact (0 mismatches in over 1 M checked reads) and cost nothing measurable (proxied/serial M1 ratio 1.004). Full
  account: whole-sim-threading.md. [measured: 1BR §3; 1CR "Criteria"; threaded-sim-stage2-results.md, U60]
- **The release player does not make off-thread calls safe; it stops checking.** The "can only be called from the main
  thread" check exists only in the development player (§2). [measured: non-workshop-routes.md §1.1]

## 1. The measured Unity-call surface

Counted by call-site transpiling of 3,614 statically found main-thread-only Unity call sites (not by patching Unity),
60 s at speed 3. Calls per rendered frame / sampled ms per frame. [measured: S0R §2.1]

| Phase (McBenchU60, 5.5 sub-ticks/frame) | cache-readable reads | deferrable void setters | marshal (callbacks) | hand (special) | total |
|---|---|---|---|---|---|
| frame side | 16,158 / 1.71 | 1,404 / 0.38 | 4.4 / 0.10 | 822 / 0.35 | 18,389 / 2.53 |
| sim sub-ticks | 10,850 / 1.53 | 947 / 0.08 | 13.2 / 0.09 | 43.9 / 0.01 | 11,854 / 1.71 |
| `UnsafeSim200ms` | 3,197 / 0.59 | 12.1 / 0.00 | 11.8 / 0.51 | 81.8 / 0.00 | 3,302 / 1.10 |
| other threads | 0 | 0 | 0 | 0 | 0 |

- 122-dupe colony (G0b-jet100, 9.3 sub-ticks/frame): 20,687 frame-side, 30,652 sub-tick and 4,908 sim200 calls per
  frame. [measured: S0R §2.1]
- **Share of F**: counted sites total 5.34 ms/frame (17.4 % of F) on McBench and 8.44 ms (16.0 %) on jet100; after
  removing the timer bias, **about 15 % of F** (frame side ~7 %). Biggest members: `Component.transform`
  1.08 ms/frame, `Transform.position` 0.54, `gameObject` 0.41. [measured/derived: S0R §2.4]
- Coverage is a lower bound: calls through delegates, events and megamorphic virtuals, and 50 sites inside generic
  methods, were not counted. [report: S0R §2.3]
- Per funnel method (UnityCache's 90 transpiled helpers, calls per frame, McBench) [measured: T14 §2]:

  | Method | Calls/frame |
  |---|---|
  | `TransformExtensions.GetPosition` | 7,310 |
  | `KMonoBehaviour.get_transform` | 2,266 |
  | `KAnimControllerBase.get_PositionIncludingOffset` | 2,098 |
  | `KBatchedAnimController.UpdateAnim` | 1,659 |
  | `Grid.PosToCell(GameObject)` | 1,421 |
  | `KBatchedAnimController.GetTransformMatrix` | 1,246 |
  | `KPrefabIDExtensions.HasTag` (GameObject / Component) | 996 / 572 |
  | `KMonoBehaviour.Trigger` | 584 |

  By cache: `gameObject`/`transform` 12,531, `GetComponent` 3,527, `position` 8,061 reads and 1,511 writes, `Time`
  489 per frame. Only 0.02 % of `GetComponent` calls return null. [measured: T14 §2]
- Static census: 24,690 game call sites of `Transform.get_position` across the assemblies; 9,223 `GetComponent`
  sites; game code funnels most hot reads through ~25 small helpers (16 `KPrefabIDExtensions` overloads each do
  `GetComponent<KPrefabID>()`). [report: S0 §2.2; 1A §2]

## 2. Which Unity members are callable off the main thread (6000.3.17f1)

The full table is in performance-and-threading.md "Main thread only vs safe off-thread". What the reports add:

- **How it was established**: an IL census followed Unity's managed wrappers down to the `*_Injected` internal calls
  and honoured `NativeMethod/FreeFunction(IsThreadSafe)` and `[ThreadSafe]`. [report: FEAS §1.1]
- **Managed (any thread)**: `Object.op_Equality`/`op_Inequality`/`op_Implicit`, `GetInstanceID`. They read
  `UnityEngine.Object.m_CachedPtr`, which Unity sets to zero when it destroys the native object; that makes
  liveness a managed load. [report: FEAS §1.1; 1A §0]
- **Native, not thread-safe**: `Component.gameObject`/`transform`/`GetComponent*`, `Transform.position` get/set,
  `GameObject.SetActive`/`activeSelf`, `Object.name`, `Time.*`, `Random.*`, `Application.isPlaying`.
- **The dev player enforces it**: missed calls on the worker threw `UnityException` from `GetComponentFastPath`.
  Treat the exception as a free detector during development. **The release player has no such check compiled in**:
  the string `%s can only be called from the main thread.` exists only in the development `UnityPlayer.dll` (28
  main-thread strings vs 6 in the release variant of 6000.3.17f1), so a missed call races (torn transform reads,
  corrupted change dispatch, crashes) instead of throwing. The managed API and internal-call sets of the two players are
  identical. Develop threading code on the dev player. [measured: S0R §3.1; non-workshop-routes.md §1.1, §3.2]
- Externs without an IL body (`Time.*` getters, `Random` statics, `Application.isPlaying`, 312 members across the
  common types) cannot carry a Harmony head; to keep them off a worker, rewrite their **callers**
  (whole-sim-threading.md §3). [measured: threaded-sim-route7-results.md §2]
- **Managed UI getters that look native**: `Graphic.rectTransform` caches into `Graphic.m_RectTransform`; reading
  the field when set is exact. [report: 1B §4, read IL]
- **Frame-constant values**: within a frame Unity holds `Time.time`, `deltaTime`, `unscaledTime`,
  `unscaledDeltaTime` constant (snapshot them once); `realtimeSinceStartup` is not constant. A snapshot was compared
  with Unity 266 k times with 0 mismatches, including speed changes and pause. [report: 1A §3.4; measured: T14 §2]
- `Time.*` getters are direct internal calls of ~3-6 ns: caching them gains nothing on the main thread. [estimate: 1A
  §1.3]
- `Time.timeScale` is set mid-frame by the game (`SpeedControlScreen` and 13 other sites); its setter cannot be hooked.
  [report: 1A §3.4]
- **What "no check" looks like in a release player** (744825, Unity 6000.3.5f2 release player, main thread blocked in a
  join): from a worker, `Object == null`, `GetInstanceID`, `gameObject`, `name`, `activeInHierarchy`, `transform`,
  `transform.position` get, `hasChanged`, `childCount`, `GetComponent<T>()`, `HasTag`, `Grid.PosToCell(go)`,
  `GetMyWorldId()`, `Grid.Element/Mass[cell]`, `Time.time`, `Time.frameCount`, `enabled`, `Trigger(unused hash)` and
  `Camera.main` all returned correct values, no exception. Reading `transform.position` + `PosToCell` of all 64,345
  buildings: 18.7 ms on the main thread, 17.9 / 12.2 / 8.2 / 4.3 / 3.4 ms on 1 / 2 / 4 / 8 / 14 workers, sums
  matching every time; writing each building's unchanged position from 8 threads raised nothing. One trial, main thread
  idle, no structural calls (`AddComponent`, `Destroy`, `Instantiate`, `SetActive`, `SetParent`) tested: it shows
  Unity does not check, not that concurrent mutation is safe. [measured: retired project's worlds-offthread run, 744825]

## 3. Exact pointer-indexed caches

### 3.1 Table design

- **Do not use `Dictionary<GameObject, …>`.** On Unity 6 Mono, dictionary-cache hits cost about as much as the Unity
  getters they replace; an eager prefetch of five values per entry added 0.68 µs per entry (ratio 1.42). [measured:
  S0R §4.1]
- What works: direct-mapped arrays (2^16 slots for objects/positions; one table per component type, 2^10 growing to
  2^16), **index = multiplicative hash of `m_CachedPtr`, match on the managed reference**, collisions overwrite. A hit
  is a field load, multiply/shift, slot load, reference compare and liveness load. [report: 1A §2]
- Matching on the reference, not the pointer, makes native address reuse harmless (tested with "new object at a
  reused native address"). [report: 1A §3.1]
- `m_CachedPtr` is private in `UnityEngine.CoreModule`; Publicizer can expose it
  (`<Publicize Include="UnityEngine.CoreModule:UnityEngine.Object.m_CachedPtr" />`) and Mono did not reject the access.
  Force the JIT of that access in a load self-test and stand down if it fails. [measured: T14 §1]
- Install by transpiling the **funnel helpers** (90 methods took 157 ms on Mono), not by patching Unity getters
  (every caller in the process would pay a prefix, and `GetComponent<T>` is shared generic code). [measured: T14 §2;
  report: 1A §2]
- Tables are main-thread only (not synchronised): count calls from other threads in dev builds (measured 0). Clear
  them on scene change. [measured: T14 §2]

### 3.2 `gameObject` / `transform`

- Exact because a component never moves to another GameObject and a GameObject's Transform is fixed for its life.
  Return the cached value only if receiver and value are both alive; otherwise call Unity (it answers or throws as
  vanilla). Hit rate 96.3 %. [report: 1A §3.1; measured: T14 §2]
- Invalidated by: destruction (pointer 0). The one replacement, `AddComponent<RectTransform>`, destroys the old
  Transform, so its pointer is 0 and the slot misses.

### 3.3 `GetComponent<T>`

- Unity returns the **first** component assignable to `T` in the GameObject's list, enabled or not, and
  `AddComponent` appends. So a non-null result stays the answer until that component is destroyed; a null result can
  change. Cache non-null results freely; cache nulls only with a per-object `AddComponent` generation (below).
  [report: 1A §3.2; tested by the load self-test add A, add B, destroy A sequence]
- Removal happens only by destruction. `Object.Destroy` is deferred to the end of the frame: until then the component is
  still attached, `GetComponent` returns it, and the cache does too; the pointer is cleared when it leaves the list.
  Covered by verify during forced deconstruct and kill events (0 mismatches). [report: 1A §3.2; measured: T14 §2]
- Writers in game code: 615 `AddComponent`, 225 `Destroy`, 110 `DestroyImmediate`, 68 `Instantiate` sites; pooled
  objects (`GameObjectPool`, `UIPool`) keep their components. Hit rate 95.9 %. [report: 1A §3.2; measured: T14 §2]
- **Null results can be cached too**, if each is tied to that GameObject's own `AddComponent` generation (prefix and
  postfix hooks on `AddComponent(Type)` bump a per-object counter; an evicted generation entry falls back to a floor
  above every generation that object had, so a stale null cannot revive). A **global** epoch bumped by every
  `AddComponent` in the process drops all cached nulls constantly and is useless. Verified with nulls included: 0
  mismatches. Caveat: `AddComponent(Type)` is 13 bytes of IL, so an optimised caller JITted before the hook could
  inline it and skip the bump (game and Unity assemblies are unoptimised; verify covers it). [report: 1C §4; measured:
  1CR "Verify", U60]
- **Size the tables or they thrash.** One fixed 2^11-slot direct-mapped table per component type made types queried on
  thousands of objects (`KPrefabID`, `PrimaryElement`) evict each other on every call: 1,018 misses per frame. Growing
  per-type tables at a safe point (to 2^16 for components, 2^18 for objects and transforms) cut evictions from
  195.7 to 75.9 per frame within one session; misses that remain are mostly evictions (direct-mapped) and cold first
  lookups. A transform table of 2^18 entries of ~80 bytes is ~20 MB the GC must scan. [measured: 1BR §3; 1CR "K1";
  report: 1C §4, §9]

### 3.4 Positions

- Writers of a transform's position in this game: `set_position`, `set_localPosition`, `SetPositionAndRotation`,
  `SetLocalPositionAndRotation`, `RotateAround(axis, angle)`, and `SetParent(Transform, bool)` (`Translate`,
  `RotateAround(point, …)`, `set_parent`, `SetParent(Transform)` and the game's `TransformExtensions.SetPosition` all
  end in one of these). No game references to `Rigidbody`/`Rigidbody2D`/`CharacterController`/joints, no
  `TransformAccessArray`; `Animator` is used only on UI. [report: 1A §3.3, IL census over every Managed assembly]
- Rules: cache **world position only for roots** (a child moves when any ancestor moves); local position for any
  non-UI transform; **never `RectTransform`** (layout writes it); prefix every writer to clear the slot, and clear the
  slot before and after a parent change. Hook with `Priority.First` so a foreign prefix that skips Unity's setter
  cannot skip the invalidation. Hit rate 72.4 %. [report: 1A §3.3; measured: T14 §2]
- The hooked Unity methods are 22-29 bytes of IL, above Mono's 20-byte inline limit, so no caller can bypass them.
  `AddComponent(Type)` (13 B) and `Object.set_name` (10 B) are below it: hooks there can be bypassed by an inlined
  copy. [report: 1A §2; 1B §9]
- Not cached exactly: `name` (allocates a new string per call; hot-looking reads are error paths),
  `activeSelf`/`activeInHierarchy`/`isActiveAndEnabled` (depend on every ancestor's `SetActive`, 2,023 sites).
  [report: 1A §3.5-3.6]

### 3.4b Child positions, rotation and scale: versioned ancestor chains

Built and verified in game for the threading prototype (whole-sim-threading.md); usable for any main-thread cache too. [report: 1C §2-3,
§5; measured: 1CR "Verify", U60]
- One entry per Transform with a **version stamp** bumped by every write to that transform. A world value (position,
  rotation) records its **basis**: the parent and the parent's version at fill time. It is valid while every link up to
  the root still matches, so a parent that moves, rotates, scales, is re-parented or detaches its children invalidates
  all descendants without visiting them. A miss reads the value and the ancestor chain in one go. Depth limit 8; never
  cache `RectTransform`s or their subtrees. Local position and local scale depend only on the transform's own writes.
- Writers to hook (every leaf managed `Transform` writer in UnityEngine.CoreModule 6000.3.17f1, read with Cecil):
  `set_position`, `set_localPosition`, `SetPositionAndRotation`, `SetLocalPositionAndRotation`, `set_rotation`,
  `set_localRotation`, `SetLocalEulerAngles`, `RotateAroundInternal`, `RotateAround(axis, angle)`, `RotateAroundLocal`,
  `Internal_LookAt`, `set_localScale`, `SetParent(Transform, bool)` (pre and post), `MoveAfterSibling`,
  `DetachChildren`. The others (`set_eulerAngles`, `set_up/right/forward`, `Rotate`, `Translate`, `LookAt`,
  `RotateAround(point, axis, angle)`, `set_parent`, `SetParent(Transform)`) end in these. All are 22-29 bytes of IL,
  above Mono's inline limit. Treat a missing hook as "do not install".
- **Write-through:** for a root, a written position can become the cached world and local position at once (a root's
  local position is its world position); verify compared 663,727 written-through positions with Unity after the write
  landed: 0 differences. A child's written world position is **not** shadowed (Unity computes it through the parent;
  bit-exactness unproven), and a written rotation is not either (whether Unity stores a rotation bit-exactly, possibly
  normalised, is unproven), so those writes cost one miss on the next read.
- What still misses in practice (sim code, per frame, U60-763612): position reads stale because **main-thread
  presentation code writes `set_position` ~334 times per frame** between sim reads (163.7); rotation reads stale after
  `set_rotation` in the sim (161.0; hit rate 68 %); evictions (29.2). `isActiveAndEnabled` can be invalidated per
  behaviour on `set_enabled`, but `SetActive`/`SetParent` anywhere still need a hierarchy-wide epoch (92,322 bumps in
  one session). [measured: 1CR "K1" table, U60]

### 3.5 Measured result (UnityCache, McBenchU60, 3 same-launch pairs)

| | ON | OFF | Δ |
|---|---|---|---|
| fps | 42.11 | 38.92 | +8.2 % |
| M1 (ms/gs) | 147.7 | 153.6 | −5.9 |
| F (ms/frame) | 13.24 | 13.86 | −0.62 |

[measured: T14 §2; better in 3 of 3 pairs. Single-cache windows were inside noise and do not resolve which cache
gives what.] The offline estimate was +4 %: per-call Unity costs could not be measured without the game.

### 3.6 Mono inlining of patched methods

- A canary in an optimised mod assembly: callers JITed **before** a Harmony patch reached the patched callee 0/1000
  times (they inlined the original body); callers JITed after it, 1000/1000. Re-JIT (touch-patch) the callers of small
  patched methods. [measured: S0R §4.2]
- Game helpers that look small (`GetPosition`, `HasTag`, `KMonoBehaviour.get_transform`) stayed hot after transpiling,
  so their game callers had not inlined them. The link this file used to draw to `DebuggableAttribute(DisableOptimizations)`
  is wrong: Mono ignores that attribute form. Debug IL makes many such methods larger than Mono's 20-byte limit, and
  gameplay callers are first JITted after mod load (project-setup-and-harmony.md "Inlining and the touch set").
  [measured: T14 §2; report: non-workshop-routes.md §1.2]
- **Do not Harmony-transpile generic methods on Mono**: a replacement compiled for one reference-type instantiation
  replaces the shared code of all of them (state-machine `GoTo`, `Parameter<T>.Set`, `GetSMI<T>`, `Ref<T>.Get`).
  Redirect the call site to your own generic helper instead. Shown in game: patching `GetSMI<T>` for two `T` broke the
  save load with 689 `InvalidCastException`s; the Mono flags `-O=-gshared,-inline`, set in `OnLoad` before the patches
  and before gameplay code is JITted, avoided it (project-setup-and-harmony.md "Turning generic sharing and inlining
  off"). [report: S0 §0; 1B §2; measured: 1CR attempt 1, 1BR §1, U60]

## 4. What game code does that needs the main thread

Sim-side calls per frame on McBench (counted sites), and why they cannot simply be cached. [measured: S0R §2.2]

| Call | Calls/frame | Main site | Why |
|---|---|---|---|
| `Application.isPlaying` | 43.9 | `KMonoBehaviour.InitializeComponent` | native read; constant during play (snapshot) |
| `Graphic.rectTransform` | 33.1 | `DreamBubble.Tick` | UI ticked from the sim |
| `UnityEngine.Random.value/Range` | 4 × 11.95 | `FallingWater.AddParticle` (inside `StepTheSim`) | global stream |
| `GameObject.SetActive` | 4.9 | `Substance.ActivateSubstanceGameObject` | runs `OnEnable`/`OnDisable` synchronously |
| `Behaviour.enabled =` | 4.4 + 4.3 + 3.5 | `ProgressBar`, `HealthBar`, research button | same |
| `Object.Instantiate` | 2.7 | `Util.KInstantiate` | `Awake`/`OnPrefabInit` run inside; value used |
| `Object.Destroy` | 2.6 | `TracesExtesions.DeleteObject` | already deferred by Unity to frame end |
| `Transform.parent =` | 0.7 | `Storage.Store` | hierarchy read back; parent-change callbacks |

- Total marshal + hand class in sim code: 150.7 per frame on McBench, 181.1 on jet100; 83 % of it is the first three
  rows, which need no Unity at all once treated. [measured: S0R §2.2-2.3]
- `UnityEngine.Random`: vanilla never calls `Random.InitState` or `Random.state`, so the sequence is already
  per-launch random; a private managed RNG at sim sites changes no saved state. [code: grep, no matches]
- `Util.KDestroyGameObject` → `TracesExtesions.DeleteObject`: `Trigger(1502190696)`, unregister from
  `CellChangeMonitor`, then `Object.Destroy`. [code: FP/TracesExtesions.cs]
- `Storage.Store` sets `transform.parent` and toggles `enabled` on stored items' components. [code: AC/Storage.cs]
- Only three classes implement `OnTransformParentChanged`, all UI: `ImageAspectRatioFitter`,
  `RawImageAspectRatioFitter`, `MotdBox_ImageButtonLayoutElement`. [code]
- Static census of sim-side sites left synchronous after all treatments: `GetComponentInChildren` 80,
  `Transform.GetChild`/`childCount` 73, `StartCoroutine` 33, `AddComponent` 22, `Instantiate` 12. Their frequency is
  unmeasured. [report: 1B §4]
- Lazy singletons that call `Resources.Load` on first use (`GameAudioSheets.Get`, `ProgressBarsConfig.Instance`,
  `Db.Get`, `AudioMixerSnapshots.Get`) and `TuningData<T>` must be touched once on the main thread before any worker
  can use them. [report: DES §2.2]
- `Object.FindAnyObjectByType<T>()` / `FindObjectOfType` scan every object: one call took 473-483 ms in a single frame
  on a ~71k-object colony (a layout call for the save overlay). Never call them at run time in a colony; get singletons
  from a game reference instead (e.g. the save indicator is `Game.Instance.activateActiveCB.Target`, registered by
  `SaveActive`: 0.1 ms). [measured: reports/test2-builds-2-3.md D3, 744825]
- Never read `SystemInfo.processorCount` (or `CPUBudget.coreCount`, which reads it) in a MonoBehaviour constructor or
  field initialiser: Unity 6000.3 throws "GetProcessorCount is not allowed to be called from a MonoBehaviour
  constructor". Read it once at mod load (see the pitfall list). [report: perf-mod-techniques.md §4 #13]

## 5. Thread identity in game code

- `Game.IsOnMainThread()` compares `Thread.CurrentThread` with `Game.MainThread`, a `static readonly` captured when
  the `Game` type initialises. [code: AC/Game.cs IsOnMainThread]
- Callers [code]:
  - `DevOnly.Assert(Game.IsOnMainThread(), …)` in `ScenePartitioner.Insert/Withdraw/Remove`, `NavGrid` (static
    `dirtyCellsSwapBuffer`), `Navigator` (`IApproachable.GetOffsets`), `OffsetTracker.GetOffsets` (2).
    `DevOnly.Assert` is `[Conditional("DEVELOPMENT_BUILD")]`/`[Conditional("UNITY_EDITOR")]` → Klei
    `Debug.Assert`, so it exists only in assemblies compiled as development builds, which the U60 public_testing
    builds were. **The released build is not:** in the 763796 decompile no `DevOnly.Assert(Game.IsOnMainThread())`
    call is left (the only `IsOnMainThread()` callers are `Chore.cs` and `FetchManager.cs` below), so nothing in game
    code stops a worker from entering these methods; `OffsetTracker.GetOffsets` keeps its own `Debug.Assert` on
    `isExecutingWithinJob`. [code: FP/DevOnly.cs; grep of the 763796 decompile, 2026-11-26]
  - `Chore.Precondition.Context.DoPreconditions`: off the main thread, preconditions without
    `canExecuteOnAnyThread` are skipped and `skippedPreconditions` is set. [code: AC/Chore.cs]
  - `FetchManager.UpdateOffsetTables.Run`: on the main thread it updates the tables; on a worker it only collects
    pickupables whose offsets fail validation. [code: AC/FetchManager.cs]
- `TuningSystem.main_thread` is set in `Global`; `TuningSystem.Load` adds `Application.dataPath/Tuning.json` only on
  that thread. A `TuningData<T>.Get()` that first loads on a worker reads a different file set. [code:
  FP/TuningSystem.cs Load, AC/Global.cs]
- `DlcManager.IsMainThread` is a `[ThreadStatic] static readonly bool = true`: the initializer runs only on the thread
  that initialises the type, so other threads read false. Used only in editor checks. [code: FP/DlcManager.cs]
- `CPUBudget.coreCount` reads `TuningData` and `SystemInfo.processorCount` on every call. [code: FP/CPUBudget.cs]
- If you run game code on another thread **while the main thread is provably parked**, redirect `IsOnMainThread` to
  "owner thread" and re-JIT its callers (a one-liner Mono may inline); the asserts protect game statics against
  concurrent use, which exclusivity satisfies. [report: S0 §0; DES §4.6]

## 6. Logging and the crash reporter off the main thread

- `KCrashReporter.OnEnable` subscribes `HandleLog` to `Application.logMessageReceived`, never to
  `logMessageReceivedThreaded`. `HandleLog` acts only on `LogType.Error` and `LogType.Exception`. Unity raises
  `logMessageReceived` only for main-thread logs, so an error or assert on your thread is written to Player.log but
  does **not** pause the game or show the crash screen. [code: AC/KCrashReporter.cs; Unity behaviour from DES §4.5,
  not re-checked]
- To surface errors: catch at the thread body, capture with `ExceptionDispatchInfo`, re-log on the main thread.
  An unhandled exception escaping a Mono thread terminates the process. [report: DES §4.5]
- `JobManager` workers catch exceptions, add them to a per-worker list, set the static `errorOccured`, call
  `Debugger.Break()`; after the join `Run` calls `Debug.LogError` for every stored exception on the calling thread.
  Neither the flag nor the lists are ever cleared, so **every later `Run` re-logs all earlier worker exceptions**.
  [code: FP/JobManager.cs WorkerThread.Run, Run]

## 7. SimDLL from another thread

- `SimMessages.*` build a struct on the stack and call the P/Invoke `Sim.SIM_HandleMessage`; there is no Unity call and
  no managed thread check on that path. [report: S0 §3, read SimMessages.cs/Sim.cs]
- Measured: a worker sent +521 kJ to a dupe's element chunk (310.15 → 315.15 K, reverted exactly from the main thread)
  in 120 µs including the hand-off; `CreatureSimTemperatureTransfer` sent `ModifyElementChunkEnergy` from the worker
  19,436 times without error. **Only one thread called SimDLL at a time** (main parked). [measured: S0R §3.3]
- SimDLL has its own threads (a "SimThread", ConcRT schedulers, SRW locks) and no visible caller-thread check. Only
  `PrepareGameData` and two `ConduitTemperatureManager_*` calls return values used during play; other messages are
  fire-and-forget, applied at the next step. [report: DES §4.3, DLL strings and Sim.cs]
- Not tested: two threads calling SimDLL concurrently. Keep calls serialised.

## 8. JobManager facts that matter for off-thread game code

The pool itself (thread count, priority, round trip, not re-entrant) is described in performance-and-threading.md.
Additional verified details [code: FP/JobManager.cs, FP/GlobalJobManager.cs, FP/WorkItemCollection*.cs]:

- Workers are `KWorker0..N−2` with **thread indices 1..N−1**; the calling thread is index 0
  (`GlobalJobManager.MainThreadIndex`); `ThreadCount` = workers + 1 = `CPUBudget.coreCount`.
- Work is not chunked by the pool: each `DoNextWorkItem` claims **one item** with `Interlocked.Increment`. The
  caller decides the split by how many items it adds.
- `WorkItemCollection<TItem, TShared>` copies the struct item out, runs it, and writes it back to the list, so
  results live in the item. `WorkItemCollectionWithThreadContext` passes `threadContexts[threadIndex]`: per-thread
  scratch must have `ThreadCount` entries, and any private pool that reuses these collections must not be wider.
- With one core (or `runSingleThreaded`) `Run` executes items inline at index 0.
- A second, private `JobManager` instance is the only safe way for a non-main thread to fork-join; it spawns its
  own N−1 threads on first use. [report: S0 §2.4; DES §4.2]

## 9. Hand-off and marshal costs on Mono

| Operation (Unity 6000.3 Mono, this CPU) | Cost | Source |
|---|---|---|
| Hand a bucket to a parked-main worker and back | in 9-12 µs, out 0.6-10.7 µs (~20 µs) | measured: S0R §3.2 |
| Synchronous marshal of one call to the parked main thread | 2.28 µs seen by the worker, 0.42 µs main-thread service | measured: S0R §3.2 (19,775 round trips) |
| `GlobalJobManager.Run` fork-join, empty | 13-32 µs | performance-and-threading.md |
| Counter bracket (two static calls) per call site | 8.9 ns counting, 2.8 ns idle | measured: S0R §1 |
| Harmony transpile on Mono | 2.5 ms per method (1,432 methods in 3.6 s; worst 125 ms) | measured: S0R §1 |
| `Stopwatch.GetTimestamp` pair | ~20 ns (estimate) | S0R §2.4 |

- Hand-offs are affordable at low rates; per-call marshals are not at volume: the ranch-station scanner bucket would
  have needed ~500 round trips per frame (~1.1 ms/frame). [measured/derived: S0R §3.4]
- A proxy read that misses on every entry is a round trip each time (`Behaviour.enabled` never cached: 43 per bucket
  call doubled its cost). Cache flags with hook invalidation instead. [measured: S0R §3.2]

## 10. Running game code on a worker with proxies

What was tried: the game's own critter-monitor buckets (~8.9 ms/gs, 707 methods) ran on a worker thread while the main
thread was parked, with every main-only Unity call site in their static reach rewritten to a cache proxy or a
synchronous marshal. [report: S0 §2; measured: S0R]

- **Worked**: 300 worker bucket calls, 101,974 entries, every proxy answer compared with live Unity: **0 mismatches**;
  0 asserts, 0 errors, no GC difference in the window. [measured: S0R §3.3]
- **Threw `UnityException`** (caught, entry partly applied, bucket sent back to the main thread) [measured: S0R §3.1;
  code: AC/RanchStation.cs, AC/FixedCapturePoint.cs, *Config.cs]:
  - `RanchStation.Def.IsCritterEligibleToBeRanchedCb`, assigned as lambdas in `RanchStationConfig`,
    `ShearingStationConfig`, `MilkingStationConfig` (and underwater variants) calling `GetSMI<IShearable>()` etc.;
  - `FixedCapturePoint.Def.isAmountStoredOverCapacity`, assigned in `CritterPickUpConfig`,
    `CreatureDeliveryPointConfig`, `FishPickUpConfig`, calling `smi.GetComponent<TreeFilterable>()`.
  Static call graphs miss these: add every delegate stored into a field (6,681 stores in 5,917 fields, 34 `Def`
  fields) and `Subscribe` handlers (917 distinct; +23 % methods with main-only sites) to the reach. [report: 1B §3]
- **Generic boundary**: 74 % of calls from non-generic into generic code were `IStateMachineTarget.get_gameObject`
  (really `Component.gameObject`), 21 % `GetSMI<T>`, 4.5 % `GetComponent<T>`/priority checks; real transitions
  (`GoTo`, `Parameter.Set`) were 0.3 %. [measured: S0R §3.4]
- **Still not modelled** by any static reach: megamorphic virtual calls, reflection, `UnityEvent` listeners,
  coroutines started from sim code, other mods' `ISim*` components and patches. [report: 1B §3; DES §4.8]
- Rule: a worker that runs game code must be the **only** thread running game code at that moment (main parked);
  `[ThreadStatic]` game state is the only difference, and none of the 7 game `[ThreadStatic]`s is on the sim path.
  [report: DES §4.6]

## 11. The whole simulation on another thread (moved)

Moved on 2026-11-18 to **whole-sim-threading.md** (§1 there holds this section's former content: the stage 1b/1c
residual, the fixes and their verification). That file adds the route-7 counting run (transitions run in place), the
real sim thread of stage 2/2b (exact but −23.8 % in its one pair; overlap window ~2.4 ms of engine work) and what a
real win would require. Short version for this file's readers: running Klei's sim code off the main thread exactly is
parked; the cache, purity and write-through techniques of §3 are sound and pay on the main thread (§3.5). Put heavy
feature work in your own data and threads (designing-heavy-features.md §3).

## Not investigated

- Release (non-development) player: read from the binary that the main-thread check is absent (§2); the race itself was
  not provoked in game.
- Concurrent SimDLL calls; Unity calls that are safe while main is parked but not marked thread-safe.
- Per-call native cost of each Unity member in isolation (only aggregates and the cache A/B are measured).
- Lockstep proof of the proxies (V′ = P): not decidable while vanilla itself diverges. (A real sim thread was built
  later: whole-sim-threading.md.)

## Sources

- Decompile (U60): `AC/Game.cs`, `AC/KCrashReporter.cs`, `AC/Chore.cs`, `AC/FetchManager.cs`, `AC/ScenePartitioner.cs`,
  `AC/NavGrid.cs`, `AC/Navigator.cs`, `AC/OffsetTracker.cs`, `AC/RanchStation.cs`, `AC/FixedCapturePoint.cs`,
  `AC/*StationConfig.cs`, `AC/*PickUpConfig.cs`, `AC/Storage.cs`, `AC/FallingWater.cs`, `AC/Global.cs`,
  `FP/JobManager.cs`, `FP/GlobalJobManager.cs`, `FP/CPUBudget.cs`, `FP/WorkItemCollection*.cs`, `FP/DevOnly.cs`,
  `FP/DebugUtil.cs`, `FP/TuningSystem.cs`, `FP/DlcManager.cs`, `FP/TracesExtesions.cs`, `FP/Util.cs`,
  `FP/KMonoBehaviour.cs`.
- Reports (U60): threaded-sim-stage0, threaded-sim-stage0-results, stage1a-unity-caches, threaded-sim-stage1b,
  threaded-sim-stage1b-results, threaded-sim-stage1c, threaded-sim-stage1c-results, threaded-sim-stage1-design,
  test14-caches-subtick, threaded-sim-feasibility; 2026-11-18: non-workshop-routes (§1.1, §3.2),
  threaded-sim-route7-results (icall counts). The §11 sources moved with it to whole-sim-threading.md.
