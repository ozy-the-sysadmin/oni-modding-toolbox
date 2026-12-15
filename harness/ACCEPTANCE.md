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
oniprobe accept tools/acceptance/AutoEject.feature -i a
oniprobe accept --option AutoEject --option UnburyItems -i a  # the specs tagged @option:AutoEject or @option:UnburyItems
```

Or the MCP tool `accept` (`features`, `options`, `instance`), which returns the report. `--option` picks the scenarios
tagged with one of those options (on the scenario or its feature), before any launch; it names the options no spec
covers, and stops when none has one.

- Starts the instance when it is not running (and stops it at the end), or uses the running one as the default
  launch.
- Compiles the runner (`harness\acceptance\`), the mod's step files and the test kit into one assembly, asks the game
  for the scenarios, then runs them one per call, grouped by launch: the default save first, then each other launch
  (`@base-game`, `@save:<file>`, `@without-mod`), stopping and starting the instance between them.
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
  `@save:<file>`, `@without-mod`, `@timeout:<seconds>` (default 600), `@original-player`, `@skip`,
  `@allow-log-errors`.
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
- `ScenarioContext` holds what steps share: named objects (`Objects["the Duplicant"]`), values, `OnCleanup(...)`
  (runs after the scenario, pass or fail), `Note(...)` (a line in the output).
- The mod's hooks: one class deriving from `AcceptanceMod`, used by `@option:` tags and by `Given every option is on`:
  `OptionIds`, `GetOption`, `SetOption` (at run time), and for options that need a restart:
  - `NeedsRestartToTurnOn` with `SetOptionsAtLoad` (write the options to the mod's settings for the next start): a
    scenario tagged with such an option runs in a launch started with it on (the run turns it on at the main menu,
    restarts, and puts the settings back after);
  - `NeedsRestart`: turning it off needs a restart too, so a control run cannot test it and reports `n/a`.
- Failure messages say what is wrong, with what was seen ("the Refrigerator does not accept Meal Lice; it accepts
  Pikeapple (HardSkinBerry)"), never the expectation again.
- `{item}` and `{element}` take the name the game shows or the id; a name several items share (every food has a
  compost copy of the same name, which is skipped) fails and asks for the id.

### Common steps

| Step | What |
|---|---|
| `Given a lab`, `Given a lab of <w> by <h> cells` | The scenario's own sealed room (16 by 7 by default) |
| `Given a finished <building> in the lab` | Placed on the lab's floor, named "the <building>"; removed after |
| `Given a Duplicant in the lab` | The nearest Duplicant, fed and rested, moved in; named "the Duplicant"; moved back after |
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
| `When the colony is saved and loaded again` | Waits for the save and its preview to be written, loads, closes the load's dialogs |
| `Then no feature is broken` | From the mod's feature registry |
| `Then every Duplicant is alive` | |
| `Then the log has no errors` | No error signature since the game started |

## After a game update

1. Refresh the decompiled game (the `oni-modding` skill).
2. `accept` with every feature. A broken feature (a patch target gone) shows in `Health.feature`'s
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
