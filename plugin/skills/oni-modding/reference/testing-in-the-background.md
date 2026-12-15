# Testing in the game without taking over the owner's PC

Written 2026-11-20 from sessions Y, Z, AA and AB of the performance project (measurements in its report
`sessionAB-moono-stalls.md`, no longer on disk: what it established is written here). Revised 2026-11-26: pointers into
the old project folder replaced by what they held; lessons of sessions AC to AF and the 2026-11-25 checks added (§2, §4).
Read this before you launch the game for a test. The owner uses this PC; a test that needs "hands off the keyboard for 30 minutes" is
the last resort, not the default.

Tags: [measured] seen in game on this PC, [read] from code, [unverified] not tested.

## 1. Why tests used to need the foreground

- A game window that is not focused ran at about 30 fps. Recordings taken while the owner typed in a terminal were
  worthless, and several sessions lost launches to it. [measured, sessions Y and AA]
- The cause is **the game's own code, not Unity and not Windows**: `App.LateUpdate` sleeps up to 33 ms per frame
  while the application is unfocused when `GenericGameSettings.sleepWhenOutOfFocus` is on, which is the default.
  [read; measured under Moono]
- Switch it off for the test process and the cap is gone. In a test mod or driver:

  ```csharp
  var prop = typeof(Klei.GenericGameSettings).GetProperty("sleepWhenOutOfFocus",
      BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
  prop.GetSetMethod(true).Invoke(Klei.GenericGameSettings.instance, new object[] { false });
  ```

  Do it in memory at start-up, in the test launch only. Do not write it into the owner's settings files (the game
  writes `settings.yml` in the game folder only from `MainMenu` with the dev setting `devAutoWorldGen` on). The
  performance project's driver mod ran exactly these two lines as a command (`focussleep 0`) at every launch; the
  test mod's harness does it at load and re-checks every frame (`tools\TestProbe\Probe.cs`, one cheap bool test a
  frame), together with `Application.runInBackground = true`. Since the property's setter is private, a
  Publicizer-built mod can also assign it directly (`Klei.GenericGameSettings.instance.sleepWhenOutOfFocus = false`).
- Under Moono (the engine replacement, section 4) this was measured: 164.6 fps focused, 162.3 minimised,
  163.4 behind another window, same launch. Moono delivers `OnApplicationFocus` to the game as Unity does; Moono's own
  PerfProbe test mod switches the same setting off for its unfocused runs. [measured; read]
- On the original Unity player the same setting is the suspected cause, but switching it off there has not been
  measured yet. [unverified] Check it once (one recording focused, one unfocused) before relying on it, and add
  the result here. Unity's own `Application.runInBackground` may also matter there.

## 2. What needs what

| Kind of test | Window in front? | Spoiled if the owner uses the PC? |
|---|---|---|
| Exactness / verify runs (a shortcut gives the game's result) | no | no |
| Counts (calls, objects, skipped work per game-second) | no | no |
| Functional checks (feature loads, no errors, save round trip) | no | no |
| Save and autosave main-thread time, per-row ms (sim, update) | no | a little: timings blur under heavy load |
| Screenshots, clicks sent as real mouse input | yes, for those seconds only | n/a |
| Final "fps as the player feels it", present/render rows | yes | yes |

Rules that follow:
- Plan the session so everything in the first four rows runs unfocused, and ask for the foreground only for the
  last two, in one short block at the end. Say how many minutes.
- Never take a screenshot of the desktop when the game is not in front: it would capture the owner's windows.
- Prefer counts and exactness to timings when the owner is active. If the owner starts another game, timing
  numbers from that period are not usable; counts still are.
- Log the foreground state with every recording (who had focus, for what share of the window) so a reader can
  tell which numbers were taken under load. The drivers sampled the foreground process id once a second
  (`GetWindowThreadProcessId(GetForegroundWindow())`) and the owner's idle time (`GetLastInputInfo`); input newer than
  the driver's own last action meant the owner was active, and timed recordings waited until they had been idle 60 s.
  Paired in-launch comparisons (A/B windows alternating) stay valid under owner load; absolute frame times do not
  (7.36 ms against the 5.85 ms reference in one such run).
- Other agents' builds and unit tests on the same PC show up too: sample other processes' CPU time per recording
  (`Get-Process` `TotalProcessorTime`, two snapshots) and note it; one autosave measured 3.8 s instead of 0.85 s because
  a build started at that moment.
- Send input through the test mod (method calls), not simulated key presses or mouse clicks: those go to whatever
  window is in front, and a modal dialog swallows them (session Y's final check died on the game's
  "MOD DIFFERENCES" dialog this way).

## 3. Do not disturb the owner's profile either

- Never load the owner's real or cloud colonies. Copies of the benchmark save only.
- A colony copy with the same name as theirs writes into their `RetiredColonies\<name>` folder (timelapse pictures and
  the colony summary json). Back that folder up before a session and restore it after, or use an isolated profile.
- Keep CPU-heavy offline work (builds, test suites) out of the time the game is being measured, and run it at
  low priority at other times.
- Do not use WMI/CIM performance queries for per-core CPU sampling during a run: one froze the whole PC for
  1–4 s at a time (session Z). `typeperf` was fine.
- PresentMon and similar present-based meters cannot see Moono's main-thread stalls (it re-presents the last
  picture); take worst frames from an in-process driver.

