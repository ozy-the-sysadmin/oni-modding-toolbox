# Changelog

Each released version is a git tag `v<version>`; mods name the version they use (see
`plugin/skills/oni-modding/reference/toolbox-versions.md`).

## Unreleased

- `accept --allow-others` (MCP `allowOthers`): an acceptance run launches its games beside one the harness did not start,
  as `start` could already. The memory guard still applies.
- Skill `oni-playing`: how to decide what to do next on any map (`reference/deciding.md`), known builds described so that
  they can be refitted (`designs/`), how to invent one (`reference/designing.md`), and five scripts for the harness to play by
  text (`scripts/`): the colony's margins in numbers, the map as text, a whole plan given as orders, running until something
  happens, the Printing Pod's offer.

## 0.16.0 (2026-12-27)

- The Workshop publisher: a change note may name the options it is about, `<Option>[+<Option>].<topic>.<kind>.md`.
  `CHANGELOG.md` keeps them in a comment at the end of the line, for a mod that shows its changes beside its options; the
  Workshop text and git's messages do not. Two more kinds: `removed`, with its own heading, and `default` (a changed
  default), listed under Changed. Notes without options work as before.

## 0.15.1 (2026-12-22)

- `accept --parallel` works when oniprobe runs as a dotnet tool: its workers were started as `dotnet accept`, which does
  not exist, and the run then reported the verdicts of earlier runs. A feature whose worker wrote no result now fails
  the run and is named, and only results written by this run are counted.

## 0.15.0 (2026-12-15)

- The Workshop publisher sends a mod's gallery: the pictures in `gallery/` beside `description.bbcode` (PNG, JPEG or
  GIF, under 1 MB each, in file-name order) replace the page's pictures at each release; `--dry-run` lists and checks
  them, `check` counts them. Without the folder the page's pictures are left alone.

## 0.14.0 (2026-12-15)

- Acceptance: the colony state after a scenario is taken a frame after its cleanups, so objects they deleted are no
  longer reported as left behind.
- Content mods for a launch: `start --content-mod <folder>` installs and enables a mod without code in the run home,
  and the acceptance launch tag `@with-mod:<name>` does it with the acceptance folder's `mods/<name>/`. A `make.cs` in
  the folder writes files into the installed copy when the launch starts (files made from the game's install, or
  generated), so a repository never holds them.
- A test Workshop on the offline Steam stand-in: tests declare subscribed items with their install folders and the
  Steam announcements the game gets about them (subscribed, unsubscribed, updated); the game installs them as Workshop
  mods. Acceptance steps for it ("Given the player is subscribed to the Workshop mod ...", "Then the Mods screen lists
  ..."), listed in `harness/ACCEPTANCE.md`. The stand-in is rebuilt once, as its generator changed.

## 0.13.0 (2026-12-15)

- Acceptance: a modal screen left open or a pause left held after a scenario counts as a change to the colony, so the
  scenario that left it is named and the save is loaded again (an open screen used to swallow the next scenarios'
  input). `ScenarioContext.ReloadAfter(why)` asks for that reload for a change no cleanup can undo; the Bionic
  Duplicant step uses it for the schedule the game adds.

## 0.12.0 (2026-12-15)

- `accept <name>` takes a feature's name (`AutoEject` for the acceptance folder's `AutoEject.feature`) as well as a
  path, and stops with an error for one that names no spec instead of running nothing and passing.
- Acceptance: a scenario may leave the colony (main menu, New Game screens, another colony); the runner then loads
  the launch's save again before the next one. `Runner.LaunchSavePath` names that save.
- `accept --parallel <n>` shares an acceptance run out over several instances at once (built once, starts staggered
  and waiting for memory), and every acceptance run ends with the scenarios now failing and now passing since the
  last run: after a game update, what it broke.
- A step text matching two step expressions is ambiguous only when both give values of their types: a `{building}`
  or `{element}` that does not name one no longer makes a step clash with a longer, unrelated sentence.
