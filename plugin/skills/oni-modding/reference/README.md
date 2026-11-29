# ONI modding reference

Small, topical Markdown notes on how Oxygen Not Included is built and how to mod it, written for coding agents (and
people) who have to write, debug, test or speed up an ONI mod. Every file starts with a Summary; load only the files
your task touches.

Build described: **Oxygen Not Included U60**. Game-logic facts were read in the test builds 763325/763612 and re-checked
in the released build **763796** (hotfix 764025) where it matters; the 82 methods that differ between the test and
release IL are listed in [decompiling.md](decompiling.md). Unity 6000.3.17f1, Mono (Boehm GC, incremental mode),
game assemblies on .NET Standard 2.1, Harmony 2.4.2. Performance numbers name the build they were measured on.

## How to use it

1. Read [PITFALLS.md](PITFALLS.md) (things that crash games or corrupt saves) and
   [PITFALLS-index.md](PITFALLS-index.md) (one line per pitfall kept in the other `PITFALLS-*` files) before writing or
   testing a mod.
2. Find your task in [RECIPES.md](RECIPES.md); each recipe names the topical file that explains the mechanism.
3. Open only the topical files below that your task touches.
4. Before relying on a detail, open the named class in your decompile of the game; if you have none, or the game has
   updated, see [decompiling.md](decompiling.md).
5. Unknown term: [GLOSSARY.md](GLOSSARY.md). Unknown location: [file-map.md](file-map.md).

Do not copy decompiled code into a mod or a document; it is Klei's. Patch it with Harmony instead.

## Conventions