## 4. Under Moono (oni-moono, the engine the project now targets)

- `--no-focus` opens the window without taking focus. [measured]
- `--background`: desktop mouse and keyboard never reach the window, which counts as focused; injected input then
  cannot be overridden by the real cursor (it was, once, while the game had the foreground without this flag).
  Always together with `--no-focus`, and a driver must never try to bring the window forward (its Alt presses go to
  the owner's window). [measured]
- `--run-home <dir>` redirects Documents, LocalAppData and LocalLow into `<dir>`: the test never touches the
  owner's profile, mods list, saves or Player.log. Verified with the real Steam client: 0 differences in their
  profile after every launch. [measured] Put a copy of the save and the mods you need inside it.
- `--renderer vulkan` explicitly: a killed start-up leaves a guard that silently falls back to OpenGL.
- Do not pass `--game`: without it Moono sets `SteamAppId` itself; with it the game's SteamManager quit at start-up.
- `--headless` / `--batchmode` exist: no window, no graphics device, paced at 60 Hz unless
  `Application.targetFrameRate` is raised; cannot render (no timelapse, no screenshots). [read, unverified in game]
  Good candidate for exactness and count runs.
- Launch through WMI (`Win32_Process.Create` with `SW_SHOWMINNOACTIVE`) so the game is no child of the foreground
  terminal and inherits no foreground right; send the window behind all others (`SetWindowPos HWND_BOTTOM`, no
  activation) and minimise it; BelowNormal priority. Moono keeps rendering minimised. [measured]
- Before each launch wait until no `OxygenNotIncluded`, `OniMoono` or `Restarter` process has existed for ~20 s
  (another agent may be between two launches); stop only a process whose path is your player folder and whose command
  line names your run home. [measured]
- Leaving a running colony from code stalls the game in some quits: pause first (`debugging-and-testing.md`,
  "Leaving a colony from code").
- Driver and harness to use: `oniprobe` (the `oni-testing` skill), grown from the test mod's `probe.ps1` that §5b describes. Moono specifics (options, versions,
  what differs, performance): `running-under-moono.md`.

## 5. On the original engine

- No `--no-focus` or run-home there. Start the game, then hand the foreground back to the window that had it, and
  switch `sleepWhenOutOfFocus` off as in section 1 (see the [unverified] note there).
- The profile is the owner's real one: back up and restore `mods.json` (compare content, never put an older copy
  over one the game rewrote), `kplayerprefs`, `RetiredColonies`, the save listings; verify by hash afterwards.

## 5b. The test mod's harness in background mode [first run 2026-11-22, test session 1: 4 launches, ~35 game minutes]

Measured in session 1 (`...\scratchpad\findings\TestSession1.md` has the details):
- Works end to end under Moono: Moono finds the Steam install, loads the test mod + the harness mod from the run home's `mods\Dev` with
  the written `mods.json` (no reset of `enabledForDlc`), the harness mod sees the marker, the save loads. [measured]
- Times: `start` to colony ready **18-31 s** with `B5_E1_SO.sav` (cycle 1, 1.5 MB); `stop` 1-2 s (clean `App.Quit`);
  test compile ~1 s; a screenshot ~1 s. fps 49-60 with `--max-frame-rate 60`. [measured]
