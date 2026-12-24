---
name: oni-testing
description: Testing an Oxygen Not Included mod inside the real game - running the mod's acceptance tests (Gherkin specs) for all or some of its options, starting background game instances under Moono (several at once, within free memory), running C# tests in the game, screenshots, probe commands, the oniprobe tool and its MCP tools, writing a test or a spec, setting up a mod repository for testing. Use whenever a mod change needs checking in game, or the user asks to run, check or write acceptance tests or specs.
---

# Testing in the game

The harness is part of the mod's toolbox version, `<toolbox>` = `%LOCALAPPDATA%\oni-modding-toolbox\v<version>`
(fetch it first if missing: the `oni-modding` skill, `reference/toolbox-versions.md`): the probe mod
(`<toolbox>\harness\OniProbe`), the `oniprobe` tool that drives it (`<toolbox>\tool`) and the test kit. Full reference:
`<toolbox>\harness\README.md` (commands, HTTP API, writing tests, input simulation, known traps). Read its "Known traps"
before writing a test.

## Run the acceptance tests

When asked to run a mod's acceptance tests (specs), for every option or for some ("run the acceptance tests for
AutoEject and Health"), in the mod repository's root:

1. **The repository.** `oniprobe.json` must be there; its `acceptance` folder (default `tests/acceptance`) holds the
   `.feature` files. Without them the repository is not set up: say so and offer "Set up a mod repository" below.
2. **The tool.** `dotnet tool restore` (the repository pins `oniprobe` in `.config/dotnet-tools.json`). No manifest:
   `dotnet new tool-manifest`, then `dotnet tool install oniprobe --version <the OniToolboxVersion in
   Directory.Build.props>` (the latest when there is none), and mention the new file.
3. **The options.** Specs select options by id: the option's property name in the mod's options class, which its
   specs carry as `@option:<Id>` tags. When the user names an option by its title or loosely, find the id (`grep -r
   "@option:" <acceptance folder>` and the options class) and say which ids you ran.
4. **The run.** MCP `accept` with `options: "AutoEject,UnburyItems"`, or `dotnet oniprobe accept --option AutoEject
   --option UnburyItems` (no option: every spec). It builds, launches as many background games as the scenarios
   need, one after the other, runs each scenario and its control run (in a random order within a launch; the report
   gives the seed, `--seed` repeats it), and stops. A full run (no option) adds the toolbox's generic health specs;
   `--health` runs only them; `--parallel 2` shares the specs out over two games at once (when memory allows two),
   and the end of the run lists what is now failing or passing since the last run. Minutes to an hour: from a shell,
   run it in the background and wait for it to end. It refuses to start while the player's own game runs, or when
   memory is short: report that rather than working around it. Before starting, `dotnet oniprobe list` (MCP
   `instances`): when another harness game is running, wait for it to end unless the user says otherwise.
5. **Options without a spec.** The run names them and runs the others (or stops when none has one). Say so, and offer
   to write the spec ("Writing a spec" below).
6. **The report.** For each scenario: its verdict (`pass`, `fail`, `flaky`, `blocked`, `skipped`) and the control
   run's (`control ok`: it failed with the option off, as it must; `control weak`: it passed with the option off, so the
   spec does not observe the option, a spec bug; `control n/a`: an option that needs a restart; `control blocked`). For a failure, the step and its message from the
   report (`report.md` and `junit.xml` in the instance's `acceptance/<date>/` folder). Do not re-run a failure
   unasked: the run already retried it once. The run also updates `<acceptance>/results/` (the game build and mod
   version each spec last passed on); mention it, and commit it when the repository's habit or the user says so.
   A scenario listed as having left the colony changed is a spec bug to report (the standard, "Sharing a colony").

## Set up a mod repository

What a mod repository needs for the harness (ask before adding these files to a repository):

- `oniprobe.json` at the root: `modId` (the mod's staticID), `project` (the mod's `.csproj`), `testSaves` (the folder
  under the game's `save_files` holding the saves tests may load), `logTag` (the mod's log prefix), `defaultSaves`,
  optionally `featureRegistry`, `testKit` (C# helper files), `acceptance` (the specs folder), `saves` (a repository
  folder of saves copied into every run home) and `acceptanceSave` (the base save acceptance runs load).
- `.config/dotnet-tools.json` pinning `oniprobe` (step 2 above), and `.mcp.json` registering its MCP server:
  `{"mcpServers":{"oniprobe":{"command":"dotnet","args":["tool","run","oniprobe","mcp"]}}}`.
- For `@option:` specs, the mod's hooks that read and set its options during a run (a class deriving from
  `AcceptanceMod`, in the specs folder): `<toolbox>/harness/ACCEPTANCE.md`, "Writing steps".

## Prefer the MCP tools

When the repository registers the `oniprobe` MCP server (`.mcp.json`), use its tools; they always run in background
mode, so they cannot touch the player's real profile:

