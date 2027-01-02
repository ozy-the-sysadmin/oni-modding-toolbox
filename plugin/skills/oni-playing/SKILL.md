---
name: oni-playing
description: How an advanced Oxygen Not Included player actually plays - who plays and how far they get, how a colony is run phase by phase, how to choose the next project on any map from what it offers, known builds to refit, the actions a player repeats and how often (mouse and keyboard, the game's Steam Deck layout, the oniprobe harness), a loop for an agent to pilot the game like such a player, and a checklist for auditing controller (Steam Deck) UI. Use when piloting the game through the harness like a player, judging a feature, a UI or its balance from a player's point of view, designing controls (Deck, controller, hotkeys), or writing realistic in-game tests and scenarios.
---

# Playing like an advanced player

Our mods are judged by players who have hundreds or thousands of hours in the game. This skill says who they are, what
they do in a colony and how often, so that an agent can play like them through the test harness and judge a feature or
a controller UI the way they would.

## First, every time

- **Play only through the harness, in the background.** Start, drive and stop the game with the `oniprobe` MCP tools
  of the `oni-testing` skill: never the player's own game, profile or saves. Rules: [reference/piloting.md](reference/piloting.md).
- **Facts from the game, numbers marked.** Building names, rates and keys in these files were read in the decompiled
  game (U60-763796) or in the game's Steam Deck layout. Figures marked **[est]** are estimates; cycle ranges are
  anecdotes from players, not rules.
- **Play the persona, not the optimum.** The advanced player pauses to plan, drags long lines, copies what already
  works, sets the priority matrix and shifts once and rarely touches them again. A test or an audit that does what
  no player does proves little.

## Index

| File | What |
|---|---|
| [reference/players.md](reference/players.md) | Who plays: audience, playtime, the progress funnel, the typical and the advanced player, two advanced colonies compared |
| [reference/progression.md](reference/progression.md) | How an advanced player runs a colony from the first cycle to the late game, the standard designs, the failures they guard against |
| [reference/deciding.md](reference/deciding.md) | What to do next on any map: rank needs by the time left, live off the map and explore early, when a farm is due, compare the answers this map allows, the colony log |
| [reference/building-well.md](reference/building-well.md) | Rooms, storeys, reserves, floors, gas layers and the pit, food stores, farms, generators: what makes a site finished, with the numbers |
| [reference/designing.md](reference/designing.md) | Inventing a build for this map from the game's rules: read, calculate, try in a lab, then build |
| [designs/](designs/README.md) | Worked examples: known builds described by what each part does, with what may change, and how to refit one |
| [scripts/](scripts) | To play by text: the colony in numbers, the map as text, a whole plan as orders, running until something happens, the Printing Pod. How: [reference/piloting.md](reference/piloting.md), "Playing by text" |
| [reference/actions.md](reference/actions.md) | The actions and how often they happen; for each: what the player wants, mouse and keyboard, the Deck layout today, the harness, what goes wrong |
| [reference/piloting.md](reference/piloting.md) | The loop for an agent to play: observe, decide, act, verify; safety rules |
| [reference/controller-ui.md](reference/controller-ui.md) | Principles and checklist for a controller UI, the game's Deck layout, how to audit a Deck UI task by task |

## Quick paths

| Need | Do |
|---|---|
| Play a colony for a while like a player | [piloting.md](reference/piloting.md): the loop; [deciding.md](reference/deciding.md) for what to do next. [progression.md](reference/progression.md) shows what colonies usually look like later, not what this map wants |
| Judge a feature or its balance as a player would | Find the phase it belongs to in [progression.md](reference/progression.md) and the actions it changes in [actions.md](reference/actions.md); ask what the advanced player would stop doing or start doing |
| Audit a Steam Deck or controller UI | [controller-ui.md](reference/controller-ui.md): play the task list, count presses and time, score the checklist |
| Design a control or a hotkey | The frequency table in [actions.md](reference/actions.md): the most frequent actions get the fewest presses |
| Write a realistic test scenario | Use the persona's real tasks ([actions.md](reference/actions.md)) on a colony of the right phase |
