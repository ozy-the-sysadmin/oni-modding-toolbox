# Running and testing a mod under Moono

Written 2026-11-22 from the performance project's Moono sessions (Z to AF: reports `moono-study.md`,
`sessionZ-moono-measure.md`, `moono-perf-window.md`, `moono-perf-window-checklist.md`). Revised 2026-11-26: the
remaining Moono reports folded in (`moono-instrument.md`, `moono-fork-plan.md`, `sessionAA-moono-fork-tests.md`,
`moono-candidates-ported.md`, `sessionAB-moono-stalls.md`, `sessionAC-moono-consolidate.md`, `moono-fork-review.md`,
`moono-upstream-sync-2026-11-25.md`, `moono-upstream-pr-check.md`); the fork retired; pointers into the old project
folder removed (the reports are no longer on disk: what they established is written here). For a session that develops
an ordinary mod (the test mod) and runs it on Moono. Read `testing-in-the-background.md` first:
its rules apply here too.

Tags: [measured] seen in game on this PC, [read] from Moono's code or docs, [unverified] not tested. Report names in
tags are provenance only.

## Summary

- **Moono (oni-moono)** replaces Unity's player and Mono with its own engine on .NET 10 CoreCLR. It runs Klei's
  DLLs from the Steam install unmodified on disk and patches them at load. The owner plays on it since 2026-11-21;
  the performance mod is retired.
- **Mods load the normal way**: same `mods\{Local,Dev,Steam}` folders, same `mods.json`, same `UserMod2`, Harmony
  patches work. The test mod, Airlock Door, True Tiles and Mod Updater load without errors. [measured]
- **It is not the original player.** A mod must still work on the original Unity player (what every other player
  has). Develop and test on Moono in the background, then confirm on the original in a short foreground block.
- Licence: "All rights reserved", public source. Use it, do not copy its code into a mod, do not publish builds.
  Nothing goes to the upstream project (issues, PRs, comments) without the owner's yes.

## 1. Which player

