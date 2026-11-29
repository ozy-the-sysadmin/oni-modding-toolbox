# Strings and localisation (STRINGS, LocString, Strings, Localization, .po)

Build: U60-763325 (public_testing, buildid 26714353). Verified: 2026-11-17. Confidence: high (string table and loader code), medium (recommended mod flow; it combines verified calls).
Read this when: you add any player-visible text (building names, status items, options, side screens), ship translations, or see `MISSING.STRINGS...` in game.
Related: ui-screens-and-side-screens.md (LocText, status items), db-configs-and-buildings.md (building config, Db.Initialize timing), mod-loading-and-packaging.md (mod content types, OnLoad order), community-libraries.md (PLib PLocalization), project-setup-and-harmony.md.

## Summary

- The runtime lookup is `Strings.Get("STRINGS.X.Y")` (FP static class `Strings`, a hash table keyed by the full key string). A missing key returns the text `MISSING.<key>` and is remembered for `Strings.GetMissingKeys` [code: FP/Strings.cs].
- Put text into that table with `Strings.Add(key, text)` or, for a tree of `static LocString` fields, `LocString.CreateLocStringKeys(typeof(Root), "STRINGS.")` which builds keys `STRINGS.<Root>.<Nested>...<FIELD>` and calls `Strings.Add` for each [code: AC/LocString.cs CreateLocStringKeys].
- Many game systems build keys by convention and read them lazily or at construction: buildings `STRINGS.BUILDINGS.PREFABS.<ID upper>.NAME/DESC/EFFECT` [code: AC/BuildingDef.cs EnsureStringKeys]; status items made with the prefix constructor read `STRINGS.<prefix>.STATUSITEMS.<ID upper>.NAME/TOOLTIP` **once, in the constructor** [code: AC/StatusItem.cs]. Register strings before you create such objects.
- Translation files are gettext `.po`; the key is `msgctxt`, the text `msgstr` (`msgid` for a `.pot` template). Untranslated entries (empty `msgstr`) are ignored [code: AC/Localization.cs ExtractTranslatedStrings].
- `Localization.OverloadStrings(dict)` replaces the **values of static LocString fields** in assemblies registered with `Localization.RegisterForTranslation(type)`; it does not touch the `Strings` table. Push translated fields into the table afterwards (`CreateLocStringKeys` again, or `Strings.Add`) [code: AC/Localization.cs].
- A translation that changes the set of `{...}` parameters, adds `<link` tags or breaks link nesting is rejected and the English text stays (one log line "TRANSLATION ERROR!") [code: AC/Localization.cs ValidateTranslatedString].
- `Localization.GetLocale()` is `null` when the game runs in English (no language selected); use `Localization.GetCurrentLanguageCode()` for the code ("en", "zh_klei", "ko_klei", "ru_klei", or a translation mod's code) [code: AC/Localization.cs].
- Changing the language restarts the game, so loading translations once at startup is enough [code: AC/LanguageOptionsScreen.cs].
- Mods: text for your own UI under any key; text that the game looks up by convention under the game's key. Keep `.po` files in a subfolder (for example `translations/`), not in the mod root (see "Mod content flags").

## Types and files

| Type | File | Notes |
|---|---|---|
| `Strings` (static) | `FP/Strings.cs` | `Get(string)`, `Get(StringKey)`, `TryGet`, `HasKey`, `Add(params string[])` (use `Add(key, text)`), `GetMissingKeys`, `VisitEntries`, `PrintTable` |
| `StringTable` | `FP/StringTable.cs` | Backing store; keyed by `string.GetHashCode()` of the key |
| `StringKey` | `FP/StringKey.cs` | `{ String, Hash = str.GetHashCode() }`; cache one in a static to avoid rehashing |
| `StringEntry` | `FP/StringEntry.cs` | `.String`; implicit to `string` and (new) `ReadOnlySpan<char>` |
| `LocString` | `AC/LocString.cs` | `[Serializable]`, fields `_text`, `_key`. Implicit `string -> LocString`, `LocString -> string` (returns **`.text`**, the field's current value), `ToString()` returns **`Strings.Get(key)`** |
| `Localization` (static) | `AC/Localization.cs` | `Initialize`, `RegisterForTranslation`, `AddAssembly`, `OverloadStrings`, `LoadStringsFile`, `ExtractTranslatedStrings`, `GenerateStringsTemplate`, `GetLocale`, `GetCurrentLanguageCode`, `GetSelectedLanguageType`, `Fixup`, `IsRightToLeft`, `SwapToLocalizedFont` |
| `ModUtil.RegisterForTranslation(Type)` | `AC/ModUtil.cs` | `Localization.RegisterForTranslation` + `GenerateStringsTemplate` into `<mods folder>/strings_templates/<namespace lower>_template.pot` |
| `STRINGS.*` | `AC/STRINGS/*.cs` (namespace `STRINGS`) | `UI`, `BUILDING`, `BUILDINGS`, `CREATURES`, `DUPLICANTS`, `ELEMENTS`, `EQUIPMENT`, `ITEMS`, `MISC`, `RESEARCH`, `ROOMS`, `CODEX`, `LORE`, `WORLDS`, `SUBWORLDS`, `WORLD_TRAITS`, `CLUSTER_NAMES`, `COLONY_ACHIEVEMENTS`, `GAMEPLAY_EVENTS`, `INPUT`, `INPUT_BINDINGS`, `NAMEGEN`, `ROBOTS`, `SETITEMS`, `VIDEOS`, `BLUEPRINTS`, `SEARCH_TERMS`, `STICKERNAMES` |
| `LocText` | `AC/LocText.cs` | TMP text component; `key` field resolves through `Strings.Get` in `Awake` (see ui-screens-and-side-screens.md) |
| Game string files | `OxygenNotIncluded_Data/StreamingAssets/strings/` | `strings_template.pot` (English template, 4.4 MB), `strings_preinstalled_{ko,ru,zh}_klei.po`, icons, Klei's merge scripts |

## How the game fills the table (startup order)

From `Global.Awake` [code: AC/Global.cs Awake]:
1. `Localization.RegisterForTranslation(typeof(STRINGS.UI))`: registers namespace `STRINGS` of Assembly-CSharp (all root classes in it) and runs `CreateLocStringKeys` on them, so English is in the table from here on.
2. `modManager.Load(Content.DLL)`: mod assemblies load and their `UserMod2.OnLoad` runs (see mod-loading-and-packaging.md).
3. `modManager.Load(Content.Strings)`: for each mod with a `strings/` folder, every `strings/*.po` is read and passed to `Localization.OverloadStrings` (replaces LocString field values of registered assemblies; this is how string-replacement mods work) [code: AC/KMod/Mod.cs LoadStrings].
4. `Localization.Initialize()`: by `SelectedLanguageType` (KPlayerPrefs `SelectedLanguageType`/`SelectedLanguageCode`): `Preinstalled` loads `strings_preinstalled_<code>.po`; `UGC` loads the `strings.po` at the root of the chosen translation mod; `None` keeps English. Loading = `GetLocale(lines)` (from the `"Language:` header line), `OverloadStrings`, font swap [code: AC/Localization.cs Initialize, LoadTranslationFromLines; AC/LanguageOptionsScreen.cs GetLanguageFilename].
5. `modManager.Load(Content.Translation)`: `Mod.LoadTranslations()` returns false in this build (no-op) [code: AC/KMod/Mod.cs].

Later, `GlobalAssets.OnPrefabInit` runs `CreateLocStringKeys` on most `STRINGS` roots again (UI, INPUT, BUILDING.STATUSITEMS, BUILDING.DETAILS, CREATURES, DUPLICANTS, ITEMS, ELEMENTS, MISC, CODEX, ...), and `LegacyModMain.LoadBuildings` on `BUILDINGS.PREFABS` and `EQUIPMENT.PREFABS` (inside `Assets.CreatePrefabs`, right after `Db.Get()`), which copies the now-translated field values into the table [code: AC/GlobalAssets.cs, AC/LegacyModMain.cs, AC/Assets.cs CreatePrefabs]. Exact ordering of `GlobalAssets.OnPrefabInit` relative to `Db.Initialize` was not traced [inferred: status item strings must already be in the table when `Db` builds `BuildingStatusItems`, so GlobalAssets runs first].

Consequence for mods: anything added in `OnLoad` is in the table before `Db.Initialize` and before building configs run. Translated text only exists after step 4, i.e. after `OnLoad`.

## Recipe: plain English strings (no translation)

```csharp
public class MyMod : KMod.UserMod2 {
    public override void OnLoad(Harmony harmony) {
        base.OnLoad(harmony);
        Strings.Add("STRINGS.BUILDINGS.PREFABS.MYPUMP.NAME", UI.FormatAsLink("My Pump", "MYPUMP"));
        Strings.Add("STRINGS.BUILDINGS.PREFABS.MYPUMP.DESC", "Flavour text.");
        Strings.Add("STRINGS.BUILDINGS.PREFABS.MYPUMP.EFFECT", "What it does.");
        Strings.Add("STRINGS.BUILDING.STATUSITEMS.MYSTATUS.NAME", "Doing a thing");
        Strings.Add("STRINGS.BUILDING.STATUSITEMS.MYSTATUS.TOOLTIP", "Tooltip for {0}");
    }
}
```

The building ID in the key is `PrefabID.ToUpper()` [code: AC/BuildingDef.cs]. For a status item created with `new StatusItem(id, "BUILDING", icon, ...)` the keys are `STRINGS.BUILDING.STATUSITEMS.<ID upper>.NAME/.TOOLTIP` and, if you call `AddNotification()` without texts, `.NOTIFICATION_NAME/.NOTIFICATION_TOOLTIP` [code: AC/StatusItem.cs].

## Recipe: LocString tree with translations

```csharp
namespace MyMod {
    public static class MYSTRINGS {                  // root class in namespace MyMod
        public static class BUILDINGS { public static class PREFABS { public static class MYPUMP {
            public static LocString NAME = UI.FormatAsLink("My Pump", "MYPUMP");
            public static LocString DESC = "Flavour text.";
            public static LocString EFFECT = "What it does.";
        } } }
        public static class UI { public static LocString OPTION_TITLE = "Pump speed"; }
    }
}

// OnLoad: register the namespace for translation (keys "MyMod.MYSTRINGS....") and get English in.
Localization.RegisterForTranslation(typeof(MYSTRINGS));
// Postfix on Localization.Initialize (runs after OnLoad, once the language is known):
static void Postfix() {
    string code = Localization.GetCurrentLanguageCode();          // "en" when no language selected
    string po = Path.Combine(modPath, "translations", code + ".po");
    if (File.Exists(po))
        Localization.OverloadStrings(Localization.LoadStringsFile(po, false));
    // Copy (possibly translated) field values into the table under the keys the game looks up:
    LocString.CreateLocStringKeys(typeof(MYSTRINGS.BUILDINGS), "STRINGS.");   // STRINGS.BUILDINGS.PREFABS.MYPUMP.NAME
    LocString.CreateLocStringKeys(typeof(MYSTRINGS.UI), "MyMod.MYSTRINGS.");
}
```

- The `.po` `msgctxt` must be the **registration path**: `<namespace>.<root class>.<nested>...<FIELD>` (here `MyMod.MYSTRINGS.BUILDINGS.PREFABS.MYPUMP.NAME`), because `OverloadStrings` walks registered assemblies by namespace [code: AC/Localization.cs OverloadStrings, CollectLocStringTreeRoots]. `ModUtil.RegisterForTranslation` also writes a matching `.pot` template you can hand to translators [code: AC/ModUtil.cs].
- `CreateLocStringKeys` re-keys each field (`SetKey`) to the path you pass; after that `ToString()` uses the new key. Calling it after `OverloadStrings` is what puts the translated text into `Strings` [code: AC/LocString.cs].
- Using a field as a string (`string s = MYSTRINGS.UI.OPTION_TITLE;`) returns the field's current text (translated after `OverloadStrings`); `.ToString()` goes through the table. Text captured into other objects before translation (status item names, `Db` resource names, cached strings in static initializers) stays English [inferred from the two conversion paths and StatusItem ctor].
- PLib offers the same flow as `new PLocalization().Register()` with `.po` files in `<mod>/translations/<code>.po`; it runs at its `Localization.Initialize` hook and then calls `Strings.Add(ls.key.String, ls.text)` for every LocString in your assembly [code: refs/fasttrack PLibDatabase/PLocalization.cs; PLib patches `Localization.Initialize`: report build10-options-and-release.md §3.2].
- Fast Track (MIT) uses `PLocalization.Register()` then `LocString.CreateLocStringKeys(typeof(FastTrackStrings.UI))` in `OnLoad` [code: refs/fasttrack FastTrack/FastTrackMod.cs].

## .po format as the game parses it

```
#. STRINGS.BUILDINGS.PREFABS.LIQUIDPUMP.NAME
msgctxt "STRINGS.BUILDINGS.PREFABS.LIQUIDPUMP.NAME"
msgid "<link=\"LIQUIDPUMP\">Liquid Pump</link>"
msgstr "<link=\"LIQUIDPUMP\">Насос для жидкости</link>"
```

- One entry per block; a blank line resets the parser. Lines must **start** with `msgctxt`/`msgstr` (no indentation); continuation lines start with `"` and are concatenated. Escapes handled: `\n`, `\"`; also `<color=^p` -> `<color=#` and curly quotes inside `<style=...>` [code: AC/Localization.cs GetParameter, FixupString].
- UTF-8. Header line `"Language: xx\n"` sets the locale for full language files; mod `.po` files loaded through `LoadStringsFile` do not need a header.
- `Localization.GenerateStringsTemplate(Type, folder)` writes `msgctxt`/`msgid` pairs sorted by key, escaping quotes/newlines and replacing typographic quotes and ellipsis [code: AC/Localization.cs WriteStringsTemplate].

## Markup in strings

- Links: `UI.FormatAsLink(text, linkID)` -> `<link="LINKID">text</link>`; the id is upper-cased and underscores removed (`CodexCache.FormatLinkID`), the text is stripped of existing link markup [code: AC/STRINGS/UI.cs FormatAsLink, AC/CodexCache.cs]. Link ids point at codex entries; `LocText` with `AllowLinks` styles them (`<b><style="KLink">`) and makes them clickable [code: AC/LocText.cs]. `UI.StripLinkFormatting`, `UI.ExtractLinkID` exist.
- Other helpers in `STRINGS.UI`: `FormatAsKeyWord`, `FormatAsPositiveModifier`, `FormatAsNegativeModifier`, `FormatAsPositiveRate`, `FormatAsNegativeRate`, `FormatAsHotkey(string)`, `FormatAsHotKey(Action)` (emits `{Hotkey/<Action>}`), `FormatAsTool`, `FormatAsBuildMenuTab`, `FormatAsOverlay`, `FormatAsManagementMenu`, `FormatAsAutomationState`, `FormatAsCaps`, `CLICK(ClickType)` [code: AC/STRINGS/UI.cs].
- `{Hotkey/<Action>}` and `(ClickType/<name>)` tokens are replaced at display time by `LocText.ParseText` with the current binding / "click" vs "press" wording [code: AC/LocText.cs].
- Parameters: `{0}`, `{1}` for `string.Format`, and named tokens like `{Temp}` that game code `Replace`s. Translations must keep the same set of `{...}` tokens or are rejected [code: AC/Localization.cs AreParametersPreserved].
- Right-to-left languages: `Localization.Fixup(text)` reverses text when `IsRightToLeft`; `LocText.Awake` applies it [code: AC/Localization.cs, AC/LocText.cs].

## Mod content flags (strings and translations)

From the mod scanner [code: AC/KMod/Mod.cs ScanContentFromSource, AddDirectory, AddFile]:
- A folder named `strings` in the mod content root flags `Content.Strings`; its `*.po` files are applied with `OverloadStrings` at startup for every language (override text of registered assemblies, including the game's `STRINGS`).
- Any `.po` file directly in the content root flags `Content.Translation`. A mod whose only content is Translation (`Mod.HasOnlyTranslationContent()`) is treated as a language pack: it is hidden from the Mods screen list and its root `strings.po` is what the language screen loads [code: AC/KMod/Mod.cs HasOnlyTranslationContent; AC/ModsScreen.cs; AC/LanguageOptionsScreen.cs]. Put a code mod's translation files in a subfolder.
- Strings/Translation content is boot content: changing it needs a restart (it cannot be unloaded) [code: AC/KMod/Mod.cs Unload assert].

## Pitfalls

- `MISSING.STRINGS.X` on screen = key not in the table at lookup time (typo, wrong upper-casing of the ID, or registered too late).
- Status item, `Db` resource and similar names are copied at construction; adding or translating strings afterwards does not change them [code: AC/StatusItem.cs ctor via `Resource(id, name)`].
- `LocString` fields must be `static`; instance fields are skipped with a dev log error [code: AC/LocString.cs].
- `CreateLocStringKeys` uses `type.Name`, not the full name: two nested classes with the same name under different parents are fine, but your root class name becomes part of the key unless you pass a parent path that already ends at the level you want.
- `StringTable` keys are full-string hashes; `Strings.Get` on a long dynamic key allocates a `StringKey` and hashes the string each call. Cache `StringKey` or the resolved text in hot UI code.
- `LocText.text`/`SetText` runs `ParseText` (and on 744825 two regexes per call) [report: build3-panels-and-verify.md §A.1, 744825]; U60 skips the regexes when no token is present (see Changed in U60).

## Seen converting a large mod (2026-11-26)

- `cond ? MyText.X : null` (and `? null : MyText.X`) has the type `LocString`; the null then goes through
  `LocString -> string`, which reads `.text` and throws `NullReferenceException` in `LocString.op_Implicit`. A const string
  used the same way was fine, so this appears only after converting. Cast the text branch: `cond ? (string)MyText.X : null`.
  The compiler does not warn; search statements for a LocString branch beside a `null` branch.
- Overloads taking `object` (`StringBuilder.Append`, `string.Format` arguments, `+` with a string) call
  `LocString.ToString()`, which is `Strings.Get(key)`: correct only if the key is registered and the table holds the
  current (translated) text. Push each translated value into the table too, not just into the field.
- `string.ToUpperInvariant()`, `.Split(...)`, `.Length` do not exist on `LocString`: cast first.
- `OverloadStrings` replaces the field's object (`fieldInfo.SetValue(null, new LocString(...))`): a reference to the old
  `LocString` kept elsewhere (a struct field, a list, a delegate's captured value) stays English. Hold a `Func<string>` or
  read the static field each time.
- `static readonly LocString` fields cannot be reliably replaced by reflection; use plain `static`.
- Code that type-loads game assemblies outside the game (a template generator) must run on CoreCLR (.NET 6+): .NET
  Framework 4.8 refuses types implementing the game's interfaces with default interface methods
  (`TypeLoadException: non-abstract, non-.cctor method in an interface`).

## Changed in U60

Compared `Localization`, `LocString`, `Strings`, `StringEntry`, `ModUtil`, `LocText` with `AC@744825`:
- `LocString` and `StringEntry` gained implicit conversions to `ReadOnlySpan<char>` (used by new span-based UI setters such as `LocText.SetContent` and `CollapsibleDetailContentPanel` overloads) [code: AC/LocString.cs, FP/StringEntry.cs].
- `Strings.GetMissingKeys(List<string>)` and the invalid-key set are new [code: FP/Strings.cs].
- `Localization.ValidateTranslatedString` is a new public method returning `TranslationError` (`None`, `MismatchedParameters`, `TooManyLinks`, `MismatchedLinkTags`); the checks are the same three as on 744825, only refactored [code: both trees].
- `LocText.ParseText(string)` returning `string` became `bool ParseText(string input, out string output)` plus `ParseTextWillModify(ReadOnlySpan<char>)`; regexes now run only if `{Hotkey/` or `(ClickType/` is present. Mods calling or patching `ParseText` must be rebuilt [code: AC/LocText.cs; code@744825: LocText.cs:225; report: u60-port-1.md §2.2].

## Not investigated

- Exact order of `GlobalAssets.OnPrefabInit` vs `Db.Initialize` (inferred above).
- How translation mods (UGC languages) are downloaded/updated through Steam (`LanguageOptionsScreen`) beyond the file name.
- Codex text (`CODEX` strings and `StreamingAssets/codex` YAML) and how codex entries are localised.
- Whether the `Content.Translation` flag on a mixed DLL + root-`.po` mod changes anything visible (only the language-pack case was read).

## Sources

- U60: `FP/Strings.cs`, `FP/StringTable.cs`, `FP/StringKey.cs`, `FP/StringEntry.cs`, `AC/LocString.cs`, `AC/Localization.cs`, `AC/ModUtil.cs`, `AC/Global.cs` (Awake), `AC/GlobalAssets.cs`, `AC/LegacyModMain.cs`, `AC/Assets.cs`, `AC/KMod/Mod.cs` (LoadStrings, content scan), `AC/LanguageOptionsScreen.cs`, `AC/InitializeCheck.cs`, `AC/BuildingDef.cs`, `AC/StatusItem.cs`, `AC/LocText.cs`, `AC/CodexCache.cs`, `AC/STRINGS/UI.cs`, `AC/STRINGS/BUILDINGS.cs`.
- 744825: `Localization.cs`, `LocString.cs`, `LocText.cs`, `Strings.cs`.
- Game files: `StreamingAssets/strings/strings_preinstalled_ru_klei.po` (format sample), folder listing.
- Peter Han's ONIMods (MIT, github.com/peterhaneve/ONIMods): `PLibDatabase/PLocalization.cs`, `FastTrack/FastTrackMod.cs`; the same PLib code compiled into a mod (`ThirdParty/PLib/Core/PLibLocalization.cs`); the retired performance mod's `Settings/OptionsScreen.cs` (`Strings.Add` for option titles); reports `build10-options-and-release.md` §3.2, `build3-panels-and-verify.md` §A.1, `u60-port-1.md` §2.2.
