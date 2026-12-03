---
name: oni-art
description: New art for an Oxygen Not Included mod - icons, sprites, building or item art, animation parts (hands, faces, Duplicant or critter poses), FX - made with Gemini's image model from the game's own art as references, then cut, previewed and approved before it goes into the mod. Use whenever a mod needs a picture or animation the game does not have, or the owner mentions Gemini, "nano banana", generating images, sprites or art.
---

# New art with Gemini

The owner draws nothing and we draw nothing: the owner runs Gemini's image model with prompts and reference images we
prepare, saves the result in Downloads, and we do everything after that. Full process, tools and the game facts it
relies on (how skin tones, gloves and faces are assembled): [reference/art-with-gemini.md](reference/art-with-gemini.md).
Tools: `<toolbox>\tools\art\` (`art.ps1`, `ArtTools.cs`, `ArtContext.cs`, `ArtExport.cs`, `preview.html`); `<toolbox>`
is defined in the `oni-modding` skill.

## Rules, every time

- **The game's own pieces first.** When a pose can be made from the game's parts (its glove frame carried along a
  posed forearm), use them: they attach as in vanilla and keep every outfit, suit and bionic part. Draw new art only
  where the game has nothing.
- **Gemini edits, it never invents.** Every request attaches the game's own art (extracted locally into the mod's
  git-ignored `_previews\art\<job>\`) and asks for a matching new piece beside it. Never a prompt from nothing.
- **New pieces are drawn on the assembled character**, never alone in empty boxes: Gemini edits our render of the
  whole posed character, then we cut the new pieces back out (`art.ps1 context`, `art.ps1 cut-context`). Empty boxes
  only for pieces with no context (icons).
- **Everything that must fit together comes from one generation**: one sheet with all frames or pieces of a
  job, so style, scale, line weight and shading match. Separate generations do not fit when animated.
- **Prompts are pasted in the chat** for the owner to copy, with the exact files to attach. Never in a text file.
- **Ask for a flat #00FF00 background** and no green in the art; several variations (2x2) for a single icon.
- **Anything that moves gets an animated HTML/JS preview** at the game's own frame rate before it goes into the mod;
  static art is shown in place in the mod's UI mock-up. The owner approves first.
- **Redo only what failed**: "keep everything, redraw only the hands of A" (or "only box N").
- **What ships**: Gemini's edited output from our sheets may ship in a mod; raw extracted Klei sprites never do.
- **Look at every image yourself** (the returned sheet, `parts\_check.png`, the preview) before showing the owner, and
  say what looks off. For an animation, zoom into every character's hands and face on every start and stop frame
  (`preview.html#sheet&seq=in` / `seq=out`), not only full rows.

## Quick paths

| Need | Do |
|---|---|
| A single icon (diagnostic, status, overlay) | Reference sheet of 4-5 game icons of the same family; prompt for a 2x2 of variations on #00FF00, readable at 24 px; `art.ps1 key` to cut; show it in the UI mock-up |
| Animation parts (hands, faces, poses) | The full pipeline in the reference: export, `job.js` pose, `ctx.job.json`, `art.ps1 context`, prompt, `art.ps1 cut-context`, `preview.html` |
| Fixing one part | The redo prompt in the reference, then `art.ps1 cut-context -Only <ids>` (or `cut -Only`) |
| A building skin or an artwork | "Building skins and artworks" in the reference: one sheet, Klei's skins as shape references, the owner picks in an in-game mock-up |
| A new decor building | "New decor buildings" in the reference: the game's own objects inside it at their real size, a game object beside it in the mock, light from the game |
| Putting approved parts in the mod | "Into the game" in the reference |
