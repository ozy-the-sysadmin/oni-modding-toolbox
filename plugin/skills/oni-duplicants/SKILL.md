---
name: oni-duplicants
description: Adding new Duplicants to an Oxygen Not Included mod - the personality (name, gender, eyes, traits, bio), a new hairstyle drawn with Gemini and split into the game's hair layer plus a second layer for long hair, the PSD mannequins the owner arranges, the catalog face (dreamIcon), and putting it all into the mod. Use when the owner wants a new Duplicant, a new hairstyle or a Duplicant's catalog face, or mentions hair sheets, PSD mannequins or personalities.
---

# Adding a Duplicant

A new Duplicant is three things: a **personality**, a **new hairstyle** in two layers, and a **catalog face**. The
art follows the `oni-art` skill's rules (Gemini edits our sheets, the owner approves each generation, we look at every
image before showing it); this skill adds what is particular to Duplicants. Full process, game facts and prompts:
[reference/adding-a-duplicant.md](reference/adding-a-duplicant.md).

Tools: the `oni-duplicants` command (.NET 10, Windows and Linux), run from source as
`dotnet run --project <toolbox>/plugin/skills/oni-duplicants/tool -- <command> [options]` (`oni-duplicants <command>`
below; `--help` on any command). It shares source files with `oni-art`, so both skill folders must be present.
`<toolbox>` is defined in the `oni-modding` skill. `--data` is an `oni-art` export folder of the Duplicant animations
(`ArtExport.cs`: `idle_default`, `ladder_ladder_0_1_loop`, `ladder_dig_loop`).

## Rules, every time

- **Male or female**, never non-binary; eyes match (women 2 or 4, men 1, 3, 5 or 6), mouth = head shape, pronouns in
  the bio match. Long hair goes to women.
- **Original names and looks**: a style inspired by a character is described by shape and colour, never named; no
  props.
- **4 styles per sheet**, head outline only (no body or neck), face guides on, white cells; prompts demand crisp thick
  black outlines and forbid fades, white, skin and anything over the mouth or eyes.
- **Hair is split by rule, not by hand**: front over the head on the game layer, the rest behind the body, back and
  profile whole in front. The owner overrides in the PSD; a hidden "Body over hair" layer means that style's front
  goes over the body.
- **The owner arranges every style in its PSD** before it goes in; never ship an unarranged cut.
- **Every Duplicant has a catalog face**, or the game shows the "unknown" icon.
- **Gemini through the API** (`generate`) only after the owner's yes to that exact call: prompt, images, model, size.
  One yes per call.
- **Discard, never delete**: rejected styles move to `discarded/`.

## Commands

| Step | Command |
|---|---|
| Hair template sheet (+ `.layout.json`) | `hair-sheet --data <export> --out <dir> [--count 4] [--face] [--head-only] [--ref <parts>,<style>[,label]] [--title ..] [--subtitle ..]` (white by default, `--green` for the old kind) |
| Cut the returned sheet | `hair-cut --layout <layout.json> --image <returned> --out <dir> --prefix <p> [--enclosed-area 1000]` (writes `parts.json`, `_check.png`) |
| Repairs | `remove-skin [--skin #hex] <png...>`, `degreen <png...>` (old green sheets), `fix-fringe <png...>`, `outline [--width 2.5] <png...>` |
| PSD mannequins | `mannequin --data <export> --parts <dir> --out <dir> [--style s=label ...]` (`<style>.psd`, `.fit.json`, `previews/`) |
| Read the arranged PSDs | `read-psd --psd <file or folder> --out <parts dir>` (reports hidden layers) |
| Front split, padding | `head-split --data <export> --parts <dir> --out <dir>`, `pad-fronts --data <export> --parts <dir>` (refuses to pad twice) |
| Fill, colours | `back-fill --parts <dir>`, `recolor --parts <dir> --styles a,b --out <dir> [--palette file.json]` |
| Face sheet (render → blank head) | `face-sheet --renders <dir of ID.png> --ids A,B,C --out <sheet.png> [--pairs 3] [--skin-at 300,560]` |
| Cut faces, make icons | `cut-faces --sheet <returned> --ids .. --out <dir>`, `icons --sheet <returned> --ids .. --out <dir> [--close A,B]` (`dreamicon_<id>.png`) |
| One Gemini call | `generate --prompt <txt> --image <png> [--image ..] --out <png> [--model gemini-3.1-flash-image] [--aspect 3:2] [--size 2K] --confirmed` (key from `GEMINI_API_KEY` or `~/.config/gemini-api.json`) |

## Quick paths

| Need | Do |
|---|---|
| A batch of new Duplicants | Reference sections 2 to 4 in order: sheet, cut, choose, mannequins, owner arranges, read back, faces, into the mod, in-game check |
| A face for an existing Duplicant | Reference section 3 |
| Change a Duplicant's sex or name before release | Gender, eyes and pronouns in the personality; rename the id, the face file and the sprite name together |
| The runtime (loader, second hair layer, save safety, kanim writer) | Gravitas Toolkit's ExtraDuplicants feature is the reference implementation (reference section intro) |
