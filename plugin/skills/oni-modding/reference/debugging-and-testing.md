# Debugging and testing

Build: U60-763325 (public_testing, buildid 26714353). Verified: 2026-11-17; "Testing aids" added 2026-11-18 from the
U60-763612 session reports, and extended the same day from the test mod's harness (`<mod repo>\tools\`, five test
batches), and again that evening (leftovers batch, batches 6-7: in-session load, test labs, their traps). Revised
2026-11-26: pointers into the performance project's folder (being deleted) replaced by the patterns they held; McDrive,
the unpaused-quit stall and IL fingerprinting under Moono added. Confidence: high for logging, crash reporter and debug mode (code read); medium for the project tooling description (from project docs and probe source).
Read this when: you need to read logs, log safely from a mod, enable debug keys / sandbox / ImGui dev tools, understand why the game showed a crash dialog or disabled your mod, or drive the game automatically for tests.
Related: mod-loading-and-packaging.md, project-setup-and-harmony.md, performance-and-threading.md, frame-loop-and-scheduler.md, save-load-and-serialization.md.

## Summary

- Log: `%USERPROFILE%\AppData\LocalLow\Klei\Oxygen Not Included\Player.log`; the previous run is `Player-prev.log` in the
  same folder. Game lines look like `[14:36:10.881] [1] [INFO] Loading MOD dll: McProbe.dll` (UTC time, managed
  thread id, level). [measured: Player.log 2026-11-17, U60; code: FP/Debug.cs]
- **`Debug.LogError`, `Debug.LogException`, `Debug.Assert(false)`, `DebugUtil.LogException`, `PUtil.LogError` and
  `PUtil.LogException` all open the crash dialog** ("Oops"), pause the game, and by default quit the game when the dialog
  closes. Use `Debug.Log` / `Debug.LogWarning` / `PUtil.LogDebug` / `PUtil.LogWarning` / `PUtil.LogExcWarn` for
  anything recoverable. [code: AC/KCrashReporter.cs HandleLog; FP/Debug.cs]
- Any uncaught exception that reaches Unity (an exception in `Update`, a coroutine, an event handler) is logged as
  `LogType.Exception` and opens the same dialog.
