# Auditing a controller (Steam Deck) UI

Read this when: you design, build or review controller play (a Steam Deck feature, a radial, a hint bar, a cursor
change), or judge whether a UI works on a pad. Principles come from how other colony, city-building and strategy games
moved to controllers (sources at the end); the Deck layout was read from the layout file Steam caches for the game; the
player's view comes from [players.md](players.md) and [actions.md](actions.md).

## Summary

- The advanced player plays on the Deck at the same depth as on the PC and judges a scheme by the frequent actions:
  drag lines, copy building, rotate, material, overlays, pause and speed, cancel and deconstruct, camera and asteroid
  jumps. The second player's verdict on the default layout: "having to use the sticks like a mouse. Not intuitive."
- The game's default Deck layout gives buttons to clicks, Dig, Cancel, Copy Building, Rotate, zoom, pause, speed,
  four management screens and two panels. Everything else, including the whole build menu and every overlay, is a
  cursor trip.
- Audit by playing the persona's tasks, counting presses, cursor trips and time per task, and scoring the checklist
  below. Feel, text size on the real screen and stick or trackpad comfort need the real Deck.

## The game's Steam Deck layout today

Read from the Deck configuration Steam caches for the game (`steamapps/workshop/content/241100/`, the file whose
`controller_type` is `controller_neptune`, action set `MainGameActionSet`, dated January 2022; it carries Steam's
default-save title, and we take it to be the layout the game ships for the Deck). Players may run a community layout or their
own instead; check which one before judging. The file binds Copy Building and Rotate to the upper back buttons
(`button_back_left_upper` / `right_upper`) and the Resources and Diagnostics panels to the lower ones
(`button_back_left` / `right`). A mod reacts to the game's actions, never to a physical button, and Steam reports
which button sends an action (its glyph): texts name the action ("hold Copy Building"), not L4 or L5.

| Input | Action |
|---|---|
| A, right trigger | left click (select, place, confirm; held = drag) |
| B, left trigger | right click (cancel tool, deselect, leave overlay) |
| X | Dig tool |
| Y | Cancel tool |
| Left stick | game cursor; click = pause |
| Right stick | camera pan; click = cycle speed |
| Left and right trackpads | cursor (absolute mouse); click = left click |
| LB / RB | zoom out / zoom in |
| D-pad | up Skills, down Starmap, right Research, left Priorities |
| L4 / R4 (upper back buttons) | Copy Building / Rotate |
| L5 / R5 (lower back buttons) | Resources panel / Diagnostics panel |
| Menu (≡) | pause menu |
| View | pause |

The game's action set also defines the other tools, the 15 overlays, the build menu directions and the other
management screens (`SteamInputInterpreter`), but this layout binds none of them. Copy Settings, Disconnect, camera
bookmarks and asteroid switching are not in the action set at all. A pad without Steam Input gets the game's built-in
pad bindings instead (`Global.GenerateDefaultBindings`: A left click, B right click, RT zoom in, LT zoom out, Back
pause, Start escape). Text fields open Steam's on-screen keyboard on a Deck (`KInputTextField`).

## Principles (condensed)

