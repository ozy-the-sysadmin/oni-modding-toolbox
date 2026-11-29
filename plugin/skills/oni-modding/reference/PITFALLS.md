# Pitfalls

Build: U60-763325 (public_testing, buildid 26714353). Verified: 2026-11-17; updated 2026-11-17 night (81-93, entries
69-91 moved to PITFALLS-performance-and-threads.md) and again from the test mod work (98-109) and its review fixes (110-118);
119-123 added late night in PITFALLS-performance-and-threads.md (build U60-763612), 124-132 on 2026-11-18 (same
file). 2026-11-18 (the test mod in game, U60-763612): section 6 moved to `PITFALLS-game-logic.md` (plus new 167-183) and
section 8 (133-166, plus 184-187) to `PITFALLS-seen-in-game.md`; this file keeps sections 1-5 and 7 in full and an
index of every moved entry. 2026-11-18 evening: 188-200 (seen in game) and 201-203 (game logic) indexed. 2026-11-19:
204-214 (seen in game, batches 8-9) and 215-223 (game logic) indexed; #201 widened to Duplicants; the index tables of
sections 6, 6b-6e and 8 moved to `PITFALLS-index.md` (the file had passed the ~400-line mark); later that day 250-251
and 256-257 added here (see "Changed in U60").
Confidence: high unless a line says otherwise.
Read this when: always, before writing, building or testing an ONI mod.
Related: PITFALLS-index.md, PITFALLS-game-logic.md, PITFALLS-seen-in-game.md, PITFALLS-performance-and-threads.md,
debugging-and-testing.md, project-setup-and-harmony.md, save-load-and-serialization.md, performance-and-threading.md.

## Summary

- Never call `Debug.LogError` (or let an exception escape) from mod code: the game treats it as a crash.
- Build net48 mods against the game DLLs but **not** against the game's `netstandard.dll`; implement every member of
  game interfaces, including members that have default bodies.
- Treat everything gameplay as main-thread only. Background threads may read some things; they must not mutate.
- Saving is not read-only: `[OnSerializing]` callbacks change state, every save writes into `RetiredColonies` and
  ends with a full GC. U60 saves cannot be opened by the live build.