| What | Where | Use it for |
|---|---|---|
| Released player, Workshop install (v2026.11.24.01 on 2026-11-26) | `%LOCALAPPDATA%\oni-moono\versioned\player\<version>\OniMoono.exe`; the version in use is named in `versioned\state\current`; `versioned\OniMoono.exe` is a launcher that stays running beside a child and may update itself | What the owner plays and what the test mod harness runs (newest version folder, started directly so one process is tracked). Each later release installs itself at the next start. |
| Older manual install | `%LOCALAPPDATA%\oni-moono\player\OniMoono.exe` | Gone on 2026-11-26 (only `versioned\` exists); the harness falls back to it if present. |
| Our fork (branch `mccore`: FPS badge, Performance window, vsync row) | archived; clone and build folders removed | Retired 2026-11-25: after v2026.11.24.01 a measured check found nothing in it the release does not do as well (section 7). |

Steam must be running (Moono starts it with `-silent` and waits up to 90 s). The game install is found through
`HKCU\Software\Valve\Steam\SteamPath` -> `libraryfolders.vdf` -> `appmanifest_457140.acf`
(the game's install folder); an install with an update pending is refused. [read]

## 2. Launch options that matter for mod work

All [read] from Moono's `src\OniMoono.Host\Options.cs`; those marked [measured] were used in our sessions.

| Option | Effect |
|---|---|
| `--run-home <dir>` | Redirects Documents, LocalAppData and LocalLow into `<dir>` (PlayerPrefs to `HKCU\Software\OniMoonoTests\<run home>`). The launch never touches the owner's profile, mods list, saves or Player.log: 0 differences after every one of over 70 launches, with the real Steam client. [measured] Put your mod, a `mods.json`, a `kplayerprefs.yaml` and save copies inside it. |
| `--background` | The desktop's mouse and keyboard no longer reach the game; only injected input does, and the window counts as focused (pointer at 0,0 until moved). Use it with every scripted test that injects pointer input: without it, while the game has the foreground, the real cursor's position replaces the injected one (a badge click missed: engine pointer at (96,1244) instead of the injected (960,14)). [measured, sessions AD/AE] |
| `--no-focus` | The window opens without taking focus. [measured] Always pass it with `--background`: a driver that tries to bring the window forward (Alt press + `SetForegroundWindow`) sends Alt key presses to the owner's foreground window (one driver did this 105 times). |
| `--renderer vulkan` | State it explicitly: a start-up killed during Vulkan initialisation leaves `vulkan-start-guard.txt` in the cache folder (`temporaryCachePath\oni-moono\`), and every later launch of that build silently falls back to OpenGL. All of session Z ran on OpenGL this way unnoticed. [measured] Since v2026.11.24.01 a start-up that runs out of video memory also falls back to OpenGL next time. |
| `--vsync-count 0` | No vsync. The game's quality level has `vSyncCount 1` and the game has no vsync option of its own, so on a 60 Hz screen a default launch is held at 60 fps (59.95 Hz screen here). Overrides only the swap interval Moono presents with: `QualitySettings.vSyncCount` still reads the game's value. Also an in-game setting (Moono Tweaks -> General). [measured] |
| `--max-frame-rate N` | Frame cap for the launch (can only lower the cap; the game's own `Application.targetFrameRate` still applies). |
| `--game-tweak none` / `--game-tweak <list>` | Moono's game tweaks off / chosen. `none` gives the game's own code paths: use it when checking that a mod behaves as on the original. **`--game-tweak NAME` alone replaces the default set** (a launch meant to add two tweaks ran with only those two): name the whole set, or use `exact`/`all`. [measured, session AC] |
| `--no-tweaks-menu` | Hides the Moono Tweaks button on the main menu; Moono's mod-overlap list is then not filled. |
| `--splash none`, `--crash-dialog off`, `--log-paths full` | Quieter, script-friendly start. |
| `--input <events>` / `--input-file <file>`, `--capture`, `--frames N` | Injected input and engine screenshots. Screenshots come from the engine, never from the desktop. |
| `--headless` / `--batchmode` | No window, no graphics device, frames paced at 60 Hz unless `Application.targetFrameRate` is raised; no rendering, so no screenshots or timelapse. Their CI uses it on Linux. [read, unverified in game] |
| `--game <dir>` | Explicit install. **Do not use it for tests**: with `--game` Moono does not set `SteamAppId`, and the game's SteamManager quit at start-up. A standalone launch (no `--game`) sets `SteamAppId=457140` in the environment instead of writing `steam_appid.txt`. [measured, session Z] |
| `--log FILE` | Writes the engine log elsewhere. Without it the log is the profile's `Player.log` (inside the run home when one is given); a mod reading `Application.consoleLogPath` expects that file. |
| `--frame-stats`, `--dxgi on|off`, `--gc low-memory` | Diagnostics and engine choices: section 5. |

A standalone start is not synced with Steam Cloud; it syncs at the next start from Steam. [read]

### Where Moono writes [read: Moono docs]

| What | Where (without `--run-home`) |
|---|---|
| Moono Tweaks choices, GC, renderer, vsync (only values differing from defaults) | `%USERPROFILE%\AppData\LocalLow\Klei\Oxygen Not Included\oni-moono\settings.json` |
| Update-check cache (one GitHub API GET every 6 h, can be switched off), load-time history | same folder: `update-check.json`, `load-times.json` |
| Unity PlayerPrefs equivalent (window size, mode) | `...\LocalLow\Klei\Oxygen Not Included\prefs` (a file) |
| Player.log | **the same file as the original player's**; capped at the first 20 MB plus the last ~20 MB |
| Crash dumps | beside Player.log: `crash-*.dmp`, `OniMoono-crash-*.zip` |
| IL-rewrite cache, Vulkan pipeline cache, start guard | `temporaryCachePath\oni-moono\` (`conversions\`, `mod-type-probes\`), `vulkan-pipelines.bin`, `vulkan-start-guard.txt` |
| Saves, mods, `mods.json`, `kplayerprefs.yaml`, RetiredColonies | the normal `Documents\Klei\OxygenNotIncluded\`, written by the game's own code |

Nothing is written into the game folder. Console runs without a run home (e.g. `--check-tweaks`) add files to the
owner's `%TEMP%\Klei\Oxygen Not Included\oni-moono\conversions`: clean those up after such runs. [measured]

## 3. What is different from the original player (for a mod author)

- **Player.log has `[engine]` lines.** At mod load Moono reports what it adapted per DLL, for example
  "mod access: MyMod.dll uses the game's non-public Bottler+Controller; loaded with access checks off",
  "mod missing types: … name types or members their assemblies lack", "mod conversions", "mod stack probes".
  A "missing types" line names members your DLL references that do not exist: fix those, they fail on the original
  too. [measured]
- **How it changes code at load** [read: Moono ARCHITECTURE]: game and mod assemblies are IL-rewritten as they load
  (every unchecked float->int conversion calls a Mono-compatible helper: 672 sites, 501 in Assembly-CSharp; directory
  listings; Thread.Abort; MonoMod's double close). Harmony (the game's own `0Harmony.dll` 2.4.2) is adjusted for CoreCLR:
  a patched method is marked no-inline and callers that had already inlined it are re-JITted. Consequences for a mod:
  - `PatchProcessor.GetOriginalInstructions` and a transpiler see the **rewritten** IL (an extra helper call where the
    IL had a float->int conversion). A mod that fingerprints IL or matches exact instruction sequences can fail under
    Moono only.
  - A mod built against publicized assemblies gets `IgnoresAccessChecksTo` and is loaded from memory, with
    `Assembly.Location` still reporting its file. `Assembly.Load(bytes)` DLLs do not get this.
  - Mono-only calls (`DllImport("mono-2.0-bdwgc.dll")`, `mono_*` APIs) and `UnityEngine.LowLevel.PlayerLoop` /
    `PlayerLoopSystem` (absent; Moono's player loop is internal) throw `DllNotFoundException` / `TypeLoadException` at
    JIT time. Detect Moono first: `Type.GetType("Mono.Runtime") == null` (any CoreCLR), or an assembly named
    `OniMoono.UnityEngine` is loaded.
  - Transpilers on uGUI/TMP code are not supported (clean-room copies); floats round as .NET does, not as Mono, except
    in world generation under the default `exact-worldgen` tweak. Other documented differences: unused particle
    features, square LineRenderer caps, NativeArray out-of-range behaviour.
- **Stand-aside.** Moono's tweaks install before any mod, each under Harmony id `OniMoono.Host.GameTweaks.<name>`.
  At each main menu, after all mods have patched, Moono logs `[Moono] mod overlaps: N (H high, L low, S where the
  tweak steps aside)` and lists them; a tweak that relies on a method a mod patches (some tweaks: any non-postfix
  patch) **leaves that method to the mod for the rest of the session** and logs a table row:
  `<tweak> | <method> | <mod> | prefix|postfix|transpiler | steps aside`. The mod keeps working; the owner loses that
  part of the speed-up. Known case: the test mod's prefix and finalizer on `RetireColonyUtility.SaveColonySummaryData` made
  `background-save` write the colony summary the normal way (100-126 ms more per save on a late-game colony); the
  the test mod no longer patches it. Low overlaps seen with the test mod: `loading-animation` (`LoadingOverlay.Load`),
  `post-load-gc` (`Game.OnSpawn`), `shared-duplicates` (`Workable.OnSpawn`). Check the table after adding a patch on
  anything in the save, load, pathing, pipe/rail, animation or partitioner code, with the tweaks on (with
  `--game-tweak none` or `--no-tweaks-menu` there is nothing to see). Timing hooks (prefix + finalizer on hot methods)
  trip step-asides too, so a profiling mod silently costs Moono's speed for the session. [measured + read]
- **Engine behaviour that matches Unity** [read: Moono source]: Destroy requests made in the update pass run when the
  update pass ends, before LateUpdate; `Component.gameObject` on a destroyed component throws (`ThrowDestroyed`);
  `Awake` is deferred until a GameObject is activated; `Application.logMessageReceived` fires on the main thread only.
- **Engine behaviour that differs** [read]: `GetComponent`/`TryGetComponent` answer from a per-object layout cache
  (about 15x faster than Unity's: caching components in a mod buys nothing here, but still does on the original);
  `UnityEngine.Object ==` is a volatile read of the native pointer (do not rely on it off the main thread: the original
  is not thread-safe); `Input.GetMouseButton*` are managed and patchable; no
  `ScreenCapture.CaptureScreenshotAsTexture` (only `CaptureScreenshot(path)`); `--run-home` does not redirect .NET's
  `Path.GetTempPath()`.
- **No fps cap when unfocused comes from Moono**: the 30 fps cap is the game's `sleepWhenOutOfFocus`
  (`testing-in-the-background.md` §1); Moono delivers `OnApplicationFocus` normally. [measured]
- **Performance numbers do not transfer** (section 5): bench colony at speed 3 about 170 fps on Moono against 37-43 on
  the original; colony load 17.5 s against 40 s. A feature that looks free on Moono may cost visibly on the original.
  Timing claims for a mod must be measured on the original player. [measured, session Z]
- **Saves are interchangeable**: a colony saved under Moono loads in the original (51 s to playable, 0 errors). With
  the default `fast-save-compression` tweak (.NET zlib instead of Ionic) saves are 14-19 % larger (bench: 23.5 against
  19.7 MB); with `--game-tweak none` the same size. Saves of the same loaded state are not byte-identical between
  launches even without tweaks (23,430,117-23,442,266 B): compare saves structurally, never by hash. [measured]
- **Looks**: at 2560x1440, same camera and world, no visible difference in fonts, text sharpness, UI layout, HUD,
  info cards, buildings, gas/liquid rendering or lighting (overlays, particles and timelapse not compared); a few
  mod-specific differences were seen with the test mod. [measured, session Z]
- **Changing resolution at run time** throws a `NullReferenceException` in the game's `KCanvasScaler.OnResize` (a
  destroyed scaler still subscribed to `ScreenResize`) and shows the game's error screen. Use one launch per
  resolution. Not checked on the original. [measured]
- **Game dialogs in test launches.** Steam installs the owner's subscribed workshop mods into the run home at each
  main-menu start, which raises the MOD EVENTS dialog (it blocks every click on the main menu until closed); a
  `mods.json` that differs from the save's raises MOD DIFFERENCES. Handle both in the driver, and delete the workshop
  copies from the run home afterwards. [measured]
- **Memory**: about 0.5-1 GB more working set and about 2 GB less commit than the original on the bench colony
  (10.1-11.0 GB working set against 9.3-10.1 GB). Moono's docs: a late-game colony 11.4-12.5 GB against 14.6 GB. A
  launch with under about 1 GB of free RAM failed at start-up. [measured + read]

## 4. The owner's profile: what a real (non-isolated) launch does

- Without `--run-home` Moono uses the owner's real profile (saves, mods, `mods.json`) and overwrites the same
  Player.log as the original. Settings live in `LocalLow\...\oni-moono\settings.json`. [read]
- On 2026-11-21 the owner's first real launch moved every save in `save_files\McBench` and
  `save_files\McBenchU60` into `cloud_save_files\<steam id>\Ultra Orbit\` (the game's own save migration; logged as
  "Migration / moving"). Cause not established. Saves kept in the owner's local `save_files` may move the same way:
  keep test saves you depend on somewhere else and copy them into the run home. `save_files\ModTest` was not
  moved. [measured]
- Benchmark saves: the owner's cloud folder still has copies (they may have been played since). The pristine spares
  (`McBenchU60.sav`, Ultra Orbit cycle 2181, the one every Moono measurement used) were kept in the performance
  project's folder, which is being deleted. Of the U60 spares, `G0b-jet100.sav` and `G0b-3x.sav` hold test duplicants
  with personalities this build does not have and bring up the game's error screen on load. [measured]
- Never start a test while a game process exists that you did not start (`OniMoono`, `OxygenNotIncluded`,
  `Restarter`): the owner is playing or another agent is testing. Never kill it.

## 5. Performance under Moono, and what stalls

Bench colony McBenchU60 (Spaced Out, cycle 2181, 9 asteroids, Growola view: 18 duplicants), 2560x1440, speed 3,
Ryzen 7 7800X3D + RTX 4080 SUPER, Moono v2026.11.20.03 unless stated. [measured: sessionZ-moono-measure.md,
sessionAA-moono-fork-tests.md, sessionAB-moono-stalls.md, sessionAC-moono-consolidate.md, moono-upstream-pr-check.md]

| | Moono | Original (vanilla) |
|---|---|---|
| fps at speed 3 (vsync off) | ~170, whatever the tweak set (none / default / exact within ±2 %) | 37-43 (the performance mod: 47-50) |
| p99 frame / 1 % low | 13-21 ms / 36-66 fps | 43-48 ms / 13-22 fps |
| Launch -> menu, menu -> playable | 11-15 s, 17-18 s | 11 s, 40 s |
| Autosave freeze (main thread) | first of a launch 1.5 s, later 0.71 s (v2026.11.20); v2026.11.24.01: first 1.14 s, later 0.85 s | 7.5-7.7 s |
| GPU busy per frame | 2.2-2.5 ms (OpenGL) | 7.3-8.5 ms |
| Process CPU | 2.6-3.9 cores, main thread 82-90 % of one | 2.5-2.8 cores |

- **The ~170 fps "ceiling" is not a cap: the main thread is busy ~5.8 ms a frame.** Phases: update 2.8 ms (game
  update incl. the sim), late 1.7 ms (animation and late update), render 1.0, post-late 0.2; main thread on CPU 81-97 %
  of each window, device wait 0.01 ms, presenter idle; the Vulkan device thread next busiest (~45 %). Proof by
  elimination: paused 297-333 fps, speed 1 204-212, speed 2 168, speed 3 161-171; OpenGL = Vulkan; `--dxgi off` = on;
  vsync 0 and `targetFrameRate` -1 throughout. A single 100 %-busy thread hopping between cores shows as ~50 % on two
  logical CPUs: per-core CPU does not show a saturated thread, per-thread CPU time does (`Get-Process` `.Threads`
  `TotalProcessorTime`, two snapshots). Speed 2 can be faster than speed 3. Engine pipeline [read]: the main thread
  records frame N+1 while the device thread executes N; the device thread waits on a presenter queue of 1-2; the
  presenter waits on the slot fence and the Vulkan→DXGI copy, so frame time is the slowest stage. Moono's frame throttle
  sleeps only while its target frame rate is > 0 (default −1; `--max-frame-rate` can only lower it), and present waits
  happen only with a swap interval > 0; its docs: `maxQueuedFrames` 1 costs a fifth of the frame rate.
- **Most 1 % lows (frames >= 20 ms, 108-193 a minute) are the game's zero-time sim call.** `Game.SimEveryTick` adds
  frame time to `simDt`, runs a sub-tick per 1/60 s and `UnsafeSim200ms(0.2)` on every 12th; on a frame with **no**
  sub-tick (real frame < 5.6 ms at speed 3) it calls `UnsafeSim200ms(0)`, whose `PrepareGameData` blocks 13-20 ms
  until the native 200 ms step started a frame or two earlier finishes. Only reachable above ~60 fps at speed 1 or
  ~180 fps at speed 3, i.e. not on the original player at bench frame rates. Moono's tweak `sim-step-pace` ("Changes
  gameplay", off by default) skips those calls when `dt > 0`: p99 21 -> 10-11.6 ms, >= 20 ms frames 122-126 -> 4-11 a
  minute, mean 165-170 -> 196-250 fps. Sim rules and per-step amounts are unchanged; game code sees SimDLL's answers
  (dig/build completion, mass callbacks, element changes) up to one 0.2 s step later, as on a slower PC. The unmodified
  game itself diverges between frame rates and between runs (Moono's `docs/research/frame-rate-dependence.md`).
- **The recurring 250-550 ms frame is the game's timelapse picture** (`Timelapser`), in both engines at the same game
  moment: at mid-cycle on cycles where a world's discovery cycle + cycle is a multiple of 10, per discovered world.
  Three frames: freeze-frame `ReadPixels` 40-150 ms, the whole world drawn once at the snapshot camera (LateUpdates
  ~114 ms: `World` 50, `BlockTileRenderer` 38, `Global` 21; render 77 ms), then ~136-300 ms waiting for the device to
  render it. Read-back, PNG encode and write are already off the main thread in U60 (`AsyncGPUReadback` + `Task.Run`).
  After every save the preview costs 130-200 ms over 2-3 frames. To remove it from a measurement: set the save's
  timelapse resolution to 0x0 (`SaveGame.Instance.TimelapseResolution = new Vector2I(0, 0)`, the game's own switch).
- **Autosave**: on the main thread almost all of it is serialisation (`SaveLoader.Save(BinaryWriter)` 642-692 ms of a
  ~710 ms later save on a 244 MB body; colony summary 19 ms; compression and write on Moono's background writer with
  default tweaks). The first save of a launch was +0.8 s on v2026.11.20 (JIT of ~2,750 methods and ~880 writer plans
  compiled; not the buffer: `SaveLoader.lastUncompressedSize` is already set by the load) and +0.29 s on
  v2026.11.24.01 (compiled code tiers up sooner). Measure saves 2-3, not the first, unless the first is the question.
- **After a load**: the frame right after the colony arrives (paused) takes 3.1-3.3 s, nearly all in the Update phase
  (GC 0, JIT ~55 ms): the first Update/Start pass over the loaded colony. The first unpaused frame was 1.4-1.7 s on
  v2026.11.20 from a quadratic scan in Moono's own `fast-partitioner-cleanup` (fixed upstream in v2026.11.24.01:
  194-285 ms). It was **not** JIT: `System.Runtime.JitInfo` counts all threads (tier-1 recompiles, workers), so "1.9 s
  of JIT in that second" overstated the main thread's share; pre-compiling the 22,400 recorded methods with
  `RuntimeHelpers.PrepareMethod` during the paused load changed nothing. The first ~10 s of play also carry 20-35 ms
  frames with 12-34 ms of main-thread JIT.
- **GC**: Server GC with DATAS, concurrent (default "Fast"; `--gc low-memory` = Workstation, about 0.8 GB less, about
  20x the GC time in Moono's tests). 0-1 gen0 collections a minute, 70-115 ms each on the bench colony; at load
  `post-load-gc` runs 2 young collections (~294 ms) while paused. Moono's data: allocations scale with fps (~40-45 MiB/s
  at 144-170 fps), 70 % from the engine. Tried by Moono and rejected: larger gen0 budgets, DATAS off, capped heap
  count, SustainedLowLatency, NoGCRegion. [read]
  Details from Moono's `gc-pauses` research (its late colony, 2026-11-20): steady gen0 23-26 ms (39-45 MiB survivors),
  gen1 44-53 ms, cost driven by promotion and card marking; DATAS gen0 budget 64 MiB per heap (~0.94 GiB over 15 heaps);
  young pauses of 30-450 ms every 30-60 s in late game. Allocation ~210 KiB a frame plus 3.3 MiB a game second; owners
  engine 70 % (own rendering/canvas/uploads 25 %, Unity API for the game 21 %, `CanvasRenderer.SetMesh` 14 %), game 27 %;
  top game sites `RemoteChore` boxing 0.8 MiB/s and `UILineRenderer` 0.6. Rejected settings with results:
  `GCGen0MaxBudget` 64 MiB worse; `GCgen0size` 256 MiB/heap 130 ms gen0 and +1.7 GB; DATAS off gen1 up to 285 ms; 4 heaps
  4-5× longer pauses; NoGCRegion of 2 GiB lasts 1-2 min; Satori not loadable; `GCHighMemPercent` causes full GCs. Open:
  `DOTNET_GCGen0MaxBudget=0x8000000` + `DOTNET_GCDGen0GrowthPercent=0x96` (~25 % less GC time, pauses 10-20 ms longer).
  Runtime config: Server + Concurrent GC and `TieredPGO` on, tiered JIT not overridden; only the BCL is ReadyToRun
  (R2R of Moono's own assemblies "saved nothing measurable"). [read: Moono source and docs at f1a23c66]
- **Host executable matters**: a build with the .NET SDK's apphost instead of Moono's native `OniMoono.exe` ran 4.5-5.5 %
  slower (161.8 against 169.9 fps; the native host gives FMOD Moono's allocator and exports the NVIDIA/AMD GPU hints).
  Compare builds only with the same host. A clang-cl build of the native host with `/guard:cf` failed fast at start
  (0xC0000409 in ntdll's CFG check); without CFG it reached 166.9. [measured]
- **Vsync**: with the game's default vsync the bench colony runs 59.5-59.6 fps at speed 3 (main thread busy 47-59 %,
  ~8.3 ms a frame waiting for the screen); off, 160-170. Game speed is held either way (2.91-2.96x at speed 3 on
  v2026.11.24.01; older releases could exceed 2x real time with vsync forced off). [measured]

## 6. Measuring under Moono

- **Use an in-process frame meter.** Moono's "stall repeats" (on by default) re-present the last picture during
  main-thread stalls longer than max(50 ms, 3x typical), so PresentMon and RTSS never see a frame much over 51 ms, even
  during a 1.5 s autosave. Record each frame's length from a MonoBehaviour's `Update` (one `Stopwatch` timestamp to the
  next); its mean matched PresentMon within 1 % in every window. Take p99, 1 % low and worst frame from it.
- **Moono's own instruments** (upstream, in the released player) [read + measured]:
  - `--frame-stats`: every 60 frames the phase split (early+fixed, update, late, post-late, particles, render, gui, end
    of frame, present, gpu) and device/presenter counts; `slow frame N (ms)` for frames over 250 ms; every 600 frames
    `game speed` (asked/achieved), `sim`, `game update` (buckets, brains, nav grids, path probes, anim events, jobs),
    `main thread waits` (device, queued frames, GC pauses by generation, allocation MiB/s, JIT, lock contentions),
    `memory:`, `machine` (main-thread CPU %). Costs 0-15 % fps and **its probes make some tweaks step aside**
    (`fast-anim-events`): a frame-stats run measures a slightly different configuration.
  - `ONI_BUCKET_PROFILE=1` (needs `--frame-stats`): per-bucket ms, calls/frame, entries/call, us/entry, top 40.
    Wraps the buckets: compare on/off only inside one launch.
  - `ONI_FRAME_STATS_AB="<Type>, <Assembly> <static bool field>"`: flips that field every 600-frame window, lines
    tagged `frame stats ab: FIELD=VALUE`. The cleanest A/B: paired difference of neighbouring opposite windows, clean
    windows only (speed 2.9-3.1), first two dropped.
  - `ONI_TWEAK_VERIFY=1`: every tweak checks its shortcuts against the game's code and logs `name: … N wrong`. Costs
    ~25 % fps: never measure speed with it.
  - Their `tools/PerfProbe` test mod (holds speed 3, logs fps every 600 frames, `ab.txt` alternation).
- **Judge small changes by rows and counts, not fps.** With the frame engine-bound, a sim-side saving does not move
  fps. Per-bucket ms per game second, with the change alternated inside one launch, resolves 0.003 ms/frame; whole-phase
  rows (± 0.02-0.15 ms) do not.
- **Hold the conditions**: the bench save opens on Impassista and the camera clamps to the active world's bounds
  (asking for x 285 gave 278.9 there, 146.9 on Growola); the original once switched the active world by itself
  mid-recording. Set the world explicitly (`ClusterManager.Instance.SetActiveWorld`), then the camera. Game speed: check
  game seconds per real second from `GameClock` (2.97-3.01 at speed 3 in every window here).
- **Per-core CPU**: `typeperf` is fine; WMI/CIM performance classes froze the whole PC 1-4 s (`testing-in-the-background.md` §3).
- Spread between launches is large (Moono's own docs report up to 43 %); single-launch numbers are indications only.

## 7. The fork: what was tried and what came of it (retired 2026-11-25)

A private fork (branch `mccore`) carried the performance mod's ideas into Moono as tweaks, an FPS badge and a Performance window.
Rule applied: keep a tweak only above 0.5 % of a 5.85 ms frame. [measured: sessionAC-moono-consolidate.md,
moono-upstream-pr-check.md, moono-upstream-sync-2026-11-25.md]

- Ported, verified exact (0 wrong in verify mode), then removed for saving < 0.5 % on the bench colony:
  `fast-rot-refresh` (Rottable refresh skipped when unchanged; 74-75 % of calls skipped, 0.25-0.37 %),
  `fast-building-heat` (building temperature walk on workers, 0.11 %), `fast-conversation-pairing` (grid instead of
  O(n²), 0.04 %; grows with the square of duplicants), `fast-plant-absorbers` (0.00 %), `fast-suit-checks` (0.04 %),
  `fast-side-screens` (hidden Timer side screen's per-frame update, 0.05 %). Under CoreCLR the per-object costs these
  removed are much smaller than on Mono.
- `fast-storage-panel` (one storage-panel refresh a frame): not exact (values read at draw time) and no measurable
  saving: removed.
- `fix-quit-stall`: see the quit stall in `debugging-and-testing.md` ("Leaving a colony from code"). Reachable only by
  code that leaves a running colony unpaused; the game's menus pause first. Not sent upstream.
- First-save warm-up (compile save writers at load end): first save 1,634 -> 1,209-1,298 ms on the old base; on
  v2026.11.24.01 only -123 ms for +196 ms at load, a net loss. Not sent upstream.
- First-unpaused-frame partitioner fix: upstream fixed the same quadratic scan independently (and more completely) in
  v2026.11.24.01; ours dropped.
- Badge and window: the released player has none; the test mod's own performance monitor replaces them.
- Upstream's way with outside work: 6 outside PRs, 3 merged (docs, a UTF-8 fix), 3 closed with the useful part
  re-implemented by the maintainer and credited. An issue with a repro is the welcome route; a tweak PR would need
  `[GameMember]` fingerprints per frozen build, a verify mode passing QA's run with 0 mismatches, a unit test, TWEAKS.md
  and PERFORMANCE.md rows, Chinese strings, and `scripts/check.sh` (bash, Linux game copy). [read]

## 8. Suggested loop for a mod session

1. Build the mod; deploy it into a run home (`-p:Deploy=true -p:OniUserDir=<run home's Klei folder>` in the test mod's
   project), never into the owner's `mods` folder during a test.