- Owner profile: 0 differences after each of the 4 launches; no game process left. [measured]
- **`--no-focus` did not hold while loading**: the game window had the foreground in 3 of 4, 3 of 4 and 2 of 3 samples
  (3 s apart) in launches 2-4 (0 of 6 in launch 1), taking it from Windows Terminal. `probe.ps1` now minimises the window
  (`ShowWindow SW_MINIMIZE`, no input) as soon as it exists and again when ready; Windows then activates the next window.
  Even so the game held the foreground in 2 of 3 load samples once: expect up to ~10 s of focus while it loads; the cause is
  on Moono's side (not investigated). [measured]
- **Minimised, Moono keeps running**: 56 fps, `Screen` stays 2560x1369, in-process screenshots unchanged. [measured]
- The window is 2560x1369, not 1440 (the taskbar's height is taken off). [measured]
- In-process screenshots work through `ScreenCapture.CaptureScreenshot(path)` (`source=ScreenCapture.CaptureScreenshot file`),
  behind other windows and minimised. [measured]
- VirtualInput (keys, world clicks, tool drags) works unchanged: InstantSwitchToggle 13/13, utility drags. [measured]
- **Test DLLs need `GenerateAssemblyInfo=true`**: Publicizer writes its `[assembly: IgnoresAccessChecksTo]` through the
  AssemblyInfo step; `TestBuild.csproj` had it off, so every test failed under CoreCLR with `MethodAccessException`
  (Mono never checked). Fixed. [measured]
- Game build 764025 vs the test mod compiled against `managed-763325`: no feature broken, no MissingMethod/TypeLoad, 0 exceptions;
  the test mod also compiles 0/0 against `<refs>\managed-764025`. [measured]
- Iterator tests: an exception or timeout used to leave the outer iterators undisposed, so their `finally` blocks never ran
  (a Blueprints test left its temporary library root set and a folder in `%TEMP%`). `Runner` now disposes the stack. [measured]
- Young colonies need setup first: carve open air away from hot biomes (Ceres has magma under its start; displaced humid
  gas freezes to Snow in a -40 C pocket and entombs small buildings), power buildings (DevGenerator + dragged wire),
  research everything and discover materials before Blueprints placement. `tests\Lab1.cs` does these. [measured]
- Cluster test 1 (2026-11-22, 8 launches, ~31 min; `...\scratchpad\findings\Cluster-Test1.md`): several world generations
  per launch work in one session (main menu -> generate -> embark -> verify -> save -> load -> quit to menu -> next), each
  ~10 s of generation. UGUI pointer paths can be driven in-process without the OS mouse: build a `PointerEventData`
  (`UnityEngine.EventSystems.EventSystem.current`: Assembly-CSharp has its own global `EventSystem` class that shadows it in
  tests) and call `ExecuteEvents.Execute` with `pointerDownHandler`/`beginDragHandler`/`dragHandler`/`endDragHandler`/
  `pointerUpHandler` (`tests\NewColonyPointerTest.cs`). [measured]
- **Do not load a save within seconds of Embark**: `Game.DelayedInitialSave` still runs `SaveLoader.InitialSave` a few
  seconds after a new colony starts; a `LoadScreen.DoLoad` in that window let it run against a torn-down sim and the
  process died natively in `SimDLL!SIM_BeginSave` (base-game colony; dump in the run home). Wait ~10 s after embark (or for
  the "Saved to" log line) before loading. [measured once]

- Test session 2 (2026-11-22, 5 launches, ~25 min): Steam installs subscribed Workshop mods into the run home's `mods` folder
  and the main menu then shows a "MOD EVENTS" dialog (close it with `send dialogs/close`); a new colony opens on the story
  intro ("ALERT ... BEGIN", `ui/click?text=BEGIN`). Owner profile 0 differences after each launch. [measured]

- Duplicant test 1 (2026-11-23, 8 launches, ~35 min): **the focus grab while loading is explained and fixed.** A windowed
  resolution larger than the work area (`kplayerprefs` `ResolutionWidth/Height` 2560x1440, `FullScreen: 0`) makes the game's
  `GraphicsOptionsScreen.SetResolutionFromPrefs` ask Moono for it, and Moono maximises the window
  (`GlfwPlatform.SetResolution` -> `window.Maximize()` = `ShowWindow(SW_MAXIMIZE)`), which restores a minimised window and
  activates it (~3 s in front, every launch). `probe.ps1` now writes `FullScreen: 1` for sizes that do not fit (moved, not
  activated) and starts the game through WMI (no foreground right inherited from the terminal): 0 foreground samples in 7
  launches (sampled every 300 ms). [measured]
- **Minimised, Moono ignores window-size changes**: a 1280x800 windowed start came up 2560x1440, and `Screen.SetResolution`
  from a test changed nothing. Small-window runs: `-NoMinimize` (window sent behind all others, not minimised). [measured]

How the test mod's `tools\probe.ps1 <action> -Background` worked, the design `oniprobe` keeps:
- `start -Background` refuses (exit 3) when any `OxygenNotIncluded`/`OniMoono`/`Restarter` process exists and prints
  who and since when; otherwise snapshots the owner's profile, fills the run home `tools\.runhome\home` (copies of
  `save_files\ModTest\` only, MyMod + TestProbe deployed as Dev mods with `-p:OniUserDir=<run home's Klei folder>`,
  a `mods.json` enabling exactly those two, a `kplayerprefs.yaml` with no intro, no patch notes and volume 0) and starts the
  installed Moono player with `--run-home --no-focus --renderer vulkan --game-tweak none --splash none --log-paths full
  --crash-dialog off --no-tweaks-menu --max-frame-rate 60`, 2560x1440 borderless. [read: options from Moono's
  `Options.cs` and the performance project's session AB/AC drivers]
- The window is sent behind all others (`SetWindowPos HWND_BOTTOM`, no activation) and minimised, and runs at BelowNormal
  priority; the foreground owner is sampled while it loads. [measured: see above, the minimise was needed]
- TestProbe switches to background mode when `testprobe-background.cfg` exists in `Util.RootFolder()` (only ever written
  into the run home), turns `sleepWhenOutOfFocus` off in memory at load and every frame, and serves on port 8771. [measured]
- `stop -Background` quits, kills only a process from the Moono player folder whose command line names the run home,
  then reports leftover game processes, the owner-profile diff and the run home's Player.log
  (`home\AppData\LocalLow\Klei\Oxygen Not Included\Player.log`: Moono's `Application.consoleLogPath` is that file, so
  `--log` is not passed; with `--log FILE` a mod reading `consoleLogPath` would read a file nobody writes). [measured]
- Facts found on the way [read]: `--run-home` redirects `Application.temporaryCachePath` but not .NET's
  `Path.GetTempPath()`, so a mod's `%TEMP%` files are shared with the owner's; Moono has no
  `ScreenCapture.CaptureScreenshotAsTexture` (only `CaptureScreenshot(path)`), so in-process capture must go through a
  file; Moono's `Input.GetMouseButton*` are managed (patchable, unlike Unity 6's externs); test DLLs loaded with
  `Assembly.Load(bytes)` do not get Moono's `ModAccess` treatment, but Krafs.Publicizer 2.3 already emits
  `IgnoresAccessChecksTo` for every publicized assembly.
