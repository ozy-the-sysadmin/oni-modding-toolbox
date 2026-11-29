# Compromise speedups: what may be given up, and what it buys

Build: U60-763796 (released build) for the study's code reading and the session O measurements; older numbers it
relies on come from U60-763325/763612 test builds (debug IL) and are marked so.
Written: 2026-11-19 from the retired performance project's reports `compromise-menu.md`, `zoomout-presentation.md`,
`sessionO-variants-zoom.md` (§3, §5, §6) and `prune-build.md`. 2026-11-26: ZoomPropTex measured alone on 764025
(sessionR-full-vs-plus.md Part 2: not confirmed, §4); vsync quantisation corrected (§3); pointers into the retired
project removed.
Confidence: medium. The rule and the exclusion list are firm; most gains are estimates (labelled), derated as the
project does; the zoom-out features and frame pacing were measured in one launch each.
Read this when: you want more fps than exact optimisation gives and are deciding what a performance mod may change, or
you plan a "zoomed-out" or reduced-rate presentation mode.
Related: kanim-and-rendering.md (the kanim pipeline, chunks, uploads), performance-and-threading.md (frame model, "What
paid"), performance-measuring.md (how these were measured), frame-loop-and-scheduler.md (sim vs render rates),
duplicants-brains-chores.md (`BrainScheduler` cadence).

Report names in evidence tags refer to the retired project's reports, which are not kept; the numbers are given here.
Abbreviations: CM = compromise-menu.md, ZP = zoomout-presentation.md, SO = sessionO-variants-zoom.md, SR =
sessionR-full-vs-plus.md.

## Summary

- **The owner's rule:** never change real mechanisms (heat transfer and the like); everyone's contraptions must work as
  before; the rest case by case. Applied as a hard filter, anything that can change the behaviour or **timing** of
  player-built machinery is out, and camera- or world-dependent simulation is suspect by nature (a contraption must
  behave the same whether or not anyone looks at it). [report: CM "The owner's rule"]
- **Under that rule compromises give little:** the provably invisible tier was estimated at ≈ +3.5 fps at speed 3
  zoomed out (35.5 → ≈ 39, derated), and 60 fps at speed 3 is not reachable by compromises. The binding limit is F (the
  per-frame work), not the sim. [estimate: CM §0]
- **The honest 60-fps option is a speed governor**: hold a target frame rate by letting game speed sag, which every
  contraption already tolerates because vanilla offers speeds 1-3. [estimate: CM §5]
- **Earlier presentation shortcuts lost because they decided per object in the hot path**, while the upload cost
  follows the number of dirty **batches**, not sprites. A redesign decides once per batch set per frame. [measured: ZP §1]
- **Measured (session O, one launch):** with both zoom-out throttles on, F fell by 0.3-0.8 ms at ortho 20 in 4 of 4
  pairs; the anim-upload throttle alone gave nothing (F +0.08-0.09 ms); neither does anything at the default zoom.
  **Session R (764025) measured the shading-texture throttle alone: F lower in only 2 of 4 pairs**, so the session O
  gain is not attributable to it and not confirmed. [measured: SO §5; SR Part 2]
  Capping at the refresh rate instead of vsync gave +8.1 % fps and p99 37.7 → 30.8 ms. [measured: SO §5-§6]
- **Baseline caution:** the study's 35.5 fps baseline predates the pre-loader on the released build; session N then
  measured 44.0 fps zoomed out with the performance mod and the pre-loader, and session O found the targets met at the default zoom
  with the leanplus set. The arithmetic below is still the method; redo it from current numbers.

## 1. Excluded by the rule (no further design work)

| Idea | Why it breaks the rule |
|---|---|
| Coarse ticking of unviewed worlds (built in the project, never run) | world-dependent sim; critter, plant and building-input timing; larger sublimation puffs |
| Off-camera level of detail on the viewed world (critters, plants, buildings) | camera-dependent sim; ranch, egg, drop and harvest timing |
| Half-rate animation clocks when zoomed out | animation completion events drive building work cycles and doors (whole-sim-threading.md §5b) |
| Threshold-class building checks at half rate (Require Inputs, Ranch Station, turbines) | building operation timing |
| Every-tick group at one run per frame (a larger SubTick) | sensor and pressure-plate timing up to 4/60 game-s |
| Brain cadence below vanilla's range (~6 per game-s); halved critter brains | outside what vanilla produces at playable fps |
| Lower-rate pipe, conveyor or logic ticks with scaled quantities | flow rates, packet timing, logic timing |
| Coarsening element converters (`ConvertMass` ignores dt) | output rates |
| Third-party "no splash" (moves and deletes CO2), radiation, power-order, logic-signal, structure-temperature and critter-feeding shortcuts | gas sim, radiation, power order, logic, heat, feeding |
| Cached paths / fast reachability with staleness | stale reachability changes delivery timing to machines |
| Idle-move reducers | critter positions depend on the camera |

[report: CM §4; third-party mod settings named by function only]

## 2. What remains: the recommended tier ("you won't see it, and no contraption can tell")

| Candidate | Player notices | Contraption? | Gain (derated estimate at the study's baseline) |
|---|---|---|---|
| Frame pacing: cap at refresh (or adaptive) instead of forced vsync | possible tear line while panning without adaptive sync | **no, provably**: only when frames are presented | F ≈ −0.9 ms, ≈ +2 fps (measured +9-19 % zoomed out on test builds, taken as +6 %); **session O: +8.1 %** |
| Pipe and rail contents drawn at 15-20 Hz when zoomed out | packets step instead of glide | no: drawing reads flow state, writes only meshes and stored items' transforms; must not trigger cell-change events | F −0.15 ms |
| Gas/liquid/temperature shading every 2nd frame when zoomed out | shading lags one frame | no: GPU textures only, the sim never reads them | F −0.1 ms; **built as ZoomPropTex: −0.3 to −0.8 ms together with the upload throttle; alone, not confirmed** (§4) |
| Interface refresh at 10 Hz (status icons, priority numbers, hover card, meters) | up to 0.1 s late | no, if limited to display; exclude side screens whose refresh writes settings and logic screens | F −0.15 ms |
| Sound managers at 5 Hz | nothing audible in practice | no: audio only | F −0.06 ms (only 0.12 ms on the test save) |
| Decorative effects' renderers hidden when zoomed out (never their gas deposition) | small effects missing | no, if every effect's sim side runs | F −0.1 ms |
| **Speed governor** (§3) | colony runs below the chosen speed under load, with a label | no, within vanilla's range (floor 1×) | holds the target by construction; the cost is speed |

Combined (all but the governor): F 15.9 → 14.4 ms, M1 unchanged ⇒ ≈ 39 fps at speed 3 (≈ 41 not derated), ≈ 49 at
speed 2 [estimate: CM §3].

**Case by case (owner's approval):**
- **Brain cadence on game time** (round-robin re-plans fixed at ~10 per game-s, vanilla's cadence at 30 fps, speed 3;
  the priority queue still served at once): idle Duplicants pick up new errands at today's pace instead of a 60-fps
  pace. Indirectly affects door and pressure-plate timing, but vanilla's cadence is already per frame and so differs
  between players' machines; this setting is one vanilla produces at 30 fps. Est. +0.7 to +1.3 fps.
- **SubTick** (every-tick group about twice per frame with merged dt): M1 −3.5 ms/gs measured (≈ +1 fps at speed 3,
  nothing at speed 2), but critters arrived one sub-tick early from float rounding and sensors see positions up to
  3/60 game-s old. Retired from the performance mod 0.13.

**What the performance mod already had and why it stays off:** AnimLod, AnimOffView, BatchCull and AtlasApplyOnce measured slower
(§4); BrainBudget buys reaction time at −15 to −29 % fps on the 122-dupe colony; PipeClock is a smoothness fix with no
speed gain; NavValidate's gain was inside noise. All are retired from the 0.13 builds. [report: CM §2; prune-build.md §1]

## 3. Arithmetic: why F binds, and the governor

Frame model `fps = (1000 − speed·M1) / F` (performance-and-threading.md).
- At the study's baseline (M1 145 ms/gs, F 15.9 ms): −1 ms of F ≈ **+2.2 fps**; −1 ms/gs of M1 ≈ **+0.19 fps**. One ms
  of F is worth about 12 ms/gs of sim. [derived: CM §1]
- 60 fps at speed 3 needs **F ≤ (1000 − 3·M1)/60**: 9.2 ms at M1 145, still only 11.9 ms if M1 fell to 95. With zero sim
  the cap is 1000/F ≈ 63 fps. [derived: CM §0]
- **Speed governor:** the speed that holds a target is `s = (1000 − target·F) / M1`.

  | Starting point | F | M1 | s for 60 fps | s for 50 fps | s for 45 fps | fps at speed 3 |
  |---|---|---|---|---|---|---|
  | Study baseline | 15.9 | 145 | 0.32 | 1.41 | 1.96 | 35.5 |
  | + recommended tier | 14.4 | 145 | 0.94 | 1.93 | 2.43 | 39 |
  | + case-by-case items | 14.1 | 142 | 1.08 | 2.08 | 2.57 | 40.5 |

  So 45 fps costs speed 3 → about 2.4×, 60 fps about 0.9× (below speed 1: a setting for people who want smoothness
  above all, not a default). Implementation sketch: a timer around `Game.SimEveryTick`, smoothing, `Time.timeScale =
  min(selected, s)`, hooks on `SpeedControlScreen` so pause and modal screens keep working, a floor at 1× so every
  state is one vanilla can produce. **It wants a refresh cap instead of vsync:** the study assumed vsync quantises
  frame times to 16.7 / 33.3 ms and would make the controller oscillate. Measured on U60, the game's vsync does not
  quantise below 60 fps (Unity waits for the previous present at the start of a frame: starts shift, lengths do not
  step; 14-18 % of frames within ±1.5 ms of a vblank multiple vs 18 % for a uniform spread), but it widens intervals
  (p99 37 → 48 ms) and costs ~12 % fps between 30 and 60 fps, so the cap is still the better base. Not built.
  [estimate: CM §3, §5; measured: vsync-measurement.md §1-2, U60-763325]
- Stacking: the tier items act on different per-frame work and stack; the brain-cadence item grows as fps rises,
  SubTick shrinks; brain cadence and BrainBudget pull in opposite directions. Derating used: measured gains × 0.66-1,
  engineering estimates × 0.5, presentation estimates × 0.4. [report: CM §6]

## 4. Presentation shortcuts: why the first ones lost, what the redesign measured

**Why the four earlier features lost** (test build 763325, ortho 20, speed 3) [measured: ZP §1, citing test 15]:
- **BatchCull** tested camera rectangles against every controller's extent through native transform reads (~1,352 per
  frame): culled 26 % of draws but `Render` went 0.77 → 1.55 ms, and the saving landed mostly on the render thread,
  which does not limit the frame.
- **AnimOffView** deferred 72 % of sprite uploads but `KAnimBatch.UpdateDirty` fell only 0.751 → 0.549 ms: the cost is
  **8.7 µs per dirty batch** (one `Texture2D.Apply` plus fixed overhead) in both cases, and dirty batches fell only
  86.2 → 63.2 per frame, because a batch with one remaining visible change pays in full. Its test ran ~790 times per
  frame in the hottest loop (+0.24 ms). Net about 0.
- **AnimLod** deferred 8 % of frame changes for F +1.0 ms. **AtlasApplyOnce** skipped 43-47 % of binds, too small to
  resolve.
- All four together had frames over 100 ms in 5 of 10 windows (0 of 10 off), probably from per-frame allocation.

**Design rules that follow:** decide per batch set once per frame (about 400 cheap checks); skip whole batch uploads so
the fixed per-batch cost is what goes; put no code in `UpdateFrame`/`UpdateAnim`; allocate nothing per frame. Gate on
the camera's orthographic size once per frame with hysteresis (on at ≥ 16, off at ≤ 14), never per object, and off
while a timelapse picture is captured. [report: ZP §1, §3]

**What must stay vs may go per frame** (≈ 6 ms of animation and render preparation at ortho 20, test-build numbers,
upper bounds for release IL): ≈ 2.6 ms must stay (animation clocks, `AnimEventManager`, updater housekeeping: their
completion and visibility events drive state machines); ≈ 1.3 ms is upload work nothing reads back (anim uploads 0.75,
the four every-frame shading textures 0.2-0.35, conduit meshes 0.24); ≈ 2 ms is draw submission, which only culling
can thin. Conveyor rail item transforms (0.31 ms) are **unproven**: no one showed that no game code reads them.
[report: ZP §2, readers checked by grep in the 763796 decompile]

**Measured in game** (session O, dev build, one launch, speed 3, uncapped, live toggles) [measured: SO §5]:

| Feature (off by default) | Ortho 20 off/on pairs, ΔF | Other checks | Verdict |
|---|---|---|---|
| ZoomAnimUpload (batch-set uploads every 2nd/3rd frame, staggered, Duplicants exempt, changed batches written at once; deferred 48 % / 64 % of dirty sets) | +0.09, +0.08 ms (worse both times) | off-window drift 12.14 → 12.86 ms exceeded any effect | **fail, keep off** (predicted −0.25 ms) |
| ZoomPropTex (4 every-frame shading textures every 2nd frame; skipped 50-67 % of recomputes) | −0.81, −0.84 (rate 2); −0.32, −0.73 ms (rate 3), all with ZoomAnimUpload also on | M1 unchanged; verify 41 checks, 0 mismatches (anim path only; the texture path has no verify of its own); 0 errors | passed as measured, but see the next row |
| ZoomPropTex alone (session R, 764025, one launch, 20 s windows, live switch) | rate 2: +0.37, +0.23, −0.23; rate 3: −0.25 ms (skipped 2,316 of 4,632 / 3,212 of 4,816 recomputes) | M1 132.9-137.4 in both arms; 0 errors | **fail** (F lower in 2 of 4 pairs); the session O gain needed the upload throttle on as well, or was drift |
| Both, at ortho 10 (default zoom) | default thresholds: active only 13 of 1,487 frames (the zoom-in transition); forced on: +1.10 and −0.16 ms | – | no gain where people play |

## Not investigated

- Every tier item except frame pacing and the two zoom-out features (not built).
- The speed governor; tearing with the refresh cap on a display without adaptive sync (the picture was not checked);
  ZoomPropTex alone with alternated launches (one in-launch run only).
- Per-chunk batch-set culling and conduit mesh throttling (designed, not built).

## Sources

- Reports (retired project, not kept): compromise-menu (offline study, code read in the 763796 decompile, kept at
  `<refs>\game-src-u60-763796\`), zoomout-presentation (offline design; the code, later
  the performance mod 0.13's zoom-out features, is not kept: §4 records the design rules), sessionO-variants-zoom §3, §5-§6,
  sessionR-full-vs-plus Part 2, prune-build §1. Test-build numbers they cite: test15-combined-zoom,
  test14-caches-subtick, test13-nav-and-baselines, brains-stage1, vsync-measurement.
- Third-party ideas (MIT, Peter Han's Fast Track): reduced-rate pipe/rail contents when zoomed out comes from its
  `DisableConduitAnimation=Reduced`; sound managers at 5 Hz from its `ReduceSoundUpdates`. Fast Track settings judged
  NOT presentation-only (they change the sim) and so excluded from a compromise menu: `NoSplash` (moves and deletes
  CO2), `RadiationOpts`, `ENetOpts`, `LogicUpdates`, `FastStructureTemperature`, `CritterConsumers`, `CachePaths` /
  `FastReachability` (stale reachability shifts delivery timing), idle-move reducers (critter positions depend on the
  camera).
