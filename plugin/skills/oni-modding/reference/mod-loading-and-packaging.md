# Mod loading and packaging

Build: U60-763325 (public_testing, buildid 26714353). Verified: 2026-11-17; 2026-11-18 `mods.json` field semantics and
DLL loading re-check from install-shipping.md. 2026-11-19: "Per-feature toggles" (the test mod options audit; the in-game comparison ran the same day). Confidence: high (loader code read in full; Workshop upload steps are web-sourced).
Read this when: you need to know where a mod lives, what files it needs, when and in what order the game loads it, how DLC gating works, what happens when it crashes, or how to make an optional feature truly inert when off.
Related: project-setup-and-harmony.md, debugging-and-testing.md, community-libraries.md, strings-and-localisation.md, worlds-clusters-dlc.md.

## Summary

- A mod is a folder under `%USERPROFILE%\Documents\Klei\OxygenNotIncluded\mods\<Platform>\<id>\` where `<Platform>` is
  `Local`, `Dev` or `Steam`. Put your own work in `mods\Dev\<name>\` (crash-tolerant, verbose logging) or `mods\Local\<name>\`.
- **`mod_info.yaml` is mandatory** for any mod with a DLL (only a pure `.po` translation mod may omit it). Minimum:
  `minimumSupportedBuild: <int>`, `version: <string>`, `APIVersion: 2`. Without `APIVersion: 2` a mod that ships a DLL is
  refused ("OldAPI"). [code: AC/KMod/Mod.cs Mod.ScanContent]
- `mod.yaml` is optional: `title`, `description`, `staticID`. **Always set `staticID`**: it is the Harmony instance id,
  the key other mods use to detect you, and the default (`<folder>.<Platform>`, e.g. `MyMod.Local`) changes when the
  mod moves between Local, Dev and Steam. [code: AC/KMod/Label.cs Label.defaultStaticID; AC/KMod/DLLLoader.cs]
- DLC gating: `requiredDlcIds` / `forbiddenDlcIds` lists in `mod_info.yaml` (e.g. `- EXPANSION1_ID`). Omit both to run on
  base game and Spaced Out. `supportedContent` is deprecated but still translated. [code: AC/KMod/Mod.cs GetModInfoForFolder]
- DLLs load very early, in `Global.Awake`, before `Db`, before `Localization.Initialize`, before any save. Every
  top-level `*.dll` in the mod folder is loaded with `Assembly.LoadFrom`; each assembly may contain at most one
  `KMod.UserMod2` subclass. [code: AC/Global.cs Global.Awake; AC/KMod/DLLLoader.cs DLLLoader.LoadDLLs]
- Load order = order of the `mods` list in `mods\mods.json` (the order shown in the Mods screen, changed by dragging).
  `OnLoad` runs mod by mod in that order; `OnAllModsLoaded` runs afterwards for every mod.
- A new mod folder is discovered after DLL loading, is added **disabled**, and needs a restart to load.
- An exception during load, or a crash whose stack trace contains your assembly or a method you patched, disables
  your mod for the current DLC (except in `mods\Dev`). A crash mid-load puts the next boot in **mod safe mode** (no mods).
- Enabled state is per DLC context: `enabledForDlc` holds `""` (base game) and/or `"EXPANSION1_ID"`. Enabling a mod while
  playing Spaced Out does not enable it for the base game.

## Folder layout and distribution platforms

`KMod.Manager.GetDirectory()` = `Util.RootFolder()` + `mods/` (on Windows `Documents\Klei\OxygenNotIncluded\mods\`).
[code: AC/KMod/Manager.cs Manager.GetDirectory]

`Label.DistributionPlatform` (stored as an int in `mods.json`) [code: AC/KMod/Label.cs]:

| Value | Name | Folder | Notes |
|---|---|---|---|
| 0 | Local | `mods\Local\<folder>` | Your manual installs. `Mod.IsLocal` true. Auto-disabled on crash. |
| 1 | Steam | `mods\Steam\<workshopId>` | Copied there from the Steam Workshop download on install. |
| 2 | Epic | - | Exists in the enum; not investigated. |
| 3 | Rail | - | WeGame (China); not investigated. |
| 4 | Dev | `mods\Dev\<folder>` | `Mod.IsDev` true. Never auto-disabled on crash; extra `ModDevLog*` output; a dev mod disables mod safe mode; the crash dialog offers "continue". |

`Label.install_path` = `mods/<platform name>/<id>`; for Local/Dev the id is the folder name. Local and Dev folders are
scanned by `KMod.Local` (constructed twice in `Global.Awake`: `new Local("Local", ...)` and `new Local("Dev", ..., isDevFolder: true)`).
Steam mods arrive through `KMod.Steam` (a `SteamUGCService.IClient`) once the Steam platform initialises in `Global.Update`.
[code: AC/KMod/Local.cs; AC/KMod/Steam.cs; AC/Global.cs Global.Update]

A typical DLL mod folder:

```
mods/Dev/MyMod/
  mod.yaml            # title, description, staticID
  mod_info.yaml       # minimumSupportedBuild, version, APIVersion: 2, optional DLC lists
  MyMod.dll           # every top-level *.dll is loaded as a separate assembly
  preview.png         # optional; shown in the Mods screen (also Preview.png / PREVIEW.PNG)
  anim/<group>/<name>/  *.png, *_anim.bytes, *_build.bytes    -> registered as "<name>_kanim"
  strings/*.po        # overloads game strings at boot
  translations/*.po   # NOT scanned by the game; read by your own code or PLib (see pitfalls)
  elements/ templates/ worldgen/ codex/   # "layerable files": overlay the game's StreamingAssets
  archived_versions/<anyname>/mod_info.yaml (+ files)   # optional older builds of the mod
```

### Content flags (`KMod.Content`, [Flags] byte)

Detected by `Mod.ScanContentFromSource` from top-level names only [code: AC/KMod/Mod.cs AddDirectory, AddFile]:

| Flag | Value | Triggered by |
|---|---|---|
| LayerableFiles | 1 | directories `codex`, `elements`, `templates`, `worldgen` |
| Strings | 2 | directory `strings` |
| DLL | 4 | any top-level file ending `.dll` |
| Translation | 8 | any top-level file ending `.po` |
| Animation | 0x10 | directories `anim`, `buildingfacades` |

If no flag is found the mod is skipped ("No supported content"). Layerable files are applied by inserting the mod's
folder at index 0 of `FileSystem.file_sources`, so the last mod loaded wins for a given path. [code: AC/KMod/Mod.cs Mod.Load]
The inserted source is the whole mod folder (`KMod.Directory`: `AliasDirectory(root, root,
Application.streamingAssetsPath, isModded: true)`), so once mounted it also serves `dlc/<dir>/worldgen/...` and
`dlc/<dir>/templates/...`; a mod whose only content is under `dlc/` sets no flag and is not mounted
[code: AC/KMod/Directory.cs] (worlds-clusters-dlc.md).

## mod.yaml and mod_info.yaml

`mod.yaml` parses into `KMod.KModHeader { staticID, title, description }` [code: AC/KMod/KModUtil.cs KModUtil.GetHeader].
Missing values fall back to the folder name / Steam title / default static id.

`mod_info.yaml` parses into `Mod.PackagedModInfo` [code: AC/KMod/Mod.cs]:

| Key | Type | Meaning |
|---|---|---|
| `minimumSupportedBuild` | int | Lowest game build the mod supports. Used to choose among `archived_versions`. |
| `version` | string | Free-form, display/diagnostic. |
| `APIVersion` | int | Must be `2` for DLL mods (`Mod.MOD_API_VERSION = 2`, Harmony 2). `1` = Harmony 1 era, refused. |
| `requiredDlcIds` | string list | All must be active (upper-cased; unknown ids warn in Dev). |
| `forbiddenDlcIds` | string list | None may be active. |
| `supportedContent` | string | **Obsolete.** Only used when both lists are absent: contains `ALL` -> no restriction; contains `EXPANSION1_ID` -> required Spaced Out (unless `VANILLA_ID` also present); lacks `EXPANSION1_ID` -> forbids Spaced Out. |
| `lastWorkingBuild` | int | **Obsolete.** Copied to `minimumSupportedBuild` if that is 0; error logged for Dev mods. |

Unknown keys produce a log line `Recoverable parse error ... Found a property 'X' on a type 'KMod.Mod+PackagedModInfo'`
(warning, not a crash). [measured: Player.log of 2026-11-17, U60]

DLC ids (`DlcManager`, [code: FP/DlcManager.cs]): `""` (vanilla), `EXPANSION1_ID` (Spaced Out), `DLC2_ID`, `DLC3_ID`,
`DLC4_ID`, `DLC5_ID`, `COSMETIC1_ID`, `COSMETIC2_ID`. The check is `DlcManager.IsCorrectDlcSubscribed(IHasDlcRestrictions)`:
all required subscribed and enabled, none forbidden. See worlds-clusters-dlc.md for what each DLC changes.

Examples:

```yaml
# runs everywhere
minimumSupportedBuild: 763325
version: 1.0.0
APIVersion: 2
```
```yaml
# Spaced Out only
minimumSupportedBuild: 763325
version: 1.0.0
APIVersion: 2
requiredDlcIds:
  - EXPANSION1_ID
```

### archived_versions

`Mod.GetMostSuitableArchive` [code: AC/KMod/Mod.cs]:
1. Reads the root `mod_info.yaml` (if it is missing and the root has no `.po`, the mod is not loaded).
2. If there is no `archived_versions` folder (or it is empty), the root is used **if the DLC check passes**.
   `minimumSupportedBuild` is not compared to the game build on this path.
3. Otherwise the root plus each `archived_versions/<sub>/` with its own `mod_info.yaml` are candidates. Keep those that
   pass the DLC check and have `APIVersion` 2 or 0, drop those with `minimumSupportedBuild > 763325` (the build number is a
   compile-time constant in `Mod.cs`), and take the highest `minimumSupportedBuild`.
4. The winner's folder becomes `Mod.ContentPath` (`relative_root`), and only its top level is scanned for content.

Use this to keep a build for live and a build for a test branch in one Workshop item: put the newer build at the root
with `minimumSupportedBuild` = the newer build number, and the older one under `archived_versions/live/`. Peter Han's
build system writes `mod.yaml` to the root and `mod_info.yaml` plus DLL into `$(ArchivedVersionPath)`
[code: refs/fasttrack/ONIMods-FastTrackBeta/Directory.Build.targets CopyArtifactsToInstallFolder].

## mods.json (the mod database)

Path: `mods\mods.json`. Shape (`Manager.PersistentData`, Newtonsoft) [code: AC/KMod/Manager.cs]:

```json
{ "version": 1, "mod_load_in_progress": false,
  "mods": [ { "label": { "distribution_platform": 4, "id": "MyMod", "title": "My Mod", "version": 123456 },
              "status": 1, "enabled": true, "enabledForDlc": [ "EXPANSION1_ID" ],
              "crash_count": 0, "reinstall_path": null, "staticID": "Me.MyMod" } ] }
```

- `status` = `Mod.Status`: 0 NotInstalled, 1 Installed, 2 UninstallPending, 3 ReinstallPending, 4 CannotInstall, 5 Corrupted.
- `enabledForDlc` is the live switch. Key = `DlcManager.GetHighestActiveDlcId()`, which only returns `""` or
  `"EXPANSION1_ID"` (`RELEASE_ORDER`). Old files with only `enabled` are migrated to `enabledForDlc: [""]`.
  [code: AC/KMod/Mod.cs IsEnabledForActiveDlc; FP/DlcManager.cs GetHighestActiveDlcId]
- **`"enabled": false` does not mean disabled.** The legacy field is read only when `enabledForDlc` is missing; every
  entry the game writes today has `enabled: false`. An entry with `enabledForDlc: ["EXPANSION1_ID"]` loads on a Spaced
  Out install whatever `enabled` says (seen: three Workshop mods a brief called "disabled" loaded in every launch).
  To disable without the UI, set `enabledForDlc` to `[]`. [measured: reports/install-shipping.md §3 note;
  threaded-sim-route7-results.md §1, U60]
- `label.version` for a Local mod is `directoryName.GetHashCode()` (set by `KMod.Local.Subscribe`, with the runtime's
  string hash). A hand-written entry with a different value makes `Manager.Subscribe` mark the mod
  `ReinstallPending` and ask for a restart. The project computed it with the same algorithm and checked it against a
  value the game had written (`McProbe` → -45260672). [report: reports/install-shipping.md §3, code read there]
- A Local mod with an existing enabled entry loads at boot step 4 (below), before the Local folder is scanned at step 6,
  so it runs from the first start without a restart prompt. [measured: reports/install-shipping.md §2-3, U60]
- A mod whose folder is gone is dropped from the file by `Manager.Sanitize` at the next start. [report:
  reports/install-shipping.md §5]
- `crash_count` is clamped to 0..3 (`Mod.MAX_CRASH_COUNT`).
- Entries are matched by `distribution_platform` + `id` (`Label.Match`).
- To enable a dev mod without the UI, edit this file **while the game is closed**: add the current DLC key to its
  `enabledForDlc`. The project does this for its probe [measured: FINDINGS.md section 8, 744825].
- The list order is the load order. `Manager.Reinsert` (drag in `ModsScreen`) reorders it.

## Boot sequence (main thread, `Global.Awake`)

[code: AC/Global.cs Global.Awake, lines ~341-384]

1. `FileSystem.Initialize()`, state-machine singletons, `Localization.RegisterForTranslation(typeof(UI))`.
2. `modManager = new KMod.Manager(); modManager.LoadModDBAndInitialize();` reads `mods.json`, handles pending
   uninstall/reinstall, calls `Mod.ScanContent()` on every known mod, decides safe mode.
3. `SetModLoadingInProgress(true)` (writes `mod_load_in_progress: true` to mods.json).
4. `modManager.Load(Content.DLL)`: for each enabled mod in list order, `DLLLoader.LoadDLLs` -> `OnLoad`. Then for each
   enabled mod `PostLoad` -> `OnAllModsLoaded(harmony, mods)`. `Manager.Load` is compiled before any mod's `OnLoad`
   runs, so a mod's prefix on the tiny `Mod.PostLoad` did not run from it on U60 (PLib's bootstrap; PITFALLS #133,
   inlining inferred) [measured: the test mod, U60-763612, 2026-11-18]; patch `DLLLoader.PostLoadDLLs` instead.
5. `Load(Content.Strings)`, `KSerialization.Manager.Initialize()`, input, audio, animation singletons,
   `Localization.Initialize()`, `Load(Content.Translation)`.
6. **Now** `Local("Local")` and `Local("Dev")` scan their folders and `Subscribe` each one. A folder not yet in mods.json
   is added with status Installed and **no** `enabledForDlc`, i.e. disabled.
7. `Load(Content.LayerableFiles)`, worldgen settings load. Animation content loads later from `Assets` (`AC/Assets.cs`).
8. Later, `MainMenu.OnSpawn` calls `modManager.Report(...)` (dialogs), then `SetModLoadingInProgress(false)`
   [code: AC/MainMenu.cs ~389]. `Db.Initialize`, entity configs and everything game-side happen after step 4, so `OnLoad`
   must not touch `Db.Get()`, `Assets`, `Game.Instance` or strings; patch the methods that create them instead (see
   project-setup-and-harmony.md "Patch timing").

## DLL loading details (`KMod.DLLLoader.LoadDLLs`)

[code: AC/KMod/DLLLoader.cs]
- Enumerates `DirectoryInfo(ContentPath).GetFiles()` (top level only), files ending `.dll` not starting with `._`.
- `Assembly.LoadFrom(path)` for each; then `assembly.GetTypes()` (a missing dependency throws here and fails the mod).
- For each assembly: find types assignable to `UserMod2`; more than one -> `Debug.LogError(...)`, abort (counts as a load
  failure). None -> a plain `UserMod2` is created, whose `OnLoad` is `harmony.PatchAll(assembly)`.
- Sets `userMod.assembly`, `userMod.path` (= ContentPath), `userMod.mod` (the `KMod.Mod`).
- One `new Harmony(staticID)` per mod (shared by all its assemblies); calls each `OnLoad(harmony)`.
- Records `patched_methods` = methods whose patch owners include the mod's staticID. The crash reporter uses this list.
- Any exception: `DebugUtil.LogException(...)` (an error log line, which also triggers the crash dialog, see
  debugging-and-testing.md) and `null` returned -> mod marked crashed.
- `ModLoader.dll` in `Managed\` (if present) is invoked once as an alternative loader (`DLLLoader.LoadUserModLoaderDLL`);
  normal installs log "Using builtin mod system."

Consequence: a helper DLL shipped next to your mod (e.g. an unmerged PLib) is loaded as its own assembly and gets the
default `UserMod2` (PatchAll on it). Merge dependencies into one DLL (ILRepack) or compile their source in
(community-libraries.md).

Settled from the code (2026-11-17; this contradicts a comment in the research project's the performance mod csproj and reports/build10 that a
separate library DLL "would not load as a separate assembly") [code: AC/KMod/DLLLoader.cs LoadDLLs, AC/KMod/Mod.cs
Load, GetMostSuitableArchive]:
- Only the **chosen content folder** is scanned: `ContentPath = install_path + relative_root`, where `relative_root`
  is `""` or `archived_versions/<folder>` as picked by `GetMostSuitableArchive`. Root DLLs are ignored when an
  archived version wins, and the reverse.
- In that folder, **every** top-level `*.dll` is `Assembly.LoadFrom`-ed in file-system order, and every assembly gets
  `OnLoad` (default: `PatchAll(assembly)`) with the mod's one shared `Harmony` instance. Subfolders are not scanned.
- A native or non-.NET DLL (`BadImageFormatException`) or a DLL with an unresolvable dependency (`GetTypes` ->
  `ReflectionTypeLoadException`) fails the **whole mod** (logged via `DebugUtil.LogException`, mod marked crashed).
  Native helpers must be loaded by your own code from a subfolder.
- Re-read in `DLLLoader.LoadDLLs` for the project's shipping check (2026-11-17): every `*.dll` except `._*` files goes
  through `Assembly.LoadFrom`, and two `UserMod2` classes in one assembly abort the load. The project's install script
  therefore refuses to install into a folder that already holds another DLL. [report: reports/install-shipping.md §1]

**A mod cannot patch `Global.Awake` or anything that runs before mods load.** Mod DLLs are loaded from inside
`Global.Awake` (a MonoBehaviour in Assembly-CSharp), so Assembly-CSharp and firstpass are already loaded and Awake is
mid-execution when `OnLoad` runs; a Harmony detour affects only later calls, and `Global` is a singleton whose Awake
does not run again. A mod can patch what Awake calls **after** `Load(Content.DLL)` returns (`KSerialization.Manager.Initialize`,
`Localization.Initialize`, input/audio/anim setup, later content loads) and everything later. Rewriting game
assemblies before they load needs an out-of-process step (a Doorstop-style preloader or on-disk rewrite), which cannot
ship through the Workshop. Process-wide runtime settings that must exist before Mono starts (`MONO_INLINELIMIT`,
`MONO_ARGUMENTS`) need the same kind of step; the project's `version.dll` pre-loader is described in
mono-runtime-and-jit.md §4. The only in-game early hook is `Managed\ModLoader.dll` (`DLLLoader.LoadUserModLoaderDLL`),
an install-folder file. [code: AC/Global.cs Awake, AC/KMod/Manager.cs Load; reports/threaded-sim-feasibility.md §4.1]

`UserMod2` [code: AC/KMod/UserMod2.cs]:

```csharp
public class MyMod : KMod.UserMod2 {
    public override void OnLoad(Harmony harmony) {
        base.OnLoad(harmony);            // = harmony.PatchAll(assembly); omit if you patch manually
        // mod.ContentPath, mod.staticID, path, assembly are available here
    }
    public override void OnAllModsLoaded(Harmony harmony, IReadOnlyList<KMod.Mod> mods) {
        foreach (var m in mods)
            if (m.IsEnabledForActiveDlc() && m.staticID == "PeterHan.FastTrack") { /* adapt */ }
    }
}
```

## Load failure, crash handling, auto-disable

| Situation | What the game does | Evidence |
|---|---|---|
| Exception thrown in `OnLoad` / `GetTypes` | Error logged, `loaded_mod_data` null; after the pass `Manager.Load` sees `loaded_content != available_content`, calls `Mod.SetCrashed()` (crash_count+1; non-Dev -> disabled for active DLC), adds `LoadError`/`Deactivated` events; main menu shows "load failure, restart?" | AC/KMod/Manager.cs Manager.Load, LoadFailureDialog |
| Exception in `OnAllModsLoaded` | Logged via `DebugUtil.LogException`; no auto-disable from the loader itself | AC/KMod/DLLLoader.cs PostLoadDLLs |
| Game crashes later (error dialog) | `KCrashReporter.ShowDialog` -> if any active non-translation mod: `SearchForModsInStackTrace` marks mods whose assembly declares a frame, or whose patched method appears (also by regex on the string trace); `ReportErrorDialog.BuildModsList` **disables every marked non-Dev mod** and lists all with toggles | AC/KCrashReporter.cs ShowDialog; AC/ReportErrorDialog.cs BuildModsList |
| Crash or kill during boot before the main menu | `mod_load_in_progress` stays true -> next boot `safe_mode_enabled`: `Manager.Load` loads nothing except Translation; dialog on the main menu. Skipped if KPlayerPrefs `DisableAutoModSafeMode` = 1 or any enabled Dev mod exists | AC/KMod/Manager.cs LoadModDBAndInitialize, Load |
| Dev mod with mod_info errors | `ModDevLogError` sets `DevModCrashTriggered` and logs an error | AC/KMod/Mod.cs |
| Bad worldgen/element YAML from a mod | `Manager.HandleErrors` adds `BadWorldGen` event with the file name | AC/KMod/Manager.cs HandleErrors |

`Mod.Uncrash()` resets the count (Dev: decrements) after a successful reinstall. Re-enable a disabled mod in the Mods
screen; nothing re-enables it automatically.

## "Restart required" and other dialogs

`KMod.EventType` values drive `Manager.Report`: LoadError, NotFound, InstallInfoInaccessible, OutOfOrder,
ExpectedActive, ExpectedInactive, ActiveDuringCrash, InstallFailed, Installed, Uninstalled, CannotInstall,
VersionUpdate, AvailableContentChanged, RestartRequested, BadWorldGen, Deactivated, DisabledEarlyAccess, DownloadFailed.
[code: AC/KMod/EventType.cs; AC/KMod/Manager.cs Report]

- All content types are "boot content" (`Manager.boot_content` = all five flags; `on_demand_content` = 0): enabling or
  disabling any mod with content requires a restart; `ModsScreen` compares the footprint and offers one.
- A Steam update to an **enabled** mod sets `ReinstallPending` and asks for a restart; the files are swapped on the next
  boot. This dialog blocks automated save loading [measured: FINDINGS.md section 8, 744825].
- Loading a save whose recorded mod list differs shows `SAVE_GAME_MODS_DIFFER` (`Game.cs`), a modal that pauses the game.
- If a local mod's detected content changes between boots (for example you add an `anim` folder), `Subscribe` treats it
  as an update; the project observed dev mods coming back with `enabledForDlc: []` after file changes and repairs
  mods.json in its scripts [measured: FINDINGS.md section 8, 744825]. The exact trigger was not traced [inferred].

## Steam Workshop publishing

- Upload with the "Oxygen Not Included Uploader" Steam tool (Library -> Tools). Upload the folder with `mod.yaml`,
  `mod_info.yaml`, the DLL and assets; no game files. Tag Base Game and/or Spaced Out. First upload is private.
  [web: https://github.com/Cairath/Oxygen-Not-Included-Modding/wiki/Publishing, unverified]
- Our mods never type `version`: the build writes it from git tags (`kit/OniModVersion.props`) and every upload is a
  release with its own tag (`oni-publishing`). Raise `minimumSupportedBuild` when the mod needs a newer game build;
  use `archived_versions` to keep support for an older build.
  [web: https://forums.kleientertainment.com/forums/topic/158363-setting-up-mod_infoyaml-and-archived_versions/, unverified]
- On subscribe the game copies the Workshop download into `mods\Steam\<id>` (`Mod.Install` -> `TryCopyTo`); the Workshop
  title from Steam is replaced by `mod.yaml`'s title. [code: AC/KMod/Mod.cs Install; AC/KMod/Steam.cs MakeMod]
- Workshop updates replace the mod folder: files your mod writes there (config.json) are lost. Store settings in
  `mods\config\<AssemblyName>\` (PLib `[ConfigFile(SharedConfigLocation: true)]`) [code: refs PLibOptions/POptions.cs
  GetConfigPath; measured: reports/build10-options-and-release.md section 5].

## Gotchas

- **Do not put `.po` files at the top level of a DLL mod.** A top-level `.po` sets `Content.Translation`;
  `Mod.LoadTranslations()` always returns false, so after `Manager.Load(Content.Translation)` an enabled mod has
  `loaded_content != available_content` and `SetCrashed()` is called (non-Dev: disabled, "failed to load" dialog).
  Use `strings/` (loaded by the game) or `translations/` (loaded by your code / PLib `PLocalization`).
  [code: AC/KMod/Mod.cs AddFile, LoadTranslations; AC/KMod/Manager.cs Load] (outcome [inferred], not run)
- **`strings/` is not per language.** `Mod.LoadStrings` reads every `*.po` in `strings/` (any name, directory order)
  and passes each to `Localization.OverloadStrings`, whatever language the player chose; the last file wins for a key.
  `OverloadStrings` only writes keys that are existing `LocString` fields of registered string trees, so a key such as
  `CASSIDY.NAME` is silently ignored: a mod must read its own `.po` for its own keys (`Localization.LoadStringsFile(path,
  false)` returns msgctxt -> msgstr, empty msgstr left out; pick the file by `Localization.GetLocale()?.Code`, null in
  English). [code: AC/KMod/Mod.cs:685-703 LoadStrings; AC/Localization.cs:421-458, 530-598] (2026-11-20, code read)
- Mod anims: `Mod.LoadAnimation` registers every `anim/<A>/<B>/` of an **enabled** mod as `<B>_kanim` (the `<A>` level
  is ignored; `_anim.bytes`, `_build.bytes` and `.png` by suffix) via `ModUtil.AddKAnimMod` into
  `Assets.ModLoadedKAnims`, during `Assets.LoadAnims`, which runs before `Db.Get()` (`Assets.CreatePrefabs`). So a
  `Db.Initialize` postfix sees every mod anim parsed (`GetData().build`). `Assets.AnimTable` is shared by name: a
  second anim of the same name replaces the first. `Assets.GetAnim` logs a warning for a missing name;
  `Assets.TryGetAnim` does not. Anim symbol names reach `HashCache` lower-cased (`HashCache.Add` lower-cases).
  [code: AC/KMod/Mod.cs:710-768; AC/Assets.cs:212-223, 337-382, 691-717; FP/HashCache.cs; FP/KGlobalAnimParser.cs:195-204]
- Two copies of the same mod (e.g. `mods\Dev\X` and `mods\Local\X`) both load if both are enabled; with the same
  `staticID` they share a Harmony id and patch twice [inferred from DLLLoader].
- `minimumSupportedBuild` higher than the running build does **not** block a mod without `archived_versions`.
- The log timestamps from `Debug.Log` are UTC (`DateTime.UtcNow`) [code: FP/Debug.cs TimeStamp].

## Per-feature toggles: making a feature truly inert when off

Design rule drawn from an audit of the test mod (55 features, each with an option) against "every option off = the base
game" [code read 2026-11-19; checked in game the same day: mod disabled vs every option off differed only in the agreed
inert saved components, the rotatable Air Filter def (`AirFilter`; "Deodorizer" in its string keys) and a hidden
Natural Backwall def]. Goal: an
option that is off at game start leaves no behaviour, save, UI or per-object difference beyond an early-return patch.
- **Gate at load, inside the hook that makes the change**, everything the game bakes in once: `BuildingDef` fields
  (rotation rules, ports, conduit types; the loader adds components from them, PITFALLS #102), prefab components and
  prefab fields (probe radii, anim file lists, an extra `Storage` or `ManualDeliveryKG`), Db entries players can see (a
  tech's `unlockedItemIDs` shows in the research tree even for a hidden building; room types appear in the Rooms
  legend, which has no DLC filter; overlay modes and legend entries; story traits), and entries in global lists that
  vanilla code iterates (`Components.*`, e.g. remote-work targets). Option values set in `OnLoad` and conflicts settled
  in `OnAllModsLoaded` are final before any prefab, def or Db hook runs, so "active at load" checks there are reliable.
  The price: turning such a feature on needs a restart; say so in the option text. A building def that must stay
  registered (so saves with it load) can be hidden completely: in no tech and not in the plan screen
  (buildings-placement-and-build-menu.md "Build menu"); a component that must stay on a prefab can take itself off the
  scheduler in `OnSpawn` (entity-model.md "KMonoBehaviour lifecycle").
- **May stay as an inert component:** a `[Serialize]` component that only holds the player's per-object or per-colony
  choices, so they survive the option being off, provided it changes nothing, does not tick (or returns at once) and
  its UI is hidden. Saves made with every option off then still contain its blocks; that is harmless, because a saved
  component type missing from the prefab is skipped and an unknown effect id is dropped silently
  (save-load-and-serialization.md). Gating it at load instead drops those choices whenever the option is off at load,
  as removing the mod would. (the test mod's owner chose to keep such components and fix only real deviations.)
- **Harmony patches stay installed:** make `if (!Active) return` (or `return true` for a prefix) the first line. A patch
  on a hot path still costs a call and blocks inlining of the target (PITFALLS #76); installing hot-path patches only
  when the option is on at load is the stricter choice.
- Do not run vanilla code "to restore vanilla state" while off: a dirty flag set unconditionally at load made a
  disabled feature re-run the Research screen's refresh on its first opening; an options-changed callback that
  refreshes every bin or dock should return when the feature was off and stays off.
- **DLC owned vs DLC active:** `DlcManager.IsContentSubscribed(id)` says the DLC is installed and enabled on this
  machine; `Game.IsDlcActiveForCurrentSave(id)` says the colony uses it (worlds-clusters-dlc.md). Registering prefabs or
  strings at load may use the first; anything that acts on objects in a colony must test the second, or a player who
  owns the Bionic pack gets the mod's per-object work in saves made without it.
- Turned off mid-session, load-time changes stay until restart; list them in the option's description.
- Check it by comparing a run with the mod disabled against a run with every option off: prefab component lists
  (`Assets.GetPrefab(id).GetComponents<Component>()`), research tree and room legend, overlay buttons, a save made in
  one and loaded in the other. Also compare other mods: a mod that completes PLib's start-up changes what other PLib
  mods register (community-libraries.md "PLib on U60").

## Changed in U60

Compared `KMod\*.cs`, `Global.cs`, `MainMenu.cs` with `AC@744825/`. Most diffs are decompiler/codegen noise.
- **Workshop items may be loose-file folders.** U60 `Steam.MakeMod` accepts a directory (`new Directory(pchFolder)`) and
  falls back to a zip; 744825 required the install path to be a file (zip). [code: AC/KMod/Steam.cs; AC@744825/KMod/Steam.cs]
- **Corrupted Workshop downloads**: new `Mod.Status.Corrupted`, `Manager.SubscribeCorruptMod`, `OnCorruptModReacquired`;
  the game force-re-downloads, marks the mod crashed, and gives up (`CannotInstall`) after 3 attempts.
- The build constant in `GetMostSuitableArchive` is 763325 (was 744825).
- `COSMETIC2_ID` added to `DlcManager`.
- Load order, `UserMod2`, `DLLLoader`, mods.json format, safe mode and crash auto-disable: unchanged.

## Not investigated

- Epic and Rail (WeGame) platforms; `ModLoader.dll` contract beyond `ModLoader.ModLoader.Start()`.
- Exact behaviour of `Manager.MatchFootprint` for saves (which mod differences trigger which dialog).
- `.zip` local mods (`Mod.ScanContent` has a DevAssert "Does this actually get used ever?").
- `buildingfacades` content handling beyond the Animation flag.
- Translation-mod selection (`LanguageOptionsScreen`, `Localization`): see strings-and-localisation.md.

## Sources

- Decompile: `AC/KMod/Manager.cs`, `Mod.cs`, `DLLLoader.cs`, `UserMod2.cs`, `Label.cs`, `Content.cs`, `Local.cs`,
  `Steam.cs`, `KModUtil.cs`, `KModHeader.cs`, `EventType.cs`, `Testing.cs`, `LoadedModData.cs`, `StatusExtensions.cs`;
  `AC/Global.cs`, `AC/MainMenu.cs`, `AC/KCrashReporter.cs`, `AC/ReportErrorDialog.cs`, `FP/DlcManager.cs`,
  `FP/IHasDlcRestrictions.cs`; same KMod files in `AC@744825/`.
- Retired research project (not kept; facts written above): `FINDINGS.md` section 8;
  `reports/build10-options-and-release.md`; `reports/install-shipping.md`; the performance mod's `mod.yaml`, `mod_info.yaml`,
  `PerfMod.cs`; FastTrack's `Directory.Build.targets` (Peter Han's ONIMods, MIT).
- Player.log of 2026-11-17 (U60 session) for log line formats.
- Web: Cairath wiki Publishing page; Klei forum topic 158363 (mod_info.yaml and archived_versions).
