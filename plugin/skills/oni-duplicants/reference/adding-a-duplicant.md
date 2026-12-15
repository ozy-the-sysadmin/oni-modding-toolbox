# Adding a Duplicant: the full process

One new Duplicant = one personality + one new hairstyle (two hair layers) + one catalog face. Every step below was
worked out on real batches; the traps are the ones that were hit. Commands are `oni-duplicants <command>` (SKILL.md
says how to run it). Art comes from Gemini through the `oni-art` skill's rules: the owner approves every generation.

The runtime side (the loader that registers personalities, hairstyles and faces, the second hair layer, save safety,
the kanim writer) lives in the mod that ships the Duplicants. Gravitas Toolkit's is the reference implementation:
`src/GravitasToolkit/Features/ExtraDuplicants/`, `Features/HairstyleContent/`, `tools/HairKanim/`, documented in its
`documentation/extra-duplicants.md`. A new mod copies the idea, not the files (the licence asks for credit).

## 1. The game facts everything relies on

### How a Duplicant is drawn

- The body build is one kanim; the head is assembled from symbol swaps: `headshape_00N`, `eyes_00N` (expressions are
  frames), `mouth_00N`, `hair_NNN` (the `hair_swap` kanim). A personality picks numbers, the game swaps the symbols.
- **Hair is one symbol**, `snapto_hair`, with frame 0 = front three-quarter, 1 = back, 2 = profile; under a hat the
  game shows `snapto_hat_hair` (hat versions of the same three views) instead. Draw order: body < head < eyes < hair <
  mouth. There is no behind-the-head or behind-the-body hair slot: a long curtain or braid drawn in the hair symbol
  covers the shirt and arms.
- When climbing a ladder the forearm and hand are drawn behind the head, so wide hair hides the hand in the back view.
- Bionic Duplicants share the suit; their face plates, lenses and visors live in the **eyes** symbol (eyes_007-013),
  skull, ear and jaw hardware in the hair (hair_043-050, 052). A new bionic needs a new eye plate and new hair
  hardware; nobody has made one work yet (the hair-only attempts looked "not bionic enough").

### Two hair layers

Long hair therefore needs a second layer the mod draws itself. Split of each new style:

| View (snapto_hair frame) | Game hair layer | Second layer (effect sprite following `snapto_hair`) |
|---|---|---|
| Front (0) | the hair over the head (`_front`) | the rest (`_front_low`), **behind the whole body** |
| Back (1) | empty | the whole hairstyle, **in front of the whole Duplicant** |
| Profile (2) | empty | the whole hairstyle, **in front of the Duplicant** |

"Over the head" is computed, not drawn ("it should be mathematical"): a hair pixel on the head mask dilated by 5
units belongs to the front part (those edge pixels go in both parts, so the head's own contour never shows between
them), except in the middle of the face (head eroded by 12) below the mouth line (y 80 in hair space) when it is not
an unbroken vertical run from the hair at that line: a beard band goes behind, a lock falling over the face stays.
The owner overrides it per style in the PSD (below).

Under a hat the second layer follows `snapto_hat_hair`. A style whose low part would poke out under every hat (a bun
behind the head) is flagged so the kanim writes a blank hat version of the low part (Gravitas: `"hatHidesLow": true`
in `tools/HairKanim/hairstyles.json`).

Limits of the second layer: one depth per layer, so in profile it is in front of the near arm too; UI portraits other
than the Printing Pod and new-colony cards draw only the game layer.

### Personality

A personality (Gravitas: one entry in `duplicants/extra_duplicants.json`, upper-case id as key) has:

| Field | Rule |
|---|---|
| `Name` | Original name, never a film or game character's. The id is the name upper-cased; rename both together while the Duplicants are unreleased (the id is in saves after release). |
| `Gender` | `Male` or `Female` only. **No non-binary Duplicants** (owner's rule). Pronouns in the bio match. |
| `Eyes` | Klei's split: women 2 or 4 (the lashed eyes), men 1, 3, 5 or 6. |
| `HeadShape`, `Mouth` | 1-5; mouth equals head shape, as Klei's do. |
| `Body` | Skin tone 1-5; spread them across the cast. |
| `Hair` | The new style's id. Long hair goes to women (the owner keeps the game's stereotypes). |
| `PersonalityType`, `StressTrait`, `JoyTrait` | Game values; `StickerType` when the joy trait is `StickerBomber`. |
| `Description` | One or two sentences in Klei's voice, `{0}` for the name ("This {0} ..." / "{0}s ..."), a joke about colony life. |

The Bio tab reads `STRINGS.DUPLICANTS.PERSONALITIES.<ID>.DESC` from the string table, so the loader must register name
and bio there. Turning the option off sets `Personality.Disabled` (no longer offered; existing Duplicants keep their
look). The game cannot spawn a Duplicant whose personality or hairstyle it does not know: around every save, the mod
writes each one as a base-game stand-in and keeps the real identity in an optional component (Gravitas:
`ExtraDuplicantSaves`, `ExtraDuplicantIdentity`), so a save loads without the mod.

### Catalog face

The Duplicant catalog, the Skills and Jobs tables and other lists show a small front face:
`Personality.GetMiniIcon()` returns the sprite `dreamIcon_<Name>` (`Assets.GetSprite`, the id with only its first
letter capital, e.g. `dreamIcon_Ingmar`). Without one the game shows the "unknown" icon. Klei's are 128x128 rects at
76.19 px per unit, trimmed content; the head, about 88 px wide, is centred with the chin 13 px above the bottom. Very
simple drawings: front view only, head only, dot eyes and a smile, one or two flat hair colours, thick black outline.

Load the PNG yourself and register it under that name (Gravitas: `dreamicons/dreamicon_<id lower>.png`, loader
`RegisterDreamIcon`). Set `texture.wrapMode = Clamp`: with the default repeat, the bottom row bleeds as a line onto the
top of the icon.

## 2. The hair, from Gemini to arranged parts

Job folder in the mod's git-ignored `_previews/art/`, one folder per round with numbered steps:
`1-to-gemini/`, `raw/`, `cut/`, `2-psd-to-arrange/` (+ `discarded/`), `3-fitted/`. Keep only the sheet being sent in
`1-to-gemini/`: the owner attaches whatever is there.

1. **Sheet.** `oni-duplicants hair-sheet --face --head-only` makes the template: 4 cells (never more: Gemini fills about 4 of 7), each with
   front, back and profile of a head as a thin light-grey outline only (no body or neck: with a body on the sheet
   Gemini always leaves a hole where it is, and the hair behind the body comes back missing), the game's eyes and mouth
   in guide grey on front and profile (without them Gemini draws straight-on symmetric fronts instead of the 3/4
   turn), white cells on a mid-grey page (on green, Gemini fades hair tips into the background). The owner places the
   hair in Photoshop later, so exact placement does not matter; size does.