- `oniprobe.json` gains `saves`, a repository folder of saves copied into every run home (saves kept with the mod,
  for any machine, never in the player's profile), and `acceptanceSave`, the base save acceptance launches load.

## 0.11.0 (2026-12-15)

- New skill `oni-duplicants`: adding Duplicants to a mod (personality rules, a new hairstyle in the game's hair layer
  plus a second layer for long hair, PSD mannequins, the catalog face), with its program `oni-duplicants`
  (`plugin/skills/oni-duplicants/tool/`): hair sheets, cutting, repairs, PSD mannequins and read-back, front split,
  face sheets and catalog icons, one confirmed Gemini call.
- The `oni-art` skill gains the lessons of the hair, building-skin and decor-building jobs (4 items per sheet, hard
  edges, hair and headgear on white with the mouth and eyes visible, no see-through materials or wispy fur, bionic
  hair as headgear, skins that change the building's shape, an in-game mock-up to choose in) and the rule for calling
  the Gemini API: only with the owner's yes to that exact call, through `oni-duplicants generate`.
- Acceptance runs share one colony safely: scenarios run in random order (`--seed` repeats one), a state check after
  each one reloads the launch's save when a scenario left the colony changed, `Given a Duplicant in the lab` prints a
  new Duplicant with no trait of its own, objects named with `ScenarioContext.Add` are deleted after the scenario and
  found again after a save and load, and options that need a restart run together in one launch with every option on,
  each scenario with the others turned off. New tags `@every-option-on`, `@every-option-off`, `@fresh`, `@no-control`.
- Generic mod-health specs run with every full acceptance run, or alone with `accept --health`: every option on at
  load, each option turned off and on in game, a save loaded with every option off and without the mod.
- `accept --compile-only` checks spec steps without starting the game. A crashed game is noticed at once and its
  launch started again.
- Standard for acceptance specs (tiers, writing rules, sharing a colony): `oni-testing` skill,
  `reference/acceptance-standard.md`.
- Memory: the harness compacts .NET's large-object heap after each colony load (a game no longer grows about 150 MB a
  load), an acceptance run restarts a game grown past 10.5 GB, and the start guard counts what running games have
  still to grow (`ONIPROBE_GAME_GB`, default 9; `--min-free-gb` now defaults to 9).

## 0.10.2 (2026-12-14)

- Acceptance runs compile every step file of the mod, not only one; also several `testKit` files and extra mods
  (the lists reached the build as a single path).
- Options that need a restart to turn on: a scenario tagged with one runs in a launch started with it on, set at the
  main menu through the mod's new `AcceptanceMod.SetOptionsAtLoad` and `NeedsRestartToTurnOn` hooks; the run home's
  settings are put back after.

## 0.10.1 (2026-12-14)

- `oniprobe accept --option <Id>` (repeatable; MCP `accept` `options`): only the specs of those mod options, chosen
  before any launch; options without a spec are named.
- The `oni-testing` skill says how to run a mod's acceptance tests for some or all options, and how to set up a mod
  repository, with nothing in the mod's own instructions.
- A start that finds no test save names the other `save_files` folders and `ONIPROBE_TEST_SAVES`.

## 0.10.0 (2026-12-14)

- `oniprobe`, a .NET tool (`dotnet tool install -g oniprobe`), replaces `harness/oniprobe.ps1`: the same commands
  (`list`, `start`, `stop`, `send`, `test`, `accept`, `log`, `restore`, `os`) as `--options`, background by default,
  `--foreground` for the player's own game. Windows and Linux (Linux untested yet: XDG_CONFIG_HOME isolates the run
  home, xvfb-run keeps the game off screen). `harness/oniprobe.ps1` and `harness/SteamStandIn/build.ps1` are removed.
  A mod pins the tool in its `.config/dotnet-tools.json` (`dotnet tool install oniprobe`), at the toolbox's version.