- Moono is not the original player: confirm UI layout and visuals on the original in the short foreground block.

## 6. Checklist before a launch

1. Is another agent using the game? One at a time.
2. Is a game process already running? Then the owner is playing: do not start, do offline work, report.
3. Which parts need the foreground? Put them last, tell the planner the minutes needed.
4. Isolated profile (Moono) or backup taken (original engine)?
5. Focus sleep switched off in the test launch; foreground state logged per recording.
6. Steam build id unchanged since the batch started (Steam can update the game mid-batch; `appmanifest_457140.acf`),
   and the save's mod list matches the enabled mods (otherwise the modal "MOD DIFFERENCES" dialog swallows input). On
   the original player a background window may run capped at ~30 fps; log it. Every load changes `kplayerprefs`
   `GAME_ID` and `NextUniqueID`. [seen: reports/sessionP-bisect.md, sessionY-0.16.0.md]
7. After the last launch: profile verified unchanged, no game process left, temp files your tools created removed.
8. Bound every request to an in-game HTTP harness by wall-clock time: Windows PowerShell 5.1's
   `Invoke-WebRequest -TimeoutSec` does not bound reading the response body, so a stalled game (e.g. a load that never
   finishes) hangs the script. Use `HttpClient` with a whole-request timeout and a deadline per poll/reload, then
   abandon and clean up. [seen: session scripts, U60-763612]