2. **Prompt** (pasted in the chat, or sent through the API after the owner's yes to that exact call): Oxygen Not
   Included hairstyle triples, one style per cell, front 3/4 / back / profile around the guide head; the style
   described in words (shape, length, colour; a look inspired by a character never names it and has no props); crisp
   solid thick black outlines, no fades, feathering, wispy tips, glows, gradients or transparency; no white, off-white
   or pale grey anywhere in the art; no skin, face, neck or body painted; the mouth and eyes stay visible (no masks,
   plates or locks over the mouth); hair as solid locks, no fur or see-through material; headgear at hair scale on the
   head, never a helmet. If the outlines come back thin and dark gold instead of Klei's thick near-black, ask Gemini,
   as an edit of the returned sheet, to redraw the outlines black and thick: better than any outline filter.
3. **Cut.** `oni-duplicants hair-cut` with the sheet's layout: finds the real cell edges, floods the background from the
   border, unmixes edge alpha against it, drops large enclosed background. Look at `_check.png`. Repairs when needed:
   painted skin (`remove-skin` with the skin colour), green spill on old green sheets (`degreen`), olive edge pixels
   (`fix-fringe`). Green sheets also let long hair run past the cell and paint the chin guide into it: one more reason
   for white. Never ship skin on hair: the head
   shows its own tone.
4. **Choose.** The owner picks from a plain list of every custom hairstyle, shipped and new, one Keep / Discard each
   (no cards, no near-duplicates of shipped ones). Discarded PSDs go to `discarded/`, never deleted.
5. **PSD mannequins.** `oni-duplicants mannequin` makes one layered PSD per kept style: the bald Duplicant in the three
   poses in hair space, the game's own layering on top ("Body over hair", "In front of all hair"), a red guide of the
   climbing hands, and the hair layers the owner moves and scales: front split into "Hair front (over body)" and
   "(behind body)", back, profile. A `.fit.json` beside each PSD records the geometry; keep it with the PSD.
6. **The owner arranges** the PSDs in Photoshop and saves them.
7. **Read back.** `oni-duplicants read-psd` turns each arranged PSD into fitted parts (`<style>_front`,
   `_front_low`, `_back`, `_profile`) with the computed front split. It reports hidden layers: the owner hiding "Body
   over hair" means that style's front hair must go over the body and arms, so move the low-front pixels the owner
   wants in front onto `_front` (keep a bun that hats should hide on the low part). Look at every style's three views
   assembled before going on.

## 3. The catalog face

1. Render each new Duplicant's head in game (front, same framing for all: a harness test that applies the
   personality to a Duplicant and screenshots it).
2. `oni-duplicants face-sheet`: a blank front-facing catalog head beside each render, filled with the skin colour
   sampled from that render (not Klei's head palette: it does not match), dot eyes and smile. Sheet of render → arrow
   → blank head, 4 per sheet.
3. Gemini adds the hair to the blank heads. Attach a sheet of Klei's own catalog faces as a **style-only** reference
   ("do not copy any of these faces or hairstyles"). Do not attach render-to-face example pairs (Gemini then copies
   Klei's Duplicants into the cells) and do not ask it to simplify the render itself (faces come back 3/4 and too
   detailed). Prompt: add the hairstyle seen straight from the front, symmetrical where the style allows, keep its
   colour and what makes it recognisable (buns, spikes, fringe, shaved side, clips), simplified as much as the
   reference: one or two flat colours, three or four strand lines at most, very thick black outline, no ears, no
   texture; do not change the blank heads; plain white background, no text. Hard styles need a numbered written
   note per face ("ONE big puff, not two buns"); redo only the faces that failed.
4. `oni-duplicants icons` on the returned sheet (`cut-faces` for loose cuts to look at): each 128x128 icon placed like Klei's (88 px
   wide head, centred, chin at y 115, shrunk to fit if the hair would leave the canvas, specks removed; an open bottom
   closed with a black band).
5. Check them in the game's catalog beside Klei's (size, placement, no edge line, the name clear of the chin) before
   showing the owner.

## 4. Into the mod (Gravitas)

1. Fitted parts into the hair job's layered folder and their entries into its `parts.json`; the style into
   `tools/HairKanim/hairstyles.json` (`hatHidesLow` where a low part would show under hats); run the kanim writer.
2. The personality entry; the face PNG into `dreamicons/` (the csproj copies the folder).
3. Counts that name the number of Duplicants: option text, the `.pot` template, `features.md`, the design file, the
   Workshop description.
4. A change note in `changes/` naming the new Duplicants.
5. In game (background harness, isolated run home): all personalities and hairstyles load with no error; each new
   Duplicant printed and seen in front, back and profile, walking and climbing, with and without a hat; its catalog
   face; a save made with them reloads with the mod and loads without it.