- Patches break silently between builds; check targets exist and fail soft.
- On the U60 test build, asserts pause the game through the crash reporter, and one state-machine exception freezes
  every state machine and is carried into later saves (#69-#70).
- Errors on your own threads never reach the crash screen; Mono shares generic code, so patching one instantiation
  patches all; Mono inlines small methods past your patches (#76, #81, #82).
- A caught `StackOverflowException` kills the game natively with no log (#157); a PLib mod gets no Options button on
  U60 unless PLib's start-up is completed by hand (#133).
- Entries live in four files; a "PITFALLS.md #NN" reference resolves through the one-line index in
  `PITFALLS-index.md` (read it after this file to see every entry's title):
  1-36, 46-48, 92-93, 250-251, 256-257 here; 37-68, 94-118, 167-183, 201-203, 215-223, 252-255 in
  `PITFALLS-game-logic.md` (section 6); 69-91, 119-132, 258-269 in `PITFALLS-performance-and-threads.md` (sections 6b-6g);
  133-166, 184-200, 204-214, 224-244 (and later entries the test agents add) in `PITFALLS-seen-in-game.md` (section 8).

Each entry: what bites, why, what to do, evidence. Entries are grouped; the group order is roughly "most likely to
hurt you first". Numbers are stable ids for cross-references (other files cite "PITFALLS.md #8"), so later
additions keep new numbers even when filed under an earlier group or in another file.

## 1. Crashes and the crash screen

1. **`Debug.LogError` is a crash.** `KCrashReporter.HandleLog` is hooked to `Application.logMessageReceived` and
   reacts to `LogType.Error` and `LogType.Exception`: it pauses the game and opens the crash/report dialog; during
   loading it defers the error and the game closes at the main menu. Closing the dialog quits the game while
   `KCrashReporter.terminateOnError` is true (the default). Klei's own `Debug.Assert(false, ...)` calls `LogError`,
   so a failed assert is a crash too; `DebugUtil.DevLogError` and `DevAssert` only log warnings despite their names.
   **Do:** log problems with `Debug.LogWarning("[MyMod] ERROR: ...")`; catch exceptions in patches and callbacks.
   [code: AC/KCrashReporter.cs HandleLog, ShowDialog; FP/Debug.cs Assert/LogError; FP/DebugUtil.cs]
   [measured: reports/test9-builds-9-10.md defect D2 (game closed at main menu twice), 744825]
2. **Your mod gets blamed for stack traces it appears in.** When mods are installed, the crash dialog searches the
   stack trace for mod assemblies and patched methods and offers to disable those mods (Dev mods are not
   auto-disabled). A prefix on a hot shared method puts your mod in many unrelated traces.
   [code: AC/KCrashReporter.cs ShowDialog -> `modManager.SearchForModsInStackTrace`, `PopupDisableModsDialog`]
3. **Crash during boot -> next boot has no mods.** An interrupted mod load leaves a flag in `mods.json`; the next
   start enters mod safe mode (skipped if a Dev mod is enabled or KPlayerPrefs `DisableAutoModSafeMode` = 1).
   [code: AC/KMod/Manager.cs; see mod-loading-and-packaging.md]
4. **U60 test build has development asserts compiled in.** `DevOnly.Assert` is `[Conditional("DEVELOPMENT_BUILD")]`
   and U60 public_testing defines it, so e.g. `DevOnly.Assert(Game.IsOnMainThread())` in
   `ScenePartitioner.Insert/Remove/Withdraw` and `NavGrid.UpdateGraph` is live: calling them off the main thread
   produces a LogError, i.e. a crash. Expect these to vanish in an optimised release build. [code: FP/DevOnly.cs,
   AC/ScenePartitioner.cs, AC/NavGrid.cs] [measured: reports/u60-port-1.md Task 1, 2.3, U60]
5. **Unhandled exceptions on your own threads** can take the game down with no log (Fast Track source comment).
   Wrap thread bodies in try/catch and marshal errors to the main thread. [measured: FINDINGS.md §6, from Fast
   Track source] `GlobalJobManager` worker exceptions are logged, not rethrown. [code: FP/JobManager.cs]
6. Logging is switched off for the session after 10,000,000 messages. Do not log per tick.
   [code: AC/KCrashReporter.cs HandleLog]
256. **Posting a notification while a colony is torn down throws.** `Notifier.Add` checks only `KScreenManager.Instance`
   and calls `NotificationManager.Instance.AddNotification` without a null check; state Exit handlers run during
   teardown. **Do:** check `NotificationManager.Instance != null` (or `Game.IsQuitting()`) before posting from code that
   can run then. [code: AC/Notifier.cs, AC/NotificationManager.cs] (ui-screens-and-side-screens.md "Notifications")
257. **A nav grid with too few link slots opens the crash screen.** `NavGridUpdater.CreateLinks` has no cap: a cell
   needing more links than `maxLinksPerCell` is a `Debug.LogError`, not a silent drop. The `NavGrid` constructor adds 1
   to the max-links argument; pass the source grid's `maxLinksPerCell - 1` to copy it. [code: AC/NavGridUpdater.cs,
   AC/NavGrid.cs] (navigation-and-pathing.md "Nav grids by id")

## 2. Building and loading a mod

7. **Do not reference the game's `Managed\netstandard.dll` from a net48 project.** U60 game assemblies reference
   only `netstandard 2.1`. If you add the game's facade, types such as `Queue<T>` resolve to the wrong place and you
   get CS7069 ("declared in mscorlib but not found"). Let the net48 reference pack supply `netstandard`.
   [measured: reports/u60-port-1.md Task 3.1, U60]
8. **Implement every member of a game interface, including default-bodied ones, when targeting net48.** Several game
   interfaces use C# default interface methods (`IEntityConfig.GetDlcIds`, `IHasDlcRestrictions.GetAnyRequiredDlcIds`,
   `IUserControlledCapacity.ControlEnabled`, and in U60 `IGameObjectEffectDescriptor.CollectDescriptors` /
   `GetDescriptors`). A net48 compile that leaves one out fails with CS8702 ("target runtime does not support default
   interface implementation"); implementing all members compiles. [measured: compile test in
   a throwaway project against U60 DLLs, 2026-11-17] [code: AC/IGameObjectEffectDescriptor.cs, AC/IEntityConfig.cs,
   FP/IHasDlcRestrictions.cs]
9. **U60 changed `GetDescriptors` to `CollectDescriptors(GameObject, List<Descriptor>)`.** Vanilla components now
   implement `CollectDescriptors`; Harmony patches on `X.GetDescriptors` of vanilla classes find no method or no
   longer run. [code: AC/IGameObjectEffectDescriptor.cs vs AC@744825; AC/Workable.cs]
10. **Publicizer side effects.** Publicizing makes event backing fields public (`KButton.onClick += ...` becomes
    ambiguous) and makes protected virtuals public (your `protected override` no longer matches). Add
    `<DoNotPublicize>` entries for those members. Another instance: `+=` on `DiscoveredResources.OnDiscover` fails
    with CS0229 (event vs backing field); add `<DoNotPublicize Include="Assembly-CSharp:DiscoveredResources.OnDiscover" />`.
    A working set (a mod's `.csproj` with embedded PLib): `Assembly-CSharp-firstpass:`
    `KButton.onClick`, `KToggle.onValueChanged`, `KSlider.onDrag`, `KMonoBehaviour.OnSpawn`, `KMonoBehaviour.OnCleanUp`,
    `KMonoBehaviour.OnPrefabInit`, `KScreen.OnDeactivate`, `KScreen.OnCleanUp`, `KScreen.OnSpawn`; `Assembly-CSharp:`
    `Reactable.InternalBegin`, `Reactable.InternalEnd`, `Reactable.InternalCleanup` (for a `Reactable` subclass).
    [code: the research project's PerfMod.csproj (the same list without `Reactable.*`, `KMonoBehaviour.OnSpawn/OnCleanUp`); reports/build3-panels-and-verify.md,
    reports/build10-options-and-release.md; measured: the test mod build, 2026-11-17]
11. **Recompile per build; enum values and constants are inlined.** U60 inserted an `Action` enum value (all
    later `Action` numbers shifted by one) and changed `SaveManager.SAVE_MINOR_VERSION`. A DLL compiled against
    the old build silently uses the old numbers. [measured: reports/u60-port-1.md Task 2.2, U60]
12. **Patch targets vanish or change signature between builds** (U60 examples: `LocText.ParseText(string)` ->
    `bool ParseText(string, out string)`; `SimpleInfoScreen.ForgeNameAndTooltipForStoredItem` removed;
    `Timelapser.SaveColonyPreview(string)` -> `(string, bool)`; `Crop.CropVal` became a class with a product list;
    `CellOffset[]` -> `IReadOnlyList<CellOffset>` in `Navigator`/`Workable`). Resolve targets with
    `AccessTools`, null-check, patch inside try/catch, and log a warning. [measured: reports/u60-data/members.txt;
    code: AC/Crop.cs, AC/Navigator.cs]
13. **`OnLoad` runs very early** (from `Global.Awake`), before `Db`, `Assets`, `Localization.Initialize` and `Game`
    exist. Register Db resources in a `Db.Initialize` postfix, strings before Db builds objects that read them
    (status items read their strings in the constructor). [code: AC/Global.cs, AC/KMod/UserMod2.cs, AC/StatusItem.cs]
14. **One `UserMod2` per assembly; every top-level DLL is a mod assembly.** Two `UserMod2` subclasses abort the
    mod; an unmerged library DLL beside yours is loaded and `PatchAll`ed as its own assembly. Merge libraries
    (ILRepack) or compile their source in. Only the folder chosen among root and `archived_versions/*` is scanned;
    a native DLL there fails the whole mod. [code: AC/KMod/DLLLoader.cs, AC/KMod/Mod.cs]
15. **Set `staticID`.** Without it the id defaults to `<folder>.<platform>`, so your Harmony id and any detection by
    other mods differ between Local, Dev and Steam installs. [code: AC/KMod/Label.cs `defaultStaticID`]
16. **Dev-mod enable state is fragile.** A dev mod is enabled when its `mods.json` entry lists the DLC context in
    `enabledForDlc` (`""` base game, `"EXPANSION1_ID"` Spaced Out; enabled in one is off in the other). When its files
    change the game may treat it as newly installed and reset `enabledForDlc` to `[]`; re-check after every rebuild.
    [measured: FINDINGS.md §8, reports/test9-builds-9-10.md T2, 744825] [code: AC/KMod/Mod.cs, AC/KMod/Manager.cs]
17. **A top-level `.po` file in a DLL mod is treated as translation content** and can get the mod disabled or
    hidden; put translations in a `translations\` subfolder. (Code path verified; outcome not run.)
    [code: AC/KMod/Mod.cs AddFile, LoadTranslations, HasOnlyTranslationContent]
18. **`minimumSupportedBuild` is only consulted when the mod has `archived_versions`.** It does not stop an old mod
    loading on a new build. [code: AC/KMod/Mod.cs GetMostSuitableArchive]
19. **Workshop updates replace the mod folder.** Settings stored there are lost; store config outside (PLib
    `[ConfigFile(SharedConfigLocation: true)]`). [reports/build10-options-and-release.md]

## 3. Threads

20. **Main thread only, by default.** All `ISim*`/`IRender*` updates, state machines, `Trigger` handlers, chores,
    brains, circuits, logic and UI run on the Unity main thread, and many "reads" mutate:
    `KPrefabID.GetTagsHash`, `OffsetTracker.GetOffsets`, `Navigator.GetCurrentAbilities`,
    `ChoreProvider.CollectChores`. `Trigger()` runs arbitrary handlers. [measured: FINDINGS.md §6, 744825]
21. **Unity does not check thread affinity in this player, which is not the same as safe.** Reads of transforms,
    `GetComponent`, `HasTag`, `Grid` arrays from a worker returned correct values with the main thread blocked;
    structural changes (`AddComponent`, `Destroy`, `Instantiate`, `SetActive`, `SetParent`) were not tested and must
    be assumed unsafe. [measured: FINDINGS.md §7.1, 744825]
22. **`SimMessages` are immediate P/Invokes into SimDLL.** Sent from one worker while the main thread was parked they
    worked (19,436 messages, exact result); two threads calling at once is untested. Send from the main thread, or
    from exactly one thread at a time. Their effect appears in `Grid` only after a later sim step.
    [measured: FINDINGS.md §5; reports/threaded-sim-stage0-results.md §3.3, U60; code: AC/SimMessages.cs,
    AC/Game.cs StepTheSim] (unity-api-and-threads.md §7)
23. **Do not cache `Grid.*` array pointers**; `Game.StepTheSim` re-points them every step. Grid indexers are raw
    pointers with no bounds check: validate cells with `Grid.IsValidCell`. [code: AC/Grid.cs, AC/Game.cs StepTheSim]
24. Patches on `AmountInstance` getters (`GetDelta`, `AttributeInstance.GetTotalValue`) run on JobManager workers
    via the batch update; custom chore preconditions with `canExecuteOnAnyThread = true` run on workers once a
    provider holds more than 48 chores. Keep them pure. [code: AC/Klei.AI/AmountInstance.cs, AC/Chore.cs,
    AC/ChoreProvider.cs]
25. `PathFinderAbilities.TraversePath` of an async navigator runs on the prober thread. [code: AC/AsyncPathProber.cs]

## 4. Garbage collection and memory

26. **Full collections stop the world for about 1.4 s on a large colony** (Boehm, non-moving; ~4.5 GB heap,
    measured on 744825: 1.33-1.42 s per collection, 2-3 per minute without incremental GC). Allocation in per-tick
    code makes them more frequent. U60 turns Unity's incremental collector on via `gc-max-time-slice=3` in the
    shipped `boot.config`; each completed cycle still costs one **236-336 ms** frame, every few minutes at speed 3
    on a 6-7 GB heap, and one U60 session saw unexplained 3.7 s collections that a later one did not reproduce.
    [measured: FINDINGS.md §2, §7.4, 744825; reports/u60-port-1.md Task 1; test14-caches-subtick.md §5;
    threaded-sim-stage0-results.md §3.3, U60]
27. **Never call `GC.Collect()` and do not ship `boot.config` edits.** U60 already enables incremental GC;
    `GarbageCollector.GCMode = Manual` does not stop Boehm collections (only `Disabled` does, which also stops
    incremental slices). [measured: reports/phase2-p20.md, 744825; reports/u60-port-1.md 2.3] Measured exception (764025):
    a process made non-incremental before game code compiles (a pre-loader calling `mono_gc_set_incremental(0)`) with
    `GCMode = Disabled` in play and collections only at load end and in saves with >= 700 MB growth gave +13-17 % fps;
    `boot.config gc-max-time-slice=0` does not disable incremental. Details and safety valves: mono-runtime-and-jit.md §6b.
28. `ProfilerRecorder` "GC Allocated In Frame" is not valid in the release player; do not trust it for allocation
    rate there. [measured: FINDINGS.md §8, 744825] (U60's development player reports it: main-thread-time.md §6.)

## 5. Saving and loading

29. **`[OnSerializing]` is not read-only.** `Operational.OnSerializing` folds elapsed active/inactive time and
    restamps both start times on every building at every save; `OccupyArea` can destroy itself; `PrimaryElement`
    sanitises mass and temperature. Two saves of the same instant differ. Never run serialization concurrently with
    the game or twice "to compare". [code: AC/Operational.cs OnSerializing] [measured: reports/phase2a-build1.md
    §3.2, reports/phase2a-census.md, 744825]
30. **Every save writes outside the save file.** `SaveLoader.Save` calls `RetireColonyUtility.SaveColonySummaryData`
    (rewrites `RetiredColonies\<colony>\<colony>.json`), the timelapse/preview writer, updates the "resume" pointer
    (KPlayerPrefs `SaveFilenameKey/`) when `updateSavePointer` is set, and ends with `GC.Collect()`. Test saves made
    on a copy of a real colony write into that colony's RetiredColonies folder. [code: AC/SaveLoader.cs Save]
    [measured: FINDINGS.md §7.6-7.7, 744825]
31. **The save freezes the main thread for seconds.** 8.5 s for a 19.1 MB save on McBench (744825), split roughly
    serialisation 4.1 s, own code incl. GC 2.6 s, compression 1.6 s. [measured: FINDINGS.md §7.6, 744825]
32. **Saves are not backward compatible.** U60 writes save version 7.39 and header build 763325; the live build
    (7.38, 744825) refuses newer saves (`LoadScreen` / `MainMenu` checks `buildVersion` and minor version). Keep test
    saves per branch; a colony played on the test branch cannot go back to live, so test on a copy.
    [code: AC/SaveManager.cs, AC/LoadScreen.cs, AC/MainMenu.cs] [measured: reports/u60-port-1.md, U60]
33. **KPlayerPrefs `AutoResumeSaveFile`** makes the main menu's resume path load that file once (the key is deleted
    when used). Handy for test harnesses; remember it is consumed. Each `KPlayerPrefs.Set*` rewrites the prefs file
    synchronously. [code: AC/MainMenu.cs ResumeGame, FP/KPlayerPrefs.cs]
34. **Serialized data is keyed by type name and field name.** Renaming a component class or namespace orphans
    its data; a renamed or retyped field is skipped and keeps its initializer value. Removing a mod drops objects
    of mod-only prefabs. An exception other than `ArgumentException` during a component's deserialisation aborts
    the whole load. [code: AC/SaveLoadRoot.cs, FP/KSerialization/DeserializationMapping.cs, AC/SaveManager.cs]
35. `KMonoBehaviour` is already `[SerializationConfig(MemberSerialization.OptIn)]`; declaring `OptOut` on a subclass
    throws. Plain classes without the attribute serialise all public fields. [code: FP/KSerialization/SerializationTemplate.cs]
36. Loading a save whose mod list differs opens a modal dialog that pauses the game (`SpeedControlScreen` uses a
    pause counter; unpause with the matching call). [measured: FINDINGS.md §8, 744825]
250. **A mod's schedule group id in a save breaks the colony once the mod is gone.** `ScheduleManager.OnSpawn` resolves
    every block's group by id: an unknown id logs `Debug.LogError` (crash screen), the next call throws, and the rest of
    `OnSpawn` (assigning Duplicants to schedules) is skipped; `Schedule.Tick` throws again every in-game hour. **Do:**
    write only vanilla group ids; swap the mod's blocks to a vanilla group while the save body is written (prefix on
    `SaveLoader.PrepSaveFile`, finalizer on `Game.Save(BinaryWriter)`; not a patch on `SaveLoader.Save(BinaryWriter)`,
    #242) and restore them in a `ScheduleManager.OnSpawn` prefix from your own saved list (measured: the swapped save
    loads cleanly without the mod, Exercise hours as Work; batches 11a and 15). [code: AC/ScheduleManager.cs OnSpawn, AC/Schedule.cs Tick; measured: test batch 11a]
    (attributes-traits-skills-effects.md "Adding a shift")
251. **Saved capacity limits do not follow a capacity change.** `CapacityControlSideScreen` saves `slider.maxValue` as a
    number when the slider is at the end (not infinity), and Spaced Out cargo bays (`CargoBayCluster`) save
    `userMaxCapacity` unclamped, so a bay scaled down still believes it has room. Bins, fridges, the Storage Tile and the
    Automatic Dispenser clamp to `storage.capacityKg` (default infinity = follows it). [code: AC/CapacityControlSideScreen.cs,
    AC/CargoBayCluster.cs, AC/StorageLocker.cs] (storage-deliveries-and-requesters.md "Changing a storage building's
    capacity")

## 6. Game logic, UI code and build quirks (37-68, 94-118, 167-183, 201-203, 215-223, 252-255): see PITFALLS-game-logic.md

Read in the game's code (U60-763325); the test mod features built on 94-118 and 167-183 ran in game on 2026-11-18.

One-line index of these entries: `PITFALLS-index.md` (moved there on 2026-11-19).

## 6b-6g. Performance, threading and patching pitfalls (69-91, 119-132, 258-269): see PITFALLS-performance-and-threads.md

The full entries (why, what to do, evidence) are in `PITFALLS-performance-and-threads.md`; numbers are unchanged, so
"PITFALLS.md #NN" references resolve there. Read that file before any performance, threading, caching or
Harmony-heavy work. 69, 70 and 82 matter to every mod.

One-line index of these entries: `PITFALLS-index.md` (moved there on 2026-11-19).

## 7. Testing practice

46. **Keep in-game tests short and drive them**; trigger the event (save, collection, state) instead of waiting.
    fps differs by about +-25% between identical runs; compare normalised section costs over at least three runs.
    [measured: FINDINGS.md §2, CLAUDE.md]
47. **Never test on a real save**; work on a copy, and remember pitfalls 30 and 32.
48. Steam Workshop updates at launch can force a "restart required" dialog that blocks automation.
    [measured: FINDINGS.md §8, 744825]
92. **Steam offline blocks automated launches.** With Steam logged off (`LogonFailure No Connection`), a launch waits on
    Steam's "cloud sync failed" dialog (`SynchronizingCloud "syncfailed"` in `Steam\logs\console_log.txt`) until someone
    clicks; retries are ignored while it is pending. Check Steam is online before a scripted session and read that log
    when the game does not appear. [measured: reports/test14-caches-subtick.md §4, U60]
93. **`mods.json` is rewritten by the game when the Steam subscription list changed.** Unsubscribing Workshop mods takes
    effect at the next launch with Steam online, when the game rewrites `mods.json`; a byte-compare "restore check" in a
    test harness then fails for reasons outside the test. Snapshot `mods.json` right before each session, not once per
    day. Observed: the next launch with Steam online logged "Latent uninstall of mod ..." and "Subscribe to mod ..."
    while still at the main menu and rewrote `mods.json` (unsubscribed entries gone, a disabled entry kept with its
    `crash_count`). [measured: reports/test15-combined-zoom.md §0; test14-caches-subtick.md §9, U60]

## 8. Seen running mods in game (133-166, 184-200, 204-214, 224-244): see PITFALLS-seen-in-game.md

Observed on U60-763612 while running the test mod in game on 2026-11-18 and 2026-11-19 (184-185 in a standalone Win32 repro).

One-line index of these entries: `PITFALLS-index.md` (moved there on 2026-11-19).

## Changed in U60

- New: pitfalls 4 (dev asserts live), 7 (netstandard facade), 9 (CollectDescriptors), 11 (Action enum shift),
  incremental GC on by default (26-27), save version 7.39 (32), event-handler style and `Unsubscribe_2` (57), plus the
  API changes listed in 12.
- Added 2026-11-17 evening from the project's U60 measurement reports: 69-80.
- Added 2026-11-17 night (threading, caching, sub-tick, zoom reports): 81-93; corrected 22 (SimDLL from a worker),
  26 (incremental collection frames), 76 (inlining canary, patch costs).
- Added 2026-11-17 from the test mod work (game code read; the mod code compiles, not run): 62-68, 94-97, 98-109, and a
  second instance in 10; 110-118 after the test mod review fixes (game code read; the workarounds compile, not run).
- Added 2026-11-17 late night (whole-sim threading, 763612 port, zoom tests): 119-123; revised 81, 86, 89, 90, 91.
- Added 2026-11-18 (Mono runtime and JIT settings, release player, pre-loader, mods.json, real sim thread): 124-132.
- Added 2026-11-18 from the test mod in-game test batches 1-5: 133-166 (section 8); from the day's feature findings:
  167-183 (game code read) and 184-187 (measured); #62 gained the `World` alias case. Same day: section 6 moved to
  PITFALLS-game-logic.md and section 8 to PITFALLS-seen-in-game.md (regrouped by topic), numbers unchanged.
- Added 2026-11-18 evening from test batches 6-7 and the leftovers batch (U60-763612): 188-200 (measured, in
  PITFALLS-seen-in-game.md; #156 gained the pending-destruction merge, #178 the game's own `RemoteWorkerDock` case) and
  201-203 (game code read, in PITFALLS-game-logic.md).
- Added 2026-11-19 from test batches 8-9 (U60-763612): 204-214 (seen, PITFALLS-seen-in-game.md); from the day's
  feature findings: 215-223 (game code read, PITFALLS-game-logic.md); #201 now covers Duplicants (`MinionModifiers`).
- Added later on 2026-11-19 from test batches 10-12 and their findings: 224-234 (seen, written by the test agents in
  PITFALLS-seen-in-game.md); 250-251 and 256-257 (here, sections 5 and 1), 252-255 (PITFALLS-game-logic.md), 258
  (PITFALLS-performance-and-threads.md); #28 narrowed to the release player; #120 and #211 point to the cause found for
  #230. Numbers 235-249 were left free for the test agents' entries.
- Indexed 2026-11-19 late: 235-238 (seen, batch 13, written by the test agent in PITFALLS-seen-in-game.md).
- Added 2026-11-19 evening from the research project's released-build and measurement reports (sessions H-O, the feature
  audit, the 763796 port, the Mono rebuild, the zoom-out study): 259-269 (PITFALLS-performance-and-threads.md section
  6g). 239-249 stay free for the test agents.
- Indexed 2026-11-20 from test batches 14-15 and a read of the performance mod's guard code (U60-763796): 239-240 (written by the
  test agent) and 241-244 (PITFALLS-seen-in-game.md); #227 now has its cause (item faller) and fix; #232 lists the performance mod's
  guarded methods; #250 and #203 hook the save body through `PrepSaveFile`/`Game.Save` (#242). 245-249 stay free.

## Not investigated

- A worker-thread `LogError` was not observed in game; from code it cannot reach the crash dialog (#82).
- Behaviour of these pitfalls on the eventual optimised U60 release build.

## Sources

- U60 decompile: KCrashReporter, Debug, DebugUtil, DevOnly, SaveLoader, MainMenu, LoadScreen, SaveManager,
  Operational, IGameObjectEffectDescriptor, IEntityConfig, IHasDlcRestrictions, KMod/*.
- The retired research project's `FINDINGS.md`, `CLAUDE.md`, reports (not kept; the facts are in the entries): u60-port-1, test9-builds-9-10, phase2a-build1, phase2a-census,
  phase2-p20, build3-panels-and-verify, build10-options-and-release, u60-data/members.txt; for 69-80: g0b-design,
  g0b-results, brains-stage1, u60-port-2, parallel-packs, packA-exact-fixes, test8-soak, threaded-sim-feasibility,
  build11-jet-brains, u60-panels, test10-panels-jet; for 81-93: threaded-sim-stage0, threaded-sim-stage0-results,
  threaded-sim-stage1-design, threaded-sim-stage1b, stage1a-unity-caches, coarse-tick-engine, subtick-30hz,
  test13-nav-and-baselines, test14-caches-subtick, m0-engine-time.
- Writer reports for the topical files (each item there is code-tagged).

- **Cloning a UI kanim breaks the original** (the test mod Duplicant customiser, 2026-11-23, measured): `Instantiate` of a
  `KBatchedAnimController` UI object (e.g. `CharacterContainer.bgAnimController`) copies `KBatchedAnimCanvasRenderer.uiMat`
  (a public Material field) by reference; the clone's `SetBatch` then `Object.Destroy`s "its" old material, which is the
  original's, and the original throws `NullReferenceException` in `CopyPropertyBlockToMaterial` every frame (the crash screen
  opens). Clone under an inactive parent and set `uiMat = null` on every renderer of the clone before activating it.
