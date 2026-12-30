# In-game test harness (OniProbe)

Developer-only. Lets you (or an agent) run an Oxygen Not Included mod inside the real game without a human: launch and load a
test save, query and drive the game over a loopback HTTP server, take screenshots, simulate input, and run C# test
code inside the game. Nothing here ships with a mod: separate project (`OniProbe\`), separate DLL, separate Dev mod
folder (`mods\Dev\OniProbe`). A mod never references it.

| Path | What |
|---|---|
| `../tool/` | The `oniprobe` tool that drives all this: `list`, `start`, `send`, `test`, `accept`, `log`, `stop`, `restore`, `os`, `mcp` |
| `OniProbe\` | The harness mod (staticID `OniProbe`, title "ONI Probe"), HTTP server on `127.0.0.1:8770` (background: 8771 and up) |
| `tests\TestKit.cs` | Shared helpers compiled into every test (`Report`, `Kit`), namespace `OniTests` |
| `tests\TestLab.cs` | Lab helpers compiled into every test (carve, run, spawn, build, load a save) |
| `tests\TestBuild.csproj` | Builds one test file into a uniquely named DLL (used by `oniprobe test`) |
| `Directory.Build.props` | Target framework, deterministic build with mapped paths, where the game assemblies are |

The harness works for one mod repository at a time, named by its `oniprobe.json`. Everything it writes for that
repository lives in `<repo>\.oniprobe\` (run homes, state, build output, screenshots); the tool puts a `.gitignore`
containing `*` there, so the folder stays out of git without touching the repository's own `.gitignore`.

Install the tool with `dotnet tool install -g oniprobe` (the .NET 10 SDK; it also builds the `net48` projects: OniProbe and
the test DLLs target .NET Framework 4.8, as the game does), and run it from the mod repository. Windows and Linux. Builds compile against `$(GameManaged)`: `-p:GameManaged=<path>` or a `GameManaged` environment
variable; else the newest `_refs\managed-*` folder (a local, git-ignored copy of the game's `Managed` folder) of the mod
repository (`oniprobe` passes it as `-p:ModRepo`; a plain build looks two folders up, where the mod repository is
when the toolbox sits inside it, then in the toolbox itself); else the game in the default Steam library.

## The mod's `oniprobe.json`

At the root of the mod repository. The repository is `--repo <path>` when given, else the git repository of the current
folder (its superproject when the current folder is inside the toolbox submodule), else the nearest folder above the
current one that holds `oniprobe.json`.

```json
{
  "modId": "MyMod",
  "title": "My Mod",
  "project": "src/MyMod/MyMod.csproj",
  "testSaves": "MyModTest",
  "logTag": "MyMod",
  "featureRegistry": "MyMod.Core.FeatureRegistry",
  "defaultSaves": ["MyModTest.sav", "Cycle1.sav"],
  "testKit": ["tools/tests/ModKit.cs"]
}
```

| Field | Required | What |
|---|---|---|
| `modId` | yes | The mod's staticID, which is also its assembly name and its `mods\Dev\<modId>` folder name |
| `title` | no (`modId`) | Title written into the `mods.json` entry |
| `project` | yes | Repository-relative path of the mod's `.csproj` |
| `testSaves` | no (`OniProbeTest`) | Folder under the owner's `save_files` holding the test saves; the only saves `start` loads |
| `logTag` | no (`modId`) | The mod's log prefix without brackets: `[<logTag>]` lines are counted by `status`, kept by the probe's `log`, and printed by `oniprobe log` |
| `featureRegistry` | no | Full name of a mod type with a static `All` (property or field) listing objects that have `Id`, `Active`, `Wanted`, `Broken`, `ConflictWith`; used by the `features` command, which otherwise answers `ERR no featureRegistry configured` |
| `defaultSaves` | no | Save file names tried in order when `start` gets no `--save`; then the newest save in the folder |
| `acceptance` | no | The mod's acceptance folder (Gherkin `.feature` files and step `.cs` files) for `accept`; default `tests/acceptance` |
| `saves` | no | A repository folder of saves copied into every background run home's test-save folder at each start, after the owner's test saves (a repository save of the same name wins). Saves kept with the mod, for every machine, without touching the player's profile |
| `acceptanceSave` | no | The save an acceptance run's launches load (a base save: map revealed, nothing pending; the `oni-testing` standard); default: `defaultSaves` |
| `acceptanceBaseGameSave` | no | The save `@base-game` launches load |
| `testKit` | no | Repository-relative `.cs` files compiled into every test DLL beside `TestKit.cs` and `TestLab.cs`: the mod's own additions to the `partial` classes `OniTests.Kit` and `OniTests.TestLab` |

What the mod's project must do: `dotnet build <project> -c Release -p:Deploy=true -p:OniUserDir=<Klei folder>` builds and
copies `<modId>.dll`, `mod.yaml` and `mod_info.yaml` into `<OniUserDir>\mods\Dev\<modId>\` (with `OniUserDir` defaulting
to the player's own user folder when not given: `Documents\Klei\OxygenNotIncluded` on Windows,
`~/.config/unity3d/Klei/Oxygen Not Included` on Linux). The toolbox's `kit/OniGame.props` does this.

OniProbe never names the mod. The tool writes `logTag`, `featureRegistry`, `testSaves` and the port into a settings
file the probe reads at load: `oniprobe-background.cfg` in the run home's Klei folder (background), or
`%TEMP%\OniProbe\oniprobe.cfg` (foreground).

## Rules

- Only load saves from the owner's `Documents\Klei\OxygenNotIncluded\save_files\<testSaves>\` (`start` refuses others;
  background runs load copies inside the run home). Check the test saves are in the folder before a session. Copy a save
  there under a new name if you want a variant.
- Never call `Debug.LogError` in test code (the game opens its crash screen). Use `Debug.Log` / `Debug.LogWarning`.
- All test code runs on the Unity main thread; do not start threads that touch the game.
- Keep sessions short and always finish with `oniprobe stop` (and `oniprobe restore --foreground` after a foreground block).
- Never touch other mods' entries in `mods.json`; the tool only edits the mod's and OniProbe's Dev entries.
- Watch the machine's memory: a Moono game takes several GB. `start` checks before launching (below); do not override
  that check on a machine that is short of RAM.

## Instances and memory

Several background games may run on one machine at once, from one repository or several: each is an **instance**,
named by `--instance <name>` (`-i`, default `a`; letters, digits, `_`, `-`). An instance has its own folder
`<repo>\.oniprobe\<instance>\` with the run home (`home\`), the tool's state (`state\`: port, log position,
owner-profile snapshot and diff, extra mods), OniProbe's state (`probe\`: `autoload.txt`, test state files, screenshot
scratch), builds of OniProbe and the tests (`build\`) and screenshots (`out\`). Give the same `--instance` to every command of a
session. The foreground mode has one fixed instance, `<repo>\.oniprobe\_foreground\`.

Ports: foreground uses 8770. A background `start` takes the first port from 8771 upward that no program listens on and no
running harness instance has recorded, writes it to the instance's `state\port.txt`, and `send`, `test`, `log` and `stop`
of that instance use it. `--port <n>` forces a port. `send` and `test` refuse (exit 2) when the instance's game is not
running, so a stale port never reaches another instance's game.

A game is a harness instance when its command line has `--run-home <path>` with `.oniprobe` in the path (or its parent's
does: Moono's `--crash-watch` child, xvfb-run's game on Linux, where Unity ignores the argument). Instance name and repository come from that path.

`oniprobe list` (no repository needed) prints every harness instance on the machine (instance, port, pids, RAM,
repository), the game processes that are not harness instances, and free and total memory with the start limits.

`start` (background and foreground) refuses, before changing anything:
1. **exit 3** when this instance already runs (background), or the original player runs (foreground);
2. **exit 3** when a game that is not a harness instance runs: the owner playing (`OxygenNotIncluded`, or `OniMoono`
   without an `.oniprobe` run home) or another tool; `--allow-others` starts anyway. Other harness instances are allowed;
3. **exit 4** (memory guard) when available physical memory (Windows: `GlobalMemoryStatusEx`; Linux: `MemAvailable`)
   is below what a start needs: `--min-free-gb` for the new game (default 9, or `ONIPROBE_MIN_FREE_GB`), plus, for
   each running instance, what it has still to grow to the size of a game with its colony loaded a few times
   (`ONIPROBE_GAME_GB`, default 9: about 7.5 GB at the first load, 8.3-8.5 GB after the next ones); or when the running harness instances
   number `--max-instances` or more (default `max(1, floor(total GB / 12))`, or `ONIPROBE_MAX_INSTANCES`). The message
   gives free and total GB, the instances running (name, repository, RAM) and these overrides.

Starts are serialised machine-wide (a named mutex, `Global\OniProbeStart`) from these checks until the game process
exists: a second start waits (up to 15 minutes) while the first builds and launches, then counts it. `stop` only ever
stops its own instance.

## Background mode (isolated run home)

The default for every session. On Windows the game runs under Moono (by default the newest
`%LOCALAPPDATA%\oni-moono\versioned\player\<version>\OniMoono.exe` the Workshop item installed, started directly rather
than through the `versioned\OniMoono.exe` launcher so one process is tracked; else `%LOCALAPPDATA%\oni-moono\player`) in
its own profile, takes no focus, and never writes the owner's profile. On Linux the game itself runs with
`XDG_CONFIG_HOME` pointing into the run home (Unity keeps saves, mods, settings and Player.log under it), on a virtual
display through `xvfb-run` when installed, from a copy of the install folder made of links in the run home's `game/`
(see Steam below). The game's Windows version runs on Linux too: "The Windows version on Linux (Proton)" below.

```sh
oniprobe start                        # [-i b] [--save Cycle1.sav] [--main-menu] [--no-build] [--fresh-saves] [--without-mod]
oniprobe send status                  # "background=True" in the first line
oniprobe test tests/MyFeatureTest.cs
oniprobe log
oniprobe stop                         # quit; leftover check; owner-profile diff; Player.log path
```

What `start` does on Windows (Linux: the same steps without Moono and window handling):
1. The checks above (exit 3 or 4, nothing touched).
2. Picks the port; snapshots the owner's profile (`mods.json`, `kplayerprefs.yaml`, the mod's `mods\config\<modId>\config.json`
   by hash; `save_files`, `cloud_save_files`, `RetiredColonies`, `mods\Dev`, LocalLow, `%TEMP%\OniProbe`, `%TEMP%\Klei` by
   name/size/time) into the instance's `state\owner-before.txt`.
3. Run home `<repo>\.oniprobe\<instance>\home`. Moono's `--run-home` maps Documents to `home\Documents`, LocalAppData to
   `home\AppData\Local` (also `Application.temporaryCachePath`), LocalLow to `home\AppData\LocalLow`, PlayerPrefs to the
   registry key `HKCU\Software\OniMoonoTests\<run home>`. Into it go:
   - **test saves**: a copy of the owner's `save_files\<testSaves>\` only (read from there, never written; changed files
     only, and a mirror dropping saves a test wrote with `--fresh-saves`) to
     `home\Documents\Klei\OxygenNotIncluded\save_files\<testSaves>\`. `--save` takes a file name in that folder;
   - **mods**: the mod and OniProbe built and deployed with `-p:Deploy=true -p:OniUserDir=<run home's Klei folder>` into
     its `mods\Dev\`, and a fresh `mods.json` enabling exactly those two (OniProbe first; `enabledForDlc` `""` and
     `EXPANSION1_ID`, the mod's emptied with `--without-mod`). No other mod is loaded;
   - **`kplayerprefs.yaml`**, rewritten each start: no intro video (`PlayShortOnLaunch` read from the owner's file), no
     patch notes, all volumes 0, `ResolutionWidth/Height` = `--size`, `EXPANSION1_ID.ENABLED` 1 (0 with `--base-game`),
     `FullScreen: 1` when that size does not fit the work area, `0` when it does. A windowed size larger than the work
     area makes Moono maximise the window when the game applies its resolution, which activates it;
   - **`oniprobe-background.cfg`** (`state=`, `port=`, `logTag=`, `featureRegistry=`, `testSaves=`) in the run home's
     Klei folder: OniProbe's background switch (below).
4. Launches `OniMoono.exe --run-home <home> --no-focus --game-tweak none --splash none --log-paths full --crash-dialog off
   --no-tweaks-menu -screen-width 2560 -screen-height 1440 -window-mode borderless --renderer vulkan --max-frame-rate 60`
   through WMI (`Win32_Process.Create`, `SW_SHOWMINNOACTIVE`), so it is not a child of the foreground terminal and has no
   foreground right (falls back to a direct start). Moono finds the Steam install in the game's install folder and starts
   Steam silently if it is not running. `--game-tweak none`: the game's own code, none of Moono's tweaks. Options:
   `--moono <path>`, `--size WxH`, `--max-fps 0` (uncapped), `--headless` (no window, no screenshots), `--lock-input`
   (Moono's `--background`: desktop input never reaches the window; the game then counts as focused with the pointer at
   0,0), `--game-tweak <value>` (`default` passes none), `--vsync-off`, `--window-mode`, `--moono-arg <arg>` (repeatable).
5. While loading: the game window is put **behind all other windows** (`SetWindowPos HWND_BOTTOM`, no activation) and
   **minimised** (`--keep-on-top` skips both), checked every 250 ms (a window found in front is minimised again), the process
   gets `BelowNormal` priority (`--priority`), and the foreground owner is sampled (the ready line says in how many samples
   the game had the foreground; expect 0). `--no-minimize` sends it behind all windows without minimising: Moono ignores
   window-size changes while minimised, so a small-window run needs `start --size 1280x800 --no-minimize`.
6. Waits for `state=colony ready=True` on the instance's port, default 420 s, then closes the mod-mismatch dialog. If the
   game reset a Dev entry's `enabledForDlc`, it rewrites `mods.json` and relaunches (up to 3 launches).

**Focus.** A background game never takes the desktop focus, so several can run while the owner works. Before the mods
load, the launch above sees to it (WMI start without a foreground right, `--no-focus`, minimised, checked every 250 ms).
From mod load to quit, OniProbe's focus guard (`FocusGuard.cs`) does, with three layers:
1. at the source: Moono's window calls that activate (GLFW maximise, restore, show, focus, request attention) are
   patched: maximise, focus and attention do nothing; restore and show become a show without activation (a minimised
   window stays minimised);
2. the game's windows get `WS_EX_NOACTIVATE`: Windows does not give them the focus when the user minimises or closes a
   window, or clicks them;
3. a thread checks the foreground every 40 ms; if a game window has it anyway, the window goes behind all others and the
   focus goes back to the window the user had (another harness game never counts as that), else it is minimised.

`status` shows `focus_guard=on focus_grabs=N window_calls_blocked=N`; `stop` prints them; expect `focus_grabs=0`.
Measured: a focused text field, a resolution change, an unminimised 1280x800 window: no grab, with the guard on or off.
`--keep-on-top` (to watch the game) turns the guard off (`focusGuard=0` in `oniprobe-background.cfg`), and so does
`send "focusguard?on=0"` at run time.

OniProbe in background mode: at load it finds `oniprobe-background.cfg` in `Util.RootFolder()` (the run home's Klei
folder; the tool never writes that file into the owner's profile, so a normal launch never sees it), takes its port,
state folder and the mod's settings from it, sets `Application.runInBackground`, switches
`GenericGameSettings.sleepWhenOutOfFocus` off **in memory** at load and keeps it off every frame (the game writes
`settings.yml`, in the game folder, only from `MainMenu` when its dev setting `devAutoWorldGen` is on, which these runs
never set). `status` shows `background=True`. A test that throws or times out has its suspended iterators disposed, so
its `finally` blocks run.

`stop`: `quit`, waits up to 90 s, then closes the window; kills only a process **whose command line names
this instance's run home**. Then prints whether a process of this instance is left (and how many other game processes run,
left alone), the owner-profile difference count (expect 0; `state\owner-diff.txt`; `%TEMP%\Klei` is shared with other
instances and the owner, see Moono below) and the Player.log path (`home\AppData\LocalLow\Klei\Oxygen Not Included\Player.log`,
the previous run's beside it as Moono keeps it). `restore` stops and reports; there is nothing of the owner's to put back
(delete the instance folder to start from nothing). `os` refuses without `--foreground`.

Tests: `test` compiles against the DLLs deployed in the instance's run home. Tests must not hard-code the
owner's profile: use `Kit.SaveDir` (the running profile's `save_files\<testSaves>\`), `Kit.StateDir` (OniProbe's state
folder) and `Kit.PlayerLog` (`Application.consoleLogPath`); a mod adds its own (its config path) in a `testKit` file.
Test DLLs need `GenerateAssemblyInfo=true` (Publicizer's `IgnoresAccessChecksTo` attributes are written there; without
them every test fails under CoreCLR with `MethodAccessException`); `TestBuild.csproj` sets it.

Limits:
- It is **Moono, not the original Unity player**: same game code (`--game-tweak none`), different engine (CoreCLR, Moono's
  uGUI/TMP, renderer, input). Logic results carry over; UI layout figures, rendering and timing may not. Confirm UI and
  visual results on the original player in a short foreground block.
- Screenshots: Moono has no `ScreenCapture.CaptureScreenshotAsTexture`; OniProbe uses `ScreenCapture.CaptureScreenshot`
  (Moono writes the frame to a PNG a few frames later), then crops and scales. Works minimised and behind other windows;
  none with `--headless`.
- Input: test DLLs patched late are handled by Moono; test DLLs carry Publicizer's `IgnoresAccessChecksTo` attributes
  (CoreCLR checks access).
- `--run-home` redirects `Application.temporaryCachePath` but not .NET's `Path.GetTempPath()`: `%TEMP%` files are shared
  with the owner's and with other instances.
- With `--real-steam`, Steam installs subscribed Workshop mods into the run home's `mods` folder; the main menu may then
  show a "MOD EVENTS" dialog (`send dialogs/close`). The stand-in has no Workshop items until a test declares some
  (see "Steam" below).
- `os` input stays foreground-only (it acts on the real desktop).
- Moono may show a message box once if several Steam installs of the game exist.
- A launch with under about 1 GB of free RAM failed at start-up with an out-of-memory error; the memory guard keeps far
  above that.

### The Windows version on Linux (Proton)

When the install folder holds `OxygenNotIncluded.exe` and no Linux executable, `start` runs it under Proton, without Steam
and without Steam's container runtime; `ONIPROBE_PLATFORM=proton` or `linux` overrides the choice. Commands and options
are the same. It is the original Unity player, so UI and visual results count, but rendered with Vulkan (below).

Needs, besides `xvfb`: `python3`, a Vulkan driver, mingw-w64's C compiler (`x86_64-w64-mingw32-gcc`) for the Steam stand-in,
and a community build of Proton (GE-Proton, Proton CachyOS): `ONIPROBE_PROTON=<its folder>`, else the newest one in
Steam's `compatibilitytools.d`. Valve's own builds are untested.

- Each run home is a Proton prefix (`home/pfx`, about 360 MB). The game's folders lie in its
  `drive_c/users/steamuser`: `Documents/Klei/OxygenNotIncluded` and `AppData/LocalLow/Klei/Oxygen Not Included`.
- The owner's profile is the prefix Steam made for the game (`steamapps/compatdata/457140`), in the library that holds
  the game, else in Steam's own folder. Test saves are copied from there; nothing is written to it.
- The game sees this machine's files on drive `Z:`; the tool translates the paths it hands over (`path=` and `dll=` of
  `send`, too).
- `stop` also ends the prefix's `wineserver` and with it everything Wine still runs there.

Limits:
- Rendered with **Vulkan** (`-force-vulkan`), not Direct3D 11. Under Direct3D 11 on Xvfb, Unity's `Time.unscaledTime` jumps to
  6.5e10 seconds in the first frames and stays there: what the game's `UIScheduler` plans never happens, and a new colony stays black.
  Seen with an NVIDIA card and with lavapipe; the cause is not known. `--moono-arg=-force-d3d11` selects it anyway.
- Without a GPU: Unity does not accept lavapipe for Vulkan and falls back to Direct3D 11, with that fault.
- `--real-steam` is refused; `--foreground` and `os` are untested.

### Steam

Steam lets one device play at a time: a test game signed in as the player takes their session, and a game they play
elsewhere (a Steam Deck) is disconnected, or knocks this PC's Steam offline. So a background test game never signs
into Steam: it runs on an offline stand-in for the game's Steam API library (`SteamStandIn/`; `steam_api64.dll` on
Windows, `libsteam_api.so` on Linux), and Steam shows nothing running.

- `SteamStandIn/gen.cs` reads every native function the game's own Steamworks.NET binds
  (`com.rlabrecque.steamworks.net.dll`, 930 in U60) and writes a C file with one export each: a harmless default, except
  what the game needs to start (Steam running, signed in, the game and every DLC owned, English, app 457140). Nothing
  is sent anywhere.
- A test Workshop: no items at start; a test declares them through the stand-in's own exports, which the acceptance
  helper `OniTests.Acceptance.Workshop` (`acceptance/WorkshopSteps.cs`) calls in the game's process:
  `OniProbeSteam_SetItem(id, state, folder, time)` (an item with its `EItemState`, subscribed and installed, and its
  install folder; state 0 forgets it), `OniProbeSteam_Callback(callback, id)` (queues `RemoteStoragePublishedFile`
  `Subscribed_t` 1321, `Unsubscribed_t` 1322 or `Updated_t` 1330 for the game's next `SteamAPI.RunCallbacks`),
  `OniProbeSteam_Pending()` and `OniProbeSteam_Version()`. The UGC calls the game makes about items
  (`GetNumSubscribedItems`, `GetSubscribedItems`, `GetItemState`, `GetItemInstallInfo`) answer from those items, and
  the details query the game sends for them completes with `k_EResultFail`, so the game installs each from its install
  folder as a "proxy" mod named by its `mod.yaml` (`SteamUGCService`). The game takes Steam's answers only at the main
  menu. Steps: "Given the player is subscribed to the Workshop mod "<title>"", "Given the Workshop mod "<title>" is
  still installed though the player is no longer subscribed to it", "When the player unsubscribes from the Workshop
  mod ...", "When Steam briefly reports the Workshop mod ... as unsubscribed", "When Steam reports an update to the
  Workshop mod ...", "Then the Mods screen lists / does not list "<title>"", "Then the game no longer has the Workshop
  mod ... or its files" ([ACCEPTANCE.md](ACCEPTANCE.md)). Items live in the run home (`workshop-stand-in\<id>`).
- The tool compiles it once per game build (and generator) into the toolbox cache's `steam-stand-in/<hash>/`
  (`%LOCALAPPDATA%\oni-modding-toolbox` on Windows, `~/.local/share/oni-modding-toolbox` on Linux, or `ONIPROBE_CACHE`).
  Windows: with llvm-mingw (a pinned release, checked against its SHA-256, downloaded once into the cache's `tools`,
  about 190 MB). Linux: with the system's C compiler (`cc`: install gcc or clang), for the Windows version with
  mingw-w64's (`x86_64-w64-mingw32-gcc`).
- Linux: the game runs from `<run home>/game`, a copy of its install folder made of symbolic links, where the
  executable is a real copy (Unity finds its data folder from it) and `libsteam_api.so` (under Proton
  `steam_api64.dll`) is the stand-in. The install
  itself is never changed; the copy is rebuilt at each start.
- Windows: `start` passes it to Moono as `--native-override steam_api64=<dll>` with `ONI_HOST_NO_DIALOG=1` in the game's
  environment: Moono takes an override only in a test run, which that variable marks (it also keeps Moono's dialogs and
  launcher away). The log says `Native steam_api64: <path> (--native-override)`.
- The game folder comes from `ONIPROBE_GAME_DIR`, else the Steam library holding Oxygen Not Included.
- `--real-steam` signs the test game into Steam as before (Workshop items, Steam's own behaviour). Publishing
  (`oni-publishing`) always uses the real Steam client, for the few seconds of the upload.

### Updating Moono

The harness starts the newest installed player directly, and Moono installs the updates Steam downloads only when its
own launcher starts, so the harness never updates Moono by itself. When a Moono bug fixed upstream still shows, compare
`%LOCALAPPDATA%\oni-moono\versioned\state\current` with the version in the Workshop copy's `SHA256SUMS`, and install it
by starting once through the launcher (still isolated), then stop:
`oniprobe start --main-menu --no-build --moono "%LOCALAPPDATA%\oni-moono\versioned\OniMoono.exe"`.

## Foreground mode

With `--foreground` the harness drives the original player in the owner's profile (Windows, through Steam): only in a
block the owner grants.

```sh
oniprobe start --foreground           # build+deploy the mod and OniProbe, launch through Steam, load, wait for ready
oniprobe send status --foreground
oniprobe test tests/MyFeatureTest.cs --foreground
oniprobe log --foreground             # new [<logTag>]/[OniProbe]/[ERROR]/Exception/Assert lines in Player.log
oniprobe stop --foreground            # App.Quit, falls back to killing the process
oniprobe restore --foreground         # remove mods\Dev\OniProbe, its mods.json entry and %TEMP%\OniProbe's files
```

The mod stays installed and enabled after `restore`; `start` puts OniProbe back.

## Commands

`oniprobe --help` and `oniprobe <command> --help` list every option. Exit codes: 0 ok, 1 failed (a test, a scenario, an
`ERR` reply, a build), 2 the instance is not running or does not answer, 3 refused (this instance or another game
runs), 4 refused (memory), 64 wrong usage or configuration.

| Command | Notes |
|---|---|
| `start --foreground [--save <path>] [--no-build] [--keep-dialogs] [--timeout 300]` | Foreground. The checks of "Instances and memory". Builds the mod (`-p:Deploy=true`) and OniProbe into `mods\Dev`, adds/repairs both `mods.json` entries (OniProbe is put first so it loads before the other mods), writes `%TEMP%\OniProbe\oniprobe.cfg` and the save path to `%TEMP%\OniProbe\autoload.txt` (OniProbe sets `AutoResumeSaveFile` from it at load and deletes it), launches via `steam://rungameid/457140`, polls `status` until `state=colony ready=True`. If the game reset a Dev entry's `enabledForDlc` to `[]` it repairs it and relaunches (up to 3 launches). Stuck at the main menu for 40 s, process exit, or timeout: fails with the relevant Player.log lines. Then closes open modal dialogs (the save always shows the "mod footprint doesn't match" confirm dialog because OniProbe is not in the save) unless `--keep-dialogs`. |
| `start [-i <name>] [...]` | See "Background mode". |
| `send "<command>" [--timeout n]` | One HTTP command (see below). Query values are URL-encoded by the tool, so paths with spaces and `\` are fine. `screenshot` without `path=` writes to the instance's `out\shot-HHmmss-fff.png`. Exit code 1 when the reply starts with `ERR`, 2 when there is no reply or the instance is not running. |
| `test <file.cs> [Namespace.Type.Method] [arg] [--timeout 120]` | Compiles the file + `TestKit.cs` + `TestLab.cs` + the `testKit` files against the game refs, the deployed mod DLL and `OniProbe.dll` (all publicized), into the instance's `build\tests\bin\OniTest_<name>_<time>.dll` (the 40 newest are kept), then `run`s it. Default type: the file's first `public static class` (with its namespace), method `Run`. Prints the reply; exit code 0 if it contains `RESULT PASS`, 1 on `RESULT FAIL`/`EXCEPTION`/`TIMEOUT`/`ERR`/build failure, 2 when the game does not answer. Timeout max 320 s. |
| `accept [features...]` | Acceptance run: the mod's Gherkin specs, each scenario in its launch, retries, control runs with options off, `report.md`, `junit.xml` and result records ([ACCEPTANCE.md](ACCEPTANCE.md)) |
| `log [--since <text>] [--all]` | Player.log lines matching `[<logTag>]`, `[OniProbe]`, `[ERROR]`, `Exception`, `Assert`. Default: only lines added since the previous `log` call (position kept in `state\log.pos`, reset by `start`). `--since` prints from the last line containing the text (pair with `send "mark?text=..."`). |
| `start --without-mod [--save <path>]` | Launches with the mod's Dev entry disabled for this launch (its `enabledForDlc` emptied; the next plain `start` re-enables it, byte for byte). For "a colony made with the mod loads without it". Tests that use the mod's types cannot run then; tests that use none of them can. |
| `start --extra-mod <csproj> [--extra-mod <csproj>]` | Also builds, deploys and enables other mods (their project file name is the mod's staticID and assembly name) in the run home. Remembered in the instance's state for the session: `test` then compiles against those DLLs, publicized like the mod. A plain `start` enables none. |
| `start --content-mod <folder> [--content-mod <folder>]` | Also installs and enables mods without code (content mods: anims, `personalities.json`, translations...) in the run home's `mods\Dev\<folder name>`; the folder name is the staticID. A `make.cs` in the folder is not copied but run once the folder is copied (`dotnet run --file make.cs -- <installed copy> <game folder>`, from the toolbox cache, away from the repository's `Directory.Build.props`) to write files into the installed copy: files made from the game's own install, or generated, which a repository must not hold. A plain `start` removes them again. Background only. Acceptance: the launch tag `@with-mod:<name>`. |
| `start --main-menu [--no-build]` | Same build/deploy/launch, but no save is loaded: ready once the main menu has answered for 6 s (for the Mods screen and the mod's options dialog). A main-menu "Resume game" click then loads the save the game last loaded, which is a test save copy after any harness session. |
| `list` | Every harness instance on the machine, other game processes, memory and the start limits. Needs no repository. |
| `os wheel X Y [--notches -3] --foreground` | Real mouse wheel at game pixel X,Y (negative = scroll down). For scroll views; the first notches right after the window takes focus may go to the camera. |
| `os drag X Y --to "X2,Y2" [--mods alt] [--button right] --foreground` | Real button drag from X,Y to X2,Y2 in 12 steps with the modifiers held throughout. |
| `os focus` / `os click X Y [--mods shift,ctrl,alt] [--button right]` / `os move X Y` / `os key K [--mods ...]` (with `--foreground`) | Real OS input (focuses the game window first; steals focus from whatever the user is doing). X/Y are game pixels, top-left origin. `K`: a letter, a digit, `F1`..`F24`, `escape`/`enter`/`space`/`tab`. Foreground only (Linux: X11 or XWayland, with `xdotool` installed); use only when the in-process route cannot do it. |
| `stop` | `quit` over HTTP, waits (30 s foreground, 90 s background), then closes the window, then kills (background: only a process naming this instance's run home). |
| `restore` | Foreground: stops the game if needed, removes the OniProbe entry and folder. Background: stop and report. |
| `mcp` | Serves the commands as Model Context Protocol tools over stdio, for AI coding assistants (`.mcp.json`: `{ "command": "oniprobe", "args": ["mcp"] }`). Each call runs the tool in a child process. |

Options of every command: `--repo <path>` (the mod repository), `--instance <name>` (`-i`), `--port <n>`, `--foreground`.
Of `start`: `--allow-others`, `--min-free-gb <n>`, `--max-instances <n>` and the rest above.

## HTTP commands

`GET http://127.0.0.1:<port>/<command>?k=v` (loopback only, replies `text/plain`; 8770 foreground, the instance's port in
background). `send help` prints this list. **Screen coordinates everywhere are full-resolution game pixels with the
origin at the top-left** (same as a full-size screenshot; the game runs at 2560x1440 by default). Commands that need a
colony fail with `ERR ... no colony loaded`.

