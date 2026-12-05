# The player's actions

Read this when: you pilot the game through the harness; you design a control, a hotkey or a controller scheme; you
write a test that should do what players do. Default key bindings were read in the decompiled game
(`Global.GenerateDefaultBindings`, `OverlayMenu`, U60-763796). The Deck column is the game's default Steam Deck layout
as Steam caches it ([controller-ui.md](controller-ui.md#the-games-steam-deck-layout-today)). Frequencies are **[est]**.

## Summary

- **Drag-placing lines dominates the work**: tiles, ladders, drywall, pipes, wires, rails are 80-90 % of all buildings
  in advanced colonies ([players.md](players.md)). Then camera, pause and speed, overlays, selecting things.
- **Copying is central**: Copy Building (B) and Copy Settings carry the repeated designs. Search in the build menu
  replaces remembering categories.
- **Management screens are set once**: priorities, schedules, consumables, skills, research are rare after setup.
- **On the Deck today**, only clicks, Dig, Cancel, Copy Building, Rotate, zoom, pause, speed, four management screens
  and two panels have buttons; everything else is a cursor trip to an on-screen button with a stick or trackpad.
- **In the harness**, world actions go through `click`, `input` and `key`; interface buttons through `ui_click`;
  reading through `screenshot`, `hover`, `status`, `inspect`.

## How often (advanced player, mid and late game) [est]

| Action | Per hour | Basis |
|---|---|---|
| Camera pan and zoom | 200-400 | constant; a zoom-out mod is the most subscribed mod |
| Select a building or Duplicant, read the panel | 60-150 | info-card mods are popular |
| Overlay switch | 40-100 | every pipe or wire job needs its overlay |
| Pause / unpause, speed change | 30-80 | plan while paused, run at speed 2-3 |
| Drag-build a line (tile, ladder, wire, pipe, rail) | 30-50 | 25,000+ line cells in each big colony |
| Dig drag | 15-40 early, 5-15 late | |
| Deconstruct or cancel drag | 10-25 | rebuild-heavy play |
| Single building placement, with rotate | 10-20 | ~5,000 non-line buildings in YT21 |
| Copy Building | 5-15, more for the second player ("extremely used") | interview |
| Material choice while placing | 5-15 | insulation, steel, plastic choices in the colonies |
| Building settings (filters, sliders, sensor thresholds) | 5-15 | narrow filters on most bins in both colonies |
| Copy Settings | 3-10 | interview; identical filters across many bins |
| Build menu search | 5-15 for players who search | interview |
| Asteroid or bookmark jump | 5-20 | Spaced Out clusters |
| Priority tool on errands | 2-10 | building priorities 96-99 % at 5 |
| Sweep, mop | 2-8 | |
| Starmap and rocket screens | 2-10 in rocket phases | |
| Priority matrix, skills, research, schedule, consumables, doors | 0-3, bursts at setup | set once |

## The actions

Each entry: what the player wants; mouse and keyboard; the Deck's default layout; the harness; what goes wrong.

### Camera: pan, zoom, jump

- **Wants**: see the place to work, then the whole system around it; jump between bases and asteroids.
- **Mouse and keyboard**: W A S D or screen edge to pan, wheel to zoom, H for the Printing Pod, Ctrl+1..0 sets a
  bookmark and Shift+1..0 jumps to it, Backtick+1..0 switches asteroid (Spaced Out), clicking an asteroid in the
  top-left list.
- **Deck**: right stick pans, LB zooms out, RB zooms in; no bookmark and no asteroid buttons (cursor to the asteroid
  list).
- **Harness**: `camera` with `cell` or `x`/`y`, `zoom` (8 close, 20 normal, 75+ far), `world` to switch asteroid; no
  argument lists the worlds. There is no simulated wheel or drag pan.
- **Goes wrong**: the camera moves between reading a screen point and clicking it; re-centre right before a click.

### Pause and speed

- **Wants**: stop time to plan a project, then run at speed 2-3 while it is built. The second player pauses for long
  stretches to plan big projects.
- **Mouse and keyboard**: Space pauses; Tab cycles speed; keypad + and - change speed; the speed buttons at the bottom
  right.
- **Deck**: View button or left stick click pauses; right stick click cycles speed.
- **Harness**: `control` with `action: pause` / `unpause`, `speed: 1..3`; `status` reports paused, speed and cycle.
- **Goes wrong**: loading or quitting while unpaused can stall the game (see [piloting.md](piloting.md)).

### Overlays

- **Wants**: see one network at a time (power, liquid, gas, automation, conveyor), the air, the heat, the rooms.
- **Mouse and keyboard**: F1 Oxygen, F2 Power, F3 Temperature, F4 Materials, F5 Light, F6 Plumbing (liquid), F7
  Ventilation (gas), F8 Decor, F9 Germ, F10 Farming, F11 Room, Shift+F1 Exosuit, Shift+F2 Automation, Shift+F3
  Conveyor, Shift+F4 Radiation (Spaced Out). Placing a pipe, wire or rail switches to its overlay by
  itself. Right click or Escape leaves the overlay.
- **Deck**: no overlay button; cursor to the overlay bar at the top right.
- **Harness**: `control` with `overlay`: `Oxygen`, `Power`, `Temperature`, `TileMode`, `Light`, `LiquidConduit`,
  `GasConduit`, `Decor`, `Disease`, `Crop`, `Rooms`, `Suit`, `Logic`, `SolidConveyor`, `Radiation`, `None`. Or `key F2`.
- **Goes wrong**: the second player forgets the F-keys and clicks the bar; an overlay left on hides what the next
  screenshot should show.

### Select and read

- **Wants**: what is this, why is it not working, what does it hold, who is doing what.
- **Mouse and keyboard**: left click selects and opens the details panel and side screens; hovering shows the hover
  card; right click or Escape deselects.
- **Deck**: A or right trigger clicks where the cursor is; the cursor is moved by the left stick or a trackpad; B or
  left trigger is a right click.
- **Harness**: `select` (prefab with `index`, or `cell`, `none` to deselect), `click` on a cell, `hover` for the card
  text, `find` to locate objects, `screenshot` with `crop` on the details panel, `inspect` for any value.
- **Goes wrong**: a click on a crowded cell picks the first object in the game's click order (`select` takes `layer`).

### Drag-build a line (tile, ladder, drywall, pipe, wire, rail)

- **Wants**: a long straight run, in the right material, joined to what is there.
- **Mouse and keyboard**: open the build menu (category buttons or keys 1-0, -, =), or type in the build menu's search
  box; pick the building; pick the material in the panel beside it; press, drag, release. Holding Shift keeps the drag
  straight. Pipes and wires follow the drag path and join their neighbours.
- **Deck**: cursor to the build menu and the building (no build button); A held while moving the cursor drags;
  straight drag has no button (Shift is a keyboard key; mapping it in Steam Input makes the cursor jump, players report).
- **Harness**: `ui_find` / `ui_click` the category, the building and the material by their text; then `input` with a
  drag: `cell:A;down:Mouse0;wait:3;cell:B;wait:3;up:Mouse0` (add `down:LeftShift` before and `up:LeftShift` after for a
  straight line). Cells must be on screen: `camera` first. Right click (`click` with `button: right`) drops the tool.
- **Goes wrong**: the drag leaves the screen; the wrong material is still selected from last time; pipes cross an
  existing network and join it.

### Place one building, rotate, choose the material

- **Wants**: the right building, facing the right way, in the right material (insulating, conductive, heat-resistant).
- **Mouse and keyboard**: as above, one click to place; O rotates while placing; the material list beside the build
  menu.
- **Deck**: R4 rotates (upper right back button; see the layout note in [controller-ui.md](controller-ui.md)); material
  by cursor; A places.
- **Harness**: `ui_click` the building and the material; `key O` to rotate; `click` the cell; `screenshot` to check the
  ghost's direction before placing.
- **Goes wrong**: an invalid cell (the ghost turns red; hover says why); materials not yet discovered do not show.

### Search the build menu

- **Wants**: find a building by name without remembering its category. The second player uses it a lot.
- **Mouse and keyboard**: click the search box at the top of the build menu and type.
- **Deck**: on a Deck the box opens Steam's on-screen keyboard (`KInputTextField` calls `SteamGamepadTextInput`), then
  typing on it.
- **Harness**: text entry is not simulated; set the field's text with `inspect` (`set`) on the build menu's search
  field (find its object with `ui_find` by name), or write a small test that sets it. **[unverified path]**
- **Goes wrong**: the on-screen keyboard costs many presses for a long name; a short prefix is enough.

### Copy Building

- **Wants**: another one of that exact building: same type, material, skin and rotation. The second player's most
  praised action; big repeated designs are built this way.
- **Mouse and keyboard**: select a building, press B (or the copy button of the build menu); the build tool opens with
  everything copied from the last selected building (`PlanScreen.CopyBuildingOrder`).
- **Deck**: a back button: L4 (upper left) in the layout file as Steam names its buttons; the second player calls it
  L5. See the layout note in [controller-ui.md](controller-ui.md).
- **Harness**: `select` the source, `key B`, then `click` or `input` drag to place; check with a `screenshot`. If `key B`
  does not open the tool, use `ui_find` for the copy button.
- **Goes wrong**: the last selected building is not the one meant (selection moved); the copied material has run out.

### Copy Settings

- **Wants**: the same filter, threshold or priority on many buildings of one type.
- **Mouse and keyboard**: select the source, click "Copy Settings" in its button row (or press `\`), then click or drag
  over the targets of the same type.
- **Deck**: no button; cursor to "Copy Settings", then A on each target.
- **Harness**: `select` the source, `ui_click` with text `Copy Settings`, then `click` or `input` drag over the targets.
- **Goes wrong**: targets of another type are ignored silently.

### Dig, cancel, deconstruct, sweep, mop, priority (area tools)

- **Wants**: mark an area for work, or take marks and buildings away.
- **Mouse and keyboard**: G Dig, C Cancel, X Deconstruct, K Sweep, M Mop, I Disinfect, Y Harvest, T Attack, N
  Wrangle (capture), P Priority, Insert Empty Pipe, Shift+D Disconnect, Q Relocate; then drag a box. The tool's
  parameter menu filters what it affects (for example pipes only); the priority tool sets 1-9 or Top Priority.
- **Deck**: X Dig, Y Cancel; every other tool by cursor to the tool bar at the bottom; hold A while moving to draw the
  box. Disconnect has no controller path players could find.
- **Harness**: `ui_click` the tool button (or `key G`: the harness notes that a hotkey did not always select a tool in
  background mode, so check with a `screenshot`), then the box with `input`:
  `cell:A;down:Mouse0;wait:3;cell:B;wait:3;up:Mouse0`.
- **Goes wrong**: the box catches pipes or wires the player wanted to keep (use the filter); dig orders far from
  ladders are never reached.

### Building settings and side screens

- **Wants**: storage filters, capacity sliders, sensor thresholds, door access, recipe queues, a Duplicant's
  assignment.
- **Mouse and keyboard**: select, then the side screen beside the details panel: checkboxes, sliders, number fields.
- **Deck**: cursor onto each control; sliders and number fields are fiddly with a stick.
- **Harness**: `select`, then `ui_find` / `ui_click` the entries; sliders and number fields are easier to set with
  `inspect` or a test.
- **Goes wrong**: clearing a bin's filter drops its contents (harness traps); a filter set on an element not yet
  discovered is lost.

### Management screens (set once)

- **Wants**: who does what (priorities), when (schedule), what they eat (consumables), what they learn (skills), what
  is researched.
- **Mouse and keyboard**: L Priorities, . Schedule, F Consumables, J Skills, R Research, V Vitals, E Reports, U
  Database, Z Starmap; or the top bar buttons.
- **Deck**: D-pad up Skills, down Starmap, right Research, left Priorities; the rest by cursor to the top bar.
- **Harness**: `key L` (and so on) or `ui_click` on the top bar; inside, `ui_click` cells and buttons; the priority
  grid is many small targets, so read it with `inspect` or a test.
- **Goes wrong**: a screen left open eats the next clicks; `control` with `action: close_dialogs` or Escape closes it.

### Notifications

- **Wants**: see what went wrong and go there.
- **Mouse and keyboard**: the messages at the left of the screen; a click jumps to the cause.
- **Deck**: cursor to the message, A.
- **Harness**: `screenshot`; `ui_find` the notification's text and `ui_click` it; `status` for dialogs.
- **Goes wrong**: advanced players leave old warnings standing; do not treat every red message as an emergency.

## Sources

- Decompiled game U60-763796: `Global.GenerateDefaultBindings` (keys), `OverlayMenu` (overlay order and keys),
  `OverlayModes` (overlay ids), `PlanScreen.OnClickCopyBuilding` / `CopyBuildingOrder`, `CopyBuildingSettings`
  (Copy Settings, Action.BuildingUtility1), `BuildingGroupScreen` and `KInputTextField` (search box, Steam keyboard),
  `STRINGS.UI.USERMENUACTIONS.COPY_BUILDING_SETTINGS`
- The game's Steam Deck layout as cached by Steam ([controller-ui.md](controller-ui.md))
- The toolbox's `harness/README.md` (commands, input simulation, known traps) and the `oni-testing` skill
- https://oxygennotincluded.wiki.gg/wiki/Controls
- https://steamcommunity.com/app/457140/discussions/2/3811785394879851339 (Deck: Shift and Disconnect)
- https://steamspy.com/app/457140 and the Workshop ranking in [players.md](players.md)
