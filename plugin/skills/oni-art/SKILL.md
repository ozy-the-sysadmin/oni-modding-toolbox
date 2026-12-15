---
name: oni-art
description: New art for an Oxygen Not Included mod - icons, sprites, building or item art, animation parts (hands, faces, Duplicant or critter poses), FX - made with Gemini's image model from the game's own art as references, then cut, previewed and approved before it goes into the mod. Use whenever a mod needs a picture or animation the game does not have, or the owner mentions Gemini, "nano banana", generating images, sprites or art.
---

# New art with Gemini

The owner draws nothing and we draw nothing: Gemini's image model does, from prompts and reference images we prepare.
Either the owner runs it in Gemini and saves the result in Downloads, or, once the owner approves the exact call in the
chat, we send it through the Gemini API ("Gemini API" in the reference). We do everything after that. Full process,
tools and the game facts it relies on (how skin tones, gloves and faces are assembled):
[reference/art-with-gemini.md](reference/art-with-gemini.md).
Tools: the `oni-art` command (.NET 10, Windows and Linux), run from source as
`dotnet run --project <toolbox>/plugin/skills/oni-art/tool -- <command> [options]` (`oni-art <command>` below stands
for that), and `<toolbox>/plugin/skills/oni-art/scripts/` (`ArtExport.cs`, `preview.html`); `<toolbox>` is defined in
the `oni-modding` skill.

## Rules, every time

- **Never call the Gemini API without the owner's yes to that exact call.** Each call costs the owner money. Show in
  the chat the prompt, the images attached in order, the model and the size, then wait. One yes covers one call: a
  redo, a variation, a retry after an error or a changed prompt asks again. Never from a script, a loop, a test or a
  subagent. The call is `oni-duplicants generate ... --confirmed` (reference); the key comes from `GEMINI_API_KEY` or
  the `api_key` field of `~/.config/gemini-api.json` and is never written into a repository.
- **The game's own pieces first.** When a pose can be made from the game's parts (its glove frame carried along a
  posed forearm), use them: they attach as in vanilla and keep every outfit, suit and bionic part. Draw new art only
  where the game has nothing.
- **Gemini edits, it never invents.** Every request attaches the game's own art (extracted locally into the mod's
  git-ignored `_previews/art/<job>/`) and asks for a matching new piece beside it. Never a prompt from nothing.
- **New pieces are drawn on the assembled character**, never alone in empty boxes: Gemini edits our render of the
  whole posed character, then we cut the new pieces back out (`oni-art context`, `oni-art cut-context`). Empty boxes
  only for pieces with no context (icons). Exception: a piece that must be whole behind other parts (hair behind a
  body, anything an arm uncovers) gets no body on the sheet, only a thin outline of what it attaches to (the head) as
  a size guide: against a body, outlined or solid, Gemini always leaves a hole where the body is.
- **Everything that must fit together comes from one generation**: one sheet with all frames or pieces of a
  job, every variant and every state side by side, so style, scale, line weight and shading match and no
  second prompt is needed. Separate generations do not fit when animated.
- **At most 4 items per sheet** (frames, icons, poses, styles). Given 7, Gemini fills about 4 and leaves the rest
  empty, and asking for the rest in the same chat costs another run. A bigger job is several sheets of 4 in the same
  chat.
- **Prompts are pasted in the chat**, with the exact files to attach, never in a text file: the owner copies them into
  Gemini, or approves them for the API.
- **Ask for a flat #00FF00 background** and no green anywhere in the art, tinted glass and glows included (green is
  keyed out); several variations (2x2) for a single icon. **Hair and headgear go on pure white instead**: Gemini fades
  them into green even when told not to, and keeps their edges crisp on white. Then nothing in the art may be white,
  off-white or very pale grey, not even highlights; the white sheet and its cut are `oni-duplicants hair-sheet` and
  `hair-cut`.
- **Hard edges, every prompt**: crisp, solid, thick black outlines against the background; no fading, feathering,
  soft or wispy tips, gradients into the background, glow halos, blur or semi-transparency; lights are flat bright
  colour inside an outline. No see-through materials (glass, visors) and no shaggy fur: ask for opaque panes and solid
  locks. Where Gemini fades art into the background, no cutter recovers a solid edge.
- **No colours the game supplies.** The game draws skin in each character's own tone: remove any skin (a face, a bald
  scalp) Gemini paints into hair or headgear.
- **Hair and headgear leave the face readable**: the mouth always stays visible (animations use it) and so do the
  eyes; no mask, jaw plate or faceplate over them. Headgear sits on the head at hair scale, never a helmet bigger than
  the head. Ask for no body or neck: Gemini draws one if it can, and hides the hair behind it.
- **A look inspired by a film or game character** is described in words (shape and colour only), never by the
  character's name, and without props, logos or costume.
- **Anything that moves gets an animated HTML/JS preview** at the game's own frame rate before it goes into the mod;
  static art is shown in place in the mod's UI mock-up. The owner approves first.
- **Redo only what failed**: "keep everything, redraw only the hands of A" (or "only box N").
- **What ships**: Gemini's edited output from our sheets may ship in a mod; raw extracted Klei sprites never do.
- **Look at every image yourself** (the returned sheet, `parts/_check.png`, the preview) before showing the owner, and
  say what looks off. For an animation, zoom into every character's hands and face on every start and stop frame
  (`preview.html#sheet&seq=in` / `seq=out`), not only full rows.

## Quick paths

| Need | Do |
|---|---|
| A single icon (diagnostic, status, overlay) | Reference sheet of 4-5 game icons of the same family; prompt for a 2x2 of variations on #00FF00, readable at 24 px; `oni-art key` to cut; show it in the UI mock-up |
| Animation parts (hands, faces, poses) | The full pipeline in the reference: export, `job.js` pose, `ctx.job.json`, `oni-art context`, prompt, `oni-art cut-context`, `preview.html` |
| Fixing one part | The redo prompt in the reference, then `oni-art cut-context --only <ids>` (or `cut --only`) |
| A building skin or an artwork | "Building skins and artworks" in the reference: one sheet, Klei's skins as shape references, the owner picks in an in-game mock-up |
| A new decor building | "New decor buildings" in the reference: the game's own objects inside it at their real size, a game object beside it in the mock, light from the game |
| Putting approved parts in the mod | "Into the game" in the reference |
