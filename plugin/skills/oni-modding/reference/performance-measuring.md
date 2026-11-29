# Measuring performance in ONI: method lessons

Build: U60-763612 (test build) for sessions H-L; U60-763796 (released build) for sessions M-O and the feature audit;
U60-764025 (hotfix) for sessions P-Y.
Written: 2026-11-19 from the retired performance project's session reports H-O, the feature-audit plan and results, and
the zoom-out study. Split out of performance-and-threading.md ("Measurement pitfalls" there keeps the older items and
points here), which was past its ~400-line mark.
2026-11-26: sessions P-Y folded in (the speed-3 amplification that explains the launch spread and the in-launch vs
launch-level disagreement, §3 and §9; units, normalisation and counts, §10; placement ruled out, §1; new session traps,
§5; more offline misses, §6); pointers into the retired project removed.
Confidence: high for what was observed (one machine: Ryzen 7 7800X3D, 8 cores / 16 threads, RTX 4080 SUPER, 2560x1440
at 59.95 Hz; the 40-dupe McBenchU60 save; speed 3); the rules drawn from it are judgement, labelled where so.
Read this when: you are about to claim that a mod, a setting or a feature makes ONI faster, or a result disagrees with
another one.
Related: performance-and-threading.md (frame model, budgets, "What paid"), mono-runtime-and-jit.md (JIT and pre-loader
results), main-thread-time.md (sampler; measuring from inside the game), compromise-speedups.md (zoom-out features,
frame pacing), debugging-and-testing.md (harness practice).

Report names in evidence tags refer to the retired project's reports, which are not kept; the numbers are given here.
Abbreviations: SH-SO = sessionH-boot-settings.md, sessionI-rebuilt-mono.md, sessionJ-perfmon-and-preloader.md,
sessionK-llvm-mono.md, sessionM-release-build-first-look.md, sessionN-release-build-stack.md, sessionO-variants-zoom.md;
SP-SY = sessionP-bisect.md, sessionQ-764025.md, sessionR-full-vs-plus.md, sessionS-gc-trade.md,
sessionT-gc-option-b.md, sessionU-gc-load-end.md, sessionV-placement-canvas.md, sessionW-perfmon-v2.md,
sessionX-rejudge.md, sessionY-0.16.0.md; FAP / FAR = feature-audit-plan.md / feature-audit-results.md;
ZP = zoomout-presentation.md.

## Summary

- **Identical launches differ by up to ~18-22 % in fps.** Only conditions alternated within one session, with several
  launches each and a decision rule fixed in advance, count. Absolute levels drift between sessions by as much as the
  effects being measured.
- **M1 (main-thread sim ms per game-second) is steadier than fps**; read it next to fps.
- **Wall ms per game-second is pinned at 1000/speed while the game holds its speed**, so it cannot rank variants that
  all hold speed 3.
- **At speed 3 a main-thread saving moves the frame about 4× its own size** (K = 3.9 ± 0.35 on McBenchU60): a shorter
  frame carries less game time and so less sim and anim work. This explains both the launch spread (a ~2 % CPU
  difference shows as ~8 % in frame time) and why in-launch row savings of under 1 % per feature added up to +8 % fps
  at launch level (§3, §9). [measured: SX §3]
- **Read sim-driven rows in ms per game-second and per-frame rows in ms per frame normalised by untouched rows;**
  then rows agree to ~1 % between launches, against 2-4 % for the raw frame. Work counts (objects and calls per
  game-second) replay to 0.0-0.5 % from the same save at the same time after load. [measured: SW §5b; SX §2]
- **A measuring probe that patches the same methods makes features stand down**, undervaluing them; session O
  removed the probe's patches and reloaded the save inside the session.