- The MCP server is now `oniprobe mcp`; `mcp/` is removed (`.mcp.json`: `dotnet tool run oniprobe mcp`).
- The art tools are one .NET 10 program, `oni-art` (`plugin/skills/oni-art/tool/`, SkiaSharp), replacing `art.ps1`
  and System.Drawing: the same commands with `--options` (`template`, `cut`, `key`, `render`, `preview`, `context`,
  `cut-context`, `latest`). Reads webp; `context --out` may name a new folder.
- Workshop publishing is one .NET 10 program (`plugin/skills/oni-publishing/publisher/`: `whats-new`, `publish`,
  `check`, `zip`), replacing `publish.ps1`, `whats-new.ps1` and the .NET Framework uploader; options are
  `--dry-run`, `--change-note`, `--visibility`... It uses the game's own Steam library, on Windows or Linux.
- The plugin's hook is a C# file run by `dotnet` (`hooks/guard.cs`) instead of a PowerShell script.
- `oniprobe os` (real mouse and keyboard, foreground) works on Linux too, through `xdotool`; keys are named (letters,
  digits, `F1`-`F24`, `escape`, `enter`, `space`, `tab`): Windows key codes are no longer taken.
- The offline Steam stand-in works on Linux: built with the system's C compiler, the game started from a copy of its
  install folder made of links.
- Build files use forward slashes, so mods and the kit build on Linux.
- Acceptance runs also write `junit.xml`.
- The kit finds the game and its user folder on Linux (`kit/OniGamePaths.props`).
- Licence: plain MIT.
- Project files: one solution at the root (`dotnet build`), CI on Windows and Linux that installs and runs the packed tool, a release workflow publishing to NuGet, Dependabot, CONTRIBUTING, SECURITY,
  issue and pull request templates; the README is a quick start for any modder.

## 0.9.1 (2026-12-14)

- Acceptance runs: common steps for a block of an element, ore buried in it, discovering an item, sandbox mode with
  Instant Build, the player building and digging, and storage filters; `{element}` and `{item}` parameters. A control
  run of an option that needs a restart reports `n/a` (`AcceptanceMod.NeedsRestart`). Failure messages say what was
  seen. `harness/ACCEPTANCE.md`.

## 0.9.0 (2026-12-14)

- Acceptance runs: `oniprobe.ps1 accept -Background` and the MCP tool `accept` run a mod's behaviour specs, written in
  Gherkin with C# step definitions, inside the game. Scenarios are grouped by launch (`@base-game`, `@save:<file>`,
  `@without-mod`); a failure runs again once (`flaky` when it then passes); a scenario tagged `@option:<Id>` runs again
  with that option off and must fail then; a new error signature in the log fails a scenario; setup a player cannot do
  is refused outside Given steps. A report per run and a result record per feature (game build, mod version,
  verdicts). Common steps: a lab of the scenario's own, finished buildings, a Duplicant, every option on, game time,
  save and load, no feature broken. `harness/ACCEPTANCE.md`; the ideas behind it, from Moono's end-to-end testing:
  `harness/research/moono-e2e-lessons.md`.
- `oniprobe.json`: `acceptance` names the mod's acceptance folder.

## 0.8.1 (2026-12-08)

- The standard forbids micro tests in plain words: a test pilots the game like a player and asserts what can be
  observed; tests that read prefabs, registries or internal state, probes and dumps are deleted, not upgraded; no test
  is required per feature. "Option off leaves no trace" and "loads without the mod" are checked by running the game.
  `conventions.md`, `options-and-saves.md`, `debugging-and-testing.md`, the `oni-testing` skill and the harness README.

## 0.8.0 (2026-12-08)

- Background test games no longer sign into Steam: they run on an offline stand-in for `steam_api64.dll`, generated
  from the game's own Steamworks.NET and built once per game build with llvm-mingw (downloaded once, checked against its
  SHA-256). Steam allows one device to play at a time, so a test game used to disconnect the player's own game on
  another device (a Steam Deck) and knock this PC's Steam offline, which then broke Workshop uploads. `-RealSteam`
  restores the old behaviour. Harness README, "Steam".
