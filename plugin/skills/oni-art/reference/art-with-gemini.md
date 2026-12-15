# New art with an image model (Gemini)

How we get new Oxygen Not Included art (sprites, animation parts) from Gemini's image model: what to extract from the
game, the sheet the owner gives Gemini, the prompts, cutting the returned image into game parts, the animated preview
the owner approves, redoing single parts, and getting the parts into a mod. Tools: the `oni-art` command in
`<toolbox>/plugin/skills/oni-art/tool/` (.NET 10, Windows and Linux; SkiaSharp for the images), and
`<toolbox>/plugin/skills/oni-art/scripts/` (`ArtExport.cs`, `preview.html`).

`oni-art <command> [options]` below stands for `dotnet run --project <toolbox>/plugin/skills/oni-art/tool -- <command>
[options]` (the first run builds it). `oni-art --help` and `oni-art <command> --help` list the options. Paths may be
relative to the current folder. On Linux, sheet labels use Arial if installed, else Liberation Sans (same metrics,
package `fonts-liberation`), else DejaVu Sans or another common font; "latest" reads `XDG_DOWNLOAD_DIR` from
`user-dirs.dirs` (default `~/Downloads`); `context` needs Chrome, Chromium or Edge on the PATH.

## Principles

- **Gemini edits, it does not invent.** From nothing it draws generic cartoons; given Klei's own art beside an empty
  slot it matches line, shading and palette well. Every request is an edit of an image that shows the game's parts.
- **New pieces are drawn on the assembled character, in context, never alone.** Hands drawn by themselves in empty boxes
  beside the game's parts came out right one by one, but assembled on the walk they looked "put together, not one
  Duplicant" (owner, 2026-11-29); the concept, where Gemini drew the whole Duplicant at once, looked right. So Gemini
  gets our render of the whole posed character (from the game's own parts, exactly as the preview poses it) and edits
  only the pieces that change; we cut them back out into their symbols (a Duplicant is still assembled from shared
  symbols in game). The empty-box template is only for pieces with no context: icons, stand-alone sprites.
- **Pieces that must be whole behind other parts get no body to avoid.** Hair behind a body, anything an arm uncovers:
  with a body on the sheet, as a solid silhouette or an outline, Gemini always leaves a hole where the body is. Show
  only a thin outline of the part it attaches to (the head) as a size guide; the exact placement is fixed after the
  cut, the size is not.
- **Everything one animation needs, in one generation.** All frames of a hand, all pieces of a fungus, in one sheet,
  so they share style, scale, line weight and lighting. Parts drawn in separate generations do not fit when animated.
- **At most 4 items per sheet** (frames, icons, poses, styles). With 7 detailed frames Gemini fills about 4 and leaves
  the rest empty; "keep frames 1-4, fill only 5-7" in the same chat costs another run. A job with more is several
  sheets of 4, generated in the same chat.
- **Hard edges.** Every prompt asks for crisp, solid, thick black outlines against the background and forbids fading,
  feathering, soft or wispy tips, gradients into the background, glow halos, blur and semi-transparency; lights are
  flat bright colour inside an outline. Wherever Gemini fades art into the background, no cutter can recover a solid
  edge.
- **Hair and headgear on white.** Gemini fades hair into a green background even when the prompt forbids it; on pure
  white it keeps crisp outlines, and a cut that unmixes the edge pixels against the white (alpha from the distance to
  the nearest solid colour) gives clean alpha. The cost: no white, off-white or very pale grey anywhere in the art, not
  even highlights. Cells are white on a mid-grey page, size guides light grey; the cut keeps small enclosed white and
  drops large enclosed white. `oni-duplicants hair-sheet` and `hair-cut` do this (the `oni-duplicants` skill).
- **Shape and colour in words.** A look inspired by a film or game character is described (shape, colours), never
  named, and leaves out props, logos and costume.
- **One drawing scale per sheet.** Each sheet shows the originals at the same pixels-per-anim-unit as its empty slots,
  so Gemini copies the line weight that comes out right after scaling. Parts of very different sizes (hands and a
  fungus crown) go on separate sheets of the same job, generated in the same Gemini chat.
- **The owner decides every generation.** We give the sheet(s), the files to attach and the prompt **pasted in the
  chat** (never in a file). Either the owner runs it in Gemini and saves the result in Downloads, or the owner says yes
  to that exact call and we send it through the API ("Gemini API" below). Everything after that is ours.
- **Concept first, parts second.** If the look is not agreed yet, a concept prompt (assembled keyframes) comes first;
  the parts sheet then shows the approved concept as the target.
- **Nothing moves into a mod before the owner has seen it move** in the animated preview.
- **Game art stays local.** Extracted sprites, sheets and previews live in the mod's git-ignored `_previews/art/<job>/`.
  Edited Klei art (Gemini's output from our sheets) may ship in a mod; the raw extracted sprites never do.

## The pipeline

| Step | Who | Command / file |
|---|---|---|
| 1. Spec: list the parts, export the game's own | us | harness test `ArtExport.cs` (below), `oni-art render` |
| 2. Sheet in context (parts of a character) | us | `job.js` (the pose) + `ctx.job.json` -> `oni-art context` -> `<name>.png`, `<name>.context.json` |
| 2b. Sheet of empty boxes (icons, stand-alone pieces only) | us | `<job>.job.json` -> `oni-art template` -> `<name>.png`, `<name>.layout.json` |
| 3. (Optional) concept prompt | owner in Gemini | the concept prompt below |
| 4. Parts prompt | owner in Gemini, or us by API after the owner's yes | sheet attached, prompt pasted; the result in Downloads (or the job's `gemini/`) |
| 5. Cut | us | `oni-art cut-context --context <name>.context.json` (or `oni-art cut --layout <name>.layout.json`); newest image in Downloads by default -> `parts/` |
| 6. Check, then animated preview | us, then owner | `parts/_check.png`; `job.js` + `oni-art preview` -> `preview.html` |
| 7. Redo failing slots only | owner, us | the redo prompt; `oni-art cut ... --only <ids>` |
| 8. Into the mod | us | "Into the game" below |

### Gemini API (steps 3, 4 and 7 without the Gemini app)

**Approval first, every call.** Show in the chat the prompt, the attached images in order, the model and the size,
then wait for the owner's yes to that call. One yes is one call: a redo, a variation, a retry after an error or a
changed prompt asks again. Never from a script, a loop, a test or a subagent, and never to "check" something. If the
answer is not a clear yes, do not send. After the call, show the image and the token count it printed.

**Key.** The environment variable `GEMINI_API_KEY`, else the `api_key` field of `~/.config/gemini-api.json`. It is
the owner's: never copy it into a repository, a log, a command line or a file of ours. No key: the owner runs Gemini.

**Call.** `oni-duplicants generate --prompt <txt> --image <png> [--image ..] --out <png> [--model ..] [--aspect ..]
[--size ..] --confirmed` (the `oni-duplicants` skill says how to run it; without `--confirmed` it refuses and sends
nothing). It sends the prompt, then the images in the order given, and prints the token usage.

- The approved prompt goes into a scratch text file only to be sent, next to the sheet in the job's git-ignored
  folder; the chat still shows it first.
- Write the answer into the job's `_previews/art/<job>/gemini/`, then cut with `--image <file>` (the cut commands
  otherwise take the newest image in Downloads). The answer is often JPEG; the tools read PNG and JPEG alike.