| Tag or name | Meaning |
|---|---|
| `[code: AC/Game.cs Game.SimEveryTick]` | Verified by reading the decompiled U60 code. `AC/` = Assembly-CSharp, `FP/` = Assembly-CSharp-firstpass. Line numbers are hints for one build only (the release-IL decompile shifts them by a few to ~45 lines per file): search by `Class.Member`. |
| `[code@744825: ...]` | Verified only in the old pre-U60 live build's decompile. |
| `[code: refs/fasttrack/...]` | Read in Peter Han's ONIMods repository (FastTrack beta branch, MIT; github.com/peterhaneve/ONIMods). |
| `[measured: ...]`, `[seen: ...]` | Observed in the running game. Report names, batch numbers and feature names in these tags are provenance only; the reports are not published, and the numbers and method are written in the note itself. |
| `[web: URL, unverified]` | From a public source; not checked against the code. |
| `[inferred]` | Reasoning, not verified. |
| `<refs>\` | The folder where you keep your decompile of the game and copies of its reference assemblies, e.g. `<refs>\game-src-u60-763796\` (made as in [decompiling.md](decompiling.md)). |
| "the test mod" | A multi-feature quality-of-life mod whose in-game test runs produced many of the findings here. Its feature names (e.g. `RemoteWork`, `MoreRooms`) appear in evidence tags. `<mod repo>` is that mod's repository and `MyMod` stands for its project name; neither is published: such paths only show where a fact came from or how a project can be laid out. |
| "the performance mod", `PerfMod` | The mod of a retired performance-research project (JIT settings, guards, an in-game performance monitor). Its sources and reports are not published; what they established is written in the notes. |
| "the harness mod", `TestProbe` | The in-game test harness used with the test mod: a Dev mod with an HTTP server that compiles and runs C# tests inside the game (described in [debugging-and-testing.md](debugging-and-testing.md) "Testing aids"). |
| "the owner" | The person whose PC, game install and profile an agent works on; tests must not disturb them. |

## Index

### Our conventions

- [conventions.md](conventions.md) - the standard our mods follow (code, build, tests, UI, reviews), adding a feature, project rules, the done list.
- [toolbox-versions.md](toolbox-versions.md) - which toolbox version a mod uses, fetching it, where the kit, harness and MCP server are, upgrading, releasing.
- [new-mod.md](new-mod.md) - starting a mod repository with the toolbox (version, kit, harness, Workshop files).
- [ui-guidelines.md](ui-guidelines.md) - rules for windows drawn with the kit's UI: process (mock-up first), fonts, colours, patterns.
- [art-with-gemini.md](art-with-gemini.md) - new sprites and animation parts from an image model: game export, template sheet, prompts, cutting, animated preview, into a mod; how skin tones, gloves and faces are assembled.
- [options-and-saves.md](options-and-saves.md) - options and saved data in a feature-based mod: off leaves no trace, data kept while off.
- [translations.md](translations.md) - `LocString` tables, keys, the translators' template, pseudo-locale checks.

### Workflow and mod platform

- [PITFALLS.md](PITFALLS.md) - always read first: crashes, loading, threads, saves, testing traps (numbered; the rest live in the `PITFALLS-*` files).
- [PITFALLS-index.md](PITFALLS-index.md) - one line per pitfall kept in the three other `PITFALLS-*` files; resolves any "PITFALLS #NN" reference.
- [RECIPES.md](RECIPES.md) - step-by-step recipes for concrete tasks: buildings, elements, critters, plants, side screens, options, save data, status items, strings, patches, per-tick code.
- [GLOSSARY.md](GLOSSARY.md) - ONI-specific terms (SMI, KPrefabID, Db, cell, sub-tick, chore, ...).
- [file-map.md](file-map.md) - which game class owns what, by topic, with decompile paths.
- [decompiling.md](decompiling.md) - getting the game's source with ilspycmd, comparing two builds, porting a mod across a game update (normalised method diffs, MVID, fingerprint tables).
- [mod-loading-and-packaging.md](mod-loading-and-packaging.md) - `mod.yaml` / `mod_info.yaml`, Local/Dev/Steam folders, DLC gating, load order, `UserMod2`, publishing, keeping an optional feature inert when its option is off.
- [project-setup-and-harmony.md](project-setup-and-harmony.md) - the `.csproj` (target framework, references, Publicizer) and Harmony patching on the game's Mono (patch cost, inlining, shared generics, fingerprints, two mods transpiling one method).
- [community-libraries.md](community-libraries.md) - PLib and other community libraries: when to use them, licences, how to embed PLib.

### Game internals

- [PITFALLS-game-logic.md](PITFALLS-game-logic.md) - traps read in the game's code: gameplay, UI and building code.
- [frame-loop-and-scheduler.md](frame-loop-and-scheduler.md) - where code runs: Unity PlayerLoop phases, per frame vs per sim sub-tick, update buckets and their `dt`, intercepting buckets, game speed and pause.
- [native-sim-grid-elements.md](native-sim-grid-elements.md) - cells, elements, mass, temperature, germs, messages to the native sim (SimDLL).
- [worlds-clusters-dlc.md](worlds-clusters-dlc.md) - which asteroid an object is on, asteroid names, Spaced Out vs base game, DLC checks, worldgen settings, story traits.
- [entity-model.md](entity-model.md) - GameObjects, `KMonoBehaviour` lifecycle, components, tags, events, prefabs.
- [state-machines.md](state-machines.md) - reading, writing and patching `GameStateMachine`s.
- [db-configs-and-buildings.md](db-configs-and-buildings.md) - `Db` resources, entity and building configs, `BuildingDef`, TUNING, research, fabricator recipes.
- [buildings-placement-and-build-menu.md](buildings-placement-and-build-menu.md) - placement checks, object layers and replacement, rotation, the build menu and icons, material selection, building skins, Copy Blueprint.
- [duplicants-brains-chores.md](duplicants-brains-chores.md) - brains, chores, priorities, fetching, workables, carried items, interrupted errands.
- [navigation-and-pathing.md](navigation-and-pathing.md) - movement, path costs, reachability, nav grids (including one built at run time), transitions.
- [attributes-traits-skills-effects.md](attributes-traits-skills-effects.md) - stats, amounts, effects, traits, skills, schedules, stress and morale, the Neural Vacillator.
- [robots-bionics-and-remote-work.md](robots-bionics-and-remote-work.md) - Rovers, Biobots, Flydos, robot batteries, Bionic boosters, the Remote Worker Dock and Remote Controller.
- [rooms-plants-critters.md](rooms-plants-critters.md) - room types, plants and growth, critters and ranching.
- [storage-conduits-conveyor.md](storage-conduits-conveyor.md) - storage, items, filters, liquid and gas pipes, conveyor rails, Auto-Sweepers, element consumers and converters.
- [storage-deliveries-and-requesters.md](storage-deliveries-and-requesters.md) - refills and emptying by Duplicants: bin and fridge requests, storage capacity, `ManualDeliveryKG`, fabricator ingredients, bottle fillers, suit docks.
- [power-and-automation.md](power-and-automation.md) - wires, generators, batteries, consumers; logic ports and automation networks.
- [rockets-and-cluster-map.md](rockets-and-cluster-map.md) - Spaced Out rockets, modules, rocket interiors, the hex starmap.
- [save-load-and-serialization.md](save-load-and-serialization.md) - persisting data, save format and versions, autosave, save compatibility, leaving a colony (skipped `OnCleanUp`, static lists, the vanilla quit race).
- [kanim-and-rendering.md](kanim-and-rendering.md) - animated objects, visibility chunks, cameras, zoom, what presentation work is safe to skip, anim clocks that drive gameplay.
- [kanim-data-and-loading-screen.md](kanim-data-and-loading-screen.md) - parsed kanim data and file format, how a Duplicant's look is assembled, what can run while a save loads.

### UI

- [ui-screens-and-side-screens.md](ui-screens-and-side-screens.md) - screens, the details panel and side screens, status items, notifications, widgets, hover cards, tools, user-menu buttons, PLib options.
- [ui-hud-overlays-and-game-screens.md](ui-hud-overlays-and-game-screens.md) - your own HUD element, overlays and legends, resource panels, skills and research screens, Printing Pod and Duplicant cards, new-game screens, pause menu, achievements.
- [strings-and-localisation.md](strings-and-localisation.md) - player-visible text, string keys, `LocString` trees and translations.

### Performance

- [PITFALLS-performance-and-threads.md](PITFALLS-performance-and-threads.md) - traps for heavy per-tick work, threads, caches of game state, mass patching, timing patches, Mono JIT settings and measuring.
- [performance-and-threading.md](performance-and-threading.md) - U60 frame budgets, GC, autosave, vsync, the worker pool, what Unity allows off the main thread, what paid and what did not.
- [unity-api-and-threads.md](unity-api-and-threads.md) - Unity calls in hot code, exact caches of Unity reads, running game code on another thread (main-thread-only members, dev vs release player).
- [designing-heavy-features.md](designing-heavy-features.md) - planning a compute-heavy feature: main-thread budgets, the off-main-thread pattern, exactness by verification, the game's own nondeterminism, honest benchmarks.
- [main-thread-time.md](main-thread-time.md) - where the main thread's time goes, sampling the game from outside, measuring from inside (profiler markers, timing patches and their cost).
- [mono-runtime-and-jit.md](mono-runtime-and-jit.md) - what the player and IL ship, Mono JIT flags and `MONO_INLINELIMIT` with measured gains, a `version.dll` pre-loader, GC facts, CoreCLR feasibility.
- [mono-rebuild-llvm.md](mono-rebuild-llvm.md) - rebuilding the game's Mono with the LLVM JIT: how, the bugs met, measured gains and costs, why it was shelved.
- [whole-sim-threading.md](whole-sim-threading.md) - running Klei's whole simulation on another thread: every stage built, measured results, why it is parked, what a real win would need.
- [performance-measuring.md](performance-measuring.md) - before you claim a speed-up: launch-to-launch noise, which metrics to trust, in-launch A/B, display state, a session checklist.
- [compromise-speedups.md](compromise-speedups.md) - speed-ups that give something up: the no-mechanics rule, what it excludes, the invisible tier, zoom-out features and what they measured.

### Testing and debugging

- [debugging-and-testing.md](debugging-and-testing.md) - logs, debug mode and sandbox, the crash screen, crash dumps, driving the game from a script, an in-game HTTP test harness and its traps.
- [testing-in-the-background.md](testing-in-the-background.md) - read before any test launch: running tests without taking over the PC (the unfocused 30 fps cap, isolated profiles, which tests need the foreground, a launch checklist).
- [running-under-moono.md](running-under-moono.md) - developing and testing a mod under the Moono engine: which player, isolated background runs, what differs from the original player, a test loop.
- [PITFALLS-seen-in-game.md](PITFALLS-seen-in-game.md) - traps that only showed when a mod ran in game (UI, buildings, chores, robots, suits, worldgen, native windows, test harness).

## Key facts in one screen

- Mods are folders under `%USERPROFILE%\Documents\Klei\OxygenNotIncluded\mods\{Local,Dev,Steam}\` with `mod.yaml`,
  `mod_info.yaml` and DLLs; the entry point is a `KMod.UserMod2` subclass (mod-loading-and-packaging.md).
- Everything gameplay runs on the Unity **main thread**; the native sim (SimDLL) runs its own threads and exchanges
  data with C# in `Game.StepTheSim`. Treat game objects as main-thread only (performance-and-threading.md).
- A sim sub-tick is 1/60 game-second; update buckets run every tick, 33 ms, 200 ms, 1000 ms and 4000 ms of game time
  (frame-loop-and-scheduler.md).
- The main thread is the bottleneck: `fps ≈ (1000 − speed·M1)/F`; on a 122-dupe colony 1 ms/frame of extra main-thread
  work costs ~1 fps (5 %). Heavy features belong on your own threads with main-thread validation
  (performance-and-threading.md, designing-heavy-features.md).
- Each frame runs a whole number of 1/60 s sub-ticks (at most 12); most updaters ignore `dt`, so running them less
  often changes results; never patch the generic `UpdateBucketWithUpdater<T>.Update` (Mono shares the code across all
  `T`) (frame-loop-and-scheduler.md).
- Errors logged on non-main threads never reach the crash screen; Unity reads off the main thread throw in a
  development player and silently race in a release player (unity-api-and-threads.md). Running the game's whole sim on
  another thread was built and is parked: exact, but slower, because only ~2.4 ms of engine work per frame can be
  overlapped without a snapshot of sim state; frame code writes sim state and animation completion drives gameplay
  (whole-sim-threading.md §5b).
- About 74 % of the main thread is managed code with a flat profile (main-thread-time.md). The one global lever that
  paid is Mono's JIT settings: `MONO_INLINELIMIT=100` plus `-O=abcrem,ssa,leaf,sched,aggressive-inlining,-float32`
  gave +14 % fps on a 40-dupe colony; the `-O` part alone, settable from `OnLoad`, +4-6 %. The inline limit needs a
  pre-loader that runs before Mono starts (mono-runtime-and-jit.md).
- The test branch shipped Unity's development player and debug-compiled IL; the released build 763796 ships the
  release player (no `MONO_ARGUMENTS`, no profiler markers, no main-thread checks) and release IL with the same Mono.
  On 763796 a pre-loader's import hook still applies the JIT set before Mono starts: vanilla 35.1 fps, the performance
  mod 39.9, the performance mod + pre-loader 44.0 on a 40-dupe colony zoomed out at speed 3 (mono-runtime-and-jit.md
  §1b, §3.1, §4b).
- Identical game launches differ by up to ~18-22 % in fps; only conditions alternated within one session count, and
  M1 is steadier than fps (performance-measuring.md).
- Patching one instantiation of a shared generic method replaces it for all reference types and broke a save load;
  `-O=-gshared,-inline` set in `OnLoad` avoids it (project-setup-and-harmony.md).
- Vanilla is not deterministic: two runs from the same save diverge in the native grid within a few frames
  (designing-heavy-features.md §10).
- Mods load inside `Global.Awake`; a mod cannot patch code that runs before that (mod-loading-and-packaging.md).
- `Debug.LogError` or an uncaught exception from a mod opens the crash screen (or closes the game during loading).
  Log problems with `Debug.LogWarning` (PITFALLS.md).
- Saves written by U60 (save version 7.39) cannot be loaded by the older live build (7.38); test on copies.
- Leaving a colony skips every `OnCleanUp` (clear statics in `OnForcedCleanUp` or on `App.OnPreLoadScene`); a quit or
  load started while the game runs can stall it for good (save-load-and-serialization.md "Leaving a colony"). Never
  write a mod's own Db id where the base game resolves it on load (schedule groups, personalities: PITFALLS #250).
- Player log: `%USERPROFILE%\AppData\LocalLow\Klei\Oxygen Not Included\Player.log`.
- On U60 a PLib mod gets no Options button unless PLib's start-up is completed by hand (PITFALLS #133); a caught
  `StackOverflowException` kills the game natively with nothing in Player.log (PITFALLS #157).
- An HTTP-driven in-game test harness (C# tests compiled and run inside the game) is described in
  debugging-and-testing.md "Testing aids".

## Provenance

Written by Claude agents from the U60 and 744825 decompiles, a retired performance-research project (its findings,
reports and measurements were distilled into these notes), the in-game test runs of a quality-of-life mod, the game
install, and a few public web pages (cited where used).