- Harness README, "Updating Moono": the harness never installs Moono's updates by itself; how to install one.

## 0.7.0 (2026-12-05)

- New skill `oni-playing`: how an advanced Oxygen Not Included player plays, for agents that pilot the game through
  the harness or judge a feature, a UI or controls from a player's view. Who plays (public numbers, the progress
  funnel, the typical and the advanced player, three advanced colonies compared), how a colony is run phase by phase
  with the standard designs and the numbers read in the game, the actions and how often they happen (mouse and
  keyboard, the game's Steam Deck layout, the harness tools), a loop to pilot a colony, and the principles, checklist
  and task list for auditing a controller (Steam Deck) UI.

## 0.6.0 (2026-12-02)

- Versions from git tags: `kit/OniModVersion.props` (imported by `OniGame.props`) sets the mod's version from the
  last `v<x.y.z>` tag (`0.3.0` at the tag, `0.3.1-dev.7+<hash>` after it, `.dirty` with uncommitted changes) and
  writes it into the DLL and the output's `mod_info.yaml`; the source `mod_info.yaml` drops its version line.
  `OniKit.ModVersion.Current` reads it for the load log.
- Every Workshop upload is a release: `publish.ps1` requires a clean checkout of `origin/main`, picks the next version
  (minor when a note is `new`, patch otherwise; `-Bump`, `-Version`), gathers the change notes waiting in
  `changes/<topic>.<kind>.md` into `CHANGELOG.md` and the Workshop change note, commits and tags the release, builds
  and uploads that commit, then pushes the commit and tag (merging if someone pushed meanwhile). A failed build or upload
  takes the release back.
- `whats-new.ps1`: commits since the last release, waiting notes, commits without a note, the next version.
- Conventions: a player-visible change adds its note in `changes/` in the same commit; nobody types a version.

Upgrading from 0.5.1: set `OniToolboxVersion` to 0.6.0 and the version in `.mcp.json`; fetch the tag; remove the
`version:` line from `mod_info.yaml`; add `changes/README.md`; tag the last uploaded commit `v<its version>` (an
annotated tag, pushed) so the next release counts from it.
## 0.5.1 (2026-11-30)

- Art in context: `art.ps1 context` renders the character posed by the job's preview (`preview.html#pose`, read with a
  headless Edge or Chrome) on green beside the target look, so Gemini edits new parts on the whole character;
  `art.ps1 cut-context` registers the returned image to that render (scale and shift from the silhouettes) and cuts
  each part into its symbol's space (a region with an optional seed fill for overlapping hands, or the difference from
  the bare head for a face, unmixed from the skin). The `oni-art` skill now draws new pieces in context, never alone in
  empty boxes (those stay for icons). `art.ps1 cut` also gained `partScale` on slots; the preview `e.tint`, `J.bar`,
  `J.extra` and `facing=-1`.
- Preview transitions: a panel's `blendIn` / `blendOut` set over how many frames the pose weight rises from the start
  of pre and falls from the start of pst (into the hold), instead of the pre and pst lengths; `#sheet&seq=in` /
  `seq=out` draws the start or stop frames instead of the loop. The preview never steps backwards in time.
- `oni-art` skill: lessons from posing on the game's anim - use the game's own pieces where a pose allows (its glove
  frame carried along the forearm), blend a posed limb as a chain (each part relative to its parent, mirrored parts
  kept mirrored, no crossfades), keep mouth sets that carry facial hair or the bionic screen, tint effects drawn over
  the face too, and zoom into hands and faces on every start and stop frame before showing.

Upgrading from 0.5.0: set `OniToolboxVersion` to 0.5.1 and the version in `.mcp.json`; fetch the tag.

