# The standard

How the code, build, tests and UI of this mod should be. Adapted from a personal standard for Go apps ("go-app"); the
spirit is kept, the Go and web specifics are translated to a C# game mod or dropped. When the code and this file
disagree, this file wins or this file changes. Reviews are made against it.

## Lenses

Unranked; most rules below apply one of them. Where two pull apart, use judgment.

- **Idiomatic.** Idiomatic C# for .NET Framework 4.8 and idiomatic ONI: use the game's own mechanisms the way the
  game's code does (components, state machines, `Subscribe` events, tags, chores, `LocString`, the game's widgets and
  prefabs). New code looks like a sibling of the rest: a reader should not be able to tell who wrote it.
- **Clear.** Optimise for the reader, human or model, starting cold. Names say what a thing is or does. Guard clauses,
  early returns, happy path un-indented. One unit does one thing, describable in a sentence. No hidden control flow.
  Clarity beats brevity and unmeasured speed.
- **Simple.** The smallest design that solves the real problem. No option, abstraction or interface "in case". Delete
  dead code, unused parameters and unused texts. A little repetition beats a clever abstraction.
- **Robust.** Fail closed: a patch whose target is missing marks its feature broken and the rest of the mod runs; an
  unexpected exception is caught at the patch boundary, logged once, and the game's own behaviour continues. Bound what
  grows: static lists of live objects are cleared on scene load, caches have a limit.
- **Configured once.** Every setting has one source (`Options`), a range checked at load (`[Limit]`), and a description
  saying its effect.
- **Private.** Never log, save or show personal data: user names, paths, platform ids.
- **Proportionate.** A rule earns its weight only where the problem can really occur. Over-applying a rule is itself a
  breach of "simple".

## What applies here