| Command | What |
|---|---|
| `status` | `state=main_menu|loading|colony ready=True/False`, frame, fps, focused, screen size; in a colony: paused, speed, cycle, game time, active world, overlay, camera, autosave/sleep settings, selected object; open dialogs; Player.log counters (`mod_lines`, `mod_warnings` for `[<logTag>]` lines, `errors`, `exceptions`, `asserts` since game start); virtual-input state |
| `pause`, `unpause`, `speed?v=1..3` | `unpause` unwinds the game's pause counter (up to 16) |
| `dialogs`, `dialogs/close` | Lists / closes shown `KModalScreen`s and the crash screen. Hidden-but-active screens (ResearchScreen etc.) are ignored. The open ManagementMenu screen (Skills, Research...) is closed with `ManagementMenu.CloseAll` (deactivating it destroys it and breaks later screens) |
| `quit` | `App.Quit()`; a running colony is paused first and quit 3 frames later, as the game's pause menu does (leaving an unpaused colony stalls for seconds under Moono) |
| `mark?text=` | Writes `[OniProbe] MARK <text>` to Player.log |
| `screenshot?path=&maxw=1600&x=&y=&w=&h=` | PNG of the rendered frame including all UI. Optional crop (full-res px), then area-average downscale to `maxw` (0 = none). The reply gives the mapping back to screen px |
| `camera[?x=&y=][&cell=][&zoom=][&world=]` | Snap the camera (world units or a cell), `zoom` = orthographic size (8 close, 20 normal, 75+ far). No args: report |
| `worlds`, `world?id=` | List asteroids/rocket interiors, switch active world |
| `overlay?mode=` | `None`, `Power`, `Logic`, `Oxygen`, `GasConduit`, `LiquidConduit`, `SolidConveyor`, `Temperature`, `Light`, `Decor`, `Rooms`, ... (the overlay's HashedString id; unknown ids give `ERR`) |
| `find?id=<PrefabID>[&n=10][&world=]` | Live objects of a prefab, active world first, nearest the camera first, with cell, world, position, screen point |
| `select?id=<PrefabID>[&index=0]` / `select?cell=N[&layer=Building]` / `select?none=1` | Selects like a click (details panel and side screens open). `focus=1` (default) snaps the camera to it (switching world), `zoom=` sets the zoom |
| `selected` | Selected object and the active side screens (type and title) |
| `hover?x=&y=` / `hover?cell=` / `hover?wx=&wy=` `[&frames=8][&release=1]` | Moves the virtual mouse there, waits, returns the hover card text (`DescribeDrawnText`). `release=0` keeps the virtual mouse there (e.g. to screenshot the card) until `input/release` |
| `hovertext` | Current hover card text |
| `click?x=&y=|cell=|wx=&wy=[&button=left|right|middle][&mods=shift,ctrl,alt][&release=1]` | In-world click through virtual input (see below). Target must be on screen (`camera?cell=` first) |
| `key?k=<KeyCode>[&mods=shift,ctrl,alt][&frames=3]` | Key press through virtual input. Names are `UnityEngine.KeyCode` names: `F1`, `A`, `Alpha1`, `Escape`, `Return`, `Tab`, `LeftShift`, ... |
| `input?seq=step;step;...` | Raw virtual input script: `move:X:Y`, `cell:N`, `world:X:Y`, `down:Key`, `up:Key`, `tap:Key`, `click[:Mouse0]`, `wait:frames`, `waitms:ms`, `release` |
| `input/state`, `input/release` | Show / release all virtual keys and the virtual mouse |
| `ui/find?text=|name=[&n=20]` | Visible UI texts (or object names) with screen rect, centre, full path and the clickable handler above them |
| `ui/click?text=|name=|path=|x=&y=[&button=right]` | Clicks a UI element through EventSystem events (enter/down/up/click) without the mouse |
| `run?dll=&type=&method=Run&arg=&timeout=120` | Runs a static method from a test DLL (what `oniprobe test` uses) |
| `get?p=`, `set?p=&v=`, `call?p=&a=1,2` | Reflection by dotted path from a type name, e.g. `get?p=SpeedControlScreen.Instance.IsPaused`, `get?p=MyMod.Core.FeatureRegistry.All[3].Active`, `call?p=GameClock.Instance.GetCycle`, `set?p=Klei.GenericGameSettings.instance.disableAutosave&v=true`. `[i]` indexes lists/dictionaries |
| `focusguard[?on=0 or 1]` | Background: the focus guard's state and counts; turns it off or on |
| `features` | The mod's features from `featureRegistry`: active, wanted, broken, conflict (`ERR no featureRegistry configured` without one) |
| `log?n=40[&filter=]` | Recent interesting Player.log lines (mod warnings, errors, exceptions, asserts, OniProbe warnings) as seen in-process |

On reaching the colony OniProbe sets `Application.runInBackground = true`, `GenericGameSettings.sleepWhenOutOfFocus =
false` and `disableAutosave = true`. It does not change speed, pause state or any player setting; the save loads
paused (the mod-mismatch dialog pauses it).

## Writing a test

A test pilots the game like a player and asserts what the player or the game can observe; no micro tests (the
`oni-modding` skill's `reference/conventions.md`, Tests).

A test is one `.cs` file (in the mod repository, e.g. `tools\tests\`) with a public static class and one of these methods:

```csharp
public static string Run(string arg)                                   // synchronous, returns the reply
public static IEnumerator Run(string arg, StringBuilder output)        // runs across frames; reply = output when it ends
```

The IEnumerator form is pumped by the harness: `yield return null` waits a frame; yielding another IEnumerator runs
it nested (exceptions in it are caught too); `WaitForEndOfFrame`, `WaitForSecondsRealtime`, `WaitUntil` work.
`WaitForSeconds` uses scaled game time and never ends while paused; prefer `Kit.RealSeconds` / `Kit.GameSeconds`.
An exception anywhere ends the test with `EXCEPTION <stack>` after the output so far. The timeout (default 120 s,
real time) ends it with `TIMEOUT`.

Tests can use anything in the game, the mod (its private members included) and OniProbe (`OniProbe.VirtualInput`,
`OniProbe.Ui`, `OniProbe.Coords`, `OniProbe.Shots`): all are publicized for the test build.

`TestKit.cs` (namespace `OniTests`):

- `Report r = new Report("Name", output)`: `r.Check(cond, "what", detail)`, `r.Equal(expected, actual, "what")`
  (prints `got X, want Y`), `r.AtLeast(min, actual, "what")`, `r.AtMost(max, actual, "what")`, `r.Near(want, actual, tolerance, "what")`,
  `r.Info(line)`, `r.Require(...)` (same as Check; use `if (!r.Require(...)) { r.Summary(); yield break; }`),
  `r.Summary()` appends `RESULT PASS n/n` or `RESULT FAIL k/n failed`. Always end with `r.Summary()`. A check that
  compares values uses `Equal`, `AtLeast`, `AtMost` or `Near`, so a failure prints got and want.
- Paths: `Kit.SaveDir`, `Kit.StateDir`, `Kit.PlayerLog`.
- Finding: `Kit.Find(prefabId, world)`, `Kit.FindOne`, `Kit.Dupes()`, `Kit.ActiveWorld`, `Kit.Cell(go)`, `Kit.Describe(go)`.
- Time: `Kit.Frames(n)`, `Kit.RealSeconds(s)`, `Kit.GameSeconds(s, maxReal)`, `Kit.Until(cond, maxReal, bool[] result)`,
  `Kit.Pause()`, `Kit.Unpause()`, `Kit.Paused`.
- UI: `Kit.Focus(go, zoom)`, `Kit.Select(go)`, `Kit.Deselect()`, `Kit.Selected`, `Kit.SideScreens()`, `Kit.SideScreen<T>()`,
  `Kit.OpenSideScreen(go, names)`, `Kit.Texts(uiRoot)`.
- Reading: `Kit.StatusItems(go)` (`"<id>: <name>"`), `Kit.Descriptors(go)`, `Kit.HoverText()`, `Kit.HoverAt(worldPos)`.
- Input: `Kit.ClickWorld(worldPos, "Mouse0", "LeftShift")`, `Kit.PressKey("F1", "LeftShift")`, `Kit.ScreenOf(worldPos)`.
- Spawning: `Kit.FindPlaceableCell(defId, nearCell)` (checks place and build location, so no "Missing Tile"),
  `Kit.SpawnBuilding(defId, cell, out fail)` (finished building via `BuildingDef.Build`, default materials),
  `Kit.CameraCell()`.
- Pipes, wires, rails: `yield return Kit.DragUtility("LiquidConduit", cells)` drags the game's utility build tool through
  the adjacent cells with virtual mouse input and instant build on, so the segments are finished and joined like a
  player's drag. Cells must be on screen (`Kit.Focus` first). Do not instant-build segments with `SpawnBuilding` and join
  them with `SetConnections` by hand: that breaks the conduit flow graph (exception in `ConduitFlow.BuildNetworkTask`).

`TestLab.cs` (add `using static OniTests.TestLab;`): `Carve` (a sealed lab with air, backwalls, items cleared),
`RunFor`, `RunUntil`, `Build` (default materials, Polypropylene instead of Visco-Gel), `Spawn`, `SpawnKg`, `FillDupe`,
`Fill`, `F`, `K`, `XY`; `OniTests.TestLab.Load <name>` (game paused first) loads another test save in the same session
(`LoadScreen.DoLoad`, about 5-15 s instead of a relaunch). Keep in the test only what depends on its own lab (origin,
layout, object keys).

The mod's own helpers (find one of its features, its config path, set one of its options at run time) go in a file
listed under `testKit` in `oniprobe.json`, as more of the partial classes:

```csharp
namespace OniTests
{
    public static partial class Kit
    {
        public static MyMod.Core.Feature Feature(string id) => MyMod.Core.FeatureRegistry.All.FirstOrDefault(f => f.Id == id);
    }
}
```

- Steps go in the argument (`"setup;run;check"` style); document them in the file's header comment.
- Prefer method calls and `ui/click` to simulated input. UGUI pointer drags can be driven in-process with `ExecuteEvents`.
- Restore what you change (options, windows, library roots) in `finally`.

Edit-and-rerun: change the file and run `oniprobe test` again; no restart. Each build gets a unique assembly name and
is loaded from bytes, so old copies stay loaded but unused (fine for a session; restart after a few hundred runs).
**Changing the mod itself needs a game restart** (`stop`, then `start`, which rebuilds and redeploys it).

Leave the colony as you found it where you can (the save is never written: autosave is off and nothing saves), but
later tests in the same session see your changes (spawned buildings, toggled switches, speed, selection).

## Screenshots

`oniprobe send screenshot` gives a 1600-px-wide PNG of the whole view in the instance's `out\`; open it with the
Read tool, and look at every screenshot you report on. For detail, crop at full resolution:
`send "screenshot?x=2200&y=600&w=360&h=560&maxw=0"` (the details panel lives roughly at x 2200-2540, y 750-1310 when
something is selected at 2560x1440). The reply line `image px * k + crop origin = screen px` converts image positions
back to screen pixels for `click`/`hover`/`ui/click`.

Works while the game window is unfocused or covered (captured inside the game). Under Moono it also works minimised; on
the original player a minimised window is untested (Unity may stop rendering then). Native Win32 windows a mod draws
itself are not in the game's frame and cannot be captured this way.

## Input simulation: what works

**In-process virtual input (default, works unfocused).** At mod load OniProbe adds pass-through postfixes to
`UnityEngine.Input.GetKey/GetKeyDown/GetKeyUp(KeyCode)` and `Input.mousePosition`, and sets
`KInputManager.isMousePosLocked/lockedMousePos` (the hook Klei's own profiling script uses) for the cursor. While a
virtual key is held, every reader sees it: Klei's `KInputController` (which turns keys into Actions such as
`ShiftMouseLeft`, overlay hotkeys, tool hotkeys) and game/mod code that reads `Input.GetKey(KeyCode.LeftShift)`
directly. Presses are frame-stamped (visible from the next frame, at least 2 frames per step), so they are not
missed. When the game is unfocused the harness tells `KInputManager` and the UGUI EventSystem they have focus for
the duration (they drop input otherwise) and puts the real state back after.

Verified in game: Shift+left-click on a Signal Switch toggles it (running) or queues "Pending Toggle on Unpause"
(paused) without selecting it; a plain click selects it and opens its side screen; F1 opens the Oxygen overlay;
hover over a cell returns the hover card text; all with the game window unfocused.

Limits:
- `Input.GetMouseButton/Down/Up` are extern on the original player and cannot be patched (`status` shows `unpatchable`;
  under Moono they are managed code and patched). Klei's input reads the mouse through `GetKeyDown(KeyCode.Mouse0)`
  (patched), so in-world clicks, drags and tools work, but UGUI's own pointer handling (hover highlights, tooltips on
  UI, clicking UI with the virtual mouse) does not see virtual buttons. Use `ui/click` for UI elements instead (it sends
  EventSystem pointer events directly and forces focus for the call), or drive UGUI pointer drags in-process with
  `ExecuteEvents`.
- `Input.GetAxis` (mouse wheel, mouse delta) is not simulated: no virtual zoom by wheel or camera pan by mouse drag; use
  `camera?zoom=`.
- Text entry into input fields is not simulated (set the field's `text` from a test, or `send "set?p=...inputField.text&v=..."`).
- `key?k=K` did not select the Sweep tool although `os key K` did; prefer `os key` for tool hotkeys.
- UGUI hover (tooltips on UI, the build menu's expanded material info) needs the real cursor: `os move X Y`.
- Code that reads `Input.inputString`, `Input.anyKey` or raw Win32 state is not covered.
- Click targets must be on screen and not covered by UI (the game ignores world clicks under UI, like for a player).

**OS-level input (`oniprobe os ... --foreground`).** Focuses the game window and moves the real cursor, then sends real
mouse and key events: on Windows through user32 (synthetic Alt + `SetForegroundWindow`, `SetCursorPos` DPI aware,
`keybd_event`/`mouse_event`), on Linux through `xdotool`. The gestures (drag steps, modifiers held) are the same code. Verified: `os click X Y --mods
shift` on a Signal Switch queued the toggle like a player's Shift+click. Caveats: it takes focus and the real mouse from
the user; the game's camera can move (edge scrolling, a human at the controls) between reading a screen position and
clicking, so read the position and click in one go; anything else on the desktop can intercept it.

## Timing (measured)

- `start`: build+deploy 1-2 s when nothing changed; Steam launch to `ready` 80-112 s with a large mid-game save on the
  original player (the game is responsive before that; `ready` waits for `Game` to finish loading). Under Moono with a
  cycle-1 colony: 18-31 s.
- `test`: first build of a session ~7 s (restore + publicize), then 1-1.5 s.
- `screenshot`: about a second (full 2560x1440 + downscale, PNG 1-3 MB).
- `stop`: ~5 s (clean `App.Quit`).
- Right after load the game renders slowly for ~20 s (frame counter low, fps 1-30) while the colony settles.

## Known traps

Harness and session:
- Another program or person using the game at the same time moves the camera, opens menus and changes selection or
  pause under you. Check `status` before acting and re-focus the camera right before clicks.
- The save always opens a "mod footprint doesn't match" `ConfirmDialogScreen` (OniProbe is not in it); `start` closes it.
- After a Dev mod's files change the game *may* reset its `enabledForDlc` to `[]`; `start` detects that and relaunches.
- Foreground `start --without-mod` leaves the mod's `enabledForDlc` empty until the next plain `start`; if the session ends
  there, put `EXPANSION1_ID` back yourself (the mod's `enabledForDlc` list in `mods\mods.json`).
- The game rewrites the `SaveFilenameKey/` resume entry in `kplayerprefs.yaml` to the loaded test save; the main
  menu's Resume button then points at the test copy.
- A mod may rewrite its own `config.json` during a session (new option defaults): in a foreground session restore it from
  a copy taken before when the owner's file must stay byte-identical.
- `log` without `--since` only shows lines since the previous call; `start` resets it. `--since` matches any line
  containing the text: use unique marks.
- `send` exits 1 on `ERR` replies: check the exit code in scripts.
- OniProbe's in-process log counters read Player.log (Klei's `Debug.Log/LogWarning` go to stdout, not to Unity's log
  callbacks).
- Two instances of one repository build the mod's project in the same folder; starts are serialised, so this only bites
  when you build by hand while a start runs.

Writing tests:
- Statics of a test class do not survive between `test` calls (each call loads a new assembly); find state again.
- Object ids saved in state files by an earlier launch point at other objects in the next one (the instance id counter
  restarts from the save): delete those files before a new launch.
- A lab step must check its origin was found before it builds or teleports anything (a failed search must not fall
  back to cell 0,0), and must reject places near hot biomes; a lab at the top of an asteroid is in a Space zone and
  vents its air unless every cell has a backwall; small sealed rooms run out of oxygen in minutes.
- A young colony needs set-up first: open air away from hot biomes, power, research, discovered materials.
- A test that leaves the virtual mouse placed (`OniProbe.VirtualInput.MoveTo` without `release`) keeps the game's
  cursor locked there; `send input/release` frees it.
- `WaitForSeconds` in a test hangs while the game is paused (scaled time).
- `ui/click` reaches buttons of a menu hidden behind its child dialog (KModalButtonMenu hides itself by scaling to 0):
  clicking the Options menu's DONE while Game Options is open throws NRE in `KModalButtonMenu.Unhide` later. Click by
  `path=` of the dialog you mean.
- `dialogs/close` right after an in-session load can throw NRE in `ResearchScreen.UpdateProgressBars`; retry a few
  seconds later.
- A `BuildTool` activated from test code (not through the build menu) throws NRE in `BuildTool.PostProcessBuild` for each
  non-instant placement (`PlanScreen` priority lookup); the construction site is placed first. These are harness
  artefacts, not mod errors. Switch it off with `PlayerController.Instance.ActivateTool(SelectTool.Instance)` (NRE every
  mouse move otherwise).
- After painting cells or changing a tube access's charge while paused, `Navigator.CanReach` stays stale until the game
  runs a moment; run a second or two before checking reachability.
- An `os click` on a text field while the game window is not focused may only focus the window; the keys typed next then
  reach the game's hotkeys. Click twice, or `os focus` first.
- An EmoteChore is only taken when a walk ends (force one mid-walk with `ChoreDriver.SetChore`). A Duplicant in the same
  room as a remote-work target works it himself (seal the operator in). Pick a non-Bionic Duplicant for delivery tests.
- `ready_for_s` does not reset on an in-session load.
- At the main menu Moono draws a "Legally Required!" logo box over the bottom right, above every window (not part of
  the game's interface; `ui/find` cannot see it). Crop it out of main-menu pictures.
- Check windows at UI scale 100 % and 135 % and at 1280x800 (`--size 1280x800 --no-minimize`).

Game behaviour that bites tests:
- **Never quit or load from a test while the game runs unpaused**: a saved object whose `Object.Destroy` is still pending
  (an ore chunk absorbed in `Game.Update`) is destroyed after `App.LoadScene`, skips OnCleanUp and stalls the game in
  "loading" for good. Pause first, or go through the pause menu (`ui/click?text=Main Menu`, then `QUIT WITHOUT SAVING`).
- New colonies save where `SaveLoader.GetActiveSaveFilePath()` points, a few seconds after Embark: the Duplicant screen's
  colony name sets it to `save_files\<name>` or, with cloud saves on, `cloud_save_files\<steam id>\<name>`. A test that
  embarks should point it into the test save folder right before Embark. Saves a test colony writes also go into its
  `RetiredColonies\<name>`. Loading in the seconds after Embark (before that first save) killed the process natively:
  wait ~10 s or for the "Saved to" log line.
- Base game in a foreground run: `kplayerprefs.yaml` `EXPANSION1_ID.ENABLED: 0` with the game stopped, and add `""` to
  the `enabledForDlc` of the mod's and OniProbe's entries only. Put both back afterwards (background: `--base-game`).
- Loading a save written by a test with `SaveLoader.Save` shortly after a load can log an [ERROR], after which the game's
  crash handler may disable a mod in `mods.json`: check `mods.json` after any foreground session that loads a
  test-written save.
- POI template objects only spawn when their cells are revealed (reveal first); a filter set on a just-spawned bin loses
  undiscovered elements; clearing a bin's filter drops its contents.
- Instant-built "plastic" buildings default to Solid Visco-Gel and melt at once (use Polypropylene; `TestLab.Build` does).
- `Assignable.Assign` of a booster silently fails unless the Bionic is on the same world and has a free slot (or is
  selected).
- **Conveyor Loaders (and Receptacles) are automation-only by default** (`Automatable.automationOnly = true`, the
  "Allow Manual Use" box unticked): Duplicants never supply a spawned loader or take from a spawned receptacle; only
  Auto-Sweepers do. Call `GetComponent<Automatable>().SetAutomationOnly(false)` (then
  `filteredStorage.FilterChanged()`) for a Duplicant delivery test.
- A Conveyor Receptacle merges arriving packets into one stack: to drain at a fixed rate, `Take(20f)` from it.
- Food chilled in a fridge counts as refrigerated after it leaves.
- An object spawned and saved in the same frame is not in the save (it joins the save manager's lists in OnSpawn); wait a
  few frames. A feature turned on live puts its components on the prefabs until the restart, so "kept on load" must be
  checked after a restart, not by an in-session load.
- A rocket habitat's interior world is larger than its room: place things relative to the interior door.
- Turn vsync off for timing measurements (`--vsync-off`).

Native crashes:
- A caught `StackOverflowException` is not survivable in this game: the process dies natively a moment later (access
  violation in ntdll.dll, no Unity crash folder, Player.log just stops), before Player.log shows anything. Unbounded
  recursion anywhere on the main thread (a patch that re-enters itself, a helper that calls itself) looks like a native
  crash, not an exception.
- Crash dumps: Windows writes a minidump of every game crash to `%LOCALAPPDATA%\CrashDumps` when the WER `LocalDumps` key
  is set. Read them with `cdb -z <dmp> -c ".ecxr;.exr -1;kn 30;q"` (cdb from the `Microsoft.WinDbg` winget package);
  JIT-compiled managed frames show as bare addresses, native ones (UnityPlayer, mono, ntdll) get names from the Microsoft
  symbol server.