## 0.5.0 (2026-11-30)

- Workshop uploads are one zip published through Steam's single-file API, as Klei's uploader makes them
  (`plugin/skills/oni-publishing/uploader/`), instead of a SteamCMD folder upload. A folder item loads in the game, but
  the Mod Updater mod reports it out of date for good and cannot force-update it ("No file found to download").
  `publish.ps1` needs Steam running and signed in, asks no password, takes no `-SteamUser`; `-NewItem` publishes a new
  item (a folder item cannot become a single file).

Upgrading: a mod whose item was uploaded with 0.1.0-0.4.0 publishes a new item once (`-NewItem`) and retires the old one.

## 0.4.0 (2026-11-30)

- New art with Gemini's image model: `tools/art/` (`ArtExport.cs` harness test exporting a Duplicant's resolved parts,
  anims and faces; `art.ps1` template sheets from a job file, cutting the returned image into parts with pivots, keying,
  frame rendering; a generic animated `preview.html`) and a new skill `oni-art` with the process,
  `reference/art-with-gemini.md` (including how skin tones, gloves and faces are assembled).

Upgrading from 0.3.0: set `OniToolboxVersion` to 0.4.0 and the version in `.mcp.json`; fetch the tag.

## 0.3.0 (2026-11-29)

- MCP tools to drive a game without raw probe commands: `status`, `control` (pause, speed, overlay, dialogs), `camera`,
  `find`, `select`, `click`, `key`, `input`, `hover`, `ui_find`, `ui_click`, `inspect`, `features`; action tools return a
  screenshot taken after the action on request. `start` takes `allowOthers`.
- Background games never take the desktop focus for the whole session, not only while starting: OniProbe's focus guard
  blocks Moono's activating window calls, marks the game's windows no-activate, and hands the focus back if anything
  still takes it. `status` and `stop` report `focus_grabs`. `-KeepOnTop` or `focusguard?on=0` turns it off.

Upgrading from 0.2.x: set `OniToolboxVersion` to 0.3.0 and the version in `.mcp.json`; fetch the tag.

## 0.2.1 (2026-11-29)

- The harness's memory guard asks for 8 GB free before a start (was 10): a game measured 6.2-6.9 GB, so about 1.5 GB
  stays free, enough for a simple test; below that Windows pages. `-MinFreeGB` / `ONIPROBE_MIN_FREE_GB` still override.

## 0.2.0 (2026-11-29)

- Works wherever the game is installed: `kit/OniGamePaths.props` finds the game's Managed folder through Moono's
  install record (the Steam library it came from), then Steam's registry entry, then the default Steam folder; an
  explicit `GameManaged` still wins. Used by the kit and the harness.
- The game's user folder is Windows' Documents folder wherever it is redirected (OneDrive), in builds and in the harness.
- Moono is a stated requirement (README, `toolbox-versions.md`); the harness says how to get it when it is missing.

Upgrading from 0.1.0: a mod that set its own default `GameManaged` (the Steam folder under Program Files) should drop
that default and keep only its `_refs` copy, so the lookup above applies.

## 0.1.0 (2026-11-29)

First release.

- Plugin `oni-modding`: skills `oni-modding` (game knowledge, conventions, UI rules, new mod, toolbox versions),
  `oni-testing`, `oni-publishing`; hooks refusing `Debug.LogError` in mod code and asking before a deploy into the real
  game profile.
- `kit/`: `OniGame.props` (build against the game), `OniKit.props` (OniKit core helpers, OniKit.Ui, PLib 4.26).
- `harness/`: OniProbe, `oniprobe.ps1` (instances, ports from 8771, memory guard, `ONIPROBE_TEST_SAVES`), test kit
  (namespace `OniTests`).
- `mcp/`: the `oniprobe` MCP server (instances, start, stop, send, test, log, screenshot).
- `plugin/skills/oni-publishing/scripts/publish.ps1`: Workshop uploads through SteamCMD.
