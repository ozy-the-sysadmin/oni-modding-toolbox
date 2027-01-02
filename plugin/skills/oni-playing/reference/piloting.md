# Piloting the game like a player

Read this when: you play a colony through the harness to try a feature, to judge it as a player would, or to audit a
UI. The tools are the `oniprobe` MCP tools of the `oni-testing` skill; read that skill's rules first. Facts about
the harness come from the toolbox's `harness/README.md`.

## Summary

- One instance, in the background, on a test save. Never the player's own game, profile or saves.
- Loop: **observe** (status, screenshot, overlays, hover, inspect), **decide** (the most urgent problem, else the next
  goal of the colony's phase), **act** while paused (tool calls as a player would click), **run** at speed 2-3,
  **verify** (screenshot, status, log). Repeat.
- Act like the persona: plan while paused, drag long lines, copy what works, set management once, tolerate mess.
- Count what you do (presses, clicks, tool calls, real time) when the goal is to judge a UI.

## Safety rules (from oni-testing)

- Use the MCP tools (always background mode). Check `instances` first; name your instance; `stop` what you start.
- `start` is refused while the player's own game runs: `allowOthers` only when the player allows it, for this once or
  as a standing permission.
- Saves: load a test save from the mod's test-save folder. Never point the harness at the player's own save files;
  copy a save into the test-save folder only when the player asks for it. The harness turns autosave off and never
  writes the save, so what you do in a session is thrown away.
- Memory: each game takes 7.5-9 GB; the guard refuses a start below 9 GB free plus what running games have still to grow. Finish or stop a game before starting
  another.
- Pause before loading another save or quitting (`control` `action: pause`): loading or quitting while the game runs
  unpaused can stall it in "loading" for good.
- Do not change the player's settings or mods; the run home is the instance's own.
- What the harness cannot judge: real fonts at the player's scale, real mouse and controller feel, touch. List those
  for the player.

## Set up

1. `instances`: what runs, free memory.
2. `start` with `instance`, `save` (a test save of the right phase: early, mid or late colony) and `size` (`1280x800`
   to see what a Steam Deck player sees). Wait for the colony.
3. `status`: cycle, paused, speed, world, dialogs. `control` with `action: close_dialogs` if any is left.
4. `camera` with no argument: the worlds. `screenshot` at a far zoom to see the base.

## Observe

| Question | Tool |
|---|---|
| Time, pause, speed, overlay, selection, open dialogs, new errors | `status` |
| What the screen shows | `screenshot` (`maxWidth` for overview, `crop` for the details panel or a notification) |
| Air, heat, power, pipes, rooms | `control` with `overlay` (Oxygen, Temperature, Power, LiquidConduit, GasConduit, Logic, Rooms...), then `screenshot` |
| What is in a cell (element, mass, temperature, germs, building) | `hover` with `cell` |
| Where the Duplicants and buildings are | `find` with a prefab id (`Minion`, `Electrolyzer`, `SteamTurbine2`...) |
| A building's state and side screens | `select`, then `screenshot` with `crop` on the panel |
| Any value | `inspect` (for example `GameClock.Instance.GetCycle` with `call`) |
| Many numbers at once (air, food, crops, power, reserves, geysers, each Duplicant) | `test` with [../scripts/ColonySurvey.cs](../scripts/ColonySurvey.cs) |
| The ground, gas, temperature, pipes cell by cell | `test` with [../scripts/MapRecord.cs](../scripts/MapRecord.cs) (below) |
| Mod or game errors | `log` |

Look at every screenshot you rely on. A player reads the screen; so do you.

## Playing by text

Five scripts for the harness's `test` (each: the file, method `OniTests.<Name>.Run`, one argument). They give and read what a
player can: nothing is spawned, hidden cells stay `?`.

| Script | Argument | Gives |
|---|---|---|
| [ColonySurvey](../scripts/ColonySurvey.cs) | none | warnings, air and where the gases lie, how long the known food lasts against the time a farm takes, what was eaten, how much of the map is seen, what it showed and the nearest closed caves, rooms one thing short of a better kind, places for a Nature Reserve, crops, power, reserves and which of them runs out, machines a geyser will overheat, rooms and who has their bonus, work; a fix list, worst first (no air where people are, wrong gas before a machine, damage, liquid on floors, piles that give off gas, food going bad, crops that do not grow, empty or buried plots, beds, toilets and tables outside their rooms, generators without a smart battery); what one more Duplicant would lack; orders out of reach; morale and skills |
| [MapRecord](../scripts/MapRecord.cs) | `overview`; `area x,y,w,h [ground temp gas pressure liquid gaspipe wire signal rail]`; `list x,y,w,h`; `def Id ...`; `near Element`; `find text` | the map as rows of characters and what changed since the last look; buildings with their state and ports; what a building needs |
| [ColonyPlan](../scripts/ColonyPlan.cs) | `check <file>`, `do <file>` | a whole plan as normal orders (commands at the top of the script). `check` first: it names missing floors, falling roofs and what they bury, sites in undug ground, water let loose, missing material, ways too low or cut off, opened rooms, rock too hard, circuits too weak, clashing pipe ends, heat sources too hot for the metal, seeds without a planter |
| [ColonyRun](../scripts/ColonyRun.cs) | `seconds [speed]` (10 when left out: the script sets the time scale itself, a cycle takes about a minute) | runs, pauses and reports the whole stretch: a line per Duplicant (what they did, food, stress, what they cannot reach), orders out of reach, buildings that do not work or that nobody can get to any more, crops that stand still, why and since which cycle, where the bad air is met, what stresses each one, ground that fell, where the hours go, what the heads were in, and after 200 s or more the share of time each machine worked. Stops early only for danger, no research, an offer |
| [ColonyOffer](../scripts/ColonyOffer.cs) | none, `take N [anyway]`, `reject` | the Printing Pod; refuses a Duplicant that beds, oxygen or the known food do not cover (run the survey first), unless `anyway` (write down why) |

The rhythm that worked: survey, one plan file, `check`, `do`, a quarter of a cycle (150 game seconds), and act on that
report before anything else: a Duplicant cut off or a buried machine costs more than any new project gives. The full
survey once a cycle, with a screenshot of the whole base: it shows at a glance what nobody thought to ask in numbers.

Speed 10 is the game's own fast test speed; since the game is paused while you think, it only shortens the
waiting. The same colony run for a full cycle at 3 and at 10 ended the same (stocks, hunger, stress, growth); a late base
with 22 Duplicants reached 8 instead of 10.

## Decide

The method is in [deciding.md](deciding.md): survey, rank by slack, compare the answers this map allows, write the choice down.
In short:

1. **Alarms that kill**: suffocation, starvation, scalding or freezing, flooding of living space, a power failure of
   life support. Fix the cause, not the symptom.
2. **Trends**: oxygen falling, food stock falling, heat creeping into farms, stress rising. Start the fix before it is
   an alarm.
3. **The next problem**: what will hurt later and takes long to fix, answered with what this map has; a known build only
   where it fits ([../designs](../designs/README.md)).
4. **Leave alone** what an advanced player leaves alone: old warnings, loose debris, building priorities at 5, the
   priority matrix and schedule once set.

Write the plan down as a short list of placements before acting, as a player does while paused.

## Act

- Pause first (`control` `action: pause`) for any project with more than one placement.
- Move the camera to the work (`camera` `cell`, `zoom` near 15-20) so every target cell is on screen.
- Place like a player: open the building with `ui_click` (category, building, material) or Copy Building
  (`select` a built one, `key B`); drag lines with `input`; rotate with `key O`; drop the tool with a right click.
- Area tools: `ui_click` the tool (or its key), then a drag box with `input`.
- Settings: `select`, `ui_click` in the side screen; Copy Settings to the others.
- Unpause at speed 2 or 3 (`control` `speed: 3`, `action: unpause`).
- Prefer the game's own interface (`ui_click`, `click`, `key`, `input`) over `inspect` set or spawning: those skip
  what the player sees. Use them only to set up a scenario, and say so.

Recipes (cells from `hover` or `find`; `A` and `B` are the drag ends):

| Do | Calls |
|---|---|
| Ladder up a shaft | `ui_click` the base category, `ui_click` "Ladder", `input` `cell:A;down:Mouse0;wait:3;cell:B;wait:3;up:Mouse0`, `click` `button: right` |
| Straight wire | same with `down:LeftShift` first and `up:LeftShift` last |
| Copy a building three times | `select` it, `key B`, `click` on each target cell, `click` `button: right` |
| Dig a box | `ui_click` the Dig tool (or `key G`), `input` box drag, `click` `button: right` |
| Same filter on five bins | `select` the set bin, `ui_click` text `Copy Settings`, `input` drag over the others |
| Look at the power network | `control` `overlay: Power`, `screenshot`, `control` `overlay: None` |

## Run and verify

- Let the game run in measured steps: one cycle is 600 s of game time, about 200 s of real time at speed 3 when the
  game keeps up **[est]**. Check `status` (cycle) rather than assuming.
- After a step: `screenshot` of the work (built? errands waiting? red ghosts?), `hover` on a cell that should have
  changed, `log` for errors, `status` for new dialogs.
- Construction needs materials and reachable cells: unbuilt ghosts after a cycle mean a missing material, no path
  (ladders) or a priority problem.
- Stop when the goal is met or the colony state stops changing; `stop` the instance.

## When judging a UI or a feature

- Use the persona's real tasks ([actions.md](actions.md), [controller-ui.md](controller-ui.md)) on a colony of the
  right phase, not a test lab.
- Record for each task: the presses or clicks a player would make (not your tool calls), the screens visited, the
  time, and every point where a player could go wrong.
- Report what needs the real player: feel, readability on the real screen, controller and touch.

## Sources

- The toolbox's `harness/README.md` (commands, input simulation, timing, known traps) and the `oni-testing` skill
- Decompiled game U60-763796: `DUPLICANTSTATS` (cycle length), `SpeedControlScreen`