- The crash dialog auto-disables every non-Dev mod whose assembly or patched method appears in the stack trace.
  Develop in `mods\Dev\` to avoid losing your enabled state, and to get a "continue" button. [code: AC/ReportErrorDialog.cs BuildModsList]
- Debug mode: create an empty `debug_enable.txt` in `OxygenNotIncluded_Data\` or in the game root (or `debugEnable: true`
  in `<game>\settings.yml`). It enables the debug hotkeys and the ImGui dev tools (Ctrl+BackQuote).
  [code: AC/DebugHandler.cs DebugHandler(); FP/Klei/GenericGameSettings.cs]
- Most useful keys with debug on: Ctrl+F4 instant build, Backspace debug paint/free camera/reveal, Ctrl+F2 spawn dupe,
  Alt+Z super speed, Ctrl+U ultra test mode (`Time.timeScale` 30), Alt+F3 `GC.Collect()`, Alt+Q teleport selected.
- Sandbox: Shift+S toggles `Game.Instance.SandboxModeActive` if the save has `SaveGame.Instance.sandboxEnabled`.
- Auto-load a save on boot: set KPlayerPrefs key `AutoResumeSaveFile` to the save path (from your mod's `OnLoad` or by
  editing `kplayerprefs.yaml` while the game is closed). [code: AC/MainMenu.cs ResumeGame]

## Logging APIs

Klei's global `Debug` class (namespace-less, `FP/Debug.cs`) shadows `UnityEngine.Debug` in game code and in mods that
do not import `UnityEngine.Debug` explicitly.

| Call | Where it goes | Crash dialog? |
|---|---|---|
| `Debug.Log(obj)`, `Debug.LogFormat` | `Console.WriteLine("[time] [tid] [INFO] ...")` -> Player.log | no |
| `Debug.LogWarning`, `LogWarningFormat` | same, `[WARNING]` | no |
| `Debug.LogError`, `LogErrorFormat` | Console `[ERROR]` **and** `UnityEngine.Debug.LogError` | **yes** |
| `Debug.LogException(e)` | `UnityEngine.Debug.LogException` | **yes** |
| `Debug.Assert(false, msg)` | `LogError("Assert failed: ...")` | **yes** |
| `DebugUtil.LogArgs`, `LogWarningArgs` | Log / LogWarning | no |
| `DebugUtil.LogErrorArgs`, `DebugUtil.LogException(ctx, msg, e)` | LogError (LogException also stores `e` for the reporter) | **yes** |
| `DebugUtil.DevAssert`, `DevLogError`, `DevLogErrorFormat` | LogWarning only (despite the names) | no |
| `DebugUtil.Assert(cond, msg)` | `Debug.Assert` -> LogError | **yes** |
| `DevOnly.Assert` (`[Conditional("DEVELOPMENT_BUILD")]`) | `DebugUtil.Assert` | **yes**, and live inside U60 test-branch game code |
| `UnityEngine.Debug.Log` / `LogWarning` | Unity log (also in Player.log) | no |
| `PUtil.LogDebug` / `LogWarning` / `LogExcWarn` (PLib) | `Debug.LogFormat` / `LogWarningFormat` with `[PLib/<assembly>]` prefix | no |
| `PUtil.LogError` / `LogException` (PLib) | `Debug.LogErrorFormat` | **yes** |

[code: FP/Debug.cs, FP/DebugUtil.cs, FP/DevOnly.cs; PLib's `PUtil.cs`]

Notes:
- After 10,000,000 messages `KCrashReporter.HandleLog` calls `Debug.DisableLogging()`; all `Debug.*` output then stops.
  Do not log per frame or per object in a loop. [code: AC/KCrashReporter.cs HandleLog, MAX_LOGS]
- Klei `Debug.Log` writes with `Console.WriteLine` and is callable from worker threads (the thread id is in the line).
  The crash hook is Unity's `Application.logMessageReceived`, which Unity documents as main-thread only, so an error
  logged from a worker thread probably does not open the dialog [web: https://docs.unity3d.com/ScriptReference/Application-logMessageReceived.html, unverified].
- Prefix your lines (`[MyMod] ...`) so they can be grepped. A safe helper:

```csharp
static class Log {
    public static void Info(string m) => Debug.Log("[MyMod] " + m);
    public static void Warn(string m) => Debug.LogWarning("[MyMod] " + m);
    public static void Exception(string what, Exception e) => Debug.LogWarning("[MyMod] " + what + ": " + e);  // not LogError
}
```

## Crash reporter rules (`KCrashReporter`)

`KCrashReporter.OnEnable` subscribes `HandleLog` to `Application.logMessageReceived`. [code: AC/KCrashReporter.cs]

`HandleLog(msg, stack, type)`:
1. Count the message; disable logging at 10,000,000.
2. Return if `ignoreAll` (set when `OxygenNotIncluded_Data\hashes.json` lists a file whose MD5 differs, or when
   `ignorekcrashreporter.txt` exists in the working directory).
3. Ignore a fixed list of Unity noise messages and messages starting with `<RI.Hid>` / `Failed to load cursor`.
4. **Only `LogType.Exception` and `LogType.Error` continue.** `LogType.Assert` and warnings do not.
5. Return if a dialog is already up, or if `terminateOnError && hasCrash`.
6. Pause the game (`SpeedControlScreen.Pause(..., isCrashed: true)`).
7. If `App.isLoading`, store it as `SceneInitializerLoader.deferred_error` (shown after the load); else `ShowDialog`.

`ShowDialog`:
- With `settings.yml` `devBootSmoke` or a scripted profile save: logs, `App.QuitCode(1)`.
- If any mod is active (`Manager.HasCrashableMods`): `SearchForModsInStackTrace` (frame's declaring assembly is a mod
  DLL, or frame method is in a mod's `patched_methods`, or a regex `Type[.:]Method` of a patched method matches the
  string trace), then `ReportErrorDialog.PopupDisableModsDialog`: lists mods (red = found in trace), **disables found
  non-Dev mods immediately**, "continue" only if a Dev mod is enabled or `terminateOnError` is false.
- Otherwise the "submit error report" dialog.
- `ReportErrorDialog.OnDestroy` calls `App.QuitCode(1)` while `KCrashReporter.terminateOnError` is true (default).
  Test harnesses set `KCrashReporter.terminateOnError = false` before closing the dialog. [code: AC/ReportErrorDialog.cs; probe/ProbeMod.cs]
- `KCrashReporter.hasCrash` stays true for the session; later errors are then ignored while `terminateOnError` is true.

## Debug mode, debug keys, dev tools

`DebugHandler.enabled` (static) is set in the constructor from: `Application.dataPath/debug_enable.txt`,
`Application.dataPath/../debug_enable.txt`, or `GenericGameSettings.instance.debugEnable`; `DebugHandler.SetDebugEnabled(bool)`
changes it at runtime. Crash/diagnostic keys additionally need `developerDebugEnable: true` in settings.yml.
[code: AC/DebugHandler.cs]

`GenericGameSettings` is read from `<game folder>\settings.yml` (`Path.GetDirectoryName(Application.dataPath)/settings.yml`).
Useful fields: `debugEnable`, `developerDebugEnable`, `autoResumeGame` (load latest save at main menu), `disableAutosave`,
`sleepWhenOutOfFocus`, `disableGameOver`, `disableFogOfWar`, `quickDevTools`, `keepAllAutosaves`, `devBootSmoke`
(quit with exit code after reaching the main menu: 1 if a crash happened), `devBootModReport` (writes
`<game>\modReport.json`), `scriptedProfile.saveGame`. Setters are private: change at runtime with Publicizer or
reflection. [code: FP/Klei/GenericGameSettings.cs; AC/KMod/Manager.cs Sanitize, WriteDevBootReport; AC/MainMenu.cs]

Default debug bindings (category "Debug", `Global.GenerateDefaultBindings`, handled in `DebugHandler.OnKeyDown`, all
ignored unless `DebugHandler.enabled`) [code: AC/Global.cs lines ~159-206]:

| Keys | Action | Effect |
|---|---|---|
| Backspace | DebugToggle | debug paint screen, free camera, reveal fog of war, spawn all worldgen |
| Ctrl+Backspace | DebugToggleFastWorkers | `Game.Instance.FastWorkersModeActive` |
| Ctrl+F4 | DebugInstantBuildMode | `DebugHandler.InstantBuildMode` (build with no materials, instant) |
| Ctrl+F2 / Alt+F2 | DebugSpawnMinion / ...AtmoSuit | spawn a duplicant at the cursor |
| Ctrl+F6 | DebugDig | dig cell under cursor |
| Ctrl+F8 | DebugExplosion | explosion at cursor |
| Ctrl+F9 | DebugDiscoverAllElements | discover all elements |
| Ctrl+F5 | DebugSlowTestMode | `Time.timeScale` 0.06 toggle |
| Ctrl+U | DebugUltraTestMode | `Time.timeScale` 30 toggle |
| Alt+Z | DebugSuperSpeed | `SpeedControlScreen.ToggleRidiculousSpeed()` |
| Alt+= / Alt+- | DebugGameStep / DebugSimStep | step one frame / force one sim step |
| Alt+F3 | DebugCollectGarbage | `GC.Collect()` |
| Alt+F7 | DebugInvincible | `DebugHandler.InvincibleMode` |
| Alt+F10 | DebugForceLightEverywhere | full light |
| Alt+P | DebugPathFinding | `DebugHandler.DebugPathFinding` |
| Alt+Q / Ctrl+Q | DebugTeleport / DebugGotoTarget | move selected object / send brains to cursor |
| Alt+F1 | DebugToggleUI | screenshot mode (hide UI) |
| Alt+1..4 | SreenShot1x/2x/8x/32x | screenshots next to the save |
| BackQuote | ToggleProfiler | sends a profiler toggle to the SimDLL |
| Ctrl+F12 / Ctrl+Shift+F12 | DebugTriggerException / DebugTriggerError | test the crash path (needs developerDebugEnable) |

Every consumed debug key sets `Game.Instance.debugWasUsed` and `KCrashReporter.debugWasUsed` (sent with metrics).

ImGui dev tools [code: AC/DevToolManager.cs; AC/Global.cs Update/LateUpdate]:
- `DevToolManager.UpdateShouldShowTools`: only when `DebugHandler.enabled`; **Ctrl+BackQuote** toggles. First use shows a
  warning that must be accepted (stored as KPlayerPrefs `ShowDevtools` = 1).
- Menu: Debuggers/Sim Debug, State Machine, Save Game Info, Performance Info, Nav Grid, Chore, StatusItems, UI,
  StringsTable, Critter Info, Batched Anim, Debug Mode Toggle (instant build checkbox), Scene/Browser, Scene/Inspector,
  Help/Command Palette. Ctrl+Space opens the command palette; Comma pings the hovered object (when tools are shown or
  `quickDevTools`).
- Writing your own: subclass `DevTool` (public parameterless constructor, override `RenderTo(DevPanel panel)`, use
  `ImGuiNET.ImGui`). The menu's reflection scan runs in `Global`'s field initializer, before mods load, so a mod's
  DevTool is **not** in the Debuggers menu; it does appear in the Command Palette ("Open DevTool: ..."), which scans
  when generated. [code: AC/Global.cs field `DevTools = new DevToolManager()`; AC/DevToolCommandPaletteUtil.cs] (palette
  visibility [inferred], not run)

Sandbox [code: AC/ToolMenu.cs OnKeyDown; AC/Game.cs]:
- `SaveGame.Instance.sandboxEnabled` is a per-save flag (set at new game from the Sandbox custom setting, or unlocked from
  the top-left toggle). Shift+S (`Action.ToggleSandboxTools`) flips `Game.Instance.SandboxModeActive` when it is set.
- Sandbox tools: Shift+B brush, N sprinkle, F flood, K sample, H heat gun, J stress, C clear floor, X destroy, E spawn
  entity, R reveal, Z critter, T story trait; tool options in `SandboxToolParameterMenu`.
- `Game.DebugOnlyBuildingsAllowed` = debug enabled and (sandbox active or instant build).

## Testing a mod: practical loop

1. Build, copy to `mods\Dev\<Mod>\`, start the game, enable it in Mods (or pre-enable in `mods.json`), restart.
2. Grep Player.log for `Loading MOD dll: <Mod>.dll`, your `[MyMod]` lines, `Failed to load mod`, `[ERROR]`, `Exception`.
   The mod section prints one `<title>: Successfully loaded from path 'root' with content 'DLL, ...'` line per mod.
3. If boot was interrupted, the next boot is in mod safe mode; with a Dev mod enabled this is skipped automatically.
   [code: AC/KMod/Manager.cs LoadModDBAndInitialize]
4. Use a disposable save; on U60 saves cannot be reopened by the live build. [measured: CLAUDE.md, reports/u60-port-1.md]
5. Unit tests outside Unity: game assemblies can be loaded by a plain .NET Framework console app for pure logic (the
   project ran its shipping DLL against the game assemblies to test config round-trips) [measured:
   reports/build10-options-and-release.md section 3.3]. Anything touching Unity objects needs the game.

## How the performance project drove the game (McProbe)

All main-thread work was done by a measurement mod, McProbe, never shipped. Its source and the scripts named below
lived in the performance project's folder, which is being deleted; the patterns are kept here. For a current harness
use the test mod's `<mod repo>\tools\` (TestProbe: HTTP on 127.0.0.1:8770/8771, the same
queue-to-main-thread design). [measured: FINDINGS.md sections 1, 7.5, 8, 744825; probe source read]

Probe mod structure:
- `ProbeMod : KMod.UserMod2`; `OnLoad` reads `probe.cfg` (key=value lines: `save`, `warmup`, `duration`, `speed`, `out`,
  `label`, `quit`, `uncapped`, `serve`, `port` (default 8765), `startpaused`, ...) from `mod.ContentPath`, installs
  timing patches (prefix `Priority.First` / postfix `Priority.Last` on every `Update/LateUpdate/FixedUpdate` of game
  MonoBehaviours and on methods listed in `extra-methods.txt`), and creates a `DontDestroyOnLoad` driver object.
- **Auto-load**: `KPlayerPrefs.SetString("AutoResumeSaveFile", cfg.save)` in `OnLoad`; `MainMenu.OnSpawn` then calls
  `ResumeGame`, which loads that path and deletes the key. The same key is what the game itself uses to reload after a
  DLC switch (`LoadScreen.Load`). [code: AC/MainMenu.cs ~399, ResumeGame; AC/LoadScreen.cs Load]
- When the game is ready (`Game.Instance` not loading): sets `GenericGameSettings.instance.disableAutosave = true`,
  `sleepWhenOutOfFocus = false`, `Application.runInBackground = true`, vsync off, `targetFrameRate = -1`, sets speed,
  closes modal dialogs and the crash screen (after `KCrashReporter.terminateOnError = false`), force-unpauses
  (`SpeedControlScreen` uses a pause counter, so it unpauses up to 16 times).
- **Batch mode** (`serve=0`): warm-up, capture N seconds, write `report-<label>-*.txt` and a frames CSV, then `App.Quit()`
  if `quit=1`. A bench script wrote `probe.cfg`, backed up the user's `mods.json` and `boot.config`, launched, waited
  for the quit and restored them (about 4 minutes a run).
- **Serve mode** (`serve=1`): `Control` starts a `TcpListener` on `IPAddress.Loopback:8765` on a background thread;
  each `GET /<command>?k=v` is parsed into a `Req`, queued on a `ConcurrentQueue`, and the HTTP thread waits up to 300 s
  on a `ManualResetEventSlim`. The driver's `Update` dequeues and executes every request **on the Unity main thread**,
  then replies `text/plain`. Commands (FINDINGS.md 7.5): `status`, `window?s=`, `speed`, `pause`, `unpause`,
  `dialogs/close`, `worlds`, `world?id=`, `camera`, `overlay?mode=`, `screenshot`, `capture/start` / `capture/stop`,
  `prof/reset` / `prof/top`, `gc?mode=&slice_ns=&collect=&step_ns=`, `get?p=`, `set?p=&v=`, `call?p=&a=` (reflection by
  dotted path, e.g. `Game.Instance.gasConduitFlow.elapsedTime`), `quit`; `help` lists the current set (more were added
  later, e.g. `save/auto`, `heaplog/*`, `census/*`). A session script started the game, sent commands as
  `Invoke-WebRequest http://127.0.0.1:8765/<command>`, and on `stop` restored the user's mods and boot.config.
  [code: probe/Control.cs, probe/Serve.cs; CLAUDE.md]
- **The later driver, McDrive** (Moono sessions, 2026-11-20/21), deliberately had **no Harmony patches**, so it changed
  no game code, tripped no Moono step-aside and ran identically on both engines. One `DontDestroyOnLoad` MonoBehaviour
  read commands appended to a file (`<n> <verb> [args]`, each n once) and wrote, per frame, the frame length and the
  sim sub-ticks advanced (`Game.simSubTick`, private), per second a status line (game time, speed, paused, focus, vsync,
  `targetFrameRate`, GC counts, `GC.GetTotalPauseDuration` on CoreCLR, `System.Runtime.JitInfo` compile time). Useful
  commands, all by reflection on the game's own members: the cycle-end autosave now (`GameClock.DoAutoSave(cycle)`,
  private, with `disableAutosave` lifted for the call), a manual save (`Game.Instance.StartDelayedSave(path, false,
  false)`), serialisation alone (`KSerialization.Manager.Clear()` then `SaveLoader.Save(BinaryWriter)` into a
  `MemoryStream` sized `lastUncompressedSize * 1.1`), timelapse off (`SaveGame.Instance.TimelapseResolution = new
  Vector2I(0, 0)`), active world, camera, speed, `uncap` (`QualitySettings.vSyncCount = 0; Application.targetFrameRate =
  -1`), and `focussleep 0` (`testing-in-the-background.md` §1). Saves were refused unless the active save's folder name
  marked it as a test copy.
- Pattern worth copying for any test harness: background thread does I/O only; game state is read and written only from
  a MonoBehaviour `Update` on the main thread.

Dev-mod quirks in mods.json the project hit [measured: FINDINGS.md section 8, 744825]:
- Probe lives in `mods\Dev\<id>` with `mod.yaml` + `mod_info.yaml`; enabled when its entry (matched by
  `distribution_platform: 4` + `id`) has the active DLC key (`"EXPANSION1_ID"` on that install) in `enabledForDlc`.
- After the dev mod's files change, the game may treat it as newly installed and reset `enabledForDlc` to `[]`;
  the scripts detect and repair this.
- Edit `mods.json` with a JSON parser, not a regex over the text: a lazy `"distribution_platform": 4 ... "enabledForDlc":
  []` match ran past an already-enabled dev entry into the next entry and enabled the player's disabled Fast Track,
  which failed to patch; the game counted a crash (`crash_count` +1) and quit. Keep a byte copy and restore it after.
  [measured: g0-stress-colony.md §8, 744825]
- A Steam Workshop update at launch shows a "restart required" dialog that blocks auto-load.
- Loading a save whose mod list differs opens a modal dialog that pauses the game.
- `ProfilerRecorder` "GC Allocated In Frame" is not valid in the release player (allocation rate unmeasured there).
  (FINDINGS-era note, 744825; U60's development player reports it, main-thread-time.md §6.) On U60 with the release `UnityPlayer.dll` swapped in, `FrameTimingManager` returned no
  frames, so render-thread and GPU times are only available under the development player; managed Stopwatch timers work
  under either. [measured: reports/sessionA-release-player.md]

### Testing aids (2026-11-18 sessions)

- **Suppress crash uploads for a modified install:** create `ignorekcrashreporter.txt` in the process's working
  directory (the game folder for a direct launch). `KCrashReporter.OnEnable` then sets `ignoreAll`; `ReportError`
  returns before uploading, and Player.log says `Ignoring crash due to ignorekcrashreporter.txt`. Use it whenever game
  files are swapped (a release `UnityPlayer.dll` makes the reporter label the build "steam-release", branch "default",
  so a crash would send a mislabelled report). Remove the file afterwards. [measured: reports/sessionA-release-player.md
  "Setup"; report: non-workshop-routes.md §4]
- **Start the game with your own environment:** `steam://` launches inherit Steam's environment. Start
  `OxygenNotIncluded.exe` directly from a child shell that sets the variables, with a temporary `steam_appid.txt`
  containing `457140` in the game folder so `SteamAPI.RestartAppIfNecessary` does not relaunch through Steam. Steam
  login, Workshop mods and the `public_testing` branch check still worked. Remove the file afterwards; never `setx` the
  variables. [measured: reports/sessionA-release-player.md "L3"; sessionD-sampler-jitflags.md]
- **Load a save without a probe mod:** with the game closed, set `AutoResumeSaveFile` in `kplayerprefs.yaml` to the save
  path; the main menu loads it and deletes the key. The game also rewrites its `SaveFilenameKey/` "resume" entry on
  every load; restore it if the save was a temporary copy (the game hides Resume when the file is missing).
  [measured: reports/install-shipping.md §2; sessionE-jitflags-confirm.md "Correctness check"]
- **Correctness checks need a launch without the probe:** the probe's patches made the performance mod stand down 12 features, and
  the performance mod's after-load save comparison refuses to run while another mod patches `SaveLoader.Save`. [measured:
  reports/sessionD-sampler-jitflags.md "Correctness"]
- **Do not load two copies of a mod.** Deploying a dev build to `mods\Dev` while the same mod is installed and enabled
  under `mods\Local` loads both. Hold the Local entry disabled (`enabledForDlc: []`) for the session and restore
  `mods.json` from a copy afterwards. [measured: reports/sessionA-release-player.md "Setup";
  threaded-sim-route7-results.md §1]
- **A mod writes files on first start:** the performance mod created `config.json` in its Local folder during every session; a
  restore check should look for files the mod creates, not only the ones the harness wrote. [measured:
  reports/sessionA-release-player.md "Restore"]
- **The test mod's harness** (`<mod repo>\tools\`, README.md there): a Dev mod (TestProbe) with an HTTP server on 127.0.0.1:8770,
  `probe.ps1 start|send|test|log|os|stop|restore`, tests are C# files compiled against publicized game + mod DLLs
  and loaded with `Assembly.Load(byte[])` (an `AppDomain.AssemblyResolve` handler matching loaded assemblies by
  simple name resolves their references), so a test can be edited and re-run without restarting. [measured: 2026-11-18,
  763612]
- **Klei `Debug.Log` / `LogWarning` never reach `Application.logMessageReceived(Threaded)`** (they go to stdout, see
  the table above), so an in-process log watcher sees only errors and exceptions; read `Application.consoleLogPath`
  (Player.log, opened with `FileShare.ReadWrite`) to count a mod's warnings. [measured: 2026-11-18]
- **Screenshots including UI, unfocused:** after `yield return new WaitForEndOfFrame()`,
  `ScreenCapture.CaptureScreenshotAsTexture()` returns the full frame with all UI canvases; works with the window
  covered or unfocused once `Application.runInBackground = true`. The texture rows are bottom-up. [measured: 2026-11-18]
- **Simulated input from inside the game:** Harmony postfixes on `UnityEngine.Input.GetKey/GetKeyDown/GetKeyUp(KeyCode)`
  and the `Input.mousePosition` getter, installed in a mod's `OnLoad`, are seen by `KInputController` (key -> Action,
  including `ShiftMouseLeft`) and by direct `Input.GetKey(KeyCode.LeftShift)` reads, despite the player's
  `aggressive-inlining` Mono option. `Input.GetMouseButton/Down/Up` are extern and fail to patch
  (`InvalidProgramException`); Klei input reads mouse buttons as `KeyCode.Mouse0..` through `GetKeyDown`, UGUI does not.
  The game cursor comes from `KInputManager.GetMousePos()`, which returns `lockedMousePos` while `isMousePosLocked`
  (Klei's ProfilingScript uses this). `KInputManager` drops all input while unfocused (`hasFocus`), and
  `KToggle`/`KButton` pointer handlers check `KInputManager.isFocused`; setting `KInputManager.hasFocus = true` for the
  duration makes simulated input and EventSystem `ExecuteEvents` clicks work with the window unfocused.
  [measured: the harness mod, 2026-11-18; code: FP/KInputManager.cs, FP/KInputController.cs, FP/KToggle.cs]
- **Hover card text:** `HoverTextScreen.Instance.drawer.DescribeDrawnText()` returns the drawn card as text
  (`" | "`-separated, rich-text tags included). [code: AC/HoverTextDrawer.cs; measured 2026-11-18]
- **Instant building from code:** `BuildingDef.Build(cell, Orientation.Neutral, null, def.DefaultElements(), 293.15f,
  playsound: false, timeBuilt: GameClock.Instance.GetTime())` after `def.IsValidPlaceLocation(null, cell, ...)` gives
  a working finished building (a Signal Switch spawned this way toggled and showed its side screen). [measured: 2026-11-18]
- **Loading a save with an extra mod** shows a `ConfirmDialogScreen` ("Mod footprint of save file doesn't match current
  mod configuration" in Player.log) that keeps the game paused until closed. [measured: 2026-11-18]
- **Profiling from outside:** an external 1 kHz main-thread sampler (suspend, read RIP, resume) needs no patches and
  costs ~3-11 % fps; JIT addresses can be named from inside the game with `mono_jit_info_table_find`. See
  main-thread-time.md §1.
- **Native crash dumps without admin rights:** this machine's machine-wide WER `LocalDumps` key makes Windows write a
  minidump of every game crash to `%LOCALAPPDATA%\CrashDumps\OxygenNotIncluded.exe.<pid>.dmp` (~95 MB). `winget install
  --id Microsoft.WinDbg --scope user` installs without elevation; its `amd64\cdb.exe` (under
  `C:\Program Files\WindowsApps\Microsoft.WinDbg_*`) runs directly: `cdb -z <dmp> -y
  "srv*<cache>*https://msdl.microsoft.com/download/symbols" -c ".ecxr;.exr -1;kn 30;q"`. ntdll, KERNELBASE, UnityPlayer
  and mono get names; JIT-compiled managed frames are bare addresses (name them from inside a live game with
  `mono_jit_info_table_find`, see above). Exception parameter address `-1` on an access violation means a #GP (e.g. a
  misaligned `movaps`), not a bad pointer. PITFALLS #157 is the first crash diagnosed this way. [measured: 2026-11-18]
- **The test mod's harness in practice** (all from `<mod repo>\tools\README.md`, 2026-11-18, U60-763612; it ran every one of
  the test mod's 42 features in five batches): `probe.ps1 start -MainMenu` stops at the main menu (Mods screen, PLib options);
  `start -WithoutMod` empties the mod's `enabledForDlc` for one launch to check that a colony made with the mod
  loads without it; `os click|move|key|wheel|drag` sends real OS input (steals focus); `oscapture.ps1` copies the
  screen, which is the only way to see a native window drawn during a load (Unity screenshots cannot). Tests live in
  `tools\tests\` (one or more per feature, modes in each file's header comment).
- **Limits of in-process virtual input:** `Input.GetMouseButton*` are extern and cannot be patched, so UGUI's own
  pointer handling (hover highlights, UI tooltips, the build menu's expanded material info) needs the real cursor
  (`os move`); `Input.GetAxis` (wheel, mouse delta) is not simulated; text entry is not simulated (set the field's
  `text`); a virtual `key?k=K` did not select the Sweep tool while a real `os key K` did (not explained). `ui/click`
  reaches buttons of a `KModalButtonMenu` hidden behind its child dialog (it hides by scaling to 0): clicking the Options
  menu's DONE while Game Options was open threw NRE in `KModalButtonMenu.Unhide` later; click by path of the dialog you
  mean. [measured: the test mod's harness, 2026-11-18]
- **New colonies from a script:** a new colony writes its first save a few seconds after embark to
  `SaveLoader.GetActiveSaveFilePath()`, which the Duplicant screen's colony name sets to `save_files\<name>` or, with
  cloud saves on, `cloud_save_files\<steam id>\<name>`; set it yourself right before Embark to keep test colonies in
  a test folder. Base-game mode for a session: with the game stopped, `kplayerprefs.yaml` `EXPANSION1_ID.ENABLED: 0` and
  `""` added to the `enabledForDlc` of the mods under test only (mods are enabled per game mode); put both back
  afterwards. [measured: the test mod's harness batch 5, 2026-11-18]
- **Harness-only traps:** a `BuildTool` driven from code without the build menu throws NRE in `PostProcessBuild` for
  non-instant builds (PITFALLS #165); utilities built with `BuildingDef.Build` are not joined, drag them with the
  utility tool instead (PITFALLS #147); after painting cells or changing a tube access's charge while paused,
  `Navigator.CanReach` stays stale until the game runs a moment; a test that leaves the virtual mouse placed keeps the
  game's cursor locked until `input/release`.
- **Harness growth, evening of 2026-11-18** (leftovers batch, batches 6-7; README "Leftovers batch", "Batch 6", "Batch 7"):
  `Tests.LeftoversTest.Load <save>` loads another ModTest save in the same session through `LoadScreen.DoLoad`
  (about 5-15 s instead of a relaunch) and `...Menu` quits to the main menu; `B6Test.cs` / `B7Test.cs` carve a test lab
  into the colony (origin kept in `%TEMP%\TestProbe\b6lab.txt`); `B7NoMod.cs` inspects a colony loaded with
  `start -WithoutMod` (a test that references no type of the mod under test runs then). Traps found there, all measured on
  U60-763612: worldgen POI objects exist only once revealed, so reveal before declaring an area free (PITFALLS #188); a
  lab near the top of an asteroid is in a Space zone and vents its air without backwalls, and small sealed rooms run
  out of oxygen (#192; seven test Duplicants suffocated); instant-built "plastic" buildings default to Solid Visco-Gel
  and melt (#191); a filter set on a just-spawned bin loses undiscovered elements (#189); a Bionic out of power takes no
  errands (#198); `Assignable.Assign` of a booster fails silently off-world or without a free slot (#195); `EventSystem`
  is ambiguous in test code (#197); `SpawnResource` merges into a chunk destroyed the same frame (#156).
- **Traps of batches 8-9 (2026-11-19, U60-763612):** `probe.ps1 test ... | Select-String -NotMatch x` drops the whole
  reply when any line matches (the reply is one string); an in-session load through `LoadScreen` leaves a mod's static
  component lists holding destroyed entries (PITFALLS #211); killing a Remote Worker Dock from code floods NREs (#212);
  a worker driven by hand while paused never completes (#213); Conveyor Loaders need Allow Manual Use for Duplicant
  deliveries (#204); receptacle stack merging, high-level Athletics and drywall over rails distort measurements (#214).
- **Traps of batch 13 (2026-11-19):** object ids kept in files between launches (`%TEMP%\TestProbe\b*obj.txt`) resolve
  to other objects in the next launch, because the id counter restarts from the save: delete them before reusing a lab;
  stored lab origins are restored the same way, so a lab step can teleport Duplicants into an old lab. A lab step that
  finds no free place must refuse rather than fall back to 0,0 (B9 built in neutronium; the session was reloaded in
  place, paused, to undo it). Work driven tick by tick while paused measures attribute gains exactly where real runs
  are too noisy (attributes-traits-skills-effects.md).
- **Flying a rocket from a test:** rockets-and-cluster-map.md "Rockets driven from code" (launch pad on a surface run,
  instant modules, `AdvancePathOneStep` without fuel, `MigrateMinion` for Duplicants).
- **Two of the owner's mods in one game:** the performance mod (the owner's performance mod, enabled during the test mod's tests) sets
  Mono JIT options (`MONO_INLINELIMIT` and `-O=...,aggressive-inlining,...`) through its `version.dll` pre-loader
  (mono-runtime-and-jit.md §4), replaces `Game.DelayedSave` for autosaves and logs `[PerfMod]` lines. It patches two
  methods the test mod also patches, `App.LoadScene` and `ChoreConsumer.FindNextChore` (harness test `PatchOverlap.cs` lists
  Harmony owners per patched method). Aggressive inlining is a candidate cause whenever a prefix on a small method does
  not run (PITFALLS #133) [inferred]; the stack-overflow crash of PITFALLS #157 was measured with the performance mod's flags on.

- **Leaving a colony from code** (quit to menu or load another save) **while it runs unpaused can stall the game for
  good.** `App.LoadScene` only sets flags; the scene changes in `App.LateUpdate`. A saved object that `Game.Update`
  destroys in that frame is destroyed while `isLoadingScene` is set, so `KMonoBehaviour.OnDestroy` calls `OnLoadLevel`
  instead of `OnCleanUp` and its `SaveLoadRoot` stays in `SaveManager`'s lists. `Game.StopBE` (an `App.OnPreLoadScene`
  handler) then reads `item.gameObject` on it and throws (`NullReferenceException at Component.ThrowDestroyed <-
  Game.StopBE <- App.LateUpdate`, 50-145 times); `isLoading` never clears, so unload + GC + StopBE repeat every frame
  and the menu never comes. Measured under Moono (whose Destroy timing copies Unity's): 3 stalls in 6 and 1 in 3 unpaused
  scripted quits at speed 3 on a late-game colony; 0 in 9 through the game's own pause menu, because `PauseScreen` is a
  `KModalButtonMenu` that pauses on show, so the quit frame's `Game.Update` runs paused and destroys nothing. Not
  tested on the original player (the same race is expected [inferred]). In a test or mod: pause first
  (`SpeedControlScreen.Instance.Pause(false)`), wait a frame, then leave the way the menu does:
  `LoadingOverlay.Load(() => PauseScreen.TriggerQuitGame())` for the main menu. Calling `PauseScreen.TriggerQuitGame()`
  directly from a behaviour's `Update` shut the sim down before later behaviours' `Update` in the same frame and crashed
  natively (access violation in `CreatureSimTemperatureTransfer.Update`). A defensive fix that worked (0 stalls in 9):
  a handler combined into `App.OnPreLoadScene` ahead of the game's, removing Unity-null entries from `SaveManager`'s
  lists (wrap it in try/catch: an exception there causes the very stall). [measured: reports/sessionAC-moono-consolidate.md
  §3, reports/moono-upstream-pr-check.md §1; code: App.cs, Game.cs StopBE, PauseScreen.cs]
- **Fingerprinting game IL** (`PatchProcessor.GetOriginalInstructions`) gives a different answer under Moono, which
  rewrites IL at load (running-under-moono.md §3): a mod that refuses to patch when the IL differs from what it expects
  will stand down there.

Session hygiene rules (owner): keep game sessions to about 10 minutes, fast-forward only when the measurement does not
concern player-felt timing, use a copied save (the bench save `McBenchU60.sav`; the owner's local copy moved into their
cloud-save folder on 2026-11-21, see running-under-moono.md §4), always `stop` the session. [measured: CLAUDE.md]

More traps and techniques from the research project's test sessions:
- **Repairing a save frozen by the state-machine error flag (PITFALLS #69).** A Harmony prefix on
  `StateMachine.Instance.Error` that logs the object and state and returns false keeps the static `error` flag clear, so
  the next fault shows. On McBench5x the first fault was a `Sickness.Cure` NRE at load; behind it 72 orphaned
  `VineBranch` SMIs threw in `GoTo` (PITFALLS #281); deleting those branches gave 0 errors. A per-bucket catch brings the
  sub-ticks back but measures a **frozen** colony (no SM changes state: a brain update read 0.48 ms there vs 1.4-1.6 ms
  once repaired). Before benchmarking an edited save, count state machines per dupe: ~72 healthy, 10-11 broken. Also
  check Player.log for one exception repeated every frame (a wedged bucket: frame-loop-and-scheduler.md). [measured:
  reports/test5-builds-5-6.md §2, test4-pathing.md §5, 744825]
- Harness traps: `GameClock.GetFrame()` advances while paused (use `GetTime()`); cached `SpeedControlScreen` references
  go stale after `LoadScreen.DoLoad`; `GC.Collect()` does nothing under `GCMode.Disabled`; `+` in a query string must be
  sent as `%2B`. [seen: reports/test4/5/7/14 sessions]
- Recording what the player sees: a GDI screen grab records whatever window covers the game; `PrintWindow` works while
  covered but reached only 14.5 fps. An in-game recorder (back buffer -> `RenderTexture` at end of frame ->
  `AsyncGPUReadback` -> JPEG on a worker) gets every frame but roughly halves fps (17.7-26.2 vs 33-38). [measured:
  reports/test15-combined-zoom.md §5]
- When checking that input left the camera unchanged, wait ~3 s after a zoom or pan: the camera eases, and an early
  reading looks like a failure. [seen: reports/mod-perf-port.md]
- Profile side effects of a launch on the original player: Steam rewrites `cloud_save_files\<id>\steam_autocloud.vdf`
  (time only) every launch; loading a copy of a colony writes into `RetiredColonies\<colony name>\` (json, cycle png);
  Steam installs subscribed Workshop mods into a fresh Moono run home. [seen: reports/mod-perf-port.md]
- Two `RailGunPayload`s were seen falling forever at x = -1 (they escape `Pickupable.deleteOffGrid`); do not delete such
  items from a test, their materials are lost. Items stuck falling below a world are a known stutter source. [seen:
  reports/phase3-pathing-and-panels.md §C]

## Changed in U60

Compared `KCrashReporter.cs`, `DebugHandler.cs`, `GenericGameSettings.cs`, `MainMenu.cs` with `AC@744825/`.
- `GenericGameSettings.ScriptedProfile` gained camera/pan, overlay, sideScreen, detailTab, screen, scriptClass fields (Klei
  profiling scripts).
- `KCrashReporter` adds popups for "OS blocked SimDLL" (`DllNotFoundException: SimDLL`) and corrupt anim files.
- `Action` enum values shifted by +1 (a new member), so hard-coded `Action` ints from 744825 are wrong.
  [measured: reports/u60-port-1.md Task 2.2]
- The U60 test build defines `DEVELOPMENT_BUILD`: `DevOnly.Assert(Game.IsOnMainThread())` in `ScenePartitioner.Insert/
  Remove/Withdraw` and `NavGrid.UpdateGraph` is live, so calling those off the main thread logs an error and opens the
  crash dialog on this branch [measured: reports/u60-port-1.md Task 2.3 (asserts found)]. Since confirmed in game:
  129 `OffsetTracker::GetOffsets is not thread safe` asserts made the crash reporter pause the game
  [measured: reports/brains-stage1.md §3.1, U60] (PITFALLS.md #70). Profiling: timing hooks cost ~20 % of fps; see
  performance-and-threading.md "Measurement pitfalls" and designing-heavy-features.md §6. The player
  itself is a development player (Player.log starts with "Player connection" lines; boot.config has
  `player-connection-mode=Listen`). [measured: Player.log 2026-11-17; reports/u60-port-1.md Task 1]
- Debug key bindings, `debug_enable.txt` check, ImGui toggle: unchanged.

## Not investigated

- Attaching a managed debugger (dnSpy / Rider to Mono) to the player; whether the development player accepts it.
- `KCrashReporter` upload path and branch rules in detail; `hashes.json` contents.
- `Application.logMessageReceivedThreaded` use (none found in the crash reporter; not searched elsewhere).
- Behaviour of sandbox unlock UI (`TopLeftControlScreen`) and `SandboxToolParameterMenu` options.
- The performance project's bench scripts beyond what is described above (gone with that folder).

## Sources

- Decompile: `FP/Debug.cs`, `FP/DebugUtil.cs`, `FP/DevOnly.cs`, `FP/Klei/GenericGameSettings.cs`, `FP/KPlayerPrefs.cs`,
  `AC/KCrashReporter.cs`, `AC/ReportErrorDialog.cs`, `AC/DebugHandler.cs`, `AC/Global.cs`, `AC/DevToolManager.cs`,
  `AC/DevToolCommandPaletteUtil.cs`, `AC/DevToolDebugModeToggle.cs`, `AC/MainMenu.cs`, `AC/LoadScreen.cs`, `AC/ToolMenu.cs`,
  `AC/Game.cs`, `AC/KMod/Manager.cs`; 744825 counterparts for the diff.
- Project: `CLAUDE.md`, `FINDINGS.md` sections 1, 7.5, 8; `reports/u60-port-1.md`; `reports/build10-options-and-release.md`;
  2026-11-18: `reports/install-shipping.md`, `sessionA-release-player.md`, `sessionD-sampler-jitflags.md`,
  `sessionE-jitflags-confirm.md`, `threaded-sim-route7-results.md`;
  `probe/ProbeMod.cs`, `probe/Serve.cs`, `probe/Control.cs`, `probe/Probe.csproj`.
- PLib `PUtil.cs`.
- 2026-11-26: performance-project reports `sessionAC-moono-consolidate.md`, `moono-upstream-pr-check.md`, McDrive source
  read; game code checked in `<refs>\game-src-u60-763796\` (`PauseScreen.cs`, `App.cs`).
- Player.log and Player-prev.log present in LocalLow on 2026-11-17.
- Web: Unity `Application.logMessageReceived` docs (unverified).