2. Launch the installed Moono player with `--run-home … --no-focus --renderer vulkan --splash none
   --crash-dialog off` (`tools\probe.ps1 start -Background` in the test mod does this; `testing-in-the-background.md`
   §5b), plus `--background` when injecting pointer input. Keep `--game-tweak none` when the question is "does my mod
   behave as on the original"; run once with the default tweaks after adding patches (stand-aside check).
3. Drive it through the harness (HTTP / method calls) or injected input; read the run home's Player.log; check the
   `[engine]` mod lines and the stand-aside table.
4. Stop; verify 0 differences in the owner's profile, no game process, run-home leftovers and `%TEMP%` files you made
   removed.
5. Before a feature is called done: one short foreground check on the original Unity player (layout, visuals,
   anything timing-related), announced to the owner with the minutes needed.
6. Installing the mod for the owner (their real `mods\Dev`) is a separate, explicit step with the game closed.

## 9. Tools that carry the techniques

- The test mod's harness (`<mod repo>\tools\`, `README.md` there) has the run home, profile
  snapshot and diff, focus-sleep switch (`TestProbe\Probe.cs`), minimise without activation, WMI start, `-LockInput`
  (= `--background`), screenshots through `ScreenCapture.CaptureScreenshot(path)`, and injection through Moono's input
  feed (`tests\PerfMonitorTest.cs`).
