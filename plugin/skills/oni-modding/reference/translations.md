# Translations

Every text a player sees goes through the game's own string table, so the mod can be translated without touching code.
No translation file: English, as before, at no cost. Code: `Core/Translations.cs` (loader, keys, template) and
`Core/StringTables.cs` (where the texts are).

## How the strings are organised

- A text is a `static LocString` field (never `const`, never `readonly`) in a class listed in `Core/StringTables.cs`.
  Small features keep their texts at the top of the feature class; big ones have a text class (`OptionsText`, `NcText`,
  `ColonyText`, `DupeText`, `BlueprintsText`, `BlueprintsUiText`, `PlacementText`, `AchievementTrackerText`, `PerfText`,
  ...). `PerfPartNames` (`PERF_MONITOR.PARTS`) names each field after the game type it names and is looked up by it.
- A list read by index is a method over separate fields (`PerfText.CauseName(i)`), never an array filled at load.
- Each class has a path under `STRINGS.<MOD>`; a field's key is that path plus its name in upper snake case:
  `OptionsText.WindowTitle` in `OPTIONS_SCREEN` is `STRINGS.<MOD>.OPTIONS_SCREEN.WINDOW_TITLE`.
- Texts that live in attributes (PLib needs them there) keep their English in the attribute and get a key from their
  name: `[Option]` on an `Options` property `OPTIONS.<PROPERTY>.NAME` / `.TOOLTIP`; `[Option]` on an enum value
  `OPTION_VALUES.<ENUM>.<VALUE>.NAME` / `.TOOLTIP`; `[FeatureInfo]` `FEATURES.<ID>.TITLE` / `.SUMMARY`. The options
  screen reads them through `Translations.Option / Choice / Feature`.
- Keys that the game itself looks up stay what they were: the story traits' `STRINGS.<MOD>.STORY_TRAITS.*`
  (named in their worldgen YAML; `DemoliorStoryTrait.Text`, `GeothermalStoryTrait.Text`) and the buildings'
  `STRINGS.BUILDINGS.PREFABS.<ID>.NAME/DESC/EFFECT`, which are filled from our fields when the game registers them.
- Not translated: ids, keys, log lines, option property names, saved data, blueprint files, the performance monitor's
  report and recordings (they read their names in English through `Translations.EnglishOf`).

At load (`<Mod>Mod.OnLoad`) `Translations.Register` gives every field its key and puts the English into the
game's `Strings` table, as `LocString.CreateLocStringKeys` does for the game's own `STRINGS` classes. A postfix on
`Localization.Initialize` (the game picks its language after the mods' DLLs load) then loads the translation, if any.
`Localization.RegisterForTranslation` is not used: it wants every text in one tree of public nested classes in a
`STRINGS` namespace, while here the texts stay beside the code that uses them; the keys have the same shape.

## Adding or changing a text

1. Add `public static LocString Something = "English text";` next to the other texts of the feature (a new class with
   texts gets a line in `Core/StringTables.cs`).
2. Use it as a string: `label.SetText(T.Something)`, `string.Format(T.SomethingFormat, n)`.
3. One sentence is one text. Never build a sentence from pieces (`a + " of " + b`): use `{0}`, `{1}` so a translation can
   change the word order. Separate sentences of a paragraph may be separate texts; a text that is appended keeps its
   leading space (`" They apply at once."`), and a translation may drop it.
4. Plurals: a "one" text and a "{0}" text (`ChangesOne` / `ChangesFormat`), chosen in code by `n == 1`. Nothing more.
5. Never copy a text into something built before the language is loaded (a `static readonly` field, a static array, an
   object made in `InstallPatches`): read the field when the text is shown, or make the holder a property or a
   `Func<string>` (see `GymSchedule` preconditions, `ScenarioStoryTrait.NotPlacedTitle`). A copy stays English.
6. `cond ? T.Something : null` has the type `LocString`, and the null then throws when it becomes a string: write
   `cond ? (string)T.Something : null`.
7. Regenerate the template (below) and commit it with the change.

## Making a translation

1. Copy `translations/<mod>_template.pot` (shipped next to the DLL) to `translations/<code>.po`, where `<code>`
   is the game's language code: `zh`, `ko`, `ru`, `fr`, `de`, `es`, `pl`, `pt`, `ja`, ... (the loader tries the locale's
   code, then the selected language's code, each also without a region or `_klei` part).
2. Fill each `msgstr ""`. Keep every `{0}` and `{0:N0}`, every `<b>`, `<color=...>`, `<link=...>` and `\n`. A text whose
   placeholders or links differ from the English is refused and stays English (the log says so). Untranslated entries
   stay English.
3. Option titles that end in a unit in brackets (`Zoom out limit (tiles)`) show the unit beside the value: keep the
   unit last and in brackets. A setting title may start with its feature's name and `": "`; the card drops that prefix.
4. Put the file in the mod's `translations` folder, start the game in that language. The log has a line
   `translation '<code>' loaded: n of m texts`.
5. Some texts are pieces the code matches against the game's own names in the game's language:
   `NEW_COLONY.COLONY.SHOWER_SUFFIX_LONG` / `_SHORT` and `COMET_SUFFIX` (" Meteor Shower", " Shower", " Meteor") are cut
   from the game's shower and comet names. Give the endings the game's names have in that language, or leave them
   untranslated and the names stay whole.

Known limits: a card's summary, when a feature has none of its own, is the first sentence of its description, cut at
". " (a language without that punctuation shows the whole description); a few titles are upper-cased in code
(`ToUpperInvariant`).

The game's own reader is used: one `msgctxt "<key>"` and one `msgstr "<text>"` per entry, `\n` and `\"` are the only
escapes. Fonts are the game's, so any language the game supports renders.

## Regenerating the template

```powershell
dotnet build tools/StringsTemplate/StringsTemplate.csproj -c Release
```

It builds the mod, loads the DLL outside the game (under .NET 10: the game's assemblies need CoreCLR) and writes
`src/<Mod>/translations/<mod>_template.pot`, sorted by key, only when its content changed. It fails
on a readonly text, a key used twice, a class with texts that is not listed in `StringTables`, a listed class without
texts, or a text the game's reader could not read back. Commit the template with the code.

## Testing a translation

`tools/tests/TranslationTest.cs` writes a pseudo-locale (every text in `[ ]`, letters accented, ~30 % longer,
placeholders and tags kept) as `translations/en.po` into the run home's mod folder; English is the run home's language,
so the next start loads it like a real translation. It is test-only and never shipped.

```powershell
.\oniprobe.ps1 test tests\TranslationTest.cs ToolkitTests.TranslationTest.Run "write" -Background   # then stop, start
.\oniprobe.ps1 test tests\TranslationTest.cs ToolkitTests.TranslationTest.Run "check;options;ach;bp" -Background
# main menu: "nc"; colony start: "dupe"; colony: "perf" or "perf:measure" (performance monitor);
# "scale:1.35" before a step for the large UI; "clean" at the end
```

Each window step fails on any visible line that is one of the mod's English texts (`LEFTOVER`), lists other non-pseudo
text for a look (`REVIEW`: game names, numbers) and takes screenshots into `<state>\trshots\` for clipping and overflow.
`live` loads the file into a running game, which is enough for windows built on open but not for texts the game copied
at start (room types, chore types, effects, schedule blocks).
