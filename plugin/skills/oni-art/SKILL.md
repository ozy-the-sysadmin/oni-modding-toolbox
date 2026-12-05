---
name: oni-art
description: New art for an Oxygen Not Included mod - icons, sprites, building or item art, animation parts (hands, faces, Duplicant or critter poses), FX - made with Gemini's image model from the game's own art as references, then cut, previewed and approved before it goes into the mod. Use whenever a mod needs a picture or animation the game does not have, or the owner mentions Gemini, "nano banana", generating images, sprites or art.
---

# New art with Gemini

The owner draws nothing and we draw nothing: Gemini's image model does, from prompts and reference images we prepare.
Either the owner runs it in Gemini and saves the result in Downloads, or, once the owner approves the exact request in
the chat, we send it through the Gemini API with the owner's key (`~/.config/gemini-api.json`; "Gemini API" in the
reference). We do everything after that. Full process, tools and the game facts it
relies on (how skin tones, gloves and faces are assembled): [reference/art-with-gemini.md](reference/art-with-gemini.md).
Tools: `<toolbox>\tools\art\` (`art.ps1`, `ArtTools.cs`, `ArtContext.cs`, `ArtExport.cs`, `preview.html`); `<toolbox>`
is defined in the `oni-modding` skill.

## Rules, every time

- **Never generate without the owner's yes, every single time.** Each call to the Gemini API costs the owner money.
  Before every call, show in the chat the exact prompt, the files attached, the model, the image size and how many
  images, then stop and wait. Send only after the owner answers yes to that request. A yes covers that one call only:
  a redo, a variation, a retry after an error or a changed prompt needs a new yes. Never call it from a script, a
  loop, a test or a subagent, and never to "check" something. After each call, show the result and say what it cost
  in tokens.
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
- **Prompts are pasted in the chat**, with the exact files to attach, never in a text file: the owner copies them into
  Gemini, or approves them for the API.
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
| Putting approved parts in the mod | "Into the game" in the reference |