- **Injected input through Moono's feed** (what `--input` uses; nothing reaches the OS or another window): create
  `OniMoono.Desktop.InputStateFeed` by reflection (`Activator.CreateInstance(t, true)`) and call `MouseMoved(screen)`,
  `MouseDown(button, mods, gui)`, `MouseUp(button, mods, gui)`, `KeyDown(key, mods, false, gui)`,
  `KeyUp(key, mods, gui)`, `Scrolled(Vector2(0, notches), gui)`, where for a pixel (x, y) from the top left
  `screen = (x, h - 1 - y)`, `gui = (x, y)`, and `mods` is the first-parameter enum of `MouseDown`'s second argument
  (`Enum.ToObject(modsType, 0)`). A press, then the release a frame or more later, is a click; the result shows in the
  next frame's picture.
- **Click latency check**: per-frame engine screenshots around one injected click (pointer over, down, held, up, then N
  more), then count changed pixels (any channel differing by more than 24) inside the widget's rectangle between
  consecutive frames to find the frame the result first shows.
- **Acceptance pass with real input**: the performance window's first three rounds were tested with direct method calls
  and missed five defects the owner found in ten minutes (mouse wheel and right drag reaching the world under the
  window, lost clicks while the layout rebuilt, Escape, window over its badge). Run acceptance checks with injected
  pointer, key and wheel events, under `--background`.
