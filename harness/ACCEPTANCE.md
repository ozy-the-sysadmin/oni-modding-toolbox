# Acceptance runs (design, not built yet)

An acceptance run checks every feature of a mod in the real game, unattended, in the background. It is run by hand
from time to time, mostly after Klei updates the game; never per change (per change, pilot only the feature you
changed).

The shape is taken from Moono's end-to-end specs (`tests/e2e/` and `docs/GAME-UPDATES.md` in the oni-moono
repository), which test thousands of Workshop mods this way. Moono's code is "All rights reserved": ideas only, every
line here is our own.

## What a run does

1. **Can the game run at all.** Start an instance at the main menu. If Moono cannot run this game build, the run stops
   and says so: that is not a failure of the mod.
2. **Load sweep**, generated from the mod's `featureRegistry`, no spec to write:
   - every option on, each test save of the run (Spaced Out, base game): no feature broken, no new log error
     signature, 3 cycles played at speed 3, saved and loaded again;
   - every option off, the same save: plays, nothing of the mod's left in the world or the log;
   - without the mod, the save made with every option on: loads and plays.
3. **Specs**: one YAML file per behaviour (below), from a list file.
4. **Report**: `.oniprobe/acceptance/<date>/report.md` (verdict per feature and per spec, game build, mod version,
   screenshots of failures) and `results.json`. A list of what only the original player can confirm (specs tagged
   `original-player`), for one short manual block.

A **log signature** is an error or exception line with numbers, paths and ids masked. The baseline is the same save
loaded without the mod, once per run: a signature that the baseline has is the game's, not ours.

## A spec

A spec is one YAML file in the mod's `tests/acceptance/`. Its header comment is the card: what the feature does, how a
player reaches it, what changes. Steps come from a fixed vocabulary that the probe runs inside the game, so a spec is
not compiled.

```yaml
# AutoEject: the Neural Vacillator finishes without the button press.
# How a player reaches it: build a Neural Vacillator, charge it, assign a Duplicant.
# What changes: without the feature the vacillator waits in its "complete" state until the player
# presses the button; with it, the Duplicant comes out and the vacillator is used up on its own.
from: ToolkitTest          # a test save, by name
dlc: any                   # any | spaced-out | base-game
options: {AutoEject: true}
steps:
  - lab: {width: 10, height: 5}                  # carves an enclosed, breathable room near the pod
  - build: {prefab: GeneShuffler, at: [3, 0], finished: true}
  - spawn: {prefab: GeneShufflerRecharge, at: [3, 1]}
  - duplicant: {at: [1, 0], assign: GeneShuffler}
  - run: {seconds: 300, until: {state: {GeneShuffler: {IsConsumed: true}}}}
  - expect: {state: {GeneShuffler: {IsConsumed: true}}}
  - expect_log: {no_new_signatures: true}
```

`at` is relative to the spec's lab, so specs do not collide when they share a launch.

### Top-level keys

| Key | What |
|---|---|
| `from` | Test save by name (`oniprobe.json` `testSaves` folder), or `main-menu` |
| `dlc` | Which saves the spec runs on |
| `options` | The mod's options for this spec, set at run time and restored after |
| `options_at_load` | Options that need a restart: the runner groups such specs into their own launch |
| `without_mod` | The launch has the mod disabled (load checks of saves made by earlier steps) |
| `tags` | `slow`, `original-player`, `game-update` (in the short list run first after an update) |
| `steps` | The steps below |

### Steps

| Step | What |
|---|---|
| `lab: {width, height}` | Carve the spec's own enclosed room (air, temperature, floor); removed at the end |
| `dig`, `build`, `spawn`, `duplicant` | World orders; `build` with `finished: true` places a completed building |
| `run: {seconds, speed, until}` | Game time; `until` stops early when its condition holds |
| `expect` | `buildings`, `items` (prefab: count or kg), `state` (a component's member on the spec's objects), `duplicants`, `cycle` |
| `select`, `click`, `ui_click`, `key`, `overlay`, `open` | The same as the probe commands of the same name |
| `expect_ui: {text, count}` | Interface elements by text or name |
| `shot: {name, crop}` | A screenshot in the report; never compared (looks are the original player's to judge) |
| `save`, `load` | Save in the run home; load a save an earlier step made |
| `expect_log` | `no_new_signatures`, `contains: [regex]` |
| `call: {test: File.cs, method, arg}` | An escape hatch: a C# test method, for what the vocabulary cannot say |

A mod adds its own steps in a C# file listed in `oniprobe.json` (`acceptanceSteps`), for things only that mod
knows (for Gravitas, "open the New colony window").

## The runner

```powershell
<toolbox>\harness\oniprobe.ps1 accept                            # the load sweep, then every spec
<toolbox>\harness\oniprobe.ps1 accept -List game-update          # tests/acceptance/game-update.txt
<toolbox>\harness\oniprobe.ps1 accept tests\acceptance\AutoEject.yaml
<toolbox>\harness\oniprobe.ps1 accept -Instances 2               # two games side by side, within the memory guard
```

- Groups specs by launch: save, DLC, options at load, with or without the mod. One launch per group; every spec of a
  group runs in that game, each in its own lab.
- A spec that fails runs once more in the same launch: failing twice is a failure, passing the second time is
  reported as flaky.
- Stops what it started, always; the owner-profile check at the end, as `stop` does.
- An MCP tool `accept` runs the same and returns the report.

## After a game update

1. Refresh the decompiled game (the `oni-modding` skill).
2. Patch targets: list each feature's Harmony targets and check them against the new `Assembly-CSharp` before
   launching. Seconds, and it names the features at risk.
3. `accept -List game-update`, then `accept`.
4. The `original-player` list for the owner.

## Moving a mod to it

The mod's piloted C# tests turn into specs over time, the most valuable first; a C# test that a spec replaces is
deleted. Until then `call` runs an existing one.

## Open questions

- Commit `results.json` per run (a history of which game build passed), or keep reports local only.
- How long the load sweep plays per save (3 cycles is a guess; Moono plays 90 s per batch of mods).