- Model `gemini-3.1-flash-image` (the default); `gemini-3-pro-image` only when the owner asks for it. `--aspect` the
  same as the sheet's (`1:1`, `4:3`, `16:9`, ...; the default is `3:2`). `--size` `512` for a quick icon try, `1K` for
  most sheets, `2K` (the default) for a sheet with many small slots; a bigger size costs more.
- No image in the answer, or an error: show the owner the answer and ask before trying again.

### 1. Spec from the game

Decide every piece the animation needs from the game data, not from memory: which anim and frames it plays, which
symbols each frame draws, which of those must change, how many frames each new symbol needs, its size and pivot. Export
them with the harness (background instance with a save loaded; `oni-testing` skill):

```
oniprobe test <toolbox>/plugin/skills/oni-art/scripts/ArtExport.cs OniTests.ArtExport.Run "out=<mod>/_previews/art/<job>/game;dupe=0;accessories;anim=anim_loco_new_kanim/floor_floor_1_0_pre/floor_floor_1_0_loop/floor_floor_1_0_pst;part=hand_paint/0-47;face=Neutral,Tired,Sick,Zombie" -Background -Instance a
```

(the method name is required before the argument). Steps: `out`, `dupe`, `accessories` (which build each part comes
from), `anims=<kanim>`, `symbols=<kanim>[/<prefix>]`, `anim=<kanim>/<anim>/...` (frames + every sprite they use),
`part=<symbol>/<frames>` (the Duplicant's resolved sprite, outfit overrides included), `build=<kanim>/<symbol>/<frames>`,
`face=<face ids>`. It writes `<symbol>_<frame>.png` and `data.json`/`data.js`: anims as element lists
`[symbol, frame, m00, m01, m02, m10, m11, m12, alpha]` (front to back; x right, y down, anim units) and sprites as
`[x0, y0, x1, y1, flipped, w, h]` (box in anim units around the symbol's pivot). The exported textures are the game's
half-resolution atlases (0.5 px per anim unit).

`oni-art render --data <export> --anim <anim> --frames 0,4,8 --scale 1 --out x.png` draws exported frames (to look at an anim
without the game, or as the "whole character" picture on a sheet).

### How a Duplicant's look is assembled (decides how new parts are drawn)

Verified in U60 (`Database/AccessorySlots.cs`, `MinionStartingStats.CreateBodyData`, `Accessorizer.ApplyBodyData`,
`WearableAccessorizer`, `FaceGraph`) and in game (Kai, Higby, Nails; 2026-11-29):

- **No tinting.** Every look is a symbol swap: `SymbolOverrideController` maps a target symbol the anims use
  (`hand_paint`, `snapto_eyes`, ...) to a source symbol of a swap build. Colours are baked into each source symbol.
- **Skin tone** is the personality's head shape number N: `headshape_N` (head_swap) and, with the same N,
  `arm_lower_N`, `arm_upper_N`, `leg_skin_N` (body_swap). Nine tones (001-007, 009, 010; 006 is the Remote Worker's
  robot head). A new part showing skin must be drawn once per tone, or avoid skin. Hair and headgear carry none:
  Gemini sometimes paints the face or a bald scalp into them; remove it, the game draws the head in each
  character's own tone.
- **Bionic hair is headgear.** The bionic Duplicants' styles (hair_swap `hair_043`-`hair_050`, `hair_052`) are hair
  plus cyber hardware that wraps onto the face: cheek and jaw plates, ear discs, an eye lens. A new bionic style makes
  the hardware the main part, not a hat on ordinary hair, and still leaves the mouth and eyes visible.
- **Hands are gloves**, not skin: `hand_paint` (48 frames; one default glove for everyone) from body_comp_default,
  replaced as a whole by an outfit's gloves (`PermitCategory.DupeGloves`, a symbol override from the clothing build;
  Kai's outfit gives `hand_paint_<outfit hash>`). A new hand frame exists only in the build it is drawn for: draw it in
  the default glove and accept that glove facades show the default glove in that animation, or tint it in game with
  `KBatchedAnimController.SetSymbolTint` from a neutral drawing.
- **Sleeves, torso, legs, shoes** are outfit symbols (dozens of facades): never redraw them, only move them.
- **Faces carry no skin colour.** `eyes_N` (14 styles, 44-46 frames) and `mouth_N` (9 styles, 55 frames) are line art in
  black, white, greys and pink, drawn over the head. `FaceGraph.ApplyShape` picks the frame per expression from
  `head_master_swap_kanim` (anim named after the `Face` id; first frame's `snapto_eyes`/`snapto_mouth` element frame;
  frames from 29 are the side-view variants). Organic mouths 001-005, 008, 009 look alike; eyes differ by personality
  (brows, lashes). A new expression is either one generic eyes + one mouth for everyone, or one eyes drawing per style.
  Existing frames worth knowing: Tired = eyes 4 / mouth 5, Sick = eyes 19 / mouth 23, Spores and Zombie = eyes 17 /
  mouth 23 (wide eyes, gaping mouth).
- **Snap points** (`snapto_hat`, `snapto_hair`, `snapto_chest`, ...) are symbols whose transform effects can follow
  (`KBatchedAnimTracker`); `snapto_hat` and `snapto_hair` share one pivot.

### 2. Context sheet (anything that belongs to a character)

The character is posed by the job's `job.js` (the animated preview, step 6), so write that first, with the game's own
parts as placeholders where new art will go (`e.key`: the sprite drawn while the part does not exist, for example a
glove frame hanging down). `oni-art context --job ctx.job.json` opens the preview in a headless Edge, Chrome or Chromium
(`preview.html#pose&panel=<n>&frames=<f>&newart=0`: the transformed element lists as JSON), renders each pose itself
from the export at an integer scale on flat #00FF00, beside the target pictures, and writes `<name>.png` (padded to a
ratio Gemini keeps) and `<name>.context.json` (each panel's place, its elements, the cuts).

```json
{
  "name": "zombie-ctx", "data": "game", "scale": 2, "density": 1, "maxWidth": 1600,
  "pad": [14, 14, 36, 18],                           // anim units of green around the poses: left, top, right, bottom
  "title": "Oxygen Not Included - zombie Duplicant. Edit only the hands and the face of A and B.",
  "poses": [ { "label": "A - edit this Duplicant", "panel": 1, "frame": 0 },        // preview panel, loop frame
             { "label": "B - edit this Duplicant", "panel": 1, "frame": 8, "params": { "look": "tint" } } ],
  "context": [ { "image": "concept_2x2.jpg", "label": "Target look (reference only)", "background": "#E4E4E0", "height": 0.62 } ],
  "cuts": [
    { "id": "hand_a", "pose": 0, "anchor": { "s": "hand_paint", "n": 0 }, "keep": [-30, -20, 50, 80], "seed": [4, 12, 4] },
    { "pose": 0, "within": "snapto_headshape", "remove": ["snapto_eyes", "snapto_mouth"],
      "outputs": [ { "id": "eyes", "anchor": { "s": "snapto_eyes" } }, { "id": "mouth", "anchor": { "s": "snapto_mouth" } } ] } ]
}
```

- Two or three poses of the same animation (they come back as variants to choose from); `params` sets the preview's
  controls. A target picture with a `background` has its green keyed out, so it is not taken for background; `height`
  shrinks it (fraction of a panel).
- Keep the sheet at about 1500 px on its long side (Gemini returns roughly a megapixel at the same ratio, so 2 px per
  anim unit on the sheet still gives the game's 1 px per unit after the cut). Look at it before handing it over.
- A **cut** names the pose it takes the drawing from and the element whose space the part goes into (`anchor`: symbol
  `s` and its occurrence `n` in the frame, front to back, so `n: 0` is the front hand). The part comes out in that
  element's own space, pivot included: the transform `job.js` already gives that element places it.
  - **region** (`keep`: a box in the anchor's space): every non-green pixel in it, except unchanged pixels of symbols
    in front of the anchor. With `seed` (`[x, y, r]` in the anchor's space, a point inside the new piece): only what is
    enclosed by the piece's own outline around that point, plus the outline. That separates a hand from the other
    hand behind it in the same colours. Without `seed`, unchanged pixels of symbols behind the anchor (a cuff) are
    left out too.
  - **diff** (`within`: a symbol, `remove`: the symbols the new drawing replaces): the pixels inside `within` (eroded
    `erode` px, 3; minus whatever is in front of it, such as hair) that differ from our render without the removed
    symbols, after correcting the returned image's overall colour drift. Alpha grows with the difference
    (`diffLow`/`diffHigh`, 22/70) and the colour is unmixed from the skin underneath, so line art drawn on one skin
    tone works on all of them. Each blob goes to the output whose anchor is nearest; with two
    outputs (eyes, mouth) the blobs are split at the empty gap across the line between the two anchors, so an eye far
    to the side or drawn low stays with the eyes.
  - `part` (on a cut or an output): the `job.js` part name it stands for in the check (default: its id).

### 2b. Empty-box template (stand-alone pieces only)

For pieces with nothing to attach to (icons, a stand-alone sprite). A job file describes one sheet. Slots are drawn as groups: the game's references (grey boxes) then the empty green box.
Everything is placed in the **slot's own space**: anim units around the new part's pivot, so the cut part comes back
with its pivot known.

```json
{
  "name": "zombie-body",            "data": "game",          // export folder for "sprite" parts
  "scale": 2.0,                     "density": 1.0,          // sheet px per anim unit; cut texture px per anim unit
  "maxWidth": 1500,                 "contextWidth": 260,     // left column for context pictures (0 = none)
  "guideColor": "#00B400",                                   // guide silhouettes: a darker green, keyed out too
  "title": "Oxygen Not Included - ... Draw each NEW part on its green box.",
  "context": [ { "image": "concept_b.png", "label": "Target look" } ],
  "sections": [ { "title": "Hands (dark green = the forearm and cuff)", "slots": [
    { "id": "hand_a", "label": "1 NEW: limp hand", "canvas": [-90, -40, 90, 100],
      "guides": [ { "sprite": "arm_lower_0", "m": [1, 0, -20, 0, 1, 0], "z": 0 } ],
      "refs":   [ { "label": "1 game: open hand", "parts": [ { "sprite": "hand_paint_3", "m": [...], "z": 1 } ] } ] } ] } ]
}
```

- `canvas` `[x0, y0, x1, y1]`: the slot's area in anim units around the pivot (leave room for the new shape).
- A part is `{ "sprite": key, "data": dir }` (an exported sprite) or `{ "png": file, "box": [x0, y0, x1, y1] }`, with `m`
  (anim matrix into slot space, default identity) and `z` (draw order).
- `guides`: neighbouring game parts. In the grey boxes they are drawn in colour; in the green box as a flat darker
  green silhouette, so Gemini sees where the new part attaches (the cuff a hand hangs from, the head a fungus grows on)
  and the cutter keys them out with the background. Not for a piece that must be whole behind the guide (hair behind
  the head and body): Gemini leaves a hole where the guide is; give it only a thin outline of the head instead.
- `refs`: grey boxes before the green one ("these are the originals"); a slot may have none (the first slot of a group
  of frames carries the reference).
- `partScale` (optional, default 1): the cut shrinks (or grows) the drawing about the pivot by this factor. Gemini tends
  to draw new parts bigger than the references (it may redraw the grey reference bigger too): compare the cut part with
  the game's (opaque area against the game frames, for example) and set it on the slots, then re-cut.

`oni-art template --job <file>` writes `<name>.png` (padded to a ratio Gemini keeps: 1:1, 4:3, 3:4, 3:2, 16:9, 5:4 ...)
and `<name>.layout.json` (each green box's rectangle and canvas). Look at the sheet before handing it over: at most
about 1500 px wide, every label readable, references at the same scale as the green boxes. Compute slot-space matrices
from exported frames with a small job-specific script kept next to the job (for example "the forearm along +x with
the wrist at the origin": the inverse of the forearm's matrix, then a rotation).

### 3. Concept prompt (when the look is not agreed yet)

Attach a picture of the character from the game (an `oni-art render` frame, or the export's parts), then:

> Draw a 2x2 grid of four keyframes of this Oxygen Not Included Duplicant <doing X> (<contact pose, passing pose, ...>),
> facing right, full body, on a flat pure green (#00FF00) background. Keep the game's exact art style: thick dark
> ink outlines, flat colours with one darker shade, the same proportions (big square head, short limbs), the same
> outfit, hair and skin colour as the attached picture. <What changes: pose, face, effects.> Crisp, solid, thick black
> outlines against the green everywhere: no fading, feathering, soft or wispy tips, gradients into the background,
> glow halos, blur or semi-transparency; lights are flat bright colour inside an outline. No text, no ground, no
> shadow, nothing green in the character.

`oni-art key --image <file> --out <png> --background white` takes the green out of a concept for use as a sheet's target.

### 4. Parts prompt

**Context sheet.** Attach the sheet first, the target picture second (full size: the copy on the sheet is small).

> Edit the first image. It shows a Duplicant from the game Oxygen Not Included <twice, A and B, two frames of a walk>.
> The second image is the target look, for reference only. Change only <the pieces>, the same way in A and B:
> <1. what each new piece looks like and where it may go; 2. ...>. Keep everything else exactly as it is: the same
> <head shape, hair, skin colour, clothes, arms, legs>, the same pose, size and position in the image. Keep the game's
> art style: thick dark ink outlines as thick as the existing ones, flat colours with one darker shade, no gradients,
> no glow. Every new piece has a crisp, solid black outline against the green: no fading, feathering, soft or wispy
> tips, glow halos, blur or semi-transparency. The background around A and B stays flat pure green (#00FF00) with
> nothing in it: no shadow, no ground, no text. Use no green in the character. Keep the image itself unchanged: same
> size, same layout, same labels.

Say for every piece where it must stay (a hand below its own wrist, with its own complete outline; a face inside the
visible face area, below the hair), and for faces: line art only, black, white, grey and pink, no new skin colour.

**Empty-box template.** Attach the sheet (and, if needed, one style or colour reference, said to be a reference). The prompt has a fixed part
and a per-slot part; write it to be pasted as is:

> Edit this image. It is a work sheet for new parts of Oxygen Not Included game art. The grey boxes show the game's own
> parts: keep them exactly as they are. Draw each new part inside its bright green box, one part per box, as the box's
> label says. Match the game parts in the grey boxes exactly: the same art style (thick dark ink outlines with the same
> line thickness, flat colours with one darker shade, slightly rough hand-inked edges, no gradients, no glow), with a
> crisp, solid black outline around every part against the green (no fading, feathering, soft or wispy tips, glow
> halos, blur or semi-transparency; lights are flat bright colour inside an outline), the same colours and the same
> size, so that a new part could replace the game part beside it. The darker green shapes inside the green boxes are
> existing game parts shown as guides: do not draw over them or colour them, and attach the new part to them the way
> the grey example is attached. Keep each green box's background flat pure green with nothing else in it: no shadow,
> no ground, no text, no frame. Use no green at all in the new parts, not even tinted glass or a glow. Keep the sheet
> itself unchanged: same size, same layout, same text, boxes in the same places.
> <Per slot: "1 - ...", "2 - ..." with the shape, angle and expression wanted.>

### 5. Cut

**Context sheet.** `oni-art cut-context --context <name>.context.json [--image <file>] [--out <dir>] [--only <ids>]` scales
the image to the sheet's size, finds each pose's green panel, then registers the returned character to our render:
it searches scale (+-5 %) and shift (+-12 px) for the best agreement of the two silhouettes (character against green),
leaving out the areas the cuts take new art from. The log gives each pose's scale, shift and agreement (99 % or more
is a good fit; under 97 % it warns: Gemini moved or redrew the character, and the cut parts will not sit right). Then
each cut is resampled into its anchor's space at `density` (3x3 supersampling) into `<id>.png` and `parts.json` /
`parts.js` (merged, the format of `oni-art cut`). `_check.png` shows per pose what came back (registered), our render,
and the pose re-assembled from the cut parts on the game's own parts: the third must look like the first. Under it,
each part at 2x on dark and light ground with its pivot. Tested on a fake result (both hands and a face repainted, the
content scaled 1.03 and shifted 2 %, colours nudged, resized to 1344x756, saved as JPEG): fit 99.8 %, parts within one
anim unit of where they were painted.

**Empty-box template.** `oni-art cut --layout <name>.layout.json [--image <file>] [--out <dir>]` (default image: the newest in Downloads, default
out: `parts/` next to the layout). It scales the image to the template's size (warns if the aspect changed), finds each
green box near its expected place by its bright-green area (so a sheet shifted or slightly rescaled by Gemini still cuts
right), keys the green and the guides out with despill (`--key-low`/`--key-high`, green dominance 25/100), scales the box
to the canvas at `density`, crops to the drawing and writes `<id>.png`, `parts.json`/`parts.js` (boxes in anim units
around the pivot, the export's sprite format) and `_check.png` (each returned box, then the part at 2x on dark and light
ground with its pivot as a red cross). The log flags empty boxes, parts touching the box edge (cut off) and boxes not
found.

### 6. Animated preview

A job's preview is `job.js` (`window.ART_JOB`) next to the export and `parts/`; `oni-art preview --dir <job folder>`
copies the generic `preview.html` there. `job.js` declares panels (anim pre/loop/pst, `loops` (6), `hold` (15 frames
on the last pst frame), play rate, ground speed, `blendIn`/`blendOut` (the pose weight `ctx.w` rises over the first
`blendIn` frames from the start of pre, by default the pre anim, and falls over `blendOut` frames from the start of
pst, by default the pst anim, counted on into the hold), a `transform(elements, ctx)` that may move elements, set `e.part` (a cut part), `e.key` (another exported sprite) or
`e.hide`, `e.tint` (`[r, g, b]` multiplied into the colour, like `KBatchedAnimController.SetSymbolTint`), and return
overlays `{symbol, part, layer: "back"|"front"}` that follow a snap point), controls (sliders or choices, also settable
in the address: `preview.html#sheet&face=tired`; `facing=-1` faces left), `bar` (the built-in controls to show:
`play`, `step`, `speed`, `face`, `zoom`, `newart`) and `extra` (`{height, draw(api)}`, a still strip under the panels,
for example one part on every skin tone). A missing part falls back to the game sprite,
so the preview works before the art exists; "New art" off shows the fallback. `#sheet` draws every loop frame of every
panel for a quick look; `#sheet&seq=in` / `&seq=out` draws each panel's start (until the weight is full, plus 4) or
stop (from the end of the loop to the end of the hold) instead, to check a transition frame by frame (also from a
headless browser: `msedge --headless=new --screenshot=<png> --window-size=2000,800 --virtual-time-budget=4000
--user-data-dir=<scratch> "file:///.../preview.html#sheet"`). The owner reviews the playing page; give him the path.

Before showing it, zoom into every Duplicant's hands and face on every start and stop frame (`seq=in`, `seq=out`), not
only full rows: full-row screenshots hide a glove off its cuff or a lost mustache.

**Posing on the game's anim** (learned on the zombie walk):

- **Prefer the game's own pieces** when the pose allows it; draw new art only where the game has nothing. A drawn limp
  hand never joined a straight forearm cleanly (the bent wrist rose above the arm line; trimming left black marks).
  The game's own glove frame, carried along the forearm, attaches as in vanilla and keeps every outfit, suit and
  bionic glove.
- **Blend a posed limb into the game's anim as a chain.** Blend the upper arm alone; blend each child relative to its
  parent (`inv(parent) * child`, in the game frame and in the target) and compose it with the blended parent. Blending
  each part's matrix on its own moves pivots in straight lines while the arm turns, so gloves float off the cuff (most
  visibly with suits). Mirror a part the game draws mirrored (determinant < 0) through the blend, or it squashes. No
  crossfades: they read as an afterimage.
- **Faces.** Some mouth sets carry facial hair painted into every frame (Higby's mustache, `mouth_008`), and the bionic
  screen mouth is `mouth_006`. Replacing the mouth symbol erases them: keep those sets' own expression frame.
- **Tints.** Stage tints go on the skin symbols with `SetSymbolTint` (`e.tint` in the preview). A game effect drawn
  over the face (the Zombie Spores head mask) needs its own tint to match the preview.

### 7. Redo failing slots

Paste in the same Gemini chat, with the last good sheet (Gemini's own output) attached:

> Keep everything in this image exactly as it is, except the green box <N> ("<label>"). Redraw only that part: <what
> was wrong and what is wanted>. Same style, size and colours as the other parts; the box background stays pure green.

Then `oni-art cut --layout ... --image <new> --only <id>[,<id>]`: only those slots are re-cut, the others stay in `parts/`.

## Into the game

- **Mod kanim files** (what the game supports for mods): `anim/<group>/<name>/<name>_0.png`, `<name>_build.bytes`,
  `<name>_anim.bytes` in the mod folder, loaded as `<name>_kanim` (mod-loading-and-packaging.md). Formats ("BILD",
  "ANIM"): kanim-data-and-loading-screen.md. Ways to make them: the community tool kanimal-SE (Spriter `.scml` + PNGs to
  kanim; not checked here), or a small writer from `parts.json` (pivots and boxes are already there; an `oni-art kanim`
  command is the natural next tool). Keep all new parts of a job in one kanim with one texture
  (`SymbolOverrideController` keeps a capped atlas list per controller).
- **Anims built at load**: an anim that only re-uses existing symbols with new transforms (the zombie walk) needs no
  files: build `KAnim.Anim` frames in memory in a postfix on `KAnimGroupFile.LoadAll` (Gravitas Toolkit
  `_previews/germs/zombie-walk.md`).
- **New parts on a Duplicant**: a symbol override from the mod kanim's symbol (`SymbolOverrideController.AddSymbolOverride`)
  while the effect lasts, removed after. Whether a mod kanim needs batch-group setup to serve as an override source is
  not verified yet: check it in game before relying on it.
- **New face**: a postfix on `FaceGraph.ApplyShape` that, while the effect lasts, sets the `snapto_eyes`/`snapto_mouth`
  override from the new symbols (the same `SetSymbolOverride` call it makes), or from other frames of the personality's
  own `eyes_N`/`mouth_N` (no new art, personality kept).
- **Things on the head**: an effect kanim made with `FXHelpers.CreateEffect` plus a `KBatchedAnimTracker` on
  `snapTo_hat` (how carried items follow `snapTo_chest`); author it at final size with the pivot at the snap point; two
  effects (one behind the Duplicant, one in front) for pieces that pass behind and in front of the hair.

## Building skins and artworks

Learned on a mod's holiday skins (a Comfy Bed, a Ceiling Light, two ice sculptures).

- **One prompt per job.** Put everything a job needs on one sheet: four variants (2x2), every state side by side in
  each cell (a lamp lit and unlit), every animation frame. A bed drawn with a sleeping Duplicant in it needed a second
  prompt ("the same beds, empty") for the part hidden behind the sleeper; next time show the sleeper as a thin
  darker-green outline guide, keyed out with the background, and ask Gemini to draw the bed through it, then fill the
  thin keyed gaps (not yet tried).
- **Skins change the shape.** A recoloured vanilla shape (new quilt and holly on the glass pod bed) was rejected:
  Klei's own skins reshape the whole building (Comfy Bed: boat, race car, rocket, giant hand). Put Klei's skins of the
  same building on the sheet as references (apply them in game with `BuildingFacade.ApplyBuildingFacade` and
  screenshot), and ask for a different object of about the same size. Keep only what gameplay uses: the floor line,
  ports, where a Duplicant lies, sits or works.
- **Gemini does not keep new pieces inside an outline**, whatever the prompt says. Do not rely on the vanilla kanim's
  piece sizes: write the skin's own kanim, whose symbols may be larger.
- **The owner chooses in an in-game mock-up**, never from the raw sheet: an HTML page over a real screenshot of a room
  with the vanilla buildings, a Duplicant for scale, each variant at game scale, a switch per building and per state.
  How: screenshot the room twice, with the buildings and with them hidden (`KBatchedAnimController.SetVisiblity(false)`;
  a `TintColour` with alpha 0 still draws them, white); a building's anim origin on screen is
  `Camera.main.WorldToScreenPoint(transform.position + kbac.Offset)` (y from the top: `Screen.height - y`); one anim
  unit is `0.005 * Screen.height / (2 * orthographicSize)` screen px. Render the vanilla building from the export at
  that scale over the screenshot to check the placement (it should match exactly), fit each variant to the vanilla
  render by mask agreement, and multiply by the game's brightness on the vanilla building (median luminance ratio).
- **Guides in a mock** (footprint ticks, origin marks) are named in the page's note; otherwise the owner asks whether
  they are part of the art.

### New decor buildings

Learned on a holiday tree (a lit 2x3 gathering point, a plant in a pot, twinkling bulbs).

- **Reuse the game's own objects inside new art.** A plant in a pot stands in the game's Flower Pot, at the Flower
  Pot's own size; the owner rejected every pot Gemini drew (rounded bottoms that look like they would tip over), a pot
  squared off in code and a Gemini redraw from the game pot. What worked: a paste-up (the approved tree cut at its
  trunk, the game's pot pieces from `build=` placed at their in-game size, the trunk going into the soil) that the
  owner touched up by hand. Do that first, before spending generations.
- **Anything standing on the floor gets a flat base in the first prompt** ("its bottom edge is one straight horizontal
  line, square corners"), and the sheet's panels must not crop it.
- **Size is judged against the game, in the mock.** Put the game's own object of the same family beside the new art
  (a toggle) as well as Duplicants. A tree 4.6 tiles tall in a pot 1.5 times the Flower Pot was "gigantic"; resizing
  the tree and its pot separately fixed it.
- **Measure the game object in an in-game screenshot**, not from the export's sprite boxes: place and size the pieces
  so they match the screenshot (rim width, rim and soil height above the floor). The bottom of a floor building often
  goes into the floor tile, which the game draws in front.
- **Light comes from the game.** A light source's rays in normal view and its Light overlay are drawn by the game's
  light, not by the building's art: screenshot a lit Floor Lamp with its art hidden and draw the new art over that.
- **Twinkling lights**: a dim base (the lit drawing with the bulbs darkened) plus a few bulb layers faded on separate
  rhythms; unpowered shows the dim base. Find bulbs by local contrast (luminance minus a median filter), saturation and
  size. The finder also takes baubles and paint marks: label every spot it found with its coordinates on the check
  image, and skip the wrong ones by position, kept with the cut command so a re-cut does not bring them back.
- **Resizing parts of a cut separately**: size the canvas from the art's real left and right extents (the art is
  rarely centred on its base; a centred canvas cut the tree's left side), and never fill or extend geometry in layers
  drawn on top (a bulb row carried down with the trunk became a streak over the pot).

### Game facts met on the way

- An unassigned bed is drawn at half brightness (`Ownable` sets `unownedTint`, RGB 128); show beds owned in a mock-up.
- A sleeping Duplicant is drawn in front of the bed, on the `Move` layer at the bed's origin, by `anim_sleep_bed_kanim`
  (`working_loop`). A Duplicant moved while the game is paused is not redrawn, so draw the sleeper from the export
  (`dupe=0;accessories;anim=anim_sleep_bed_kanim/working_loop`) instead of a screenshot.
- Ice sculptures have two qualities only: `IceSculpture_Bad` (`icesculpture_crap_kanim`) and `IceSculpture_Average`
  (`icesculpture_idle_kanim`). Built by a test at 20 °C they melt as soon as the game runs: unpause before building
  them, or build them cold.
- `ArtExport.cs` `anim=` writes building sprites only for symbols it can resolve through a Duplicant, and their boxes
  can be wrong (half size for the Flower Pot): export a building's pieces with `build=<kanim>/<symbol>/<frames>`
  (`symbols=<kanim>` lists them).

## Pitfalls

- Parts drawn alone in empty boxes do not look like one character once assembled: draw them in context (step 2).
- A context cut takes whatever Gemini changed inside its area, wanted or not (a redrawn cheek, a smudge): look at
  `_check.png` and ask for a redo when the face picked up more than the face.
- A `seed` must fall inside the new piece (the log says so when it falls on background: usually Gemini moved the
  piece, for example redrew the arm shorter; take the variant from the other pose); a piece drawn without a closed
  outline leaks into its neighbour (the check shows it). Hair in front of the face hides the part of the face drawn
  under it, as in game.
- Green in the art is keyed out, tinted glass and glows included: forbid green in the prompt; use another key colour
  only by changing the tools (or white, for hair and headgear: Principles).
- Soft edges (a wispy hair tip, a glow fading into the green) come back half keyed, with no solid edge to cut: ask
  for a redo with a solid outline there rather than fixing it in the cut.
- See-through materials (glass, visors, force fields) and shaggy fur or wisps cannot be cut from green: the green
  shows through and the strands lose their colour. Ask for opaque materials (glass as a solid tinted pane with a
  highlight) and hair as solid locks.
- Gemini may redraw the grey references or the labels: harmless (only green boxes are cut), but it may also move boxes;
  the cutter tolerates shifts up to a quarter of a box and falls back to the expected place (logged).
- A part touching its box edge was probably cut off by the box: make the canvas bigger and redo that slot.
- Gemini's line weight follows what it sees: references at another scale than the green box give wrong lines.
- Half-resolution exports look soft when blown up on a sheet; that is expected. Cut at `density` 1 (the game's full
  resolution) unless the part must match a half-resolution neighbour pixel for pixel.
- The exported sprites and every sheet contain game art: `_previews` only, never committed, never published.