- **Offline harness runs on the same machine disturb game sessions** (one launch fell from ~35 to 25 fps).
- **Offline predictions miss, sometimes in sign** (a JIT flag change; the LLVM JIT's size). Decide in game.
- **Benchmark at the zoom people play**, not only fully zoomed out: the default zoom on load is ortho 10, where F is
  about 2-3 ms lower and the zoom-out features do nothing.

## 1. Launch-to-launch noise

| Session | Identical-condition launches | Spread |
|---|---|---|
| H (test build, the performance mod + pre-loader) | 30.2 / 36.9 fps | 22 %; M1 158.2 / 147.5; F 17.4 / 15.1 |
| I (same set-up) | 30.9 / 35.8 fps | about 16 %; with H, 30.2-36.9 (≈ 20 %) |
| J (same set-up, pre-loader arm) | 41.06 / 34.78 / 35.51 fps | **18 % between J1 and J4 on an idle machine at full boost** (4.54-4.62 GHz at every window start) |
| M (released build) | B 34.75 vs E 31.73 (E proved the same JIT state as B) | 8.7 % between identical configurations |

[measured: SH §3; SI; SJ Part 2; SM Q2]

- **What the cause is not.** Machine idle (nothing above 0.15 s CPU in 5 s), no throttling, no background load in J. "The
  first launch is slow" (H, I) did not hold in J, where launch 1 was the fastest. [measured: SH; SJ]
  **CPU placement and clock are ruled out** within a launch (session V, 764025): Windows kept the main thread on the two
  preferred cores (highest `SchedulingClass` in `GetSystemCpuSetInformation`, here cores 0 and 8), about 25 % on each
  logical processor and under 3 % anywhere else, migrating 12-17 times/s; its SMT sibling was busy 15-17 %; effective
  clock 4.72-4.80 GHz (1.7 % spread, from a timed dependent-add chain: `QueryThreadCycleTime` counts invariant-TSC
  cycles and cannot show clocks). All flat while fps drifted 41.2 → 37.0 over the launch; the fastest window had the
  lowest clock. [measured: SV Part 1]
- **What it looks like.** In session W the slow launch (frame +7.7 %) had nearly every CPU-bound managed row 6-12 %
  slower, with the same work counts (0.0-0.5 %), the same colony sizes and the same notification count; GPU/driver-bound
  rows (`FinishFrameRendering` +3.5 %, `PropertyTextures`) barely moved. A per-process speed factor on all main-thread
  managed code, not a phase and not game or UI state. Heap and code layout after the load are the remaining guesses
  [inferred]. Through the speed-3 amplification (§9) a ~1.8 % slower CPU explains the +7.7 %. [measured: SW §5d; SX §3]
- **Later spreads, same method:** session Q, three identical ALL-ON launches 41.76 / 45.34 / 45.46 fps (8.9 %); session R,
  FULL 38.87-41.41; session Y, a whole session 10-20 % slower in every category at once (a machine-wide factor).
  [measured: SQ step 3; SR; SY §4]
- **Sessions drift as much as effects.** The same pre-loader set-up gave ~40 fps in the night sessions F/G, 30-37 in H/I
  and 35-41 in J; the no-pre-loader arm in J (31.7) sat below an older no-flags baseline (34.9). [measured: SJ table]
- **Consequences** (the rules the project ended up with, judgement):
  - alternate conditions in one session (e.g. `L B B L L B`, `P V M P V M P V`), ≥ 3 launches per condition;
  - fix the rule before launching: at least 5 % on the mean **and** separation (every launch of A beats every launch of
    B, or 2 of 3); report "inside noise" when it fails, even if the mean looks good;
  - a setting expected at 1-3 % cannot be seen with a 20 % swing; session H estimated ≥ 4 alternated launches per
    condition and judged it not worth the game time;
  - quote absolute values next to percentages, and compare only with baselines from the same session.

## 2. Which number to read

- **fps** = frames / wall time over the windows; it carries everything, including the noise.
- **M1** (main-thread sim ms per game-second) is the steadier figure. Examples: in session K every LLVM launch had a
  lower M1 than every baseline (worst 138.5 vs best 143.6); in session O M1 separated lean from leanplus in every launch
  (max 139.4 vs min 147.0); in session N the P vs M M1 difference (−4.6 %) fell under the 5 % bar while every P launch
  was still lower. [measured: SK; SO §2; SN]
- **F** (non-sim main-thread ms per frame) tells sim gains from per-frame gains: the LLVM JIT cut F by ~1 ms, so its gain
  was not only in the sim. [measured: SK]
- **W (wall ms per game-second) cannot rank variants that hold speed.** In session O every window ran at 2.99-3.01×, so
  W was 333.0-333.5 ms/gs for lean, leanplus and full alike (+0.06 %), while fps differed by 8 % and M1 by 6 %. The
  driver's rule, written with W as its metric, therefore returned "no demonstrable gain"; the report left the choice
  between W and M1/fps to the planner. Use W only when the game cannot hold its speed. [measured: SO §2]
- **Freeze removers are measured by the worst frame of a forced event**, not by averages: e.g. vanilla's save froze one
  frame for 7.3-8.9 s against a worst frame of 204-496 ms with the background-save stack; a forced conveyor rebuild
  hitch removed 337 ms [154, 520] pooled over 6 + 6 trials (3 + 3 alone left the 95 % CI spanning the 100 ms bar).
  [measured: FAR rows 4, 14]
- **The first window after a load or a patch install carries JIT and compile hitches**; discard a warm-up window
  (session O discarded 20 s; the LLVM JIT still had hitches 60 s after ready). [measured: SO; SK]

## 3. In-launch toggling vs launch-level comparison

**In-launch (feature audit, the performance mod 0.12.1 dev build, 763796, two ≤ 12-min sessions):** a driver inside the mod toggled
each feature or group in ABBA blocks and read the performance monitor's timed rows and the total W per block.
[measured: FAR; design: FAP §2]
- **A/A noise:** σ_block(W) = 2.61 % of W (later runs 0.96-2.77 %, median ≈ 2.5 %). With 10-20 blocks W resolves only
  about ±1.2-1.8 %, so total time cannot decide any single feature at the owner's 0.5 % bar; ±0.5 % needs ~100 blocks.
  Rows have ~10× less absolute noise and bound what a feature can save.
- **Result: every steady-state feature came out at or under ~1.1 % on its own rows** (largest: reachability 1.11 %
  [1.09, 1.12]; rot 0.83 %), and every W CI contained 0. The keep-set check failed: two features' rows summed to
  1.77 % while W's CI was [−1.04, 1.36] % and the sum of all timed rows 0.98 %; savings in a feature's own row were
  partly paid back in other rows (animation −0.53 %, drawing −0.36 % in one group).

**Launch-level (session O, the performance mod 0.13.0 shipping sets, 763796, 3 + 3 + 2 alternated launches, no stand-downs):**
- leanplus (lean + 8 borderline features: reachability skip, rot skip, Unity cache, sim-texture skip, partitioner
  cleanup, two anim-event features, structure-temperature parallel) vs lean: **fps +8.0 %, M1 −6.4 %**, every launch
  separated;
- full (+15 features the audit dropped) vs leanplus: **fps +7.3 %, M1 −1.5 %**, both full launches above every
  leanplus launch (only 2 launches: "consistent with", not proven). [measured: SO §2]

**Why they disagreed (session X, 764025, the performance mod 0.15.1, no probe loaded): the frame amplifies main-thread savings.**
At speed 3 a saving of x ms of a feature's own rows per frame shortens the frame by about 3.9·x (§9). Switching off the
20-feature "local group" added 1.13 ms of own-row time per frame and 4.45 ± 0.37 ms of frame (21.06 → 25.51 ms, 47.5 →
39.2 fps, 2 launches per side); in-launch toggles implied K of 2.8-4.8 per factor. The audit compared each feature's
own-row share against a 0.5 % bar without that factor, and its whole-frame W could not resolve effects (§2). Judged as
K × own-row saving, all 8 "borderline" features were worth 0.9-6.7 % of the frame (performance-and-threading.md "What
paid"). [measured: SX §3-§4]
- Facts that differed between the two set-ups (still true, no longer needed as explanations): the audit used the dev
  build with the probe loaded but ignored, UnityCache in its dev form (90 methods instead of 43), FramePacing in cap
  mode, 2.90-2.94 game-s per s; session O used the shipping sets after an in-process reload (heap about 6.3 GB),
  uncapped, at exactly 3×.
- **Group verdicts across 3 + 3 launches failed for the same reason.** Session Q (group-off bisection, 10 launches) found
  "no demonstrable gain" for every group, though M1 rose 7-13 % in both launches with one group off, 5-10× the ALL-ON
  M1 spread: a single slow ALL-ON launch widened the fps spread to 3.70 fps and the fixed rule failed. Session R
  (FULL vs PLUSONLY, 3 + 3) gave −3.7 % "no gain" for a group that session X put at about +5 % of frame. With a ±4 %
  amplified launch spread, launch-level fps comparisons of a few launches cannot resolve 3-5 % effects. Session R also
  removed features by config switch where O had compiled them out; that difference was never tested on its own.
  [measured: SQ step 3; SR Part 1; SX §4]

## 4. Probe patches make features stand down

- A mod that refuses to run beside foreign patches on its targets (the performance mod checks once per game session) will stand
  features down when a measuring probe patches the same methods. On 763796 with McProbe loaded, **9 the performance mod features
  stood down** (job wake, panel optimisations, partitioner cleanup, pathing, reachability skip, sim-texture skip, suit
  marker cache); without the probe only the GC scheduler stood down. Session N's M and P arms therefore undervalue
  the performance mod. Earlier sessions had 12 stand-downs. [measured: SN Part 2 caveat; SH-SI]
- **How session O avoided it without rebuilding the probe** [measured: SO §1]:
  1. point the probe's drill-down list at an empty file, so no drill-down method is patched;
  2. at ready, paused, remove the probe's timing hooks and counters through its endpoint (`changed=231`);
  3. keep only a light timer on `Game.SimEveryTick`, which no feature watches;
  4. pause and **reload the save in the same process**, so a new mod session runs every check again with no probe patch
     present (reload to ready 30-31 s);
  5. prove it per launch: 0 stand-down lines after the reload and every feature `active` in the status read just before
     quitting.
  Side effect: all numbers come from a second load in one process, the same for every variant.
- **The other route:** the dev build skips owners containing the probe's id in its foreign-patch check, verified from
  the log, not assumed (feature audit). A shipping build must not do this.
- Correctness checks that need the save path (the after-load comparison) also need a run without probe patches on
  `SaveLoader.Save`; session O got one for free after the reload. [measured: SO §4]
- **Leftover probe patches also blind the mod's own monitor:** with the probe's few permanent patches still in place,
  the shipping monitor left `Game.SimEveryTick`, `Game.UnsafeSim200ms`, `ConduitFlow.Sim200ms`,
  `StateMachineUpdater.AdvanceOneSimSubTick` and `Game.LateUpdate` untimed ("another mod patches it"), and the
  Simulation category read 0.03 ms. [measured: SW §5]
- **Best: no probe at all.** Session X compiled a bench driver into a separate build of the mod (excluded from shipping
  builds, verified by a string check on the DLLs): the game loads a save copy through its own `AutoResumeSaveFile`
  kplayerprefs key; the driver waits for the after-load comparison to finish (≥ 3 s), settles 3 s paused, sets vsync 0
  and target −1, snaps the camera (x 285, y 199.6, ortho 20), sets speed 3, unpauses, records N windows (per-window
  feature switches through the mod's own options path), optionally opens and dumps the monitor panel, then calls
  `App.Quit`. Spec passed in one environment variable of the child process. 10 launches: 0 untimed targets, 0
  stand-downs. [measured: SX §1.1]

## 5. Keep the machine quiet, and pin what you install

- **An offline harness on the same machine disturbs game sessions.** In session M an offline Mono harness used about
  one core (6 % of the machine) during three launches; one baseline fell to 24.95 fps, dropping to 16 fps in its last
  window (M1 152 → 168 → 206 ms/gs), against 34.75 fps for the clean baseline. In session J the same harness hit one
  launch of each arm. [measured: SM; SJ]
- **Record other load per window** (per-process CPU deltas) and the effective clock at window start; sessions N and O
  logged "others" per window and refused nothing silently. [measured: SN; SO]
- **Pin builds by hash and install from a private copy.** Another agent rebuilt the dev DLL during session N; the driver
  refused to install the unapproved build (hash check), so one part was not run. The audit and session O copied the
  builds to their results folder first. [measured: SN Part 3; FAR; SO]
- Shut down your own compiler servers before launching (`VBCSCompiler`, `dotnet build-server`). Another session's
  build server started mid-batch in session R; mostly idle (20.5 CPU-s in 15 min), but the launch it overlapped was the
  slowest of its condition. [measured: SR]
- **Check the Steam build id before every launch.** Steam installed 764025 between two launches of a batch (files
  rewritten 1-3 s before a launch that still logged the old build); the later launches ran a different game and a mod
  with per-build tables stood down entirely (decompiling.md "Porting a release hotfix"). [measured: SP "Attempt 2"]
- **Keep the game window in the foreground.** On the test machine a game window behind the terminal ran capped at about
  30 fps (33.6 ms frames); two launches of session Y were invalid for that. [measured: SY §4]
- **Loading a save made with another mod list opens the modal "MOD DIFFERENCES" dialog**, which swallows key presses and
  clicks: the game was never unpaused and no autosave happened. Bench with the mod list the save was made with, or close
  the dialog from code. [measured: SY §5]
- **Schedule windows around the colony's own events:** the timelapse screenshot (one frame of ~500 ms at +99.5 s after
  load on McBenchU60), the cycle-change autosave (the 2 s hold fell inside a recording at +204 s), and the first full
  collection after a load (mono-runtime-and-jit.md §6b). Pair such windows by slot or read the median frame.
  [measured: SX §7; ST]
- **A loaded save changes the player's files** even when nothing is saved: kplayerprefs `GAME_ID` and `NextUniqueID`
  change on every load (restore them), and a colony copy that keeps its name writes the timelapse PNG and the colony
  JSON into the original colony's `RetiredColonies\<name>\` folder (testing-in-the-background.md). [measured: SP; SX §8;
  SY §6]

## 6. Offline predictions vs the game

| Prediction (offline) | In game | Source |
|---|---|---|
| JIT set S3 (S5 without `abcrem,ssa`) faster by +2 to +6 % on host workloads | **4.3 % slower** (wrong sign) | sessionG-s3-vs-s5.md; mono-runtime-and-jit.md |
| LLVM JIT 1.28-1.30× on managed code → frame −7 to −11 % (derated) | +11.2 % fps on debug IL; inside noise on release IL | mono-rebuild-llvm.md |
| clang-cl rebuilt Mono in mini mode −9 % | not visible at session I's noise; no M1 regression | SI |
| Zoom-out anim upload deferral −0.25 ms F | F higher by 0.08-0.09 ms in both pairs | SO §5; compromise-speedups.md |
| Inline-limit gain should shrink on release IL | the whole pre-loader layer still +10.2 % (split not measured) | SN |
| Non-incremental GC + one collection per autosave: +2 to +10 % fps | **+13.3 %** (3 vs 3) and **+17.3 %** (2 vs 2), M1 −6 to −7 % (underestimated) | SS; ST; mono-runtime-and-jit.md §6b |
| Fingerprint check on an unknown build: 90-140 ms at load (CoreCLR, Harmony warm-up included) | 2.3 ms on Mono in game | SQ; decompiling.md |
| Nested canvases for the dirty parts of the overlay canvas: +1 to +3 % | canvas phase −0.03 to −0.10 ms, F higher in 2 of 3 pairs: no gain | SV Part 2; performance-and-threading.md |
| Main thread pinned to a preferred core with its SMT sibling kept free: 0 to +4 % | **worse** in 4 of 4 pairs (F +0.16 to +1.04 ms, fps −3 to −10 %) | SV Part 1 |
| Zoom-out shading textures every 2nd frame alone (session O's −0.3 to −0.8 ms came with the upload throttle also on) | F lower in only 2 of 4 pairs | SR Part 2; compromise-speedups.md |

- The project's structural estimates ran 1.5-7× optimistic; its rule is to halve predicted gains and keep predicted
  losses as they are. Presentation estimates were derated harder (× 0.4) after features predicted at −1.2 to −2.3 ms
  measured +1.5 to +1.9 ms. [report: overlap-rework-study.md §4; compromise-menu.md §6]
- Host workloads miss engine-bound code, start-up code (the LLVM bug killed the game at the first scene load, which no
  workload ran) and start-up cost (17× compile cost became +108 s of boot).

## 7. Zoom, speed and display

- **Default zoom when a colony loads is ortho 10**, not ortho 20 (the maximum zoom-out most project numbers use).
  [measured: SO §3]
- Same launch, zoom features off: **F 10.0 ms at ortho 10 vs 12.1-12.9 ms at ortho 20**; earlier builds measured about
  −2.0 to −2.5 ms at play zoom. Sim cost (M1) does not scale with the view; anim uploads, draw submission,
  `PropertyTextures` area, ground chunks and status icons do. [measured: SO §5; ZP §4]
- The owner's targets (45 fps at speed 3, 60 at speed 2) were met at the default zoom by the leanplus set and missed
  zoomed out (table in performance-and-threading.md, "Released build 763796"). A feature that only helps zoomed out
  should be judged at both zooms; the zoom-out features were inactive at play zoom by design and showed no consistent
  gain when forced on there. [measured: SO §3, §5]
- **Display state matters:** the owner's game runs with vsync on a 59.95 Hz display, so measured "uncapped" fps above
  60 means "target met". vsync vs a 60 cap without vsync, same launch: 42.1 vs 45.5 fps, p99 37.7 vs 30.8 ms, M1
  unchanged (3 of 3 pairs). Adaptive sync cannot be detected from inside the game, and the cap can tear. [measured: SO §6]

## 8. A session checklist (judgement, from the above)

1. Record the starting state (hashes of the player, Mono, mods, `boot.config`, config files) and restore it byte-exact.
2. Copy every build to install into a private folder and check its hash before each launch.
3. Clear `MONO_*` and mod-specific variables in a throw-away child shell; set per condition; prove the JIT state per
   launch (Player.log line where it exists, the mod's own line, or a code-size probe: mono-runtime-and-jit.md §1b).
4. Check stand-downs after every load; remove probe patches or reload so that none remain.
5. Alternate conditions, ≥ 3 launches each, warm-up window discarded, 3 × 20 s windows, pause before quitting.
6. Log other CPU load per window; nothing else builds or runs harnesses during launches.
7. Fix the decision rule in advance; report fps, M1 and F with spreads; call a failure "inside noise".
8. Measure at the zoom and speed players use as well as the worst case.
9. Check the Steam build id and that the game window is in the foreground before every launch; restore kplayerprefs
   keys and the colony's `RetiredColonies` folder after every load.
10. To judge features, prefer in-launch toggles read through rows and counts (§10) and convert with K (§9); use
    launch-level fps only as a sanity check.

## 9. The speed amplification (why small main-thread savings move the frame ~4×)

[measured and fitted: SX §3, McBenchU60, 764025, speed 3, ortho 20, uncapped]
- **Model.** At speed s a frame of F ms carries s·F/1000 game-seconds. Let a = per-frame work that does not depend on
  how much game time the frame carries, S = sim work per game-second (scheduler buckets, `Sim200ms`), E = per-frame work
  that grows with game time per frame (animation advance, `World.LateUpdate`, `CellChangeMonitor`, `GameScheduler`).
  Then F = a + F·(S+E)·s/1000, so **F = a / (1 − (S+E)·s/1000)**, and any main-thread saving changes the frame by
  **K = 1 / (1 − (S+E)·s/1000)** times its own size.
- **Fitted at speed 3** from two configurations: a ≈ 4.9 ms, S+E ≈ 255 ms/gs, K ≈ 4.3. Measured directly: 4.45 ± 0.37 ms
  of frame for 1.133 ms of own-row savings, **K = 3.93 ± 0.35**; another pair gave ≈ 3.9. Use K = 3.9 (range 3.0-4.3).
  At speed 2 K ≈ 1.6, at speed 1 ≈ 1.35, so every frame percentage shrinks 2.4-3×; the ranking of features does not
  change.
- **Evidence that per-frame work grows with game time per frame:** speed 2 against speed 3 in one launch lowered
  per-frame rows by 10-46 % (`KBatchedAnimUpdater` −16 %, `World.LateUpdate` −15 %, canvases −15 %, `CellChangeMonitor`
  −32 %, `GameScheduler` −46 %).
- **Relation to the older frame model** (`fps ≈ (1000 − speed·M1)/F`, performance-and-threading.md): it counts only the
  sim (M1) as proportional to game time, which gives ×1.85 on McBench. Counting E as well gives ~4.
- **Consequences:** a uniform CPU slowdown ε changes the frame by ≈ 4.3 ε (§1: W2's +7.7 % frame ≈ 1.8 % slower CPU);
  a feature that saves 0.1 ms of its own rows per frame at speed 3 is worth ~0.4 ms of frame (~2 % at 21 ms); judging
  features by their own-row share against a 0.5 % bar undervalues them about 4× at speed 3.

## 10. Units, normalisation and counts (monitor recordings)

From the performance monitor v2 recordings (main-thread-time.md §8: a full partition of the frame, timed rows, work
counts, JSON per recording). [measured: SW §5-§6; SX §1.3, §2]
- **Two kinds of rows.** Sim-driven rows (scheduler buckets, `Sim200ms` hooks; calls per game-second steady across fps)
  belong in **ms per game-second**: the sum of untouched sim rows varied 0.6-1.0 % between launches (paired by slot).
  Per-frame rows (rendering, animation, canvases, render-every-tick hooks) belong in **ms per frame**, divided by the sum
  of untouched per-frame rows of the same recording: the large ones then vary 0.5-1.6 % (raw: 2-5 %). The raw frame
  varied 1.9-4.4 %. GPU/driver-bound rows (`PropertyTextures`, `KScreenManager`) do not follow the CPU and are used raw;
  behaviour-driven rows (Rottable, chore buckets, `Sublimates`, colliders) stay at 2-9 %.
- **Trap:** ms per game-second of a big phase looks steady by construction: at speed 3 the whole frame time per
  game-second is 333 ms whatever the fps. Use it only for sim-driven rows.
- **Counts replay.** The sim runs almost identically from the same save, so counts at the same time after load ("slot
  k" of each launch) agree across launches: scheduler-fixed calls (any SIM bucket's calls per game-second, `Sim200ms`
  at 5.00/gs) 0.01-0.05 %; objects per game-second of buckets with a stable population 0.01-0.5 %; mod work counters of
  fixed work 0.1-0.5 %; duplicant-chore buckets 0.3-3.6 %; colliders and sublimates 4-9 % (item and debris populations
  do not replay). Within one launch, event-driven counts vary 3-13 % from minute to minute (day cycle), so compare slot
  k with slot k, never minute 1 with minute 3. Per-frame counts read per game-second carry the fps noise (3-4 %); judge
  them per frame. Anything that reads gas next to storages does not replay (the native gas sim is not bit-exact
  between launches, PITFALLS.md #122): a rot-skip feature's vanilla share varied 9-32 % paired.
- **What can be resolved.** Counts: ~0.5 % for sim-driven work, ~0.1 % for scheduler-fixed calls, 2-4 % for duplicant
  behaviour, ~10 % for colliders and sublimates, across launches. Ms inside one launch, consecutive 60 s recordings:
  big phases 0.3-1.3 % CV, single rows 1-4 % (behaviour rows 10-20 %); 3 alternated pairs resolve about 1-2 % of a big
  phase and 3-5 % of a row. Ms across launches: CV 3-8 % on everything; standard error ≈ 5 %/√N, so about 6 launches
  per side for a 3 % frame effect. Below ~0.1 ms (0.5 % of the frame) ms cannot judge a feature in any design tried.
- **A feature's saving = counts skipped × cost per operation.** Cost per operation is steady inside a launch (Require
  Inputs ms per 1,000 objects 0.18 % CV, reachability 0.57 %) and carries the launch factor between launches, which
  cancels when both arms are measured in the same launch.
- **In-launch toggle design that worked:** 8 recordings per launch in a drift-balanced order, the second launch of a
  pair mirrored; least squares with a per-launch intercept and a per-launch linear drift term; report mean and median
  frame (the median is robust to the timelapse or GC hitch); a 2^(4−1) fractional design for four factors. Residual
  noise was still 1.3-3.7 % of the frame per recording (warm-up drift, timelapse hitch, a full collection, an autosave).
  Launch-level configurations: 2 launches each, unpause, 30 s delay, then 3 × 45 s recordings with a 2 s gap, slot k
  compared with slot k. [measured: SX §1.2, §11]

## 11. More traps (older sessions, still valid)

- **A stop-the-world collection is charged to whatever section was running.** On 744825 each 1.35-1.6 s collection
  added +8-10 ms/gs to one random section in that window. Drop windows containing a collection, compare only when two
  windows agree, or hold the collector off during capture (~150 MB/min heap growth is harmless for 2 min). On U60 the
  final incremental step (236-336 ms) does the same at a smaller scale. [measured: phase2c-g1-g8.md §B]
- **In-launch toggling rules:** switch only in a `WaitForEndOfFrame` coroutine, never during a save, through each
  feature's own enable/disable path. The OFF arm is not vanilla (the prefix still runs and returns early), so confirm
  near-threshold keeps with a launch-level pair; an exact speed-up cannot save more than the OFF cost of the rows it
  patches. Per-system A/B (flip every N runs, ≥ 10 runs per phase for 200 ms systems) is valid only for features whose
  results are identical either way. [report: feature-audit-plan.md §2.3-2.6; perfmon-port.md §9]
- **Under Moono** external present-based meters cannot see main-thread freezes (the last frame repeats), and the
  zero-time `UnsafeSim200ms(0)` stutter shows only above ~60 fps at speed 1 or ~180 fps at speed 3
  (running-under-moono.md §5-6).
- **On the original player a colony loaded from the main menu is one frame** (McBenchU60 copy: one 46.7 s frame,
  764025), so a monitor that counts loading frames or waits for "the frames after the colony appears" sees a single
  huge frame. Under Moono the same load spans many frames (18-19 s, plus a 3-5 s first pass over the colony).
  [measured: mod-perf-port.md original-game test and stage 2]
- **A player-facing stutter count needs one definition, used everywhere.** A Moono performance window first showed
  "107 a minute" and "10 a minute" side by side: three counters differed in whether paused frames, loading frames and
  unclassified frames counted, and divided by colony time including pauses. What held up: a stutter is a frame of
  unpaused colony play, outside loading, ≥ 20 ms and ≥ 2× the running median, < 100 ms, after a normal frame; count it
  once and let every view read the same flags; rates per second of play. Treat as loading everything up to the first
  frame under 50 ms after the colony arrives (or the first with game time, max 10 s); keep "first frames after loading"
  (the first frame with game time and the first that runs the 200 ms step, ~0.3 s with 12 sub-ticks) out of play's
  numbers. Under vsync, count a frame only from 1.75 refresh periods (a frame shown twice always counts, one never).
  Classify causes from game state (no sub-tick but time added = waiting for SimDLL's step; host JIT ≥ half the excess =
  compiling), and leave the rest "unknown" rather than guess; show "Measuring…" instead of extrapolating a per-minute rate
  from 2-3 s. [measured: Moono fork performance window rounds 2-4, McBench, 2026-11-20/21]

## Sources

- Reports (retired project, not kept): sessionH-boot-settings, sessionI-rebuilt-mono, sessionJ-perfmon-and-preloader,
  sessionK-llvm-mono, sessionM-release-build-first-look, sessionN-release-build-stack, feature-audit-plan (§2),
  feature-audit-results, sessionO-variants-zoom, zoomout-presentation (§4), overlap-rework-study (§4 derating),
  compromise-menu (§6), sessionG-s3-vs-s5; 2026-11-26: sessionP-bisect, sessionQ-764025, sessionR-full-vs-plus,
  sessionS-gc-trade, sessionT-gc-option-b, sessionU-gc-load-end, sessionV-placement-canvas, sessionW-perfmon-v2,
  sessionX-rejudge, sessionY-0.16.0.
- The session drivers were PowerShell scripts that installed a hash-checked build into the game's `mods\Dev`, wrote the
  launch environment into a child process, started `OxygenNotIncluded.exe` directly, drove a probe mod over loopback,
  and restored and hash-checked every touched file afterwards (debugging-and-testing.md, testing-in-the-background.md
  for the current harness). Not kept.