| Part | Needed when | Rules |
|---|---|---|
| Code | Always | [Code](#code) |
| One build | Always | [Build](#build) |
| Tests | A feature changes the game | [Tests](#tests), the `oni-testing` skill |
| UI | A feature shows anything | [UI](#ui), [ui-guidelines.md](ui-guidelines.md) |
| Measuring | Code runs every frame or every sim tick, or a change claims a speed-up | [Measure](#measure-dont-guess) |
| Network API | Other programs call the mod | Never: the mod has none. The harness's HTTP API is a test tool only. |

## Code

- **Reuse before building**, in this order: the .NET base library, the game's own API, PLib (embedded), then a helper in
  `Core/`, written once and used everywhere. A concern written twice in the mod is a defect unless the reason is written
  down. Never hand-roll what the game already does (its tooltips, widgets, tools, notifications, chores).
- **Direct access over reflection.** The build publicizes the game's assemblies (Krafs.Publicizer): call private game
  members directly. Reflection only where direct access is impossible (other mods' types, members that differ between
  game builds), cached once, and its miss handled.
- **Errors handled once.** Catch at the patch or callback boundary with `Log.WarnOnce(key, e)`; never log and rethrow;
  never `Debug.LogError`.
- **Explicit.** State lives in the feature that owns it; no static constructor with side effects; no work at class load.
- **Every frame is precious.** No allocation, LINQ, string building or scan of all objects per frame or per sim tick.
  Use the game's events; update text only when its value changes.
- **Comments: default none.** One comment says one thing: what (a `///` summary for a type or member whose name cannot
  say it all: units, ownership, side effects, when it may fail), how (inside a method, above the block), or why (a
  constraint not visible in the code, e.g. a game quirk). Never restate the code or the name. **No history**: not what
  changed, not which bug it fixed, not which session or test found it; git holds that. No commented-out code. A `TODO`
  says the event that ends it ("remove when the game ships its own"). Comments cite only documents a reader of this
  repository can open.
- **Dependencies current.** Every change starts from current dependencies: NuGet packages, the .NET SDK used by
  `tools/`, PLib. Update them in their own commit, fixing what the update breaks in that commit. The game's assemblies
  follow the game build the mod targets.

## Build

- One command builds the mod: `dotnet build src/<Mod>/<Mod>.csproj -c Release`, the same on any
  machine with the game installed and the .NET SDK that `global.json` names (10). Deterministic, no local path in the
  output.
- 0 warnings, 0 errors, with the SDK's recommended analyzers on (`AnalysisLevel` `latest-recommended`). A warning is
  fixed, not suppressed; a suppression carries its reason. Rules that do not fit a game mod are off in
  `src/<Mod>/.editorconfig`, each with its reason; the embedded PLib is not analysed.
- Generated files are committed (the translation template); build output is not.

## Tests

Same rule as the go-app standard: verify against the running program. No micro tests: no unit tests, no test that
reads prefabs, registries, options, types or internal fields, no probe, dump or diagnostic kept as a test. Micro tests
are deleted, not upgraded.

- The running program is the game under Moono, driven by the harness (`tools/`). A test pilots the game like a player
  (builds, spawns, runs game time, clicks, presses keys) and asserts what the player or the game can observe. It
  survives a refactor of the feature's internals.
- A test exists only where a piloted test is wanted for behaviour that is central or easy to break. None is required
  per feature; a missing test is not a review gap. Checks such as "option off leaves no trace" or "a save loads without
  the mod" are made by running the game, not by a test file that reads state.
- Deterministic: fixed seeds and saves, no reliance on timing beyond what the harness waits for.
- A failure says what it got and what it wanted: `"slots: got 5, want 6"`, never `"wrong"`.

## UI

[ui-guidelines.md](ui-guidelines.md) holds the owner's rules; these are the general ones under them.

- **Reuse before you draw.** The game's own prefabs, widgets, fonts, sprites, tooltips and colours first (clone the
  game's element so it follows UI scale and theme); then the mod's shared kit (the kit's `OniKit/Ui/`, listed in
  [ui-guidelines.md](ui-guidelines.md)). A window's own files hold only what that window
  alone draws. A second hand-drawn copy of a widget the kit already has is a defect.
- **Colours from one place.** No colour literal scattered in feature code: `UiPalette` (the game's own colours where it
  has them), or a named entry of the feature's palette for what only that feature draws.
- Each window does its one task clearly for someone who uses it often. One bold thing per view, usually the primary
  action or the number the player came for.
- None of the generated-UI tells: all-caps labels over every heading, numbered markers on things that are not steps,
  identical cards, an arrow on every button, animation that answers no action.
- Every view designs its states: empty, loading, error, success. An empty state says what to do next; an error says what
  broke and how to recover.
- Words: the game's own vocabulary; name things by what the player does; a button says what happens.
- Nothing moves on its own; one click target does one thing.
- A UI change is done when its screenshots were looked at (see [Before you say done](#before-you-say-done)).

## Measure, don't guess

- Every number in a performance claim comes from a measurement: the performance monitor, the harness's timings, or
  a Moono profile. A cause not seen in a measurement is a hypothesis and is called one.
- A fix is proven by the same measurement before and after, at similar load. A gain that could not be measured is not
  claimed.

## Reviewing

1. Say in two lines what the reviewed part is and does.
2. Which parts of this standard apply, each with one line on why.
3. Each part against its section, then usage: dependencies behind their latest, anything hand-rolled that the game,
   .NET or a kit already does, any concern written twice, obsolete game APIs still called.
4. Report by part, most important first: what is fine (one line), the gaps (each with `file:line`, the rule, the
   change; a claim that something is unused carries its proof, the search over the whole repository), what does not
   apply. Then fix, a part at a time.

## Adding a feature

For a mod built as a set of independent features (a `Feature` base class, a registry, one option per feature, an
options screen; Gravitas Toolkit's `Core/` is the reference implementation, to move into the kit when a second mod
needs it). A single-purpose mod keeps the same rules without the framework: patches that fail closed, an option to turn
it off, saved data that survives removal.

1. **Class.** `src/<Mod>/Features/<Id>.cs` (big features: a folder). Copy the shape of a small feature such as
   `AutoEject.cs` or `BottlerAutoDrop.cs`:
   - `internal sealed class <Id> : Feature`, with `[FeatureInfo(FeatureCategory.<Cat>, "<icon>", Tags = ..., Dlc = ..., Summary = "...")]`.
     Icon: `sprite:<name>` or `building:<prefab id>`, `|`-separated fallbacks. Tags: `AddsBuildings`, `ChangesBalance`,
     `SavedWithColony`.
   - `Id` (stable; equals the on/off option's property name), `IsWanted(Options o) => o.<Id>`.
   - `InstallPatches()`: only through `Prefix/Postfix/Finalizer/Transpiler(target, nameof(Method), "Type.Method")`. A
     missing target marks the feature broken; the rest of the mod runs.
   - Every patch body: return early unless `Active`; wrap in `try/catch` with `Log.WarnOnce(key, e)`. Never
     `Debug.LogError` (the game treats it as a crash). State-machine actions especially: one exception stops them all.
   - `OnActiveChanged()` applies or undoes the effect on objects that already exist (live toggle). `OnOptionsChanged()`
     for value settings. `ForgetOnSceneLoad(...)` clears static lists of live objects when a colony is left.
2. **Option.** In `Core/Options.cs`, a block under a `// [<Id>]` marker:
   `[Option("Title", "Description.", <category>)] [JsonProperty] public bool <Id> { get; set; } = true;`
   - Sub-options are named `<Id><Something>` (or carry `[FeatureOption("<Id>")]`); `[Limit(min, max)]` for numbers.
   - `[RestartRequired]` on the on/off option if turning it on needs a restart (new buildings, changed defs, ports, room
     types, extra storages). Off at load, such a feature installs nothing but `KeepWhileOff()`.
   - The description says what it does, when it needs a restart, and what turning it off does to existing things.
3. **Registry.** Add `new <Id>(),` to the list in `Core/FeatureRegistry.cs`, normally at the end. Order matters where two
   features touch the same prefab or method (see the comments there).
4. **Text.** Player-facing strings are `static LocString` fields (never `const` or `readonly`) grouped at the top of the
   class, or in a `<Feature>Text.cs` for big features; a new class with texts gets a line in `Core/StringTables.cs`.
   One sentence per text, `{0}` placeholders instead of concatenation; read the field when the text is shown, never copy
   it into a static or an object built at load. Regenerate the template
   (`dotnet build tools/StringsTemplate/StringsTemplate.csproj -c Release`). Plain wording, short.
   Details: [translations.md](translations.md).
5. **Other mods.** If a Workshop mod does the same job, list its `staticID` in `ConflictingMods`; the feature then stands
   down while that mod is enabled. Never depend on another mod. When the feature re-implements a Workshop mod's idea,
   credit it: `IdeaBy = "<author>"`, `IdeaMod = "<mod title>"` in `[FeatureInfo]` (author and title as on the Workshop;
   Peter Han for his mods), and add the row to the Credits table in the root `README.md`.
6. **Saved data.** Per-object or per-colony data: a `KMonoBehaviour` with `[SerializationConfig(MemberSerialization.OptIn)]`
   and `[Serialize]` fields, placed with `PrefabComponents.AddOrKeep<T>` / `KeepOnSaveGame<T>()` and `Attach` when turned
   on in game, so an off option adds nothing to a colony that never used it and keeps what one that did has. Settings
   that belong to the player, not the colony, go in `Options` (`[JsonProperty]`, no `[Option]`). Details:
   [options-and-saves.md](options-and-saves.md). A save must still load with the mod removed.
7. **DLCs.** Guard DLC content (`FeatureDlc` flag, `DlcManager` checks); never reference content that may be absent.
8. **Quality.** No per-frame allocations or scans of all objects; cache reflection; use the game's events. Verify every
   game member against the decompiled game, not memory.
9. **Test and document.** A piloted test in `tools/tests/<Id>Test.cs` only where one is wanted (see [Tests](#tests));
   a row in the mod's feature list; a design file for a big feature.
10. **Change note.** Anything a player would notice adds `changes/<topic>.<kind>.md` (kind `new`, `changed`, `fixed`)
   in the same commit: one plain line for players. See Versions below.

## Project rules

- **Reuse.** Take ideas from other mods; write our own code. Never copy art or code without an explicit permissive
  licence, and even then rewrite it idiomatically and efficiently. Art comes from the game itself, at run time.
- **Balance.** Think like the game's designers; defaults close to vanilla. A tool that deliberately goes beyond vanilla
  says so and stays within technical limits.
- **Options.** Every feature behind its own option. An option never used leaves no effect and adds nothing to a colony.
  Off stops offering new things but does not remove what the player built or set; inert data may stay in saves and
  comes back when re-enabled. Where an option changes a base-game building type itself (ports, robot storage, room
  types), off removes that change from existing buildings too, without destroying anything.
- **UI.** HTML mock-up first, approved before building; minimal, values first, very little text. All rules:
  [ui-guidelines.md](ui-guidelines.md). Before showing UI work, review it as a new player and as a veteran and fix what
  you find.
- **Testing.** Batch checks, few launches; background under Moono with an isolated run home only; never touch the
  player's real profile, saves or other mods; never launch while the player's own game runs, unless they
  allow it (once, or as a standing permission). Several harness
  instances may run side by side (one per agent or task), within the memory guard: each game takes 7.5-9 GB. Looks and
  real-mouse behaviour must be confirmed on the original player. Details: the `oni-testing` skill.
- **Other mods.** Never depend on another mod, and do not discuss other Workshop mods' numeric ids with the owner.
  Listing a mod's `staticID` in `ConflictingMods` is fine even when that id is numeric (a Workshop mod without its
  own staticID uses its numeric id).
- **Nothing personal** in the repository: no owner name, no local absolute paths (use repo-relative paths,
  `%USERPROFILE%`, "the game's install folder"). The build is deterministic and maps source paths away. The one
  exception is the project's public GitHub name and address, which `LICENSE` and `README.md` must carry.
- **License.** MIT with an attribution condition (`LICENSE`): works using substantial parts of our code must credit
  "<mod name> by ozy-the-sysadmin" and the mod's GitHub address where their users can see it. Credit the Workshop mods
  whose ideas a feature re-implements (`IdeaBy`/`IdeaMod` in `[FeatureInfo]`, a README credits table).

## Versions and releases

- **Nobody types a version.** The build takes it from git tags (`kit/OniModVersion.props`): `0.3.0` at the release
  tag, `0.3.1-dev.7+2d76b2d` seven commits later. It goes into the DLL and the shipped `mod_info.yaml`; the source
  `mod_info.yaml` has no version line. The mod logs it at load (`Log.Info("version " + ModVersion.Current)`), so a
  player's log names the exact commit.
- **Every push to main carries its change notes.** A player-visible change adds a file in `changes/` (step 10 above):
  separate files, so parallel work never conflicts. Internal changes (tests, docs, refactors) add none.
- **Every Workshop upload is a release:** the `oni-publishing` publisher picks the next version (minor when a note is
  `new`, patch otherwise), writes `CHANGELOG.md` from the notes, tags `v<version>`, uploads and pushes. Never upload
  any other way, never move or delete a release tag.
- **What is new since the last release:** `dotnet run --project <toolbox>/plugin/skills/oni-publishing/publisher -- whats-new` (commits,
  waiting notes, commits without a note, the next version).

## Before you say done

- [ ] Builds with 0 warnings, 0 errors.
- [ ] This page followed: nothing written twice, no reflection where direct access works, no comment
      that restates code or records history, nothing per frame that allocates.
- [ ] New feature: option, registry line, `[FeatureInfo]`, text, conflicts, saved data via `PrefabComponents`.
- [ ] Option off at load leaves no trace: checked in game by loading a colony with the option off (when you touched
      patches, prefabs or saved data).
- [ ] A save made with the feature on loads, and plays, with it off and without the mod: checked in game.
- [ ] Tested in game under Moono in the background; owner-profile difference 0; no game process left; temp files removed.
- [ ] Screenshots you mention were looked at; UI checked at 100 % and 135 % and 1280x800.
- [ ] What needs the original player is listed for the owner.
- [ ] The mod's feature list and the design file updated (status, tests, defaults).
- [ ] A player-visible change has its note in `changes/`.
- [ ] No owner name or local path in anything you wrote.
- [ ] Committed with explicit paths; fetched and merged before any push.
