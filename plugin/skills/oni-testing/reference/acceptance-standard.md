# The acceptance standard

How much to specify, how to write it, and how specs share a colony without disturbing each other. For every mod that
uses the harness's acceptance runs (`<toolbox>/harness/ACCEPTANCE.md` is the mechanics: tags, steps, verdicts).

It borrows from:

- **Specification by Example** (Gojko Adzic) and **Example Mapping** (Matt Wynne): a feature is a few rules; each rule
  gets one or two key examples, not every case.
- **Cucumber's BDD practice** ("Writing better Gherkin"): declarative steps in the player's words, one behaviour per
  scenario, short Backgrounds.
- **Risk-based testing** (ISTQB): depth follows what a failure would cost and how likely it is.
- **Test design techniques** (ISTQB): equivalence classes and boundary values for value options, pairs rather than
  every combination of options.
- **The test pyramid** (Martin Fowler): tests that drive the whole game are the costly top; keep them few and broad.
- **xUnit Test Patterns** (Gerard Meszaros): a shared fixture nobody changes, a fresh fixture per test on top of it,
  and teardown that leaves nothing behind.

## How much: tiers

Every option gets a tier in the mod's acceptance plan (below). The tier sets how many scenarios it may have.

| Tier | For | Scenarios |
|---|---|---|
| **Generic** | Every option, with no spec of its own | The toolbox's `ModHealth.feature`, added to every full run: every option on at load, each option turned off and on again in game, a colony saved with every option on loaded with every option off and without the mod |
| **A** | Every option with a visible effect | One key example: the player does the thing, the effect shows; its control run proves the option causes it |
| **B** | Options that add buildings, keep data in the save, or change balance | One scenario per rule, 2 to 5; one of them saves and loads when the feature keeps data |
| **C** | Big systems (several screens, many rules) | A rule map: each rule its scenarios, grouped with `Rule:`; over 5 scenarios only here |

Not specified: what only a person can judge (looks, real mouse and controller feel, touch, fonts at the player's
scale). The plan lists those for the original player instead.

Value options: one scenario at a typical value; the limits only when a limit is itself a rule. Never a sweep.

## How to write a scenario

- **One rule per scenario, one `When`.** Given sets the stage, When is what the player does (or time passing), Then is
  what the player or the game shows. A second `When ... Then` is a second scenario.
- **The player's words.** "Given a charged Neural Vacillator", never component or field names. A step says what, not
  how: after a game update, one step definition changes, not every spec.
- **Reuse before writing.** Read the common steps (`ACCEPTANCE.md`, "Common steps") and the mod's own step files before
  adding one. A new step is a new word in the vocabulary: general (`{building}`, `{item}`, `{int}`), not tied to one
  scenario.
- **Times as limits.** "within 3 minutes", never fixed waits; the limit is generous (twice what it takes).
- **The header comment** says what the feature does and what the game does without it: the control run's story.
- **The title** is the rule, as a sentence: "The Neural Vacillator finishes on its own".
- **Tags:** `@option:<Id>` on the feature; launch tags (`@base-game`, `@save:`, `@without-mod`, `@every-option-on`,
  `@every-option-off`) only when the scenario needs that launch; `@fresh` only when the scenario needs the save
  untouched; `@timeout:` when it runs longer than ten minutes; `@no-control` only for a rule that holds with the option
  off by design ("built ones stay when it is turned off"): its control run could never fail.
- **Every other scenario's control run must fail.** When an option turned off in game only hides something (a build
  menu entry), the scenario goes through what it hides (builds from the menu), so the control run fails.

## Sharing a colony: fixtures and isolation

Scenarios run one after the other in the same game (one launch per base save and launch tags, never one per
scenario), in a random order within a launch (the report gives the seed; `--seed` repeats it). So:

- **The base saves are a shared fixture: nobody changes them.** A mod keeps a few saves, by DLC set (base game; Spaced
  Out; every DLC; a mid-game colony when features need industry), never one per spec, in the repository (the
  `saves` folder of `oniprobe.json`, with `acceptanceSave` naming the one runs load). Each is listed in the plan
  with its game build and what it contains. Nothing pending in them: no research in progress, no construction, dig
  or deliveries queued (the colony's own Duplicants would do it during a scenario, and the run compares the colony
  before and after each one); and the whole map revealed: the game creates a world's ruins, items and critters only
  when their cells are first uncovered (`WorldGenSpawner`), so a lab carved into unexplored rock would make them
  appear mid-run.
- **Each scenario builds what it needs, in its own lab.** `Given a lab` carves a sealed room away from earlier ones;
  buildings, items and Duplicants come from Given steps and go with the scenario (`ScenarioContext.OnCleanup`).
- **New Duplicants, not the colony's.** `Given a Duplicant in the lab` prints a new one (no memories, relationships or
  stress from an earlier scenario) and deletes it after. Borrow one of the colony's (`one of the colony's Duplicants`,
  `LabDupes.Borrow`) only for what needs a Duplicant with a past.
- **Global changes are undone.** A step that changes the colony outside its lab (research, schedules, sandbox,
  options) puts it back in a cleanup. The runner compares that state before and after each scenario (plus what the
  mod's `AcceptanceMod.State()` adds); a difference is reported as "left the colony changed", and the launch's save
  is loaded again (seconds, no restart) before the next scenario. A spec in that list is fixed, not tolerated.
- **Options that need a restart** run in one launch started with every option on, each scenario with the options it
  does not test turned off: one launch for all of them, not one per option.

## The acceptance plan

One file in the mod repository (`documentation/acceptance-plan.md` or beside the specs): the base saves, then one
row per option:

| Option | Tier | Rules | Specs | Status | For the player |
|---|---|---|---|---|---|

Status: `none`, `written`, `passes` (with the game build). A new option gets its row, and its tier's specs, in the
change that adds it. After a game update, a full run (`accept`), then the rows that changed.

## Before calling a spec done

- [ ] It runs: pass, and `control ok` (or `n/a` for an option that cannot be turned off live).
- [ ] Not in the report's "left the colony changed" list.
- [ ] No more scenarios than its tier allows; each a different rule.
- [ ] No new step where a common or existing one says the same.
- [ ] The plan's row updated.
