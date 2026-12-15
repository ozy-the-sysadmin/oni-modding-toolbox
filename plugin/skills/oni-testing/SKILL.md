---
name: oni-testing
description: Testing an Oxygen Not Included mod inside the real game - starting background game instances under Moono (several at once, within free memory), running C# tests in the game, acceptance runs of Gherkin specs (after a game update), screenshots, probe commands, the oniprobe MCP tools, writing a test. Use whenever a mod change needs checking in game.
---

# Testing in the game

The harness is part of the mod's toolbox version, `<toolbox>` = `%LOCALAPPDATA%\oni-modding-toolbox\v<version>`
(fetch it first if missing: the `oni-modding` skill, `reference/toolbox-versions.md`): the probe mod
(`<toolbox>\harness\OniProbe`), the `oniprobe` tool that drives it (`<toolbox>\tool`) and the test kit. Full reference:
`<toolbox>\harness\README.md` (commands, HTTP API, writing tests, input simulation, known traps). Read its "Known traps"
before writing a test.

## Prefer the MCP tools

When the repository registers the `oniprobe` MCP server (`.mcp.json`), use its tools; they always run in background
mode, so they cannot touch the player's real profile:

| Tool | What |
|---|---|
| `instances` | Every harness game on the machine (any repository), ports, memory; free memory and the limits |
| `start` | Build, deploy into the instance's own run home, launch under Moono, load a test save (`save`, `mainMenu`, `size` such as `1280x800`, `withoutMod`, `noBuild`; `allowOthers` only when the user says so) |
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

Without the MCP server, the same from a shell in the mod repository: `oniprobe start|test|send|log|stop|list -i a ...`
(background by default; `oniprobe --help`). Where the tool is not installed (`dotnet tool install -g oniprobe`):
`dotnet run --project <toolbox>\tool\OniProbe.Cli -c Release -- <command> ...`.

## Rules

- **Instances.** Name them (`a`, `b`, ...): each has its own run home under `<repo>\.oniprobe\<instance>\` and port.
  Several may run at once (one per agent or task). Always `stop` what you started; check `instances` first.
- **Memory.** Each game takes 6-7 GB. A start is refused when free memory is under 8 GB or the cap (one per 12 GB of
  RAM) is reached; do not override the guard to squeeze in another game, finish or stop one instead.
- **Never the player's game.** A start is refused while the player's own game runs. A game started by another agent's
  older harness shows as "not a harness instance": `--allow-others` starts beside it, leave it running.
- **No Steam.** Test games run on an offline Steam stand-in (all DLCs owned, no Workshop items), so they never take
  the player's Steam session on another device (a Steam Deck). `--real-steam` (command line only) signs a test game in;
  only for something that needs the Workshop or Steam itself, and only when the player is not playing elsewhere.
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

## Acceptance runs

A mod's behaviour specs, in Gherkin (`.feature` files in the folder `oniprobe.json` names as `acceptance`), with C#
step definitions run in the game: `accept` (MCP) or `oniprobe accept`. Run them by hand, above all
after a game update; never per change. A scenario tagged `@option:<Id>` also runs with that option off and must fail
then, which proves it observes the feature. Writing specs and steps, tags, verdicts, the common steps:
`<toolbox>\harness\ACCEPTANCE.md`.

## Machine settings

- `GameManaged`: the game's Managed folder (or the mod's `_refs\managed-<build>`), for building tests.
- `ONIPROBE_TEST_SAVES`: this machine's test-save folder under `save_files\` when it differs from `oniprobe.json`.
- `ONIPROBE_MIN_FREE_GB`, `ONIPROBE_MAX_INSTANCES`: the memory guard, for a machine with less or more RAM.