1. **Split intents across two inputs**: global "build, plan, know" on one, "act on what is under the cursor" on the
   other (Frostpunk's two trigger radials, Age of Empires II's selection radial, RimWorld's context menus).
2. **Three presses at most** from the world view to any tool or screen (RimWorld); one button always backs out, one
   always confirms (Frostpunk).
3. **Pause, or offer to pause, in planning menus**, and keep speed on one easy input (Frostpunk 2, Prison Architect).
4. **Radials: 8 slots or fewer, 2 levels or fewer, fixed positions** (marking-menu research; Halo Wars; complaints
   about Anno's and Tropico's nesting). Grow a second contextual radial rather than overloading one (Frostpunk 2).
5. **Pins and recents**: let the player pin favourites and show recently used items (Factorio, Don't Starve Together
   requests, Baldur's Gate 3 custom radials).
6. **Two cursor modes**: a snapping or magnetic cursor for speed and a free precise pointer one click away (Factorio,
   Baldur's Gate 3, Terraria); accelerate across empty space, slow over targets, keep it big (Stardew Valley, Anno).
7. **Trackpad and gyro are real pointers** beside the stick; no input locks another out (Valve's recommendations; Civ
   VII's pointer mode).
8. **Area tools have a pad grammar**: tap one cell, hold to paint, or two taps for start and end, chosen in options
   (Halo Wars, Anno). **Straight-line mode is native**, not emulated Shift (ONI Deck players' cursor jump).
9. **Copy or template** for repeated layouts so the player rarely redraws (Two Point Hospital).
10. **Dense screens walkable by D-pad focus** with bumper tabs, on the existing UI, focus always visible (Factorio's
    directional focus; Surviving Mars' unclear highlight).
11. **No required holds, chords or drags** without a tap or toggle alternative; remapping on actions (Xbox
    accessibility guideline 107, Game Accessibility Guidelines).
12. **Prompts with the right glyphs**, showing only what is valid now, never flickering between mouse and pad
    (Steam Deck compatibility rules).
13. **Text at least 12 px on the Deck (9 px is the floor)**, with a UI scale option (Valve; Satisfactory held back from
    Verified by text size).
14. **Works out of the box** on a Deck; teaches itself; a controls map reachable from the pause menu (Caves of Qud,
    Anno, Age of Empires tutorials).
15. **Every mouse-only tool has a pad path** (ONI Deck players missing Disconnect and Screenshot mode), and the pad
    path is re-tested whenever the mouse UI changes (Don't Starve Together's crafting regression).

## Checklist

Reach and structure
- [ ] Every tool and screen (including Disconnect, Copy Settings, screenshot mode, the Database) works without mouse,
      keyboard or touch.
- [ ] Any tool or screen opens in 3 presses or fewer from the world view.
- [ ] One button always backs out, one always confirms, everywhere.
- [ ] Global and contextual actions sit on separate, consistent inputs.

Radials and menus
- [ ] 8 items or fewer per ring, 2 levels or fewer, positions never move.
- [ ] The highlighted item shows its name (and cost); the choice survives the stick returning to centre or this is an
      option.
- [ ] A planning menu can pause the game (option).
- [ ] Favourites or pins and a recent-items row exist.

Cursor and selection
- [ ] A snap or magnetic mode and a free pointer one click away.
- [ ] Acceleration across empty space, slowdown over targets, adjustable speed.
- [ ] Trackpads (and gyro) move the same cursor as the stick; nothing locks another input out.
- [ ] Cursor and focus highlight are large and high-contrast at 1280x800.

Area tools and building
- [ ] Dig, build lines, deconstruct, cancel and priority work by hold-to-paint and by two taps.
- [ ] Straight-line mode is a native toggle.
- [ ] The area preview shows its size before confirming; cancelling is one press.
- [ ] Copy Building and Copy Settings have direct inputs; rotate and material choice work while placing.
- [ ] The build menu search can be reached and typed into from the pad.

Dense screens
- [ ] Priorities, storage filters, schedules and research are walkable cell by cell; bumpers change tab or page.
- [ ] Every scroll area scrolls from the pad; headers stay visible in big tables.

Inputs, readability, onboarding
- [ ] No long hold, chord or drag without an alternative; hold or toggle choices; remapping by action.
- [ ] Glyphs match the active device and do not flicker; the prompt bar shows only valid actions.
- [ ] No text below 9 px at 1280x800, body text 12 px or more, a UI scale option; icons readable at 30 cm; colour is
      not the only cue.
- [ ] A controls map from the pause menu; first-use hints; defaults work on a Deck without setup.

## How to audit, area by area

For each area, play its tasks on a mid or late colony at 1280x800, first as the default layout allows, then with the
UI under review. For each task record: **presses** (button presses), **cursor trips** (moving the cursor to a target
with a stick or trackpad), **screens** passed through, **estimated time**, and **failure points** (where the player
could pick the wrong thing or lose the cursor). A cursor trip counts as about 1-2 s on a stick **[est, ours; measure on
a real Deck]**. Compare with the mouse and keyboard count.

| Area | Persona tasks (weight by [actions.md](actions.md) frequency) |
|---|---|
| Build | Drag a 20-cell straight ladder, wire, pipe; place one building in a chosen material, rotated; Copy Building and place three copies; find a building by search and place it |
| Dig and tools | Dig a 10x5 box; cancel part of it; deconstruct a row of pipes only (filter); sweep an area; set priority 9 on one errand; Disconnect a pipe |
| Overlays | Power, then Plumbing, Ventilation, Automation, off; Temperature to find a hot spot |
| Side screens | Set a Storage Bin to one item, then Copy Settings to five bins; set a sensor threshold; restrict a door to one Duplicant |
| Management screens | Disable Cooking for one Duplicant in Priorities; move a Duplicant to another shift; forbid one food in Consumables; queue a research |
| Camera and selection | Jump to another asteroid and back; find a named Duplicant; select a building hidden behind another object |
| Time | Pause, inspect three things, resume at speed 3 |
| Notifications | Open the newest warning and go to its cause |

Scoring:

1. Per task: presses + cursor trips, time, failure points; mouse and keyboard reference beside it.
2. Per area: the checklist items that apply, pass or fail, with the evidence (screenshot, count).
3. Overall: weight each task's cost by its frequency; the frequent actions (lines, copy, overlays, pause, camera)
   decide the verdict. A UI that makes rare screens easy but frequent actions slower fails.
4. List what only the real Deck can confirm: stick and trackpad feel, readability at arm's length, glyphs, touch.

### Simulating a pad in the harness

There is no Steam Input under Moono. A test can stand in for it the way every Steam Input button reaches the game: make
`new KInputController(true)`, give it the game's handler (`Global.GetInputManager().GetDefaultController().inputHandler`),
set `KInputManager.currentControllerIsGamepad = true`, then for each button `QueueControllerEvent(action, down)` and
`Dispatch()`. The background harness disables screen input (`KScreenManager.inputDisabled`); let it through around the
test's own events. The cursor position is the harness's virtual mouse (`input` `move`). This checks logic and screens,
not feel.

## Sources

- The game's default Deck layout (Steam's cached `controller_neptune` configuration for the game); decompiled game
  U60-763796: `SteamInputInterpreter`, `Global.GenerateDefaultBindings`, `KInputController`, `KInputTextField`,
  `SteamGamepadTextInput`
- https://gamedeveloper.com/design/the-simple-most-difficult-challenge-of-bringing-frostpunk-to-consoles
- https://news.xbox.com/en-us/2019/09/20/frostpunk-console-edition-radial-driven-design-of-gameplay-and-controls/
- https://news.xbox.com/en-us/2025/09/18/adapting-frostpunk-2s-depth-to-a-gamepad/
- https://blog.playstation.com/2022/06/29/delivering-a-premium-colony-simulator-with-rimworld-console-edition/
- https://www.dualshockers.com/rimworld-console-edition-review-ps4-xbox-one/
- https://factorio.com/blog/post/fff-368 and https://cf-www.factorio.com/blog/post/fff-370
- https://news.ubisoft.com/en-us/article/6xDLQxuay1FASfTGQyquJl/anno-1800-console-edition-accessibility-spotlight
- https://blog.playstation.com/2023/09/05/how-baldurs-gate-3-adapts-its-expansive-rpg-gameplay-for-your-dualsense-controller/
- https://waytoomany.games/2018/11/26/review-civilization-vi-switch/ and https://pushsquare.com/reviews/ps5/sid-meiers-civilization-vii
- https://waywardstrategy.com/2020/03/23/halo-wars-the-ultimate-design-for-console-rts/ and https://www.halopedia.org/Circle_Menu
- https://ageofempires.com/learn-to-play/controlling-your-empire-gathering-resources-xbox
- https://worthplaying.com/article/2020/3/31/reviews/118773-ps4-review-two-point-hospital/
- https://kotaku.com/1790062740 (Stardew Valley cursor) and https://terraria.wiki.gg/wiki/Cursor_modes
- https://admin-forum.paradoxplaza.com/forum/threads/new-user-xbox-feedback.1179252/post-25474697 (Surviving Mars focus)
- https://forums.kleientertainment.com/forums/topic/142487-tweak-to-the-crafting-menu-when-playing-with-controller/
- https://www.dgp.toronto.edu/~ravin/papers/uist2004_simplemm.pdf and https://billbuxton.com/MMUserLearn.html
- https://partner.steamgames.com/doc/steamdeck/compat and https://partner.steamgames.com/doc/steamhardware/recommendations
- https://partner.steamgames.com/doc/features/steam_controller/concepts
- https://learn.microsoft.com/en-us/gaming/accessibility/xbox-accessibility-guidelines/107 and
  https://devdocs.xbox.com/gaming/accessibility/xbox-accessibility-guidelines/101
- https://gameaccessibilityguidelines.com/avoid-provide-alternatives-to-requiring-buttons-to-be-held-down/
- https://www.pcgamer.com/games/survival-crafting/satisfactorys-biggest-patch-since-launch-makes-it-friendlier-for-steam-deck-players-its-no-exaggeration-to-say-this-update-includes-more-than-a-years-worth-of-work
- https://steamdeckhq.com/news/caves-of-qud-finalizes-steam-deck-support
- https://www.gamingonlinux.com/2022/03/oxygen-not-included-got-a-few-improvements-recently-to-help-steam-deck
- https://steamcommunity.com/app/457140/discussions/2/3811785394879851339 (ONI Deck: Shift, Disconnect, Screenshot mode)
