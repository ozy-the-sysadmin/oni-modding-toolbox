---
name: oni-modding
description: Writing or changing an Oxygen Not Included mod (C#, Harmony, Klei's U60 API, base game and DLCs) - game internals and pitfalls, the conventions our mods follow, adding a feature, windows and UI, starting a new mod, and refreshing the decompiled game after a game update. Use before touching an ONI mod's code or design.
---

# Oxygen Not Included modding

## First, every time

- **The toolbox version.** The mod's `Directory.Build.props` names the toolbox version it uses (`OniToolboxVersion`);
  that version must be in `%LOCALAPPDATA%\oni-modding-toolbox\v<version>` before building or testing. Fetching it,
  upgrading, changing the toolbox: [reference/toolbox-versions.md](reference/toolbox-versions.md).
- **Verify, don't remember.** Every game type, member and behaviour you rely on is checked in the decompiled game
  (`_refs/game-src-<build>/` in the mod's repository, local and git-ignored). No decompile yet, or the game updated:
  [reference/decompiling.md](reference/decompiling.md).
- **Look it up.** The knowledge base is indexed in [reference/README.md](reference/README.md): entity model, state
  machines, chores, storage and deliveries, rooms, rockets, the sim, UI screens and side screens, save/load,
  performance, threads. Read the page for the area before designing; its pitfalls list is the cheapest bug prevention.
- **Follow the conventions** in [reference/conventions.md](reference/conventions.md): one feature per option, patches
  through the feature base, every patch fails closed, saved data that survives the mod's removal, texts as `LocString`,
  no per-frame allocation, credits for borrowed ideas.

## Adding a feature

Follow the recipe in [reference/conventions.md](reference/conventions.md#adding-a-feature). In short: a `Feature`
class with `[FeatureInfo]`, its option(s), a registry line, texts, conflicts with Workshop mods doing the same job,
saved data through `PrefabComponents`, DLC guards, a test, a docs row.

## UI

Windows are drawn with the shared UI kit (`OniKit.Ui`, from the toolbox's `kit/`, compiled into the mod). An HTML mock-up comes
first and is approved before code. Rules, palette and patterns: [reference/ui-guidelines.md](reference/ui-guidelines.md).

## New art

New sprites or animation parts come from Gemini's image model, drawn by the owner from a template sheet and a prompt we
give him, then cut, previewed animated and approved before they go into a mod: [reference/art-with-gemini.md](reference/art-with-gemini.md)
(tools in `<toolbox>\tools\art\`).

## A new mod

Lay the repository out so it builds against the game with the toolbox's kit, deploys into a test run home and uses
the harness and these conventions: [reference/new-mod.md](reference/new-mod.md).

## Testing and publishing

In-game tests, several game instances at once, screenshots: the `oni-testing` skill. Workshop uploads: the
`oni-publishing` skill.