| Tool | What |
|---|---|
| `instances` | Every harness game on the machine (any repository), ports, memory; free memory and the limits |
| `start` | Build, deploy into the instance's own run home, launch under Moono, load a test save (`save`, `mainMenu`, `size` such as `1280x800`, `withoutMod`, `noBuild`; `allowOthers` beside the player's own game, when they allow it: Rules) |
| `stop` | Quit the instance cleanly; reports leftovers, focus grabs and the player's-profile check |
| `test` | Compile a test file (`tools/tests/<Name>.cs`) and run it in the game; passes when it ends `RESULT PASS n/n` |
| `accept` | Acceptance run: the mod's Gherkin specs, each scenario in its launch, with retries and control runs; returns the report (below) |
| `status` | Main menu / loading / colony, paused, speed, cycle, world, overlay, camera, selection, dialogs, log counters |
| `screenshot` | The game's screen as an image (`maxWidth`, `crop`) |
| `control` | Pause, unpause, speed 1-3, overlay, list or close dialogs |
| `camera` | Move to a cell or world point, zoom, switch world; no argument lists the worlds |
| `find`, `select` | Objects of a prefab with cell and screen point; select one (details panel, side screens) or none |
| `click`, `key`, `input` | In-world click (screen point, cell, world point; button; Shift/Ctrl/Alt), a key press, a raw input script (drags, holds) |
| `hover` | The hover card text at a point or cell |
| `ui_find`, `ui_click` | Interface elements by text or name (rect, path); click one by text, name, path or point |
| `inspect` | Get, set or call any game or mod member by dotted path |
| `features` | The mod's features: wanted, active, broken, conflicting |
| `log` | New mod / error / exception lines of the game log |
| `send` | Any other probe command (`help` lists them) |

Action tools take `screenshot: true` to return the screen right after the action. Input never uses the real mouse or
keyboard, so it works with the window minimised and several games at once. Screen coordinates are full-resolution game
pixels, top-left origin (a `maxWidth: 0` screenshot's); the screenshot reply gives the scale back.

Several instances can be driven at the same time (one per agent or task, calls in parallel). The games never take the
desktop focus (harness README, "Focus"); `status` and `stop` report `focus_grabs`, expect 0.

Without the MCP server, the same from a shell in the mod repository: `dotnet oniprobe start|test|accept|send|log|stop|list
-i a ...` (background by default; `dotnet oniprobe --help`, and `--help` after a command).

## Rules

- **Instances.** Name them (`a`, `b`, ...): each has its own run home under `<repo>\.oniprobe\<instance>\` and port.
  Several may run at once (one per agent or task). Always `stop` what you started; check `instances` first.
- **Memory.** Each game takes 7.5-9 GB (it grows by about 1 GB at its second colony load, then stays flat). A start is
  refused when free memory is under 9 GB plus what the running games have still to grow, or the cap (one per 12 GB of
  RAM) is reached; do not override the guard to squeeze in another game, finish or stop one instead.
- **Never touch the player's game.** A start is refused while it runs. When the player allows test games beside it, for
  this once or as a standing permission (the project's instructions, your memory), start with `--allow-others` (MCP
  `allowOthers`) without asking again; the memory guard still applies. A game started by another agent's older harness shows as "not a harness instance": `--allow-others` starts beside it, leave it running.
- **No Steam.** Test games run on an offline Steam stand-in (all DLCs owned, no Workshop items until a test declares
  some: the Workshop steps of `harness/ACCEPTANCE.md`), so they never take the player's Steam session on another
  device (a Steam Deck). `--real-steam` (command line only) signs a test game in; only for something the test
  Workshop cannot show, and only when the player is not playing elsewhere. Another mod's content (a hairstyle pack, a
  translation) for a launch: `start --content-mod <folder>`, or the acceptance tag `@with-mod:<name>`.
- **Batch.** Few launches, many checks per launch; a test takes steps in its argument (`"setup;run;check"`).
- **What the harness cannot confirm**: looks with real fonts at the player's scale, real mouse and controller feel,
  touch. List those for the player.
- **Playing like a player** (piloting a colony, judging a feature or a controller UI from a player's view): the
  `oni-playing` skill.

## Writing a test

A test pilots the game like a player (builds, spawns, runs game time, clicks, presses keys) and asserts what the
player or the game can observe. No micro tests: nothing that only reads prefabs, registries, options or internal
fields, and no probe or dump kept as a test file (the standard, `oni-modding` skill, `reference/conventions.md`).

One `.cs` file in `tools/tests/`, namespace `OniTests`, a `public static class` with
`public static IEnumerator Run(string arg, StringBuilder output)` (or a one-frame `string Run(string arg)`):

```csharp
Report r = new Report("MyFeature", output);
r.Equal(expected, actual, "what");   // failures print got and want
r.Summary();                         // always last: RESULT PASS n/n or RESULT FAIL k/n
```

`Kit` (finding objects, frames, seconds, focus, selection, side screens, hover text) and `TestLab` (carving a lab,
running game time, spawning, building) come from the toolbox; the mod adds its own helpers as `partial` classes in a
file listed under `testKit` in `oniprobe.json` (e.g. reading the mod's features or setting its options). Restore what
the test changes in `finally`. Never `Debug.LogError` (the game opens its crash screen).

## Writing a spec

A mod's behaviour specs, in Gherkin (`.feature` files in the folder `oniprobe.json` names as `acceptance`), with C#
step definitions run in the game. They run when asked, above all after a game update; never on their own per change.
A scenario tagged `@option:<Id>` also runs with that option off and must fail then, which proves it observes the
feature.

Before writing or planning specs, read [reference/acceptance-standard.md](reference/acceptance-standard.md): how many
scenarios an option gets (its tier), how to write one, how scenarios share a colony (new Duplicants, labs, cleanups),
and the mod's acceptance plan. The mechanics (tags, steps, verdicts, the common steps): `<toolbox>/harness/ACCEPTANCE.md`.

## Machine settings

- `GameManaged`: the game's Managed folder (or the mod's `_refs\managed-<build>`), for building tests.
- `ONIPROBE_TEST_SAVES`: this machine's test-save folder under `save_files` when it differs from `oniprobe.json` (set it
  as a user environment variable on that machine; a start that finds no save names the folders there).
- `ONIPROBE_MIN_FREE_GB`, `ONIPROBE_MAX_INSTANCES`, `ONIPROBE_GAME_GB`: the memory guard, for a machine with less or more RAM.
