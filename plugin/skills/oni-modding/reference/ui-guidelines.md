# UI guidelines

Rules for any window, panel or control the mod adds. They come from the owner's reviews of the New colony and
Duplicant customiser windows (2026-11-21 to 11-23).

## The shared kit

Windows drawn in code use one kit, `the kit's `OniKit/Ui/``; a window's own files keep only what it alone draws
(its palette entries, glyphs and art lookups, its layout).

| Need | Kit |
|---|---|
| Colours | `UiPalette`: the game's values where it has them (PLib's `PUITuning.Colors`, the modal veil, trait colours), the rest named once |
| Text | `UiText` (the game's heading and body fonts, measuring, first sentence, plain text), `UiKit.Text` (labels centred on the line box), `UiKit.Tip` (the game's tooltip; empty text clears it) |
| Buttons | `UiButton` (`Blue`, `Pink`, `Red`, `Flat`, `Dashed`; heading font, icon and label centred; `inText` for a value or link in body text), `UiSwitch`, `UiInline` (bare inline icons, `UiInline.Help` for the "?"), `UiSegments`, `UiSlider`, `UiStepper` |
| Fields | `UiField.Plain` (one-line field), `UiField.Create` (edited in place: Enter or click away keeps, Esc reverts) |
| Containers | `UiStage` (reference stage), `UiSheet` (modal sheet), `UiMenu`, `UiPopover` with `UiHoverGrace`, `UiScroll` |
| Art | `UiArt.Named` (the game's sprites with fallbacks, misses reported once), `UiGlyphs` (the game's close, check, question mark and padlock; drawn shapes for the rest) |
| Behaviour | `UiPointer`, `UiRepeat`, `UiResize`, `UiFlash`, `UiPool`, `UiIcon` |

The kit's controls are drawn in code rather than cloned from the game's prefabs (`KButton`, `KToggle`, `KScrollRect`):
the windows were built against approved mock-ups and scale through their stage; colours, fonts and sprites stay the
game's.

## Process

1. **Mock-up first.** Build an HTML mock-up under `_previews/<feature>/` (local only, git-ignored: it may hold art
   extracted from the game, which must not be redistributed). The owner criticises and approves it before any game code.
2. **Review it yourself first**, as a new player and as a veteran. Fix what you find; do not hand over a list of doubts.
3. **Build against the approved mock-up.** Note every difference and why.
4. **Check in game** at UI scale 100 % and 135 % and at 1280x800; layout assertions in a test (see `DupeLayoutTest.cs`).
   Look, tooltips and real mouse on the original player.

## Rules

- **Minimal on open.** Values first; choosers open on click. Very little text, no helper sentences.
- **Tooltips**: one short line. Icon-only controls get a 1-3 word action ("Reroll asteroid", "Remove"). No tooltip that
  only repeats its control's label.
- **"?"** shows its content on hover (the exact effect, e.g. of each setting level); it stays while the pointer is over
  the "?" or its popover, closes ~150 ms after leaving both; a click pins it. No tooltip naming the button.
- **Colour**: no colour coding beyond the game's own. Pink = the single primary button of a view, blue-grey = neutral,
  red only for reset or destructive actions. A toggle that is on takes the muted selection colour, never pink. A
  disabled button recedes (dark box, faded label): it never draws the eye more than an enabled one.
- **No redundant markers.** No grey qualifier after a value that is simply the default ("asteroid's own", "chosen");
  keep a qualifier only when it says something the player cannot see otherwise ("instead of X", "n %").
- **One family of controls.** One slider design that really drags; one inline-icon style; buttons of one family
  ("+ Add" and "Add random" look alike).
- **Inline icons** (reroll, remove) show on hover only.
- **Stable sizes.** Nothing jumps when content changes; windows keep their size.
- **Menus at the cursor**; context menus also below their button.
- **No floating toasts or pop-up notices.** Routine results show in place; Undo is the way back. A message the player
  did not ask for goes in reserved space inside the panel (a one-line band, or the footer of a sheet), newest replaces
  previous, until the next action.
  owner: "I don't like having windows appear on top of my UI. It should be better integrated, and showing only when necessary."
- **No ✕** on a window or sheet that has Cancel or Back (Esc still works). Popovers without Cancel keep their ✕.
  owner: "when you have a cancel button you can safely remove the quit/cross button top right"
- **Nothing truncated with "…".** Long text tightens (smaller size, then two lines) or puts the rest in the hover.
  Size buttons to their values.
- **Nothing hidden without a visible scrollbar.** A list that overflows shows its bar.
- **Baselines from layout.** Labels of one row share one baseline, measured from the font's line metrics, never by
  centring glyphs (glyph centring put "Story traits" higher than "Points of interest").

## Fonts

| Role | Font |
|---|---|
| Window, section and popover titles, group labels, buttons, the card's name bar | The game's heading font |
| A button that reads as part of the text around it (a value to pick, a link) | The game's body font |
| Everything else: toolbar labels, footer, values, read-outs, section captions in the New colony window | The game's body font |
| Numbers in a read-out ("0 of 3 points left") | Body font, numbers bold |
| Section counts ("2/8") | Heading font, beside their heading |

The heading font is for real headings only. Glyphs from a fallback font ("−", "›", "·") must still sit on the line's
baseline (`DupeUi` places text by measured baseline).

## Concrete patterns from the two big windows

- **Editable text is underlined**: a dotted hairline exactly as wide as the letters, one canvas unit thick (1 px at
  100 % on 1080p, scales with UI scale), 2-on/2-off, alpha .45 (.85 on hover), placed on TMP's drawn baseline. Used for
  click-to-rename names and the points total. Click to edit in place: Enter or click away commits, Esc reverts.
- **Pills** (point costs) sit top right of a tile or row, aligned per column (same x and top offset); a pill keeps full
  opacity in a dimmed row.
- **Choosers** (traits, interests, asteroids, geysers): open in place of the content, with Back and OK scoped to the
  chooser (Back restores, OK keeps), not the window's Cancel/OK. The filter box is always visible and focused, searches
  names and effects across tabs; tabs show counts while filtering.
- **Tiles**: one line when every tile of the view fits (13 px, else 12 px), otherwise all two lines; never mixed. Tiles of
  a row share its height.
- **Esc order**: popover -> in-place edit -> stepper -> chooser filter -> chooser Back -> Cancel.
- **Steppers** (`UiStepper`): − / + with hold-to-repeat (0.38 s, then 0.07 s); a click on the value types it (a second
  click where the first one opens the stepper, as the points total).
- **Undo/redo** with step names in the tooltip; one drag = one undo step.
- **Window size** from a reference stage (`UiStage`: 1260x700, 1120x700 below 1.7:1) scaled to the screen; short layout
  under 600 units of height.
- **Starmap**: pointer cursor on anything clickable (including empty hexes, which get a hover outline), grabbing cursor
  for the whole drag; a refused drop shows its reason at the cursor.
- **Performance**: pool rows and tiles, redraw on change only, no per-frame allocation; `Update` returns at once unless a
  key or button went down.
