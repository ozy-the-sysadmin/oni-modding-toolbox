# Community libraries

Build: U60-763325 (public_testing, buildid 26714353). Verified: 2026-11-17. Confidence: medium-high (PLib source read in the ONIMods tree, version 4.25.0.0; PLib run on U60-763612 in the test mod on 2026-11-18, where its bootstrap failed and was worked around; the `PScrollPane` wheel trap added the same evening; PLib UI in a colony and the Airlock Door dependence 2026-11-19; other libraries only from listings).
Read this when: you want an options screen, custom UI, translations, key bindings, buildings or lights without writing the plumbing, or you need to know a library's licence and how to ship it.
Related: project-setup-and-harmony.md, mod-loading-and-packaging.md, ui-screens-and-side-screens.md, strings-and-localisation.md, db-configs-and-buildings.md.

## Summary

- **PLib** (Peter Han) is the standard ONI modding library. Licence **MIT** (repo `github.com/peterhaneve/ONIMods`,
  `LICENSE`: "Copyright (c) 2024 Peter Han"; images in that repo are CC BY-NC-SA 4.0). Keep the MIT notice when you embed it.
  [code: refs/fasttrack/ONIMods-FastTrackBeta/LICENSE; measured: reports/workshop-inventory.md section 4]
- Version used here: **4.25.0.0** (source compiled into the mod, see "How to embed PLib" below). Get it from NuGet
  (package `PLib`, full library only), the GitHub releases, or source. [web: https://github.com/peterhaneve/ONIMods/blob/main/PLib/README.md, unverified]
- **Ship PLib inside your DLL.** The game loads every top-level `*.dll` in your mod folder as a separate mod assembly,
  so do not drop `PLibCore.dll` etc. next to your DLL. Merge with ILRepack (what PLib's author does) or compile the
  PLib sources into your project (what the performance mod and the test mod do). [code: AC/KMod/DLLLoader.cs; measured: reports/build10-options-and-release.md section 2]
- Multiple mods carrying different PLib versions coexist: shared parts are "forwarded components"; only the newest
  version of each, among all loaded mods, is instantiated, through a registry `MonoBehaviour` on `Global.Instance`.
  [code: PLibCore/PRegistry.cs, PRegistryComponent.cs]
- Minimal use in `OnLoad`: `PUtil.InitLibrary(false); new POptions().RegisterOptions(this, typeof(MyOptions));`
  -> an "Options" button for your mod in the Mods screen (on U60 only with the bootstrap workaround below, PITFALLS #133).
- Logging: `PUtil.LogDebug` / `LogWarning` / `LogExcWarn` are safe; `PUtil.LogError` / `LogException` call
  `Debug.LogErrorFormat` and open the crash dialog (debugging-and-testing.md).
- Check any other mod's licence before copying code; many popular repos are MIT, some are "all rights reserved" or
  custom licences that forbid reuse (table below).

## PLib components

Assemblies / namespaces (`PeterHan.PLib.*`), from `refs/fasttrack/ONIMods-FastTrackBeta/PLib*/`:

| Component | Key types | What it gives you |
|---|---|---|
| Core (required) | `PUtil`, `PPatchManager`, `RunAt`, `PLibMethodAttribute`, `PLibPatchAttribute`, `PRegistry`, `PForwardedComponent`, `PPatchTools`, `PTranspilerTools`, `PDetours`, `PGameUtils`, `PStateMachines` | init, logging, timed patch registration, cross-mod registry, transpiler helpers, fast reflection detours |
| Options | `POptions`, `[ConfigFile]`, `[Option]`, `[Limit]`, `[RestartRequired]`, `[ModInfo]`, `[DynamicOption]`, `[RequireDLC]`, `IOptions`, `SingletonOptions<T>`, `*OptionsEntry` | JSON config file + Options dialog in the Mods screen |
| UI | `PDialog`, `PPanel`, `PGridPanel`, `PButton`, `PCheckBox`, `PLabel`, `PTextField`, `PSlider`, `PComboBox`, `PScrollPane`, `PUIElements`, `PUITuning` | build game-styled UI and side screens in code |
| Actions | `PActionManager`, `PAction`, `PKeyBinding`, `PToolMode` | rebindable key actions |
| Database | `PLocalization`, `PCodexManager`, `PColonyAchievement` | load `translations/*.po` from your mod, codex entries, achievements |
| Buildings | `PBuildingManager`, `PBuilding` | declarative building registration (strings, tech, plan screen) |
| Lighting | `PLightManager`, `ILightShape`, `PRayMode` | custom `Light2D` shapes |
| AVC | `PVersionCheck`, `SteamVersionChecker`, `JsonURLVersionChecker` | "mod outdated" warning; **uses the network** (URL checkers) |

- `PScrollPane` without a `BackColor` has no raycast graphic of its own: the mouse wheel then stops scrolling whenever a
  gap between rows is under the cursor (the event bubbles from the dialog background, an ancestor). Put a transparent
  `Image` (`raycastTarget` on) on the pane (PITFALLS #196) [measured: the test mod's embedded PLib copy, U60-763612,
  2026-11-18].

### Core: init, logging, timed patches

```csharp
public override void OnLoad(Harmony harmony) {
    base.OnLoad(harmony);
    PUtil.InitLibrary();                                   // true = log "[PLib] Mod X initialized, version Y"
    new PLocalization().Register();                         // translations/*.po next to the DLL (Database component)
    new POptions().RegisterOptions(this, typeof(MyOptions));
    new PPatchManager(harmony).RegisterPatchClass(typeof(MyMod));   // scans [PLibMethod]/[PLibPatch]
}

[PLibMethod(RunAt.AfterDbInit)]      // runs once Db is initialised
internal static void AfterDbInit(Harmony harmony) { /* Db.Get() is safe */ }

[PLibMethod(RunAt.OnStartGame)]
internal static void OnStartGame() { }
```

`RunAt` values (uint) [code: PLibCore/PatchManager/RunAt.cs]: Immediately 0, AfterModsLoad 1, BeforeDbInit 2,
AfterDbInit 3, InMainMenu 4, OnStartGame 5, OnEndGame 6, AfterLayerableLoad 7, BeforeDbPostProcess 8,
AfterDbPostProcess 9, OnDetailsScreenInit 10. `[PLibPatch(RunAt.X, typeof(T), "Method")]` applies a Harmony patch
only at that moment (useful for targets in types that must not be touched early). The Fast Track mod uses exactly this
set of calls [code: FastTrack/FastTrackMod.cs OnLoad lines ~203-208].

`PRegistry.PutData(key, value)` / `PRegistry.GetData<T>(key)`: a process-wide dictionary shared by all PLib mods
(flags such as "Bugs.MassStringsReadOnly" that one mod sets for others). [code: FastTrack/FastTrackMod.cs]

### Options: config file and dialog

```csharp
[ConfigFile(SharedConfigLocation: true)]   // mods/config/<AssemblyName>/config.json: survives Workshop updates
[RestartRequired]                           // dialog offers restart after OK
[JsonObject(MemberSerialization.OptIn)]
[ModInfo("https://github.com/me/mymod")]
public sealed class MyOptions : SingletonOptions<MyOptions> {
    [Option("Enable fast thing", "Tooltip text", "General")]
    [JsonProperty] public bool Fast { get; set; } = true;

    [Option("Interval (s)", "How often", "General"), Limit(1, 60)]
    [JsonProperty] public int Interval { get; set; } = 5;
}
// read anywhere: MyOptions.Instance.Fast   (POptions.ReadSettings<T>() under the hood)
```

- Path: `POptions.GetConfigFilePath(type)`: shared location `KMod.Manager.GetDirectory()/config/<assembly name>/`
  when `UseSharedConfigLocation`, else the mod folder; file name `config.json` (`POptions.CONFIG_FILE_NAME`).
  [code: PLibOptions/POptions.cs GetConfigPath]
- Mod-folder config is wiped by every Workshop update; use the shared location for published mods.
  [measured: reports/build10-options-and-release.md section 5]
- `Option` titles/tooltips may be `STRINGS.*` keys (resolved through the string table) or literal text.
- `IOptions.OnOptionsChanged()` is called after the file is written; `CreateOptions()` adds dynamic entries.
- Version your config (Fast Track: `ConfigVersion` + `CURRENT_CONFIG_VERSION`, rewrite defaults when older) so changed
  defaults reach existing users. [code: FastTrack/FastTrackOptions.cs Instance]
- `POptions.ShowDialog(typeof(MyOptions), onClose)` opens the dialog from your own UI.
- Hiding an option on a condition: any attribute on the property that implements `IRequireFilter` (`bool Filter()`)
  is asked when the dialog is built; false leaves the entry out. PLib ships `RequireDLC`, `RequireMod` and
  `RequireVersion`; a mod can write its own (for example a Windows-only filter on `Application.platform`). The value
  stays in the config file. [code: PLibOptions/OptionsEntry.cs, IRequireFilter.cs]
- Data that is not a dialog entry (a list edited in game, remembered positions) can live in the same class as a
  `[JsonProperty]` without `[Option]`; save it with `POptions.WriteSettings(instance)`.
- PLib's restart prompt calls the game's `modManager.Save()` then restarts. [code: PLibCore/PGameUtils.cs]
- An enum option lists its choices in `Enum.GetValues` order, i.e. by numeric value, not declaration order: an enum
  whose values are meaningful numbers (`AtEverySave = 0, OnlyWhenNeeded = 700`) shows the 0 choice first whatever the
  default. Pick the numbers for the order you want, or map them. [code: PLibOptions/SelectOneOptionsEntry.cs ctor;
  seen: sessionU-gc-load-end.md, the performance mod 0.14.2]

### Side effects of carrying PLib

Applied once per process by the newest PLib copy [measured: reports/build10-options-and-release.md section 3.2]:
patches on `KMod.Mod.PostLoad` (bootstrap), `ModsScreen.BuildDisplay` (Options button), `Localization.Initialize`,
`Debug.LogFormat`, two `TMP_InputField` methods. Account for these if your mod patches the same methods.

### PLib on U60 (seen in game, 2026-11-18, U60-763612)

- **The bootstrap does not run on U60: no PLib mod gets an Options button.** The registry instantiates its shared
  components (POptions, PBuildingManager, PVersionCheck, PLocalization, ...) from a Harmony prefix on
  `KMod.Mod.PostLoad`; the prefix is installed but does not run when `Manager.Load` calls `PostLoad` (most likely
  inlined; a direct call does run it). Workaround (the test mod `Core\PLibBootstrapFix.cs`): a prefix on
  `KMod.DLLLoader.PostLoadDLLs` that finds the `PRegistryComponent` on `Global.Instance.gameObject` and invokes its
  private static `ApplyLatest` once if `instantiated` is false; it is idempotent and also starts the shared components
  of every other PLib mod (PITFALLS #133). Any mod that ships PLib and wants its Options button needs this until PLib or
  the game changes. Side effect seen on the owner's install: the Airlock Door mod's two doors appear in the build menu
  and research tree only while the test mod (with this fix) is loaded; without it they are in neither (Harmony: 1 vs 14 PLib
  patches), so that mod silently depends on another mod running PLib's registry [seen: batch 10].
- Option tooltips are one unwrapped line by default (`ToolTip.SizingSetting = DynamicWidthNoWrap`, PITFALLS #135);
  the test mod wraps them in its PLib copy (`PUIElements.cs`).
- `PTextField.OnTextChanged` fires only at the end of an edit; for per-keystroke filtering add a listener to the built
  `TMP_InputField.onValueChanged`. A field deactivated mid-edit leaves its `PTextFieldEvents` screen "editing" and
  swallowing keys: destroy such a field rather than hiding it (PITFALLS #179) [code: PLib UI/PTextFieldEvents.cs].
- A `PDialog` over the game's Duplicant selection screens needs `SortKey > 100` (they use `KModalScreen` 100; PLib's
  own options dialog uses 150) [code: AC/KModalScreen.cs, PLib UI/PDialog.cs].
- In a colony (the test mod's copy, 2026-11-19): a `PDialog` is a plain `KScreen` with `ConsumeMouseScroll` false: set it
  true before `Activate()` or the wheel over the dialog also zooms the camera [seen: batch 11b]; Escape closes a
  SortKey-100 dialog without opening the pause menu. `PLabel` / `PCheckBox` with an empty `Text` build no text child
  (give " " to set it later). `GameObject.SetParent(GameObject)` is in `PeterHan.PLib.Core` (extension methods), not
  `PeterHan.PLib.UI`.

### Replacing PLib's options dialog with your own screen (the test mod, 2026-11-20; compiled, not yet run)

- The Mods screen's Options button is made by whichever PLib copy runs the registry, but its click lands in the
  mod's own `POptions.Process(0, OpenDialogArgs)` (through `ModOptionsHandler`), which builds `OptionsDialog`. A
  Harmony prefix on your copy's `POptions.Process` that reads `OptionsType` by name (`PPatchTools.TryGetPropertyValue`,
  as PLib does: the args object may come from another copy) and returns false after opening your screen replaces the
  dialog for your mod only; returning true falls back to PLib's dialog [code: PLib Options/POptions.cs Process,
  ModOptionsHandler.ShowDialog].
- To stay byte-compatible with what PLib wrote, read with `POptions.ReadSettings(POptions.GetConfigFilePath(type), type)`,
  write with `POptions.WriteSettings(obj, path, ConfigFileAttribute.IndentOutput)` and then call
  `IOptions.OnOptionsChanged()` on the written object: that is exactly PLib's OK path. PLib's Reset replaces the whole
  object, so non-[Option] `[JsonProperty]` data (lists edited in game) is lost on Reset+OK in PLib's own dialog
  [code: PLib Options/OptionsDialog.cs OnResetConfig, WriteOptions].
- `[RestartRequired]` on a single property works in PLib 4.25 (compares old and new with `Equals`); the prompt is
  `PUIElements.ShowConfirmDialog(null, PLibStrings.RESTART_REQUIRED, () => { PGameUtils.SaveMods(); App.instance.Restart(); },
  null, RESTART_OK, RESTART_CANCEL)`. From the pause menu this restarts without saving the colony.
- PLib box layouts give each child `min + share of (preferred - min)` when the panel is too small. A `PScrollPane`
  reports its whole content as preferred height and 0 as min, and a wrapping `LocText` reports min 0, so in a vertical
  column with a long scroll list the text rows above and below it are squashed to almost nothing. Override with a
  `LayoutElement` on the pane (or its panel), `layoutPriority = 2`, small `preferredHeight`, `flexibleHeight = 1`
  (`PUIUtils.CalcSizes` takes the highest priority) [code: PLib UI/BoxLayoutGroup.cs DoLayoutLinear, PUIUtils.CalcSizes;
  inferred, not seen].
- Wrapped text inside PLib layouts: a `LocText` (via `PUIElements.AddLocText`) with a style whose
  `enableWordWrapping = true` plus a `LayoutElement` (`preferredWidth` small, `flexibleWidth = 1`, `minWidth = 0`); the
  width is set in the horizontal pass before TMP is asked for its height [inferred from Unity's layout order, not seen].

## How to embed PLib

Option 1, ILRepack (PLib author's method) [code: refs/fasttrack/ONIMods-FastTrackBeta/Directory.Build.props, .targets]:
- `PackageReference ILRepack.Lib.MSBuild.Task` (2.0.40 in that tree), reference PLib (NuGet or project refs), and an
  `ILRepack` target after Build with `InputAssemblies` = your DLL + `PLib*.dll`, `Internalize="true"` (so your copy's
  public types do not clash with other mods'), `LibraryPath="$(GameFolder)"`, output over `$(TargetPath)`.
- Turn off Copy Local for game and Unity DLLs; never merge Unity or game assemblies.
  [web: PLib README, unverified]

Option 2, compile the sources in (first done in the research project's performance mod, build 10,
and reused since in the test mod) [measured: reports/build10-options-and-release.md section 2]:
- Copy `PLibCore`, `PLibUI`, `PLibOptions` sources (115 files) into `ThirdParty/PLib/`, keep each MIT header.
- Embed PLib's translations under the names PLib looks up:
  `<EmbeddedResource Include="ThirdParty\PLib\Core\translations\*.po" LogicalName="PeterHan.PLib.Core.PLibStrings.%(Filename)%(Extension)" />`
  and `<None Remove="ThirdParty\**\*.po" />` (a loose top-level `.po` would also mis-flag the mod, see mod-loading-and-packaging.md).
- Provide `PVersion.cs` (normally generated by PLib's build: `public const string VERSION = "4.25.0.0";`).
- Extra references needed by PLib UI/Options: `FMODUnity`, `UnityEngine.InputLegacyModule`,
  `UnityEngine.TextCoreFontEngineModule`, `Unity.TextMeshPro`, `UnityEngine.UI`, `UnityEngine.UIModule`,
  `UnityEngine.ImageConversionModule`, `Newtonsoft.Json`.
- With Publicizer on game assemblies, add `DoNotPublicize` for `KMonoBehaviour.OnPrefabInit`, `KScreen.OnSpawn`,
  `KScreen.OnDeactivate`, `KScreen.OnCleanUp`, `KSlider.onDrag`, `KToggle.onValueChanged` (PLib overrides/uses them).
- Under net48, `ImageConversion.LoadImage` Unity 6 span overloads did not compile. Fix in `PLib UI/PUIUtils.cs`: look up
  `typeof(ImageConversion).GetMethod("LoadImage", new[] { typeof(Texture2D), typeof(byte[]), typeof(bool) })` on first
  use, cache it as a `Func<Texture2D, byte[], bool, bool>` via `Delegate.CreateDelegate`, and call that; a missing
  method then fails only the image load. Also `#pragma warning disable CS0168` there (exception variable unused outside
  DEBUG). Note such edits in the file's MIT header ("Modified for ...").
- Result: one DLL (709 KB for the performance mod). PLibAVC was left out because it uses the network.

Either way: add a THIRD-PARTY-NOTICES file with PLib's MIT text.

## Other libraries and reusable code

| Library / repo | What | Licence | Evidence |
|---|---|---|---|
| ONIMods (Peter Han): PLib, Fast Save, Stock Bug Fix, Fast Track (github.com/peterhaneve/ONIMods), DebugNotIncluded, SandboxTools, ~45 mods | reference implementations of almost every mod technique | MIT (code), CC BY-NC-SA 4.0 (images) | refs LICENSE; reports/workshop-inventory.md s4 |
| Harmony 2.4.2 (pardeike) | patching; shipped by the game in `Managed\0Harmony.dll` | MIT | reference only, never ship [web: https://github.com/pardeike/Harmony, unverified] |
| Krafs.Publicizer | build-time access to private members | MIT [web: https://github.com/krafs/Publicizer, unverified] | used by this project |
| `Lib.Harmony.Ref` (NuGet) | Harmony reference assembly for netstandard2.1 builds | - | ONIMods Directory.Build.props |
| Cairath ONI modding wiki and `Cairath.ONIMetadataFileGenerator` (NuGet) | guides; generates mod.yaml / mod_info.yaml at build | not checked | [web: https://github.com/Cairath/Oxygen-Not-Included-Modding/wiki, unverified] |
| O-n-y OxygenNotIncludedModTemplate | project template | not checked | [web: https://github.com/O-n-y/OxygenNotIncludedModTemplate, unverified] |
| Aze (Better Info Cards etc.) | UI mods, contains PLib | MIT per the raw LICENSE file (GitHub's API reports "Other"/NOASSERTION for it: read the file, not the API field) | reports/workshop-inventory.md s4 |
| Sanchozz, skairunner | gameplay mods | MIT | same |
| Jlib (LIghtJUNction) | PLib fork with perf helpers | MIT claimed | reports/perf-mod-techniques.md |
| ONI Perf, oni-gc-runtime (Salacious) | perf mods | MIT (3 fastLoad files Klei-derived, not MIT) | same |
| abyss7 OniFixes | perf fixes | Apache-2.0 | same |
| Sgt_Imalas mods | many popular mods | custom "ModRepository License v1.0": source-available; no reuse in a distributed project or redistribution of builds without written permission; also an excluded-person clause and **no AI-generated contributions** | reports/workshop-inventory.md s4 |
| Cairath/ONI-Mods (the mods, not the wiki) | gameplay/QoL mods | no licence (API null); Steam page forbids re-uploads without permission: ideas only | same |
| aki-art, Zonkeeh | content mods | no licence: ideas only | same |
| sgmasters/oni-mods ("Dupe Brain Boost" etc.), onimp/oni_multiplayer | perf / multiplayer | MIT (repo only; not mapped to Workshop items, code not read) | same (2026-11 survey) |
| Romen, oni-moono | perf / runtime replacement | all rights reserved: ideas only | same |
| Pholith, many others | - | no licence found: ideas only | same |
| PipLib (CynicalBusiness) | older library, last updated 2020 | not checked | workshop listing |

Rule from the project: never assume a mod without a licence can be copied; record attribution per ported file.
[measured: reports/workshop-inventory.md, reports/build10-options-and-release.md section 3.1]

### Fast Track: options that change gameplay, and defects (triage against 744825; re-check on U60)

Players report behaviour caused by Fast Track (Peter Han, MIT); check their Fast Track config before blaming your mod.
Options whose names do not say they change play (0.18.6): ChorePriorityMode=Normal (a dupe that finishes an errand
waits for its round-robin turn, ~45 frames = 3.5-4.5 game-s at speed 3, vs vanilla ~2 frames); ReduceColonyTracking
(report time sampled at 1 s, trackers 5x slower); RadiationOpts (emitters start at 4x intensity per ray and emit while
idle); ENetOpts (battery/transformer draw order, powered threshold and the wasted-energy report change); NoSplash (breath
CO2 placed at head level, deleted when submerged); CachePaths/FastReachability (reachability and errand costs lag up to
~6 s after digging or door changes); PickupOpts (new fetch destinations skipped on first evaluation); ParallelInventory
(critters missing from resource screens); MiscOpts (SuitMarker skips `UnreserveSuits()`); AnimOpts (layered anims lose
SyncTime); LoadOpts (other mods' `IGlobalAsyncLoader` never run); OptimizeDialogs (save-migration prompt never shown).
Defects seen: both idle-move reducers test `Random.Range(1,100) >= 96`, so they skip ~4 % of off-screen moves, not 95 %;
`PathCacher.SetValid` returns the record it just inserted to its pool (`==` written for `!=`), so pooled records alias;
several pieces are never called. Now done by vanilla: the `NavGrid.UpdateGraph` de-dup, `FindElementByName`,
StringBuilder pooling in GameUtil; on U60 `LocText.ParseText` already checks for `{Hotkey/` / `(ClickType/` before its
regex. Vanilla per-frame costs it targets: `ColonyAchievementTracker.RenderEveryTick` uses `Dictionary.ElementAt`;
`Components.Cmps<T>.GetWorldItems` allocates a list per call (~50 per frame through `TrackerTool`). Measured value of its
options: performance-and-threading.md. [report: reports/fasttrack-triage.md §1-5, 744825; reports/u60-port-2.md §3, U60]

Fast Track's net main-thread effect on 744825 was about zero: its gains were offset by joins on its own
`AsyncJobManager` (strictly FIFO, one job at a time, the main thread does not help, waits up to 5 s): `Game.Update`
exclusive 0.6 → 5.3 ms/gs, `World.LateUpdate` 1.6 → 5.8 (PickupOpts), `Game.StepTheSim` exclusive 9.8 → 18.2 (16
extra workers competing with SimDLL while the main thread waits in `PrepareGameData`). Fast Save 3.11-3.13
`BackgroundSave` keeps the whole object walk on the main thread, grows a 4 MB `MemoryStream` by doubling (vanilla
presizes to the last uncompressed size) and leaves manual and quit saves on the vanilla path; its `DelegateSave` writes
`long[]` fields wrongly. [report: fasttrack-triage.md §1-2, one run per configuration, 744825]

### Dupery and its content-mod format (checked 2026-11-20)

- Dupery (Barley, github.com/Barleytree/Dupery, MIT, "Copyright (c) 2021 Barley"; Workshop page marked NOT
  MAINTAINED, last update January 2023) is a framework: it edits the printable personality pool through JSON files and
  imports personalities and hairstyles from separate content mods. Maintained fork: Dupery Fixed (Sgt_Imalas, source
  in Sgt_Imalas-Oni-Mods/DuperyFixed under the "Sgt_Imalas ModRepository License v1.0", which forbids distributing
  compiled builds of derivatives without permission). Dupery's published mod.yaml has no `staticID` (the game's default
  id is then `2679326313.Steam`); Dupery Fixed's was not checked (default would be `3172734005.Steam`), so match by
  title too. Art in content mods belongs to their authors.
- Content mod (example: Barleytree/Example-Character-Mod, "Print Cassidy"): no DLL; `personalities.json` at the content
  root (required, marks the mod; Dupery also accepts any root file whose name contains `personalities.json`);
  `anim/assets/<name>/<name>.png, _anim.bytes, _build.bytes` (the game loads it as `<name>_kanim`); optional
  `strings/<lang>.po` with msgctxt `<ID>.NAME` / `<ID>.DESCRIPTION`. Build symbols `hair_<x>` and `hat_hair_<x>` become
  Hair / HatHair accessories whose id is the symbol name; a personality uses one with `"Hair": "hair_<x>"`. Dupery Fixed
  adds: `anim/dupery_anims` (when present, only anims under it are read), `dreamicons/dreamicon_<id>.png`, a `Model`
  field (`Minion`, `BionicMinion`, `AquaticMinion` from another mod), custom head shapes, eyes (with
  `anim_<eye>_blinks`), mouths (`anim_<mouth>_flap`), bodies and skins, and moves its own config files to
  `mods/config/DuperyConfigs` (`PERSONALITIES.json`, `OVERRIDE_PERSONALITIES.json`, `OVERRIDE.<staticID>.json`).
- personalities.json: object of `<ID>` -> { Name, Description (`{0}` = name), Gender (Female/Male/NB), PersonalityType,
  StressTrait, JoyTrait, StickerType, CongenitalTrait, Printable, StartingMinion, Randomize, HeadShape, Mouth (defaults
  to HeadShape), Eyes, Hair, Body, Neck, Belt, Cuff, Foot, Hand, Pelvis, Leg, ArmSkin, LegSkin, SpeechMouth, Model }.
  Numbers may be JSON numbers or numeric strings. [web: Dupery wiki "Mod Instruction Manual", "Custom Character Mods";
  Dupery Fixed wiki page; Example-Character-Mod tree; read 2026-11-20]
- The test mod's HairstyleContent reads this format with its own code (hairstyles and standard/Bionic personalities;
  not the custom non-hair parts or Randomize) and stands down when a Dupery is enabled.

## Changed in U60

- PLib 4.25.0.0 compiled into the performance mod against build 744825; whether it compiles and runs unchanged on U60 was not
  checked here (the project's U60 build failures were elsewhere: reports/u60-port-1.md Task 3.1 lists none in PLib files,
  so it compiled [inferred from that list]). PLib targets both `net48` and `netstandard2.1`.
- Peter Han's tree now builds mods for `netstandard2.1` with `Lib.Harmony.Ref` 2.4.2.

## Not investigated

- PLib UI layout API in depth (see ui-screens-and-side-screens.md for game UI); PLib Buildings/Lighting/Actions usage.
- PLib on U60 in game (Options dialog drawing, restart prompt); build10 report lists these as unverified even on 744825.
- NuGet package contents and the latest PLib version on GitHub.
- Licences of Cairath and Ony templates.

## Sources

- A copy of Peter Han's ONIMods repository (FastTrack beta branch, MIT; github.com/peterhaneve/ONIMods), read in the
  retired research project's `refs/fasttrack/ONIMods-FastTrackBeta/` (not kept; `refs/fasttrack/...` tags in this file
  mean that repository): `LICENSE`, `Directory.Build.props`, `Directory.Build.targets`,
  `PLibCore/PUtil.cs`, `PLibCore/PRegistry.cs`, `PLibCore/PRegistryComponent.cs`, `PLibCore/PatchManager/RunAt.cs`,
  `PLibCore/PatchManager/PLibMethodAttribute.cs`, `PLibPatchAttribute.cs`, `PLibCore/PGameUtils.cs`,
  `PLibOptions/POptions.cs`, `SingletonOptions.cs`, `IOptions.cs`, `ConfigFileAttribute.cs`, `OptionAttribute.cs`,
  `LimitAttribute.cs`, `PLibCore/PLibCore.csproj`, `FastTrack/FastTrackMod.cs`, `FastTrack/FastTrackOptions.cs`.
- PLib 4.25.0.0 release DLLs (file versions 4.25.0.0) and the performance mod's `PerfMod.csproj`, `PerfMod.cs` (retired;
  the embedding is reproduced in the test mod); `reports/build10-options-and-release.md`;
  `reports/workshop-inventory.md` (not kept);
  `reports/perf-mod-techniques.md`; `reports/u60-port-1.md`.
- Web: PLib README (github.com/peterhaneve/ONIMods/blob/main/PLib/README.md); Krafs.Publicizer README.
