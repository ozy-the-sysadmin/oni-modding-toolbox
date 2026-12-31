# Acceptance runs

An acceptance run checks a mod's features in the real game, unattended and in the background, from behaviour specs
written in Gherkin (Cucumber's language). Run it by hand from time to time, above all after Klei updates the game;
never per change (per change, pilot only the feature you changed).

The ideas behind it come from Moono's end-to-end testing, studied through its documents and summarised in
[research/moono-e2e-lessons.md](research/moono-e2e-lessons.md). Moono's code is "All rights reserved": none of it is
used here.

## Running it

```sh
oniprobe accept -i a                                          # every .feature of the mod
oniprobe accept tools/acceptance/AutoEject.feature -i a     # one spec file or folder; `accept AutoEject` names it too
oniprobe accept --option AutoEject --option UnburyItems -i a  # the specs tagged @option:AutoEject or @option:UnburyItems
oniprobe accept --health -i a                                 # only the toolbox's generic specs (acceptance/generic)
oniprobe accept --seed 4711 -i a                              # the same random order as the run whose report gave 4711
oniprobe accept --parallel 2 -i a                             # every spec, shared out over instances a and a2 at once
oniprobe accept --allow-others -i a                           # also while the player's own game runs (with their permission)
```

Or the MCP tool `accept` (`features`, `options`, `seed`, `health`, `parallel`, `allowOthers`, `instance`), which returns the report. `--option` picks the scenarios
tagged with one of those options (on the scenario or its feature), before any launch; it names the options no spec
covers, and stops when none has one.

- Starts the instance when it is not running (and stops it at the end), or uses the running one as the default
  launch.
- A full run (no file, no option) adds the toolbox's generic specs, `acceptance/generic/ModHealth.feature`: every
  option on at load, each turned off and on again in game, a colony saved with every option on loaded with every
  option off and without the mod. They cover every option, spec or not.
- Compiles the runner (`harness\acceptance\`), the mod's step files and the test kit into one assembly, asks the game
  for the scenarios, then runs them one per call, grouped by launch: the default save first, then each other launch
  (`@base-game`, `@every-option-on`, `@every-option-off`, `@without-mod`, `@with-mod:<name>`), then the launches that
  load a save (`@save:<file>`, which an earlier launch may have written), stopping and starting the instance between
  them.
- `--parallel <n>` shares the features out over n instances (named after `-i`: a, a2, a3...), heaviest first, each
  to the least loaded: a feature weighs two runs per scenario plus a launch when it needs its own. The mod is built
  once and deployed into each run home; each instance then runs its share as an ordinary run in its own oniprobe
  process (live lines prefixed `[a2]`, full logs in `<instance>/acceptance/parallel-<time>/`). Starts are staggered
  and wait for memory: a start refused by the memory guard is tried again every minute. Every share uses the same seed.
- At the end, the run compares the result records with those before it and lists the scenarios **now failing** and
  **now passing** since the last run: after a game update, the first list is what the update broke.
- Within a launch, the scenarios run in a random order, so a scenario that only passes after another shows up. The
  output and the report give the seed; `--seed <n>` repeats that order, `--seed 0` keeps the files' order.
- Before and after each scenario, the runner compares the colony outside the labs: Duplicants, buildings, research,
  schedules, sandbox, the options that are on, a modal screen still open, the pauses held, and what the mod's
  `AcceptanceMod.State()` adds. A difference is
  listed in the report ("left the colony changed") and the launch's save is loaded again in the running game (seconds,
  no restart) before the next scenario. A scenario tagged `@fresh` always gets the save reloaded first; one that finds
  no room for its lab gets it too, then runs again.
- A step that makes a change no cleanup can undo (the game adds a Default Bionic Schedule for the first Bionic
  Duplicant) calls `ScenarioContext.ReloadAfter(why)`: the launch's save is loaded again after the scenario, and the
  change is not reported.
- A scenario may leave the colony: quit to the main menu, open the game's New Game screens, start or load another
  colony. After its cleanups the runner loads the launch's save again (`Runner.LaunchSavePath` names it), so the next
  scenario finds its colony. Cleanups run first, wherever the scenario ended: one that needs the colony must check that
  it is loaded. A colony the scenario started stays on disk; delete its save folder in a cleanup.
- A scenario that fails runs again once: passing then makes it `flaky`.
- A passing scenario with `@option:<Id>` tags runs again with those options off (the control run). It must fail then;
  if it still passes, the scenario does not observe the feature (`control weak`).
- Writes `.oniprobe\<instance>\acceptance\<time>\report.md` (every scenario's verdict, new log errors, undefined
  steps with a stub to paste, the list for the original player) with each run's output beside it, and one record per
  feature in the acceptance folder's `results\` (game build, mod version, date, verdicts): commit those, they say which
  game build last passed.
- Exit code 1 when a scenario failed.

## Verdicts

| Verdict | When |
|---|---|
| `pass` | Every step passed and the log has no new error signature |
| `fail` | A When or Then step failed, or a new error signature appeared in the log |
| `flaky` | Failed, then passed when run again |
| `blocked` | A Given step failed, a step is undefined, the launch failed, or the game did not answer: never counted against the feature |
| `skipped` | Tagged `@original-player` (listed for the owner's manual block) or `@skip` |

A **log signature** is an error or exception line of Player.log with paths, numbers, ids and addresses masked. A
signature counts when the log before the scenario does not have it (tag `@allow-log-errors` to accept them).

## Writing specs

The mod's `oniprobe.json` names its folder (`"acceptance": "tools/acceptance"`): `.feature` files, and `.cs` files
with the mod's steps and hooks.

```gherkin
# AutoEject: without the feature, the vacillator waits in its "complete" state until the player presses the button.
@option:AutoEject
Feature: Auto eject

  Background:
    Given a lab
    And a finished Neural Vacillator in the lab
    And a Duplicant in the lab

  Scenario: The Neural Vacillator finishes on its own
    When the Duplicant is assigned to the Neural Vacillator
    Then the Neural Vacillator is used up within 3 minutes
```

- **Plain-language steps.** A step says what a player would say ("a charged Neural Vacillator"), not how the test
  does it. After a game update, one step definition changes, not every spec.
- **Given may set things up; When and Then go through the player.** Placing a finished building, moving a Duplicant
  or carving a lab is setup a player cannot do: such helpers call `ScenarioContext.SetupOnly(...)`, which fails outside a
  Given step. When steps act as the player does; Then steps check what the player or the game can see.
- **Waits are conditions,** never fixed times: `Wait.Until`, `Wait.Stable` (the same answer for N frames),
  `Wait.GameTime(seconds, condition)`.
- **Each scenario in its own lab.** `Given a lab` carves a sealed, breathable room near the printing pod, away from
  buildings and earlier labs; `Given a finished <building> in the lab` places buildings left to right on its floor.
- **Tags:** `@option:<Id>` (on for the run, off for the control run; on the feature or the scenario), `@base-game`,
  `@save:<file>`, `@without-mod`, `@every-option-on`, `@every-option-off` (the launch starts with every option on, or
  off, at load), `@with-mod:<name>` (the launch also has the acceptance folder's content mod `mods/<name>/` installed
  and enabled, as `start --content-mod` does; its `make.cs` writes files a repository must not hold, such as anims),
  `@fresh` (the launch's save loaded again first), `@no-control` (no control run: the rule holds with the option
  off by design, such as "a built one keeps working when the option is turned off"), `@timeout:<seconds>` (default 600),
  `@original-player`, `@skip`, `@allow-log-errors`.
- How many scenarios, how to word them, how they share a colony: the `oni-testing` skill's
  `reference/acceptance-standard.md`.
- Gherkin as Cucumber defines it, in English: Feature, Rule, Background, Scenario (Example), Scenario Outline with
  Examples, Given/When/Then/And/But/*, tags, data tables, doc strings, comments.

## Writing steps

```csharp
public static class GravitasSteps
{
    [Then("the Neural Vacillator is used up within {int} minute(s)")]
    public static IEnumerator VacillatorUsedUp(int minutes)
    {
        GeneShuffler vac = ScenarioContext.Get("the Neural Vacillator").GetComponent<GeneShuffler>();
        yield return Wait.GameTime(minutes * 60f, () => vac.IsConsumed, "the vacillator used up");
    }
}
```

- Static methods with `[Given]`, `[When]` or `[Then]` and a Cucumber expression: `{int}`, `{float}`, `{word}`,
  `{string}` (quoted), `{building}` (a building's name as the game shows it), optional text `(s)`, alternatives
  `is/are`; `^...$` for a regular expression. More types: `StepRegistry.AddParameterType` in a static constructor.
- A step returns void or IEnumerator; it fails by throwing (`Expect.That`, `Expect.Equal`; anything else is reported
  with its type and place). A last parameter of type `DataTable` or `DocString` gets the step's table or doc string.
- `ScenarioContext.Add(name, go)` names an object a step made: it is deleted when the scenario ends, and after "the
  colony is saved and loaded again" the name points to the loaded copy (Duplicants found by name, the rest by kind and
  cell). The lab stays the scenario's lab through the load. Use it for everything a step creates.
- `ScenarioContext` holds what steps share: named objects (`Objects["the Duplicant"]`), values, `OnCleanup(...)`
  (runs after the scenario, pass or fail), `Note(...)` (a line in the output).
- The mod's hooks: one class deriving from `AcceptanceMod`, used by `@option:` tags and by `Given every option is on`:
  `OptionIds`, `GetOption`, `SetOption` (at run time), and for options that need a restart:
  - `NeedsRestartToTurnOn` with `SetOptionsAtLoad` (write the options to the mod's settings for the next start): a
    scenario tagged with such an option runs in the launch started with every option on, with every option it does
    not tag turned off for it (the run writes the settings at the main menu, restarts, and puts them back after);
  - `NeedsRestart`: turning it off needs a restart too, so a control run cannot test it and reports `n/a`;
  - `State()`: the mod's own colony-wide state (name to a short value), compared before and after each scenario with
    the runner's.
- Failure messages say what is wrong, with what was seen ("the Refrigerator does not accept Meal Lice; it accepts
  Pikeapple (HardSkinBerry)"), never the expectation again.
- `{item}` and `{element}` take the name the game shows or the id; a name several items share (every food has a
  compost copy of the same name, which is skipped) fails and asks for the id.

### Common steps

| Step | What |
|---|---|
| `Given a lab`, `Given a lab of <w> by <h> cells` | The scenario's own sealed room (16 by 7 by default) |
| `Given a finished <building> in the lab` | Placed on the lab's floor, named "the <building>"; removed after |
| `Given a Duplicant in the lab`, `Given a Bionic Duplicant in the lab` | A new Duplicant, as the printing pod makes one but with no trait of its own, fed and rested; named "the Duplicant"; deleted after. In C#: `LabDupes.New(name, x, model)` |
| `Given the Duplicant has the trait <name or id>` | For a scenario that needs one |
| `Given one of the colony's Duplicants in the lab` | The nearest of the colony's Duplicants, with its past, moved in; moved back after (`LabDupes.Borrow`) |
| `Given a block of <element> in the lab` | One cell of that element on the lab's floor ("the block") |
| `Given <n> kg of <element> inside the block` | Loose ore spawned inside the block, named "the <element>" |
| `Given the colony has discovered <item>` | As finding it would (items by the name the game shows, or by id) |
| `Given sandbox mode is on with Instant Build` | Put back after |
| `Given every option is on` | Every on/off option of the mod; put back after |
| `When the player builds a <building> in the lab` | With sandbox Instant Build, as the player's build tool does: finished at once |
| `When the player digs the block` | The dig tool on the block's cell |
| `Then the block is gone`, `Then the <element> lies in an open cell` | |
| `Then the <building> accepts <item>`, `... does not accept <item>` | Its storage filter |
| `When <n> seconds of game time pass`, `When <n> cycles pass` | At speed 3, paused after |
| `When the colony is saved and loaded again` | Waits for the save and its preview to be written, loads, closes the load's dialogs; the lab and the named objects carry over (their loaded copies) |
| `When the colony is saved as "<name>" and loaded again` | The same, as `<name>.sav`, which a later launch loads with `@save:<name>.sav` |
| `When every option is turned off and on again`, `Then no option logged an error doing so` | Each option that is on, in turn, with 2 s of game time each way; names the options that logged an error |
| `Then no feature is broken` | From the mod's feature registry |
| `Then every Duplicant is alive` | |
| `Then the log has no errors` | No error signature since the game started |

### Workshop steps

The offline Steam stand-in's test Workshop ([README.md](README.md), "Steam"): items the player is subscribed to and
Steam's announcements about them. The game takes those only at the main menu, so these scenarios leave the colony (the
runner loads the launch's save after them). Each item gets a new id, its files live in the run home, and it is
forgotten after the scenario (`OniTests.Acceptance.Workshop` in C#). A game started with `--real-steam` has no test
Workshop: the steps fail then.

| Step | What |
|---|---|
| `Given the player is subscribed to the Workshop mod "<title>"` | Steam lists the item, installed, and announces it; the game adds it to its mod list (a mod with only `mod.yaml` and `mod_info.yaml`) |
| `Given the Workshop mod "<title>" is still installed though the player is no longer subscribed to it` | An entry in the game's mod list with its files in `mods\Steam\<id>`, which Steam does not list |
| `When the player unsubscribes from the Workshop mod "<title>"` | Steam stops listing it and announces the unsubscribe |
| `When Steam briefly reports the Workshop mod "<title>" as unsubscribed` | The announcement only: Steam still lists it (as when Steam drops an item for a moment) |
| `When Steam reports an update to the Workshop mod "<title>"` | |
| `Then the Mods screen lists "<title>"`, `... does not list "<title>"` | The Mods screen opened as its main menu button does; opening it makes the game drop entries Steam did not announce this session |
| `Then the game no longer has the Workshop mod "<title>" or its files` | Its mod list and `mods\Steam\<id>`, without opening the Mods screen |

## After a game update

1. Refresh the decompiled game (the `oni-modding` skill).
2. `accept` with every feature. A broken feature (a patch target gone) shows in the generic `Mod health` specs'
   `Then no feature is broken`; a feature that loads but no longer does its job fails its own spec.
3. Give the owner the report's list for the original player.

## Not built yet

In order of value (see the research notes):

1. **Patch calls and changed members.** Count calls to each feature's patch targets during its scenarios, and list
   the game members whose body changed between two builds: a feature patching a changed member is at risk even when
   it still loads.
2. **Clicks a player could make.** A UI click step checks that the element is the topmost under the pointer; the probe's
   `ui/click` does not.
3. **A baseline without the mod** for log signatures, so load-time errors count too.
5. **Known issues file:** narrow, reviewed failures that read as `known` instead of `fail`, removed with the fix.
6. **A list of the test saves** with their hash, game build, DLC and the specs that use them.
