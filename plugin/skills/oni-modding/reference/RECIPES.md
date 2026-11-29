# Recipes: task-oriented how-tos for ONI mods

Build: U60-763325 (public_testing, buildid 26714353). Verified: 2026-11-17. Confidence: medium (per-recipe ratings in the index).
Read this when: you have a concrete modding task ("add a building", "save extra data") and want the shortest correct path.
Related: mod-loading-and-packaging.md, project-setup-and-harmony.md, debugging-and-testing.md, community-libraries.md,
db-configs-and-buildings.md, entity-model.md, state-machines.md, frame-loop-and-scheduler.md, native-sim-grid-elements.md,
worlds-clusters-dlc.md, duplicants-brains-chores.md, attributes-traits-skills-effects.md, rooms-plants-critters.md,
ui-screens-and-side-screens.md, strings-and-localisation.md, save-load-and-serialization.md.

Conventions in this file:
- `AC/` = `<refs>\game-src-u60-763796\Assembly-CSharp\`, `FP/` = `...\Assembly-CSharp-firstpass\` (U60 decompile; recipes were checked in 763325, see README "Conventions").
- Examples are mod code written for this file. Every game member they call was checked to exist with that signature in
  the U60 decompile unless the line says "unverified". They were not compiled or run in game.
- Examples assume `using HarmonyLib; using UnityEngine;` and a mod namespace `MyMod`. Inside a namespace, the bare name
  `Debug` resolves to the game's global `Debug` class (`FP/Debug.cs`, writes to Player.log), not `UnityEngine.Debug`.
- Everything that touches game objects is **main thread only** unless stated otherwise.

## Summary

- A mod is a folder with `mod.yaml` (title/description/staticID), a **required** `mod_info.yaml` (`APIVersion: 2`,
  `minimumSupportedBuild`, optional `requiredDlcIds` / `forbiddenDlcIds`) and a DLL with one `KMod.UserMod2` subclass (R1).
- `UserMod2.OnLoad` runs very early (before `Localization.Initialize`, `Db` and all prefabs). Register strings there;
  patch `Db.Initialize` (postfix) for Db resources and `GeneratedBuildings.LoadGeneratedBuildings` (prefix) for plan
  menu entries (R2, R3).
- Building, entity and plant configs are found by reflection over **all loaded assemblies**; you never register an
  `IBuildingConfig` / `IEntityConfig` yourself (R3, R5, R6).
- Vanilla side screens appear automatically for components that implement `ICheckboxControl`, `ISingleSliderControl`,
  `IIntSliderControl`, `IUserControlledCapacity`, `ISidescreenButtonControl`, `INToggleSideScreenControl`,
  `IThresholdSwitch`, `IActivationRangeTarget` (R8).
- The vanilla Mods screen has no Options button; PLib Options adds one by patching `ModsScreen.BuildDisplay` (R9).
- Extra save data: `[SerializationConfig(MemberSerialization.OptIn)]` + `[Serialize]` fields on a `KMonoBehaviour` on a
  saved object; colony-wide data goes on the `SaveGame` object (R10). Removing the mod later skips that data silently.
- Sim-rate interfaces (`ISim200ms` etc.) stop when paused; render-rate interfaces and Unity `Update` keep running (R12).
- DLC gating in U60: `IHasDlcRestrictions` (`GetRequiredDlcIds` / `GetForbiddenDlcIds`); `GetDlcIds` and
  `supportedContent` are obsolete (R15).
- **net48 projects must write out default interface members.** `IEntityConfig.GetDlcIds`,
  `IHasDlcRestrictions.GetAnyRequiredDlcIds`, `IUserControlledCapacity.ControlEnabled`,
  `IGameObjectEffectDescriptor.CollectDescriptors`/`GetDescriptors` (and some members of `ISidescreenButtonControl`)
  have default bodies in the game; a net48 compile that omits them fails with CS8702. Implement them (return `null` from
  `GetDlcIds` so `EntityConfigManager` does not log the "obsolete" warning). The examples below do this.
  [measured: compile test (a throwaway project) against U60 DLLs, 2026-11-17]

## Recipe index

| # | Task | Confidence |
|---|---|---|
| R1 | Minimal mod skeleton | high |
| R2 | Patch a method safely | high |
| R3 | Add a building | high |
| R4 | Add an element | low-medium |
| R5 | Add a critter | medium |
| R6 | Add a plant | medium |
| R7 | Add a status item and a notification | high |
| R8 | Add a side screen | medium-high |
| R9 | Add a mod options screen (PLib) | medium-high |
| R10 | Read/write extra save data | medium-high |
| R11 | Localisation | medium |
| R12 | Run code every sim tick vs every frame | high |
| R13 | Add a trait or effect | medium-high |
| R14 | Add a chore / workable | medium |
| R15 | Gate content by DLC | high |
| R16 | Spawn an entity / drop an element at runtime | high |
| R17 | Debug-only hotkey | medium |
| R18 | Add a research tech node | low (pointers only) |

More task pointers (patterns written up in the topical files; each was used by a test mod feature that ran in game on
U60-763612, 2026-11-18):

| Task | Where |
|---|---|
| Give a building its own build-menu icon without its own kanim | buildings-placement-and-build-menu.md "Build-menu icons" |
| Let two buildings share a cell (e.g. a tube through a ladder) | buildings-placement-and-build-menu.md "Object layers and replacement" |
| Put a dig order on a cell from code | PITFALLS-game-logic.md #172, duplicants-brains-chores.md "Dig errands" |
| Draw a HUD element of your own (scaled, hidden in screenshot mode) | ui-hud-overlays-and-game-screens.md "A HUD element of your own" |
| Change what an existing overlay highlights | ui-hud-overlays-and-game-screens.md "Materials overlay internals" |
| Edit a Duplicant card before it is printed | attributes-traits-skills-effects.md "Duplicant generation" |
| Change world traits, seasons or asteroids of a new game | worlds-clusters-dlc.md "World traits" and "Cluster composition" |
| Make a story trait that never fails worldgen | worlds-clusters-dlc.md "Story traits" |
| Draw over the game while a save loads | kanim-data-and-loading-screen.md "Loading blocks the main thread" |
| Add a title to a vanilla slider side screen | PITFALLS-seen-in-game.md #158 |

## R1: Minimal mod skeleton

**When to use:** starting any code mod.

**Steps**
1. Create a class library targeting `net48` (what the project's own mod uses; see project-setup-and-harmony.md) that
   references `Assembly-CSharp`, `Assembly-CSharp-firstpass`, `0Harmony`, `UnityEngine`, `UnityEngine.CoreModule` from
   `OxygenNotIncluded_Data\Managed\` with Copy Local off.
2. Add exactly one public subclass of `KMod.UserMod2` per assembly. More than one aborts the load
   `[code: AC/KMod/DLLLoader.cs DLLLoader.LoadDLLs]`.
3. Write `mod.yaml` and `mod_info.yaml` next to the DLL.
4. Copy the folder to `%USERPROFILE%\Documents\Klei\OxygenNotIncluded\mods\Dev\MyMod\` (or `mods\Local\MyMod\`).
   The game registers the `Local` and `Dev` folders under `KMod.Manager.GetDirectory()` = `<RootFolder>/mods/`
   `[code: AC/Global.cs Global.Awake, AC/KMod/Manager.cs Manager.GetDirectory]`. Enable it in the Mods screen; the game
   restarts.

```yaml
# mod.yaml  (fields of KMod.KModHeader)
title: "My Mod"
description: "What it does."
staticID: MyName.MyMod
```
```yaml
# mod_info.yaml  (fields of KMod.Mod.PackagedModInfo)
APIVersion: 2
minimumSupportedBuild: 763325
version: 1.0.0
# requiredDlcIds:            # optional, see R15
#   - EXPANSION1_ID
# forbiddenDlcIds:
#   - EXPANSION1_ID
```
```csharp
namespace MyMod {
    public sealed class MyModMain : KMod.UserMod2 {
        internal static string Dir;
        public override void OnLoad(Harmony harmony) {
            Dir = mod.ContentPath;                 // KMod.Mod.ContentPath
            base.OnLoad(harmony);                  // default = harmony.PatchAll(assembly)
            Debug.Log("[MyMod] loaded from " + Dir);
        }
        public override void OnAllModsLoaded(Harmony harmony, IReadOnlyList<KMod.Mod> mods) {
            // optional: detect other mods by m.staticID (needs using System.Collections.Generic)
        }
    }
}
```

**Verify:** Player.log (`%USERPROFILE%\AppData\LocalLow\Klei\Oxygen Not Included\Player.log`) shows
`Loading MOD dll: MyMod.dll`, then `<label>: Successfully loaded from path 'root' with content 'DLL'`, then your line
`[code: AC/KMod/DLLLoader.cs, AC/KMod/Mod.cs]`.

**Gotchas**
- No `mod_info.yaml` = the mod is not loaded (only translation-only mods are exempt) `[code: AC/KMod/Mod.cs Mod.GetMostSuitableArchive]`.
- DLLs with `APIVersion` other than 2 are disabled ("DLLs found but not using the correct API version") `[code: AC/KMod/Mod.cs]`.
- `supportedContent` and `lastWorkingBuild` still parse but are deprecated; the game converts them and logs a warning
  (`supportedContent` -> required/forbidden lists; `lastWorkingBuild` -> `minimumSupportedBuild`) `[code: AC/KMod/Mod.cs Mod.GetModInfoForFolder]`.
- `minimumSupportedBuild` only selects among `archived_versions/*` folders (highest build `<= 763325` wins); a root-only mod
  loads regardless of it `[code: AC/KMod/Mod.cs Mod.GetMostSuitableArchive]`.
- Every `.dll` in the mod folder is loaded with `Assembly.LoadFrom`, and each gets its own `UserMod2` (a default one that
  calls `PatchAll` if it has none) `[code: AC/KMod/DLLLoader.cs]`. Do not leave stray DLLs (e.g. an unmerged library) there
  unless you mean it.
- If `OnLoad` throws, `LoadDLLs` catches it, logs "Exception while loading mod" and the mod's DLL content is dropped
  `[code: AC/KMod/DLLLoader.cs]`.
- `staticID` from mod.yaml replaces the folder-derived ID; keep it stable forever (saves and PLib key on it).

**Pointers:** `KMod.UserMod2` `[code: AC/KMod/UserMod2.cs]`; `KMod.KModHeader` `[code: AC/KMod/KModHeader.cs]`;
`KMod.Mod.PackagedModInfo` `[code: AC/KMod/Mod.cs]`; mod load order inside `Global.Awake`: `Load(Content.DLL)` ->
`Load(Content.Strings)` -> `Localization.Initialize()` -> `Load(Content.Translation)` -> ... -> `Load(Content.LayerableFiles)`
`[code: AC/Global.cs:343-376 in 763796]`. Typical layout:
`src\MyMod\MyModMod.cs` (the `UserMod2` class), `mod.yaml`, `mod_info.yaml`.
Details: mod-loading-and-packaging.md.

## R2: Patch a method safely

**When to use:** changing or observing game behaviour.

**Steps**
1. Pick the patch kind: **postfix** (observe or adjust `__result`; runs even if a prefix skipped the original) for most
   work; **prefix** returning `bool` only when you must skip the original; **transpiler** only for a change in the
   middle of a method that cannot be done around it. Prefer postfix: it composes best with other mods.
2. Target the member with `[HarmonyPatch(typeof(T), "Name")]`. Use `nameof` for public members; protected/private
   members need a string (or a publicized reference assembly).
3. Inject what you need by parameter name: `__instance`, `__result` (use `ref` to change it), `__state`, original
   parameter names, and private fields as `___fieldName` (three underscores, exact field name; `ref` to write).
4. Choose the right moment (table below). Patches applied in `OnLoad` exist before any game system starts.
5. Wrap patch bodies in try/catch; an exception escapes into the game method.

| Need | Patch point | Why |
|---|---|---|
| Strings, Harmony patches | `UserMod2.OnLoad` | runs in `Global.Awake` before `Localization.Initialize` and before any scene `[code: AC/Global.cs:344-355]` |
| Translations | postfix `Localization.Initialize` | locale is null during `OnLoad` (`Localization.sLocale` starts null) `[code: AC/Localization.cs]` |
| Db resources (effects, traits, status items, tech unlocks) | postfix `Db.Initialize` | `Db.Get()` first runs `Initialize` inside `Assets.CreatePrefabs`, before configs `[code: AC/Assets.cs Assets.CreatePrefabs, AC/Db.cs]` |
| Plan menu entries | prefix `GeneratedBuildings.LoadGeneratedBuildings` | runs right before building configs are registered `[code: AC/LegacyModMain.cs LegacyModMain.LoadBuildings]` |
| Per-colony setup | postfix `Game.OnPrefabInit` / `Game.OnSpawn` (protected) or `SaveGame.OnPrefabInit` | once per loaded game `[code: AC/Game.cs, AC/SaveGame.cs]` |

```csharp
// Postfix with __result on a public static method.
[HarmonyPatch(typeof(GameUtil), nameof(GameUtil.GetFormattedMass))]
static class GetFormattedMass_Patch {
    static void Postfix(float mass, ref string __result) {
        try { if (mass < 0f) __result = "<negative> " + __result; }
        catch (System.Exception e) { Debug.LogWarning("[MyMod] " + e); }
    }
}

// Prefix reading a private field (Notifier.Selectable) and the instance.
[HarmonyPatch(typeof(Notifier), nameof(Notifier.Add))]
static class NotifierAdd_Patch {
    static bool Prefix(Notifier __instance, Notification notification, KSelectable ___Selectable) {
        // return false would skip the original; keep true unless you must suppress it
        return true;
    }
}

// Protected member: string name, no publicizer needed.
[HarmonyPatch(typeof(Game), "OnSpawn")]
static class GameOnSpawn_Patch {
    static void Postfix(Game __instance) => Debug.Log("[MyMod] game spawned");
}

// Db resources.
[HarmonyPatch(typeof(Db), nameof(Db.Initialize))]
static class DbInit_Patch {
    static void Postfix() { /* create effects, traits, status items, tech unlocks here */ }
}
```

**Private access without attributes:** `AccessTools.Field(typeof(T), "name")`, `AccessTools.Method(...)`,
`AccessTools.FieldRefAccess<T, F>("name")` (fast, cache the delegate in a static), or `Traverse.Create(obj).Field("name").GetValue<F>()`
(slow; fine for one-offs). Alternative: Krafs.Publicizer makes reference assemblies public at compile time (the test
mod's `MyMod.csproj` uses `Krafs.Publicizer` 2.3.0); a renamed private member then fails at JIT time, not
at load, so resolve every patch target by name at load (`AccessTools.Method`, null-check) and disable only the feature
that misses (the test mod's `Core\Feature.cs` does this).

**Verify:** log a line from the patch; `Harmony.GetPatchInfo(method)` lists owners. The game itself records each mod's
patched methods after `OnLoad` (`LoadedModData.patched_methods`) `[code: AC/KMod/DLLLoader.cs]`.

**Gotchas**
- Overriding `OnLoad` without `base.OnLoad(harmony)` (or your own `PatchAll`) means attribute patches never apply.
- Overloaded targets need `[HarmonyPatch(typeof(T), "Name", new[] { typeof(A), typeof(B) })]` or Harmony throws an
  ambiguous-match error that aborts the whole `PatchAll`.
- Patching a virtual method patches only the declaring type's body; overrides in subclasses are separate methods.
- Inlined trivial methods may not be patchable in theory; game assemblies are compiled unoptimised in U60 (brief), so in
  practice small getters patch fine `[inferred]`.
- `[HarmonyPatch]` classes are applied in reflection order; use `[HarmonyPriority]` / `[HarmonyAfter("id")]` for
  ordering against other mods.
- Transpilers: match on call targets (`CodeInstruction.Calls(MethodInfo)`), never IL offsets; fail closed (return the
  original instructions and log) when the pattern is not found.

**Pointers:** Harmony 2.4.2 ships as `Managed\0Harmony.dll` (brief). A proven pattern: a per-feature base class (e.g. `Core\Feature.cs`)
(manual `harmony.Patch` per feature through `Prefix/Postfix/Finalizer/Transpiler(target, ...)`; a missing target marks
only that feature broken); the fail-closed manual-patch shape is in project-setup-and-harmony.md. Details and transpiler / enumerator /
generic patching: project-setup-and-harmony.md.

## R3: Add a building

**When to use:** a new placeable structure.

**Steps**
1. Subclass `IBuildingConfig` (it is an abstract class despite the name). Implement `CreateBuildingDef` and
   `DoPostConfigureComplete`; override `ConfigureBuildingTemplate` for components that every variant (complete, under
   construction, preview) shares `[code: AC/IBuildingConfig.cs]`.
2. Build the def with `BuildingTemplates.CreateBuildingDef(id, width, height, anim, hitpoints, construction_time,
   construction_mass, construction_materials, melting_point, build_location_rule, decor, noise)` `[code: AC/BuildingTemplates.cs]`.
3. Set ports on the def: power `RequiresPowerInput`, `EnergyConsumptionWhenActive`, `PowerInputOffset`
   (`RequiresPowerOutput`, `PowerOutputOffset` for generators); pipes `InputConduitType` / `OutputConduitType`,
   `UtilityInputOffset` / `UtilityOutputOffset`; automation `LogicInputPorts` / `LogicOutputPorts`
   (`List<LogicPorts.Port>`); `ViewMode` (overlay), `AudioCategory`, `Floodable`, `Overheatable`,
   `SelfHeatKilowattsWhenActive`, `ExhaustKilowattsWhenActive` `[code: AC/BuildingDef.cs]`.
4. Add strings `STRINGS.BUILDINGS.PREFABS.<ID_UPPER>.NAME / DESC / EFFECT` before configs register (R11; `OnLoad` is fine).
   `BuildingDef.Name` reads them via `Strings.Get`, and `BuildingDef.PostProcess` creates the research tech item from
   `Name` during registration `[code: AC/BuildingDef.cs BuildingDef.Name, BuildingDef.PostProcess]`.
5. Add to the build menu with `ModUtil.AddBuildingToPlanScreen(category, id, subcategoryID[, relativeBuildingId, ordering])`
   in a prefix on `GeneratedBuildings.LoadGeneratedBuildings`. Categories are `HashedString`s of the `BUILDINGS.PLANORDER`
   entries: "Base", "Oxygen", "Power", "Food", "Plumbing", "HVAC", "Refining", "Furniture", "Equipment", "Utilities",
   "Automation", "Conveyance", "Rocketry", "HEP" (plus "Farm") `[code: AC/TUNING/BUILDINGS.cs PLANORDER, AC/ModUtil.cs]`.
   Subcategory strings come from `PlanSubcategoryName` (e.g. `generators`, `scrubbers`).
6. Unlock by research: in a `Db.Initialize` postfix add the ID to an existing tech, e.g.
   `Db.Get().Techs.Get("PowerRegulation").unlockedItemIDs.Add(ID)`. `Techs.PostProcess` (run from `Db.PostProcess` after
   all configs) resolves IDs to tech items `[code: AC/Database/Techs.cs Techs.PostProcess, AC/Tech.cs]`. Without a tech
   the building is available from the start.
7. Anim: reuse a vanilla `*_kanim` name, or ship `anim/<any>/<name>/<name>_anim.bytes, <name>_build.bytes, <name>_0.png` in
   the mod folder; it registers as `<name>_kanim` `[code: AC/KMod/Mod.cs Mod.LoadAnimation]`.

```csharp
using TUNING;

namespace MyMod {
    public class PoweredBoxConfig : IBuildingConfig {
        public const string ID = "MyMod_PoweredBox";

        public override BuildingDef CreateBuildingDef() {
            BuildingDef def = BuildingTemplates.CreateBuildingDef(ID, 1, 2, "floorlamp_kanim", 10, 10f,
                TUNING.BUILDINGS.CONSTRUCTION_MASS_KG.TIER1, MATERIALS.ALL_METALS, 800f,
                BuildLocationRule.OnFloor, TUNING.BUILDINGS.DECOR.BONUS.TIER1, NOISE_POLLUTION.NONE);
            def.RequiresPowerInput = true;
            def.EnergyConsumptionWhenActive = 5f;
            def.PowerInputOffset = new CellOffset(0, 0);
            def.LogicInputPorts = LogicOperationalController.CreateSingleInputPortList(new CellOffset(0, 0));
            def.ViewMode = OverlayModes.Power.ID;
            def.AudioCategory = "Metal";
            return def;
        }

        public override void DoPostConfigureComplete(GameObject go) {
            go.AddOrGet<EnergyConsumer>();
            go.AddOrGet<LogicOperationalController>();
        }
    }

    [HarmonyPatch(typeof(GeneratedBuildings), nameof(GeneratedBuildings.LoadGeneratedBuildings))]
    static class PlanMenu_Patch {
        static void Prefix() => ModUtil.AddBuildingToPlanScreen("Power", PoweredBoxConfig.ID, "generators");
    }

    [HarmonyPatch(typeof(Db), nameof(Db.Initialize))]
    static class Tech_Patch {
        static void Postfix() => Db.Get().Techs.TryGet("PowerRegulation")?.unlockedItemIDs.Add(PoweredBoxConfig.ID);
    }
}
```
(`"Power"` converts implicitly to `HashedString`; vanilla uses `new HashedString("Power")` in PLANORDER.)

**Verify:** the building appears in the Power menu with its name (not a `MISSING.STRINGS...` key); Player.log has no
"Exception in RegisterBuilding for type ..." `[code: AC/GeneratedBuildings.cs]` and no "Mod: Unable to add ... category"
`[code: AC/ModUtil.cs]`. In the research screen the building shows under Power Regulation.

**Gotchas**
- With `using STRINGS;` and `using TUNING;` both present, `BUILDINGS` is ambiguous; write `TUNING.BUILDINGS.` (vanilla does,
  e.g. `AC/ManualGeneratorConfig.cs`).
- `ModUtil.AddBuildingToPlanScreen(category, id)` without a subcategory files it under "uncategorized" `[code: AC/ModUtil.cs]`.
- Do not call `GeneratedBuildings.MakeBuildingAlwaysOperational` when the def has logic ports; set `def.AlwaysOperational`
  instead (the game warns) `[code: AC/GeneratedBuildings.cs]`.
- Configs are discovered from `AppDomain.CurrentDomain.GetAssemblies()` -> `GetTypes()`; a mod assembly whose
  `GetTypes()` throws (missing dependency) breaks this scan `[code: AC/LegacyModMain.cs LegacyModMain.Load]` `[inferred: impact]`.
- Prefab IDs are saved; renaming `ID` orphans placed buildings ("Could not find prefab" on load, object skipped)
  `[code: AC/SaveManager.cs SaveManager.Load]`.
- Tech IDs differ between base game and Spaced Out (`Db.Initialize` loads a different tree file) `[code: AC/Db.cs:183]`;
  use `TryGet`.

**Pointers:** `BuildingConfigManager.RegisterBuilding` (order: `CreateBuildingDef` -> `ConfigureBuildingTemplate` ->
complete/under-construction/preview prefabs -> `PostProcess` -> `DoPostConfigureComplete`) `[code: AC/BuildingConfigManager.cs]`;
vanilla models `AC/FloorLampConfig.cs` (powered), `AC/ManualGeneratorConfig.cs` (generator + logic port),
`AC/SmallSculptureConfig.cs`. More: db-configs-and-buildings.md, power-and-automation.md, storage-conduits-conveyor.md.

## R4: Add an element

**When to use:** a new solid/liquid/gas. This is the least supported path; read it all first.

**What is verified**
- `ElementLoader.Load(ref Hashtable substanceList, Dictionary<string, SubstanceTable>)` runs from
  `Assets.SubstanceListHookup` during `Assets.OnPrefabInit`, before `Db` and prefabs `[code: AC/Assets.cs]`.
- It reads every `*.yaml` under `elements/` via `ElementLoader.CollectElementsFromYAML()`, which uses
  `FileSystem.GetFiles` over **all** file sources `[code: AC/ElementLoader.cs, FP/Klei/FileSystem.cs]`.
- A mod folder containing an `elements` directory gets `Content.LayerableFiles`; when loaded, its folder is inserted at
  the front of `FileSystem.file_sources` as an alias of StreamingAssets `[code: AC/KMod/Mod.cs AddDirectory / Load,
  AC/KMod/Directory.cs]`. So `<mod>/elements/myelement.yaml` is read by the same loader `[inferred from code; not tested in game]`.
- Each entry's ID becomes `(SimHashes)Hash.SDBMLower(elementId)`; first definition wins (`elementTable.ContainsKey`);
  the entry is skipped unless its `dlcId` is a key of the substance-table dictionary (`""` or `"EXPANSION1_ID"`)
  `[code: AC/ElementLoader.cs ElementLoader.Load]`.
- Name and description come from `Strings.Get(localizationID)` / `Strings.Get(description)` at load, so the strings must
  exist before `Assets.OnPrefabInit` (register in `OnLoad`).
- If no `Substance` exists for the hash, the loader creates a bare `new Substance()` with an auto colour and no
  material/anim; `ManifestSubstanceForElement` logs nothing for that case `[code: AC/ElementLoader.cs]`.

**Steps (verified parts)**
1. Copy an entry from `StreamingAssets\elements\liquid.yaml` (fields: `elementId`, `maxMass`, `specificHeatCapacity`,
   `thermalConductivity`, `lowTemp`/`highTemp` + transition targets, `defaultTemperature`, `defaultMass`, `molarMass`,
   `state`, `localizationID`, `dlcId`, `tags`, ...; full list in `AC/ElementData/ElementEntry.cs`).
2. Put it in `<mod>/elements/myelements.yaml` under a top-level `elements:` list with a unique `elementId`.
3. Register `STRINGS.ELEMENTS.<ID>.NAME` (and the description key if you set one) in `OnLoad`.

**Not verified (community practice)**
- Giving the element a real look (substance material, debris anim, colours) by prefix-patching `ElementLoader.Load` to
  add a `Substance` to the passed `SubstanceTable` before the YAML pass.
- Making `SimHashes` names print (`Enum.ToString` / `Enum.Parse` patches for unknown enum values), and save compatibility
  when the mod is removed. Community libraries such as Neutronium exist for this
  `[web: https://github.com/romen-h/Neutronium, unverified]`.

**Verify:** `ElementLoader.FindElementByName("MyElement")` is non-null after load; spawn it with R16.

**Gotchas:** removing an element mod from a save that contains it is not investigated; assume it breaks the save.
Duplicated element IDs across mods: first file read wins (mod sources are inserted at index 0, so the last-loaded mod is
read first) `[inferred]`.

**Pointers:** `AC/ElementLoader.cs` (`CollectElementsFromYAML`, `Load`, `CopyEntryToElement`, `ManifestSubstanceForElement`),
`AC/Substance.cs`, `AC/SubstanceTable.cs`. Background: native-sim-grid-elements.md.

## R5: Add a critter

**When to use:** a new creature, ideally a variant of an existing species (far less work than a new brain).

**Steps**
1. Implement `IEntityConfig` (`CreatePrefab`, `OnPrefabInit(GameObject)`, `OnSpawn(GameObject)`) `[code: AC/IEntityConfig.cs]`.
   Discovery is automatic (`EntityConfigManager.LoadGeneratedEntities`); order with `[EntityConfigOrder(n)]`.
2. Easiest: call the species base builder (`BaseHatchConfig.BaseHatch(id, name, desc, anim_file, traitId, is_baby)`),
   which internally calls `EntityTemplates.ExtendEntityToBasicCreature(...)` and builds the chore table with
   `ChoreTable.Builder().Add(def, condition)` and `EntityTemplates.AddCreatureBrain` `[code: AC/BaseHatchConfig.cs]`.
3. Create a base trait with `Db.Get().CreateTrait(...)` and add `AttributeModifier`s for calories, HP, age (as
   `HatchConfig.CreateHatch` does) `[code: AC/HatchConfig.cs, AC/ModifierSet.cs CreateTrait]`.
4. Diet: build `List<Diet.Info>` (`BaseHatchConfig.BasicRockDiet(poopTag, caloriesPerKg, conversionRate, diseaseId,
   diseasePerKg)`) and apply with `BaseHatchConfig.SetupDiet(prefab, infos, refCaloriesPerKg, minPoopKg)`.
5. Eggs: `EntityTemplates.ExtendEntityToFertileCreature(prefab, dlcRestrictions, eggId, eggName, eggDesc, eggAnim,
   eggMass, babyId, fertilityCycles, incubationCycles, eggChances, eggSortOrder)`; the egg prefab is created and
   registered for you.
6. Baby: a second `IEntityConfig` that builds the same body with `is_baby: true` and calls
   `EntityTemplates.ExtendEntityToBeingABaby(prefab, adultTag)` `[code: AC/BabyHatchConfig.cs]`.

```csharp
using System.Collections.Generic;
using Klei.AI;

namespace MyMod {
    public class RockHatchConfig : IEntityConfig {
        public const string ID = "MyMod_RockHatch", BABY_ID = "MyMod_RockHatchBaby", EGG_ID = "MyMod_RockHatchEgg";
        const string TRAIT_ID = "MyMod_RockHatchBaseTrait";

        public static GameObject Create(string id, string name, string desc, string anim, bool baby) {
            GameObject go = BaseHatchConfig.BaseHatch(id, name, desc, anim, TRAIT_ID, baby);
            go = EntityTemplates.ExtendEntityToWildCreature(go, HatchTuning.PEN_SIZE_PER_CREATURE);
            Trait t = Db.Get().CreateTrait(TRAIT_ID, name, name, null, false, null, true, true);
            t.Add(new AttributeModifier(Db.Get().Amounts.Calories.maxAttribute.Id, HatchTuning.STANDARD_STOMACH_SIZE, name));
            t.Add(new AttributeModifier(Db.Get().Amounts.Calories.deltaAttribute.Id, -HatchTuning.STANDARD_CALORIES_PER_CYCLE / 600f, name));
            t.Add(new AttributeModifier(Db.Get().Amounts.HitPoints.maxAttribute.Id, 25f, name));
            t.Add(new AttributeModifier(Db.Get().Amounts.Age.maxAttribute.Id, 100f, name));
            float calPerKg = HatchTuning.STANDARD_CALORIES_PER_CYCLE / 140f;
            List<Diet.Info> diet = BaseHatchConfig.BasicRockDiet(SimHashes.Sand.CreateTag(), calPerKg,
                TUNING.CREATURES.CONVERSION_EFFICIENCY.NORMAL, null, 0f);
            return BaseHatchConfig.SetupDiet(go, diet, calPerKg, 25f);
        }

        public GameObject CreatePrefab() {
            GameObject go = Create(ID, "Rock Hatch", "Eats rock, leaves sand.", "hatch_kanim", false);
            var eggs = new List<FertilityMonitor.BreedingChance> {
                new FertilityMonitor.BreedingChance { egg = EGG_ID.ToTag(), weight = 1f } };
            return EntityTemplates.ExtendEntityToFertileCreature(go, this as IHasDlcRestrictions, EGG_ID, "Rock Hatch Egg",
                "An egg.", "egg_hatch_kanim", HatchTuning.EGG_MASS, BABY_ID, 60f, 20f, eggs, 100);
        }
        public void OnPrefabInit(GameObject inst) { }
        public void OnSpawn(GameObject inst) { }
        public string[] GetDlcIds() => null; // required under net48 (CS8702), see PITFALLS.md #8
    }

    public class RockHatchBabyConfig : IEntityConfig {
        public GameObject CreatePrefab() {
            GameObject go = RockHatchConfig.Create(RockHatchConfig.BABY_ID, "Rock Hatchling", "Small.", "baby_hatch_kanim", true);
            EntityTemplates.ExtendEntityToBeingABaby(go, RockHatchConfig.ID);
            return go;
        }
        public void OnPrefabInit(GameObject inst) { }
        public void OnSpawn(GameObject inst) { }
        public string[] GetDlcIds() => null; // required under net48 (CS8702), see PITFALLS.md #8
    }
}
```
(`SimHashes.Sand.CreateTag()` follows vanilla's `SimHashes.Carbon.CreateTag()` in `AC/HatchConfig.cs`. `ID` -> `Tag`
conversion for `ExtendEntityToBeingABaby` relies on the implicit string-to-Tag conversion that vanilla uses there.)

**Verify:** sandbox spawner (sandbox mode, Spawner tool) lists the critter; spawn it (or R16) and check it eats and
the egg hatches into the baby. Codex/egg strings are plain text here; add `STRINGS.CREATURES.SPECIES...` keys for full UI.

**Gotchas**
- `BaseHatchConfig.BaseHatch` sets the build symbol `hatch_build_kanim` for adults; other species' base builders have
  their own anim expectations. A fully new species needs its own nav grid choice, chore table, and kanim with every anim
  name the chore states play (not investigated here).
- Trait IDs are global; reuse of a vanilla trait ID changes the vanilla critter.
- Ranching (grooming, feeders) keys on species tags set by the base builder `[inferred]`.

**Pointers:** `AC/EntityTemplates.cs` (`ExtendEntityToBasicCreature` overloads incl. `ExtendEntityToBasicCreatureData`,
`ExtendEntityToFertileCreature`, `ExtendEntityToBeingABaby`, `AddCreatureBrain`), `AC/ChoreTable.cs`, `AC/Diet.cs`,
`AC/FertilityMonitor.cs`, `AC/HatchTuning.cs`. More: rooms-plants-critters.md, state-machines.md.

## R6: Add a plant

**When to use:** a new farmable or wild plant with a seed.

**Steps**
1. `IEntityConfig.CreatePrefab`: `EntityTemplates.CreatePlacedEntity(id, name, desc, mass, anim, initialAnim, sceneLayer,
   width, height, decor)`.
2. `EntityTemplates.ExtendEntityToBasicPlant(go, new Crop.CropVal(productId, growSeconds), tempLethalLow, tempWarnLow,
   tempWarnHigh, tempLethalHigh, safeElements, ..., baseTraitId:, baseTraitName:)`. It adds the wilt/pressure/entomb
   checks, `Uprootable`, `Effects`, `Notifier`, and calls `ConfigureCrop` `[code: AC/EntityTemplates.cs]`.
3. Irrigation: `EntityTemplates.ExtendPlantToIrrigated(go, new PlantElementAbsorber.ConsumeInfo { tag, massConsumptionRate })`;
   fertiliser: `ExtendPlantToFertilizable`.
4. Growth behaviour component: `go.AddOrGet<StandardCropPlant>()` (as most crops).
5. Seed: `EntityTemplates.CreateAndRegisterSeedForPlant(plant, dlcRestrictions, SeedProducer.ProductionType.Harvest, seedId,
   name, desc, seedAnim, "object", 1, tags, SingleEntityReceptacle.ReceptacleDirection.Top, default(Tag), sortOrder,
   domesticatedDesc)` and a placement preview `EntityTemplates.CreateAndRegisterPreviewForPlant(seed, id + "_preview",
   anim, "place", w, h)`.

```csharp
using System.Collections.Generic;

namespace MyMod {
    public class GlowBulbConfig : IEntityConfig {
        public const string ID = "MyMod_GlowBulb", SEED_ID = "MyMod_GlowBulbSeed";
        public GameObject CreatePrefab() {
            GameObject go = EntityTemplates.CreatePlacedEntity(ID, "Glow Bulb", "A test plant.", 1f,
                Assets.GetAnim("bristleblossom_kanim"), "idle_empty", Grid.SceneLayer.BuildingFront, 1, 2,
                TUNING.DECOR.BONUS.TIER1);
            EntityTemplates.ExtendEntityToBasicPlant(go, new Crop.CropVal("PrickleFruit", 3600f),
                218.15f, 278.15f, 303.15f, 398.15f, new[] { SimHashes.Oxygen, SimHashes.CarbonDioxide },
                baseTraitId: ID + "Original", baseTraitName: "Glow Bulb");
            EntityTemplates.ExtendPlantToIrrigated(go, new PlantElementAbsorber.ConsumeInfo {
                tag = GameTags.Water, massConsumptionRate = 1f / 30f });
            go.AddOrGet<StandardCropPlant>();
            GameObject seed = EntityTemplates.CreateAndRegisterSeedForPlant(go, this as IHasDlcRestrictions,
                SeedProducer.ProductionType.Harvest, SEED_ID, "Glow Bulb Seed", "Plant it.",
                Assets.GetAnim("seed_bristleblossom_kanim"), "object", 1, new List<Tag> { GameTags.CropSeed },
                SingleEntityReceptacle.ReceptacleDirection.Top, default(Tag), 50, "Domesticated.");
            EntityTemplates.CreateAndRegisterPreviewForPlant(seed, ID + "_preview",
                Assets.GetAnim("bristleblossom_kanim"), "place", 1, 2);
            return go;
        }
        public void OnPrefabInit(GameObject inst) { }
        public void OnSpawn(GameObject inst) { }
        public string[] GetDlcIds() => null; // required under net48 (CS8702), see PITFALLS.md #8
    }
}
```

**Verify:** the seed appears in a Farm Tile's seed list and the sandbox spawner; planted, the plant shows growth % in
its info panel and drops the crop when harvested.

**Gotchas**
- Always pass `baseTraitId`/`baseTraitName`: the method creates a trait with that ID via `Db.Get().CreateTrait`
  `[code: AC/EntityTemplates.cs ExtendEntityToBasicPlant]`.
- The crop product must be a registered prefab ID (`PrickleFruitConfig.ID == "PrickleFruit"` `[code: AC/PrickleFruitConfig.cs]`).
- The `crop_id` overload looks the crop up in `TUNING.CROPS.CROP_TYPES`; the `Crop.CropVal` overload does not need that table.
- `this as IHasDlcRestrictions` is null for a config that does not implement it; vanilla does the same
  (`AC/PrickleFlowerConfig.cs`).

**Pointers:** `AC/PrickleFlowerConfig.cs` (full vanilla model incl. light needs via `Db.Get().PlantAttributes.MinLightLux`),
`AC/Crop.cs`, `AC/EntityTemplates.cs`. More: rooms-plants-critters.md.

## R7: Add a status item and a notification

**When to use:** show state on an object's info card / world icon, or raise a message in the notification bar.

**Steps**
1. Create the `StatusItem` once (static), after Assets exist: a `Db.Initialize` postfix or lazily on first use. Its
   constructor resolves the icon sprite through `Assets.GetSprite`, and the prefix constructor reads strings
   `STRINGS.<prefix>.STATUSITEMS.<ID>.NAME/TOOLTIP` immediately `[code: AC/StatusItem.cs]`.
2. Toggle it on an object: `GetComponent<KSelectable>().ToggleStatusItem(item, on, data)`; or `AddStatusItem` /
   `RemoveStatusItem` / `ReplaceStatusItem` (all return a `Guid` handle) `[code: AC/KSelectable.cs]`.
3. Dynamic text: `item.resolveStringCallback = (str, data) => ...` (or `SetResolveStringCallback`) and
   `resolveTooltipCallback`.
4. Notification: `new Notification(title, NotificationType, tooltipFunc, tooltipData, expires, ...)` and
   `go.AddOrGet<Notifier>().Add(n)`; remove with `Notifier.Remove(n)` `[code: AC/Notification.cs, AC/Notifier.cs]`.

```csharp
namespace MyMod {
    public static class MyStatus {
        public static StatusItem Overloaded;
        public static void Create() {   // call from a Db.Initialize postfix
            Overloaded = new StatusItem("MyMod_Overloaded", "Overloaded", "Too much {0} stored.", "",
                StatusItem.IconType.Exclamation, NotificationType.BadMinor, false, OverlayModes.None.ID);
            Overloaded.resolveStringCallback = (str, data) => string.Format(str, data);
        }
    }

    public class OverloadWatcher : KMonoBehaviour, ISim1000ms {
        [MyCmpGet] private KSelectable selectable;
        private Notification note;
        public void Sim1000ms(float dt) {
            bool over = Random.value < 0.01f;       // your condition
            selectable.ToggleStatusItem(MyStatus.Overloaded, over, "stuff");
            if (over && note == null) {
                note = new Notification("Box overloaded", NotificationType.BadMinor,
                    (list, data) => "One or more boxes are overloaded.");
                gameObject.AddOrGet<Notifier>().Add(note);
            } else if (!over && note != null) {
                gameObject.AddOrGet<Notifier>().Remove(note);
                note = null;
            }
        }
    }
}
```

**Verify:** select the object: the status line appears on its card (and a world icon if `showWorldIcon`); the
notification shows top-left with the object's name as notifier and clicking it focuses the object
(`Notifier.AutoClickFocus`).

**Gotchas**
- `IconType.Info` and `IconType.Exclamation` override the icon name ("dash", "status_item_exclamation"); with
  `IconType.Custom` pass a sprite name that exists, or the game logs "Status item '...' references a missing icon"
  `[code: AC/StatusItem.cs SetIcon]`.
- `allow_multiples: false` means one instance per `KSelectable`; toggling twice does not stack.
- `Notifier.Add` silently returns when `KScreenManager.Instance` is null or notifications are disabled
  (`DebugHandler.NotificationsDisabled`) `[code: AC/Notifier.cs]`.
- `NotificationType` values: Bad, Good, BadMinor, Neutral, Tutorial, Messages, DuplicantThreatening, Event,
  MessageImportant, Custom `[code: AC/NotificationType.cs]`.
- Status items on state machine states (`ToggleStatusItem` on a `State`) are the usual vanilla way; see state-machines.md.

**Pointers:** `AC/StatusItem.cs`, `AC/KSelectable.cs`, `AC/Notifier.cs`, `AC/Notification.cs`; vanilla collections
`Db.Get().BuildingStatusItems`, `MiscStatusItems`, `CreatureStatusItems` `[code: AC/Db.cs]`. Display side:
ui-screens-and-side-screens.md.

## R8: Add a side screen

**When to use:** a user control in the details panel of your building.

**Simplest: implement a vanilla control interface on a component of your prefab.** Each vanilla side screen's
`IsValidForTarget` looks for the interface with `GetComponent<I>()` (several also accept `GetSMI<I>()`):

| Interface (AC/<name>.cs) | Side screen shown | Notes |
|---|---|---|
| `ICheckboxControl` | `SingleCheckboxSideScreen` | component or SMI |
| `ISingleSliderControl` (: `ISliderControl`) | `SingleSliderSideScreen` | hidden if `GetSliderMin(0) == GetSliderMax(0)`; excluded for a few generator IDs |
| `IIntSliderControl` (: `ISliderControl`) | `IntSliderSideScreen` | component or SMI |
| `IUserControlledCapacity` | `CapacityControlSideScreen` | shown only if `ControlEnabled()` (default true) |
| `ISidescreenButtonControl` | `ButtonMenuSideScreen` | component or SMI; `SidescreenEnabled()` |
| `INToggleSideScreenControl` | `NToggleSideScreen` | component only |
| `IThresholdSwitch` | `ThresholdSwitchSideScreen` | component only |
| `IActivationRangeTarget` | `ActiveRangeSideScreen` | component only |
| `IMultiSliderControl`, `ICheckboxListGroupControl` | (multi-slider / checkbox list screens) | not traced |

`[code: AC/SingleCheckboxSideScreen.cs, AC/SingleSliderSideScreen.cs, AC/IntSliderSideScreen.cs, AC/CapacityControlSideScreen.cs,
AC/ButtonMenuSideScreen.cs, AC/NToggleSideScreen.cs, AC/ThresholdSwitchSideScreen.cs, AC/ActiveRangeSideScreen.cs]`

```csharp
using KSerialization;

namespace MyMod {
    [SerializationConfig(MemberSerialization.OptIn)]
    public class EcoToggle : KMonoBehaviour, ICheckboxControl {
        [Serialize] private bool eco;
        public string CheckboxTitleKey => "STRINGS.MYMOD.UI.ECOTOGGLE.TITLE";   // a registered string KEY
        public string CheckboxLabel => "Eco mode";
        public string CheckboxTooltip => "Halves power use.";
        public bool GetCheckboxValue() => eco;
        public void SetCheckboxValue(bool value) { eco = value; /* apply */ }
    }
}
// in the building config: go.AddOrGet<EcoToggle>();  (DoPostConfigureComplete)
```

**Custom screen:** subclass `SideScreenContent` (`IsValidForTarget(GameObject)` abstract; `SetTarget`, `ClearTarget`,
`GetSideScreenSortOrder`, `GetTitle` virtual) and insert a `DetailsScreen.SideScreenRef { name, screenPrefab, tab }` into
the private `DetailsScreen.sideScreens` list in a postfix on `DetailsScreen.OnPrefabInit` `[code: AC/SideScreenContent.cs,
AC/DetailsScreen.cs]`. PLib does exactly this: `PUIUtils.AddSideScreenContent<T>(uiPrefab)` /
`AddSideScreenContentWithOrdering<T>(targetClassName, insertBefore, uiPrefab)` `[code: PLib UI\PUIUtils.cs (PLib source)]`.
Building the UI without PLib means cloning an existing side screen prefab (see ui-screens-and-side-screens.md).

**Verify:** select the building: the checkbox panel appears with your title.

**Gotchas**
- The `*TitleKey` properties are string-table keys passed to `Strings.Get`, not display text; an unregistered key shows
  `MISSING.` text `[code: AC/SideScreenContent.cs GetTitle]`.
- `DetailsScreen` calls `IsValidForTarget` on the **prefab** (`screenPrefab`), and instantiates the screen only on first
  use; keep `IsValidForTarget` stateless `[code: AC/DetailsScreen.cs]`.
- Side-screen values are not saved unless you `[Serialize]` them (R10).
- Under net48, `IUserControlledCapacity` implementers must also write `public bool ControlEnabled() => true;`, and
  `ISidescreenButtonControl` implementers must write out its default-bodied members, or the build fails with CS8702
  (Summary; PITFALLS.md #8).
- `Activatable` (`AC/Activatable.cs`) is a compact vanilla example of `ISidescreenButtonControl`.

**Pointers:** see table; `AC/DetailsScreen.cs` (`SideScreenRef`, `sideScreens`); ui-screens-and-side-screens.md.

## R9: Add a mod options screen (PLib)

**When to use:** user-editable settings.

**How the game decides:** it does not. The vanilla `ModsScreen` builds rows with a manage button and an enable toggle
only; there is no options concept in `AC/ModsScreen.cs` or `AC/KMod/*` `[code: searched AC/ModsScreen.cs]`. PLib Options
adds the "Options" button with a postfix on `ModsScreen.BuildDisplay` for mods that registered an options class
`[code: PLib Options\POptions.cs ~line 310 (PLib source)]`. Without PLib: no button; read your own config file.

**Steps**
1. Embed PLib (Core + UI + Options): merge `PLibCore.dll`, `PLibUI.dll`, `PLibOptions.dll` into your DLL with ILRepack
   (common practice) or compile PLib's MIT sources into your project (e.g. into `src\MyMod\ThirdParty\PLib\`; steps in community-libraries.md "How to embed
   PLib"). Prebuilt DLLs: PLib's GitHub releases or NuGet.
2. Write an options class with `[ConfigFile]`, `[Option]`, optional `[Limit]` and `[RestartRequired]`.
3. In `OnLoad`: `PUtil.InitLibrary(false)` then `new POptions().RegisterOptions(this, typeof(MyOptions))`.
4. Read values with `POptions.ReadSettings<MyOptions>()` (returns null when no file yet) or via `SingletonOptions<T>.Instance`.

```csharp
using Newtonsoft.Json;
using PeterHan.PLib.Core;
using PeterHan.PLib.Options;

namespace MyMod {
    [JsonObject(MemberSerialization.OptIn)]
    [ConfigFile("config.json", true, true)]   // file name, indent, shared location (mods/config/<assembly>/)
    [RestartRequired]
    public sealed class MyOptions : SingletonOptions<MyOptions> {
        [Option("Box power (W)", "Power drawn by the powered box.", "General")]
        [Limit(1, 100)] [JsonProperty] public float BoxWatts { get; set; } = 5f;

        [Option("Verbose log", "Write extra lines to Player.log.", "General")]
        [JsonProperty] public bool Verbose { get; set; }
    }

    public sealed class MyModMain : KMod.UserMod2 {
        public override void OnLoad(Harmony harmony) {
            base.OnLoad(harmony);
            PUtil.InitLibrary(false);
            new POptions().RegisterOptions(this, typeof(MyOptions));
            Debug.Log("[MyMod] watts=" + MyOptions.Instance.BoxWatts);
        }
    }
}
```

**Verify:** Mods screen shows an Options button on your row; OK writes the JSON file (path from
`POptions.GetConfigFilePath(typeof(MyOptions))`); restart prompt appears when `[RestartRequired]`.

**Gotchas**
- Default config location is the mod folder, which a Workshop update replaces; `SharedConfigLocation = true` writes to
  `<mods>/config/<assembly name>/` instead `[code: POptions.GetConfigPath, ConfigFileAttribute]`. The project flagged
  this for its own release `[reports/build10-options-and-release.md §4]`.
- Option titles/tooltips may be string-table keys; PLib looks text up in the string table first (the project's mod uses
  keys like `STRINGS.MCCORE.OPTIONSSCREEN.*`) `[reports/build10-options-and-release.md]`.
- Several mods carry PLib; the newest copy applies the shared patches once per process (`KMod.Mod.PostLoad`,
  `ModsScreen.BuildDisplay`, `Localization.Initialize`, `Debug.LogFormat`, two TMP_InputField methods)
  `[reports/build10-options-and-release.md §3.2]`.
- With Krafs.Publicizer, PLib sources need `DoNotPublicize` entries for a few protected overrides (see `PerfMod.csproj`).
- Wrap PLib init in try/catch so a PLib failure does not kill the mod (the performance mod does).
- New defaults do not reach users who already have a config file (values are written on first save).
- **On U60 the Options button does not appear at all** unless PLib's start-up is completed by hand: PLib's bootstrap
  prefix on `KMod.Mod.PostLoad` never runs there. Call the registry's `ApplyLatest` from a `DLLLoader.PostLoadDLLs`
  prefix (community-libraries.md "PLib on U60", PITFALLS #133) [measured: the test mod, U60-763612, 2026-11-18].
- Long option tooltips run across the screen unless wrapped (PITFALLS #135).

**Pointers:** a mod class such as `src\MyMod\MyModMod.cs` (registration:
`new POptions().RegisterOptions(this, typeof(Options))`), `Core\Options.cs` (attribute use), `Core\OptionsScreen\`
(a custom options window), PLib `Options\POptions.cs`, `SingletonOptions.cs`, `ConfigFileAttribute.cs`, `OptionAttribute.cs`,
`LimitAttribute.cs`. More: community-libraries.md.

## R10: Read/write extra save data

**When to use:** state that must survive save/load.

**Steps**
1. Put `[SerializationConfig(MemberSerialization.OptIn)]` on a `KMonoBehaviour` and `[Serialize]` on each field to save
   (`KSerialization.Serialize` attribute class) `[code: FP/KSerialization/SerializationConfig.cs, Serialize.cs]`.
2. Add the component to a prefab that is saved (a building or entity config: `go.AddOrGet<T>()`). On save,
   `SaveLoadRoot` writes every `KMonoBehaviour` on the object (type name + byte length + fields) unless the type has
   `[SkipSaveFileSerialization]` `[code: AC/SaveLoadRoot.cs]`.
3. Colony-wide singleton: add your component to the `SaveGame` object in a postfix on `SaveGame.OnPrefabInit`. Vanilla
   adds `EntombedItemManager` and `WorldGenSpawner` there the same way `[code: AC/SaveGame.cs OnPrefabInit]`.
4. Post-load fix-ups: a parameterless method marked `[OnDeserialized]` (`System.Runtime.Serialization`) is invoked after
   fields are read (`template.onDeserialized.Invoke(obj, null)`); `[OnSerializing]` before writing
   `[code: FP/KSerialization/DeserializationTemplate.cs, DeserializationMapping.cs]`.

```csharp
using System.Runtime.Serialization;
using KSerialization;

namespace MyMod {
    [SerializationConfig(MemberSerialization.OptIn)]
    public class ColonyStats : KMonoBehaviour {
        public static ColonyStats Instance;
        [Serialize] public int boxesBuilt;
        [Serialize] public float lastEventTime;

        protected override void OnPrefabInit() { Instance = this; }
        protected override void OnCleanUp() { if (Instance == this) Instance = null; }

        [OnDeserialized] private void OnDeserialized() {
            if (boxesBuilt < 0) boxesBuilt = 0;   // validate old/foreign data
        }
    }

    [HarmonyPatch(typeof(SaveGame), "OnPrefabInit")]
    static class SaveGame_OnPrefabInit_Patch {
        static void Postfix(SaveGame __instance) => __instance.gameObject.AddOrGet<ColonyStats>();
    }
}
```

**Verify:** change the value, save, reload: the value persists. Player.log shows no "Expected to be at offset" warnings
(field layout mismatch) `[code: AC/SaveLoadRoot.cs LoadInternal]`.

**What happens if the mod is removed**
- A component type with no matching component on the loaded object is skipped by its recorded byte length
  (`reader.SkipBytes`), silently `[code: AC/SaveLoadRoot.cs LoadInternal]`.
- A whole object whose prefab no longer exists (your building) is skipped with "Could not find prefab '<id>'"
  `[code: AC/SaveManager.cs Load]`; it vanishes from the colony.
- The game warns on load when the save's active-mod footprint differs (`modManager.MatchFootprint`) `[code: AC/SaveLoader.cs]`.

**Gotchas**
- Use `OptIn`; `OptOut` saves every field including references that cannot serialize.
- Adding/removing `[Serialize]` fields between versions is tolerated (fields are matched by name in the type template)
  `[inferred from FP/KSerialization/DeserializationTemplate.cs; see save-load-and-serialization.md]`.
- Static fields are not saved; reset statics on `OnCleanUp` or `App.LoadScene` to avoid leaking across loads.

**Pointers:** `AC/SaveLoadRoot.cs`, `AC/SaveManager.cs`, `AC/SaveGame.cs`, `FP/KSerialization/*`. More:
save-load-and-serialization.md.

## R11: Localisation

**When to use:** any player-visible text (needed for R3, R5-R8 even in English).

**Steps**
1. Declare a static class tree with `public static LocString` fields mirroring the game key path.
2. In `OnLoad`, call `LocString.CreateLocStringKeys(typeof(STRINGS), null)`. With `parent_path` null the keys start at
   the class name, so `MyMod.STRINGS.BUILDINGS.PREFABS.X.NAME` becomes key `STRINGS.BUILDINGS.PREFABS.X.NAME`; each field
   is pushed with `Strings.Add(key, text)` `[code: AC/LocString.cs CreateLocStringKeys]`.
3. Translations: ship `<mod>/translations/<code>.po` (msgctxt = key, msgstr = text). In a postfix on
   `Localization.Initialize`, read `Localization.GetLocale()?.Code`, load the file with
   `Localization.LoadStringsFile(path, false)`, overwrite your fields with
   `Localization.OverloadStrings(dict, "STRINGS", typeof(STRINGS), ref e1, ref e2, ref e3)`, then call
   `CreateLocStringKeys` again so the string table gets the translated text `[code: AC/Localization.cs]`.

```csharp
using System.IO;

namespace MyMod {
    public static class STRINGS {
        public static class BUILDINGS { public static class PREFABS { public static class MYMOD_POWEREDBOX {
            public static LocString NAME = "Powered Box";
            public static LocString DESC = "A box that uses power.";
            public static LocString EFFECT = "Consumes power. Does nothing else.";
        } } }
        public static class MYMOD { public static class UI { public static class ECOTOGGLE {
            public static LocString TITLE = "Eco settings";
        } } }
    }

    [HarmonyPatch(typeof(Localization), nameof(Localization.Initialize))]
    static class Localization_Initialize_Patch {
        static void Postfix() {
            try {
                Localization.Locale locale = Localization.GetLocale();
                string po = locale == null ? null
                    : Path.Combine(MyModMain.Dir, "translations", locale.Code + ".po");
                if (po != null && File.Exists(po)) {
                    string e1 = "", e2 = "", e3 = "";
                    Localization.OverloadStrings(Localization.LoadStringsFile(po, false), "STRINGS",
                        typeof(STRINGS), ref e1, ref e2, ref e3);
                }
            } catch (System.Exception e) { Debug.LogWarning("[MyMod] translation: " + e); }
            LocString.CreateLocStringKeys(typeof(STRINGS), null);
        }
    }
}
// and in OnLoad: LocString.CreateLocStringKeys(typeof(STRINGS), null);  (English baseline)
```

**Verify:** the building name shows correctly; switch language (preinstalled `zh`/`ko`/`ru` locales exist,
`Localization.PreinstalledLanguages`) and restart: translated text appears. A missing key shows as `MISSING.STRINGS...`.

**Gotchas**
- `OnLoad` runs before `Localization.Initialize`, so `GetLocale()` is null there `[code: AC/Global.cs:348-354, AC/Localization.cs]`.
- `Localization.RegisterForTranslation(typeof(T))` registers **namespace**-rooted keys: it uses `T.Namespace + "."` as
  prefix and walks every top-level class of that namespace, so for `MyMod.STRINGS` the keys become
  `MyMod.STRINGS...`, which do not match the game's `STRINGS.BUILDINGS...` lookups. It also overwrites the LocString keys
  `[code: AC/Localization.cs RegisterForTranslation, CollectLocStringTreeRoots]`. If you use it (for template generation
  with `Localization.GenerateStringsTemplate`), call `CreateLocStringKeys(typeof(STRINGS), null)` afterwards.
- `OverloadStrings` rejects translations whose `{0}` parameters or `<link>` tags differ from English and logs
  "TRANSLATION ERROR!" `[code: AC/Localization.cs OverloadStrings, ValidateTranslatedString]`.
- `Locale.Code` is the short code from the locale table ("zh", "ko", "ru", ...), derived from the .po `Language:` header
  (preinstalled zh file says `zh_CN`) `[code: AC/Localization.cs Locale table, GetLocale(string[])]` `[inferred: exact mapping]`.
- Inside a mod class named `STRINGS`, the game's `STRINGS.UI` is shadowed; write `global::STRINGS.UI...`.
- A mod `strings/` folder and root `.po` files are the game's own translation-mod mechanism (`Content.Strings` /
  `Content.Translation`), separate from this recipe `[code: AC/KMod/Mod.cs AddDirectory, AddFile]`.

**Pointers:** `AC/LocString.cs`, `AC/Localization.cs`, `FP/Strings.cs` (`Strings.Add`, `Strings.Get`, `TryGet`).
More: strings-and-localisation.md.

## R12: Run code every sim tick vs every frame

**When to use:** periodic logic.

**Mechanism (verified)**
- A `KMonoBehaviour` that implements any of `ISimEveryTick`, `ISim33ms`, `ISim200ms`, `ISim1000ms`, `ISim4000ms`,
  `IRenderEveryTick`, `IRender200ms`, `IRender1000ms` is registered with `SimAndRenderScheduler.instance.Add(this,
  simRenderLoadBalance)` in `Spawn()` (if `autoRegisterSimRender`, default true) and removed on destroy
  `[code: FP/KMonoBehaviour.cs Spawn, OnDestroy; FP/SimAndRenderScheduler.cs Add]`.
- `Game.Update` calls `SimEveryTick(Time.deltaTime)`: dt clamped to 0.2 s, accumulated, and one 1/60 s sub-tick run per
  1/60 s of scaled time; every 12th sub-tick runs `UnsafeSim200ms(0.2)` (native sim step); each sub-tick calls
  `StateMachineUpdater.AdvanceOneSimSubTick()`, which advances the sim bucket groups `[code: AC/Game.cs Update, SimEveryTick]`.
- Render buckets advance from `Game.LateUpdate` with `Time.unscaledDeltaTime` `[code: AC/Game.cs:1610-1611]`.
- Pause sets `Time.timeScale = 0` `[code: AC/SpeedControlScreen.cs]`, so scaled dt is 0: no sim sub-ticks, no `ISim*`
  callbacks. Render-rate callbacks and Unity `Update` keep running while paused.
- Game speed (timeScale) raises the number of sub-ticks per frame, so `ISim*` callbacks run more often per real second;
  their `dt` stays in game seconds.
- Bucket periods per sub-tick: every tick (1), 33 ms (2), 200 ms (12), 1000 ms (60), 4000 ms (240); load-balanced
  types are spread over the period `[code@744825: FINDINGS.md §5, FP/StateMachineUpdater.cs]`.

| Need | Use | Runs when paused | dt |
|---|---|---|---|
| Gameplay logic, coarse (most cases) | `ISim1000ms` / `ISim4000ms` | no | game seconds |
| Gameplay logic, responsive | `ISim200ms` | no | game seconds |
| Tight gameplay coupling (rare, costly) | `ISim33ms` / `ISimEveryTick` | no | game seconds |
| Visuals that follow game state | `IRender200ms` / `IRender1000ms` | yes | real seconds |
| Per-frame visuals/UI | `IRenderEveryTick` or Unity `Update()` | yes | real seconds |
| Per-colony global tick without an entity | a `KMonoBehaviour` added to the `Game` object (postfix `Game.OnPrefabInit`) implementing `ISim1000ms` | per interface | - |
| Logic per state | state-machine `Update(..., UpdateRate.SIM_1000ms)` | as sim | see state-machines.md |

```csharp
namespace MyMod {
    public class ColonyTicker : KMonoBehaviour, ISim4000ms, IRender1000ms {
        public void Sim4000ms(float dt) { /* gameplay: dt in game seconds, never while paused */ }
        public void Render1000ms(float dt) { /* visuals: also while paused */ }
    }

    [HarmonyPatch(typeof(Game), "OnPrefabInit")]
    static class Game_OnPrefabInit_Patch {
        static void Postfix(Game __instance) => __instance.gameObject.AddOrGet<ColonyTicker>();
    }
}
```
(Set `simRenderLoadBalance = true` in `OnPrefabInit` for per-entity components with many instances.)

**Verify:** log once per call with `GameClock.Instance.GetTime()`; pause and confirm only render calls continue; at
speed 3 the sim call count per real second rises.

**Gotchas**
- Interfaces are only auto-registered on `KMonoBehaviour`, at spawn; adding an interface to an already spawned component
  type at runtime is not possible, and a plain `MonoBehaviour` gets nothing.
- All callbacks run on the main thread inside the frame; heavy `ISimEveryTick` work costs frame time at every speed.
- First sim sub-tick of a session waits for the first 200 ms step (`hasFirstSimTickRun`) `[code: AC/Game.cs SimEveryTick]`.
- Use `Game.Instance` null checks in code that may run on the main menu.

**Pointers:** `FP/SimAndRenderScheduler.cs`, `FP/StateMachineUpdater.cs`, `AC/Game.cs`, `FP/ISim*.cs`, `FP/IRender*.cs`.
More: frame-loop-and-scheduler.md, performance-and-threading.md.

## R13: Add a trait or effect

**When to use:** temporary (effect) or permanent (trait) attribute modifiers, mostly on duplicants.

**Steps (effect)**
1. In a `Db.Initialize` postfix: `new Klei.AI.Effect(id, name, description, durationSeconds, show_in_ui,
   trigger_floating_text, is_bad)`, add `AttributeModifier`s with `effect.Add(...)`, register with
   `Db.Get().effects.Add(effect)` `[code: AC/Klei.AI/Effect.cs, AC/Klei.AI/Modifier.cs, AC/ModifierSet.cs effects]`.
2. Apply at runtime: `go.GetComponent<Effects>().Add(id, should_save: true)`; query with `Effects.Get(id)`
   `[code: AC/Klei.AI/Effects.cs]`.

**Steps (trait)**
1. In a `Db.Initialize` postfix: `Trait t = Db.Get().CreateTrait(id, name, desc, null, should_save: true, null,
   positive_trait: true, is_valid_starter_trait: true)`; `t.Add(new AttributeModifier(...))` `[code: AC/ModifierSet.cs CreateTrait]`.
   Vanilla wraps the same calls in `TraitUtil.Create*` helpers listed in `TUNING.TRAITS.TRAIT_CREATORS`
   `[code: AC/Klei.AI/TraitUtil.cs, AC/TUNING/TRAITS.cs]`.
2. To let new duplicants roll it, add a `TUNING.DUPLICANTSTATS.TraitVal { id, rarity, mutuallyExclusiveTraits }` to
   `DUPLICANTSTATS.GOODTRAITS` (or `BADTRAITS`) `[code: AC/TUNING/DUPLICANTSTATS.cs]`.
3. Give it directly: `go.GetComponent<Klei.AI.Traits>().Add(Db.Get().traits.Get(id))` `[code: AC/Klei.AI/Traits.cs]`.

```csharp
using Klei.AI;
using TUNING;

namespace MyMod {
    [HarmonyPatch(typeof(Db), nameof(Db.Initialize))]
    static class TraitsEffects_Patch {
        public const string EFFECT = "MyMod_PepTalk", TRAIT = "MyMod_Sprinter";
        static void Postfix() {
            var db = Db.Get();
            var fx = new Effect(EFFECT, "Pep Talk", "Feeling motivated.", 600f, true, true, false);
            fx.Add(new AttributeModifier(db.Attributes.Athletics.Id, 2f, "Pep Talk"));
            db.effects.Add(fx);

            Trait t = db.CreateTrait(TRAIT, "Sprinter", "Runs a little faster.", null, true, null, true, true);
            t.Add(new AttributeModifier(db.Attributes.Athletics.Id, 3f, "Sprinter"));
            DUPLICANTSTATS.GOODTRAITS.Add(new DUPLICANTSTATS.TraitVal {
                id = TRAIT, rarity = DUPLICANTSTATS.RARITY_UNCOMMON });
        }
    }
}
// runtime: dupe.GetComponent<Effects>().Add(TraitsEffects_Patch.EFFECT, true);
```

**Verify:** apply the effect and open the duplicant's Vitals/Status: "Pep Talk" listed with +2 Athletics and a timer.
Reroll printing-pod candidates until the trait shows (rarity affects odds).

**Gotchas**
- The `Effect` constructor has several overloads with optional args; with exactly 7 arguments the
  `(…, bool is_bad, Emote emote = null, …)` overload is chosen. Duration is in seconds (600 = one cycle).
- Effects are saved by ID when `should_save` is true; removing the mod leaves an unknown ID in saves (behaviour not
  investigated).
- Attribute IDs: use `Db.Get().Attributes.<X>.Id` or amount delta/max attributes, e.g.
  `Db.Get().Amounts.Stress.deltaAttribute.Id` `[code: AC/Database/Attributes.cs, AC/Database/Amounts.cs, AC/Klei.AI/Amount.cs]`.
- Trait name/description strings are passed directly; for translation use LocStrings (R11).

**Pointers:** `AC/Klei.AI/Effect.cs`, `Effects.cs`, `Trait.cs`, `Traits.cs`, `TraitUtil.cs`, `AC/ModifierSet.cs`,
`AC/MinionStartingStats.cs` (`GenerateTraits`, private). More: attributes-traits-skills-effects.md.

## R14: Add a chore / workable

**When to use:** "a duplicant walks here and works for N seconds, then something happens".

**Steps**
1. Subclass `Workable`; set the time in `OnPrefabInit` with `SetWorkTime(seconds)`; override `OnStartWork`,
   `OnWorkTick` (return true to finish early), `OnStopWork`, `OnCompleteWork` (all take `WorkerBase`) `[code: AC/Workable.cs]`.
2. Create the chore when needed: `new WorkChore<T>(choreType, this, only_when_operational: false, ...)`; keep the
   reference; cancel with `chore.Cancel(reason)`; null it in `OnCompleteWork` `[code: AC/WorkChore.cs, AC/Chore.cs]`.
3. Pick a `ChoreType` from `Db.Get().ChoreTypes` that matches the duty column the player expects (e.g. `Toggle` for
   operating switches, `Repair`, `EmptyStorage`, `Art`, `Research`) `[code: AC/Database/ChoreTypes.cs]`; the type decides
   which errand column and personal priority apply.
4. For the priority tool, add `Prioritizable.AddRef(go)` in the config (WorkChore reads
   `target.GetComponent<Prioritizable>()`) `[code: AC/WorkChore.cs, AC/Prioritizable.cs]`.

```csharp
namespace MyMod {
    public class PolishWorkable : Workable {
        private Chore chore;
        protected override void OnPrefabInit() { base.OnPrefabInit(); SetWorkTime(20f); }
        public void RequestPolish() {
            if (chore == null)
                chore = new WorkChore<PolishWorkable>(Db.Get().ChoreTypes.Toggle, this, only_when_operational: false);
        }
        protected override void OnCompleteWork(WorkerBase worker) {
            base.OnCompleteWork(worker);
            chore = null;
            Debug.Log("[MyMod] polished by " + worker.name);
        }
        protected override void OnCleanUp() {
            if (chore != null) { chore.Cancel("object removed"); chore = null; }
            base.OnCleanUp();
        }
    }
}
// config: go.AddOrGet<PolishWorkable>(); Prioritizable.AddRef(go);  trigger RequestPolish() e.g. from ISidescreenButtonControl
```

**Verify:** after `RequestPolish`, the errand appears in the building's Errands tab and a duplicant with that duty
enabled performs it; log line on completion.

**Gotchas**
- `WorkChore` defaults `only_when_operational: true`; a building that is not operational (no power, disabled) never gets
  worked unless you pass false.
- Work animations: `workAnims` / `overrideAnims` fields on `Workable` (default `working_pre`, `working_loop`); without an
  override kanim the dupe plays a generic interact `[inferred]`.
- A chore holds a reference to the target; always cancel it in `OnCleanUp`.
- `Activatable` (`AC/Activatable.cs`) is a compact vanilla model: chore on demand, `Prioritizable.AddRef/RemoveRef`, cancel.

**Pointers:** `AC/Workable.cs`, `AC/WorkChore.cs`, `AC/StandardChoreBase.cs` (`Cancel`), `AC/Database/ChoreTypes.cs`.
More: duplicants-brains-chores.md.

## R15: Gate content by DLC

**When to use:** content that needs (or must not have) Spaced Out (`EXPANSION1_ID`) or another DLC.

**Levels**
1. **Whole mod:** `mod_info.yaml` `requiredDlcIds: [EXPANSION1_ID]` / `forbiddenDlcIds: [...]`; the mod is only loaded
   when `DlcManager.IsCorrectDlcSubscribed(info)` `[code: AC/KMod/Mod.cs GetMostSuitableArchive]`. Unrecognised IDs log a
   warning. `supportedContent` is deprecated.
2. **Building:** override `GetRequiredDlcIds()` / `GetForbiddenDlcIds()` on the `IBuildingConfig`;
   `BuildingConfigManager.RegisterBuilding` returns early when not satisfied `[code: AC/IBuildingConfig.cs,
   AC/BuildingConfigManager.cs]`. `GetDlcIds()` is `[Obsolete]`.
3. **Entity:** implement `IHasDlcRestrictions` (`FP/IHasDlcRestrictions.cs`) on the `IEntityConfig`. `GetDlcIds` on an
   entity config logs "implements GetDlcIds, which is obsolete"; an entity config that has the two methods but does not
   declare the interface logs an error; `IMultiEntityConfig` must not implement it (wrap each config instead)
   `[code: AC/EntityConfigManager.cs]`.
4. **Runtime:** `DlcManager.IsExpansion1Active()` (= `IsContentSubscribed("EXPANSION1_ID")`: owned and enabled in content
   settings), `DlcManager.IsContentSubscribed(id)`, `Game.IsDlcActiveForCurrentSave(id)` for the loaded save
   `[code: FP/DlcManager.cs, AC/Game.cs]`.

IDs: `DlcManager.VANILLA_ID = ""`, `EXPANSION1_ID`, `DLC2_ID`, `DLC3_ID`, `DLC4_ID`, `DLC5_ID`; arrays
`DlcManager.EXPANSION1`, `DLC2`, ... `[code: FP/DlcManager.cs]`.

```csharp
namespace MyMod {
    public class RadBoxConfig : IBuildingConfig {
        public override string[] GetRequiredDlcIds() => DlcManager.EXPANSION1;
        public override BuildingDef CreateBuildingDef() { /* ... */ return null; }
        public override void DoPostConfigureComplete(GameObject go) { }
    }

    public class SpaceCritterConfig : IEntityConfig, IHasDlcRestrictions {
        public string[] GetRequiredDlcIds() => DlcManager.EXPANSION1;
        public string[] GetForbiddenDlcIds() => null;
        public string[] GetAnyRequiredDlcIds() => null; // default member: must be written out under net48
        public GameObject CreatePrefab() { /* ... */ return null; }
        public void OnPrefabInit(GameObject inst) { }
        public void OnSpawn(GameObject inst) { }
        public string[] GetDlcIds() => null; // required under net48 (CS8702), see PITFALLS.md #8
    }
}
// runtime: if (DlcManager.IsExpansion1Active()) { ... }
```
(The `return null` bodies are placeholders; a real config must return a def/prefab.)

**Verify:** start a base-game colony and a Spaced Out colony; the gated building is absent from the plan menu in the
wrong mode. Player.log shows the `requiredDlcIds=...` line for the mod at load `[code: AC/KMod/Mod.cs ModDevLog]`.

**Gotchas**
- "Subscribed" is process-wide content settings, not the current save; use `Game.IsDlcActiveForCurrentSave` for
  save-specific behaviour.
- Tech tree and some tech IDs differ per DLC (R3).
- Plan menu categories can themselves be DLC-gated (`PlanInfo` "HEP" takes `DlcManager.EXPANSION1`) `[code: AC/TUNING/BUILDINGS.cs]`.

**Pointers:** `FP/DlcManager.cs`, `FP/IHasDlcRestrictions.cs`, `AC/EntityConfigManager.cs`, `AC/BuildingConfigManager.cs`.
More: worlds-clusters-dlc.md, mod-loading-and-packaging.md.

## R16: Spawn an entity at a cell at runtime, and drop an element

**When to use:** debug tools, events, rewards. **Main thread only** (Unity objects and `SimMessages` P/Invokes).

**Steps**
1. Get the prefab: `Assets.GetPrefab(tag)` (or `Assets.TryGetPrefab`, null if missing) `[code: AC/Assets.cs]`.
2. Position: `Grid.CellToPosCBC(cell, layer)` (cell bottom-centre) or `Grid.CellToPosCCC` (centre); check
   `Grid.IsValidCell(cell)` `[code: AC/Grid.cs]`.
3. Instantiate with `GameUtil.KInstantiate(prefab, pos, layer)` (sets z from the layer) then **`SetActive(true)`**:
   prefabs are inactive templates (vanilla: `AC/SandboxSpawnerTool.cs`) `[code: AC/GameUtil.cs]`.
4. Elements as debris: `ElementLoader.FindElementByHash(h).substance.SpawnResource(pos, kg, kelvin, byte.MaxValue, 0)`
   `[code: AC/Substance.cs, AC/ElementLoader.cs]`.
5. Elements into the cell: `SimMessages.AddRemoveSubstance(cell, SimHashes.X, CellEventLogger.Instance.ElementEmitted,
   kg, kelvin, byte.MaxValue, 0)` (adds mass; negative removes) or `SimMessages.ReplaceAndDisplaceElement(cell, h,
   CellEventLogger.Instance.SandBoxTool, kg, kelvin)` `[code: AC/SimMessages.cs, AC/CellEventLogger.cs]`.

```csharp
namespace MyMod {
    public static class Spawn {
        public static GameObject Critter(string prefabId, int cell) {
            if (!Grid.IsValidCell(cell)) return null;
            GameObject prefab = Assets.TryGetPrefab(prefabId.ToTag());
            if (prefab == null) return null;
            GameObject go = GameUtil.KInstantiate(prefab, Grid.CellToPosCBC(cell, Grid.SceneLayer.Creatures),
                Grid.SceneLayer.Creatures);
            go.SetActive(true);
            return go;
        }
        public static void Water(int cell, float kg) {
            Element water = ElementLoader.FindElementByHash(SimHashes.Water);
            water.substance.SpawnResource(Grid.CellToPosCCC(cell, Grid.SceneLayer.Ore), kg, 293.15f, byte.MaxValue, 0);
            // or straight into the sim grid:
            SimMessages.AddRemoveSubstance(cell, SimHashes.Water, CellEventLogger.Instance.ElementEmitted,
                kg, 293.15f, byte.MaxValue, 0);
        }
    }
}
```

**Verify:** the object appears at the cell; for `SimMessages` the cell's mass changes on the next sim step (visible in
the element overlay / cell hover), not in the same frame.

**Gotchas**
- `disease_idx = byte.MaxValue` means no disease (vanilla convention).
- `SimMessages` calls are queued for the native sim and applied at the next `Game.StepTheSim`; reading `Grid.Mass[cell]`
  right after shows the old value `[code: AC/Game.cs UnsafeSim200ms]` `[inferred: timing]`.
- Buildings are not spawned this way; use `BuildingDef.Build(cell, orientation, storage, selected_elements, temperature,
  ...)` `[code: AC/BuildingDef.cs]` (details in db-configs-and-buildings.md).
- Do not spawn during load (`Game.Instance.IsLoading()`) or from worker threads.

**Pointers:** `AC/SandboxSpawnerTool.cs`, `AC/GameUtil.cs KInstantiate`, `FP/Util.cs KInstantiate`, `AC/SimMessages.cs`,
`AC/Grid.cs`. More: entity-model.md, native-sim-grid-elements.md.

## R17: Debug-only hotkey

**When to use:** test helpers (spawn, toggle a feature) that must not affect normal play.

**Steps**
1. Create a `GameObject` with a `MonoBehaviour` in `OnLoad`, `Object.DontDestroyOnLoad` it (for example a
   small `Core\Ticker.cs` class).
2. In `Update`, return unless `Game.Instance != null` and `DebugHandler.enabled` (debug mode on) or
   `Game.Instance.SandboxModeActive` `[code: AC/DebugHandler.cs, AC/Game.cs]`.
3. Read keys with legacy `Input.GetKeyDown(KeyCode.X)` (the game itself uses legacy `Input`, e.g. `Game.LateUpdate`);
   reference `UnityEngine.InputLegacyModule.dll`.
4. Use `DebugHandler.GetMouseCell()` for the hovered cell.

```csharp
namespace MyMod {
    public class DebugKeys : MonoBehaviour {
        void Update() {
            if (Game.Instance == null || !DebugHandler.enabled) return;
            if (Input.GetKey(KeyCode.LeftControl) && Input.GetKeyDown(KeyCode.F9)) {
                int cell = DebugHandler.GetMouseCell();
                Spawn.Water(cell, 100f);     // R16
            }
        }
    }
}
// OnLoad: var go = new GameObject("MyModDebugKeys"); Object.DontDestroyOnLoad(go); go.AddComponent<DebugKeys>();
```

**Verify:** enable debug mode (see debugging-and-testing.md), hover a cell, press Ctrl+F9.

**Gotchas:** keys fire while the player types in a text field unless you check input focus (not investigated); a
rebindable action needs PLib Actions or the game's `Action` enum (not investigated).

**Pointers:** `AC/DebugHandler.cs`, `AC/Game.cs SandboxModeActive / DebugOnlyBuildingsAllowed`. More: debugging-and-testing.md.

## R18: Add a research tech node

**Status: pointers only, not investigated end to end.** Adding an unlock to an existing tech is R3 step 6 (verified).

- Techs are built in `Techs.Init()` with `new Tech(id, List<string> unlockedItemIDs, techs, overrideDefaultCosts)`;
  the constructor reads `STRINGS.RESEARCH.TECHS.<ID>.NAME/DESC` `[code: AC/Database/Techs.cs, AC/Tech.cs]`.
- `Db.Initialize` then calls `Techs.Load(tree_file)` with the base or Spaced Out research tree asset, which sets node
  layout and prerequisites `[code: AC/Db.cs:182-183, AC/Database/Techs.cs Load]`; a new node needs prerequisites and a
  position that this loader does not provide. Tier/cost tables: `Techs.TECH_TIERS`, `Techs.GetTier`.
- Community libraries handle this (PLib ships a `PLibDatabase.dll` in its releases; its tech API was not checked).

## Changed in U60

- DLC restrictions: `IBuildingConfig.GetDlcIds` and `IEntityConfig.GetDlcIds` are `[Obsolete]`; use
  `GetRequiredDlcIds` / `GetForbiddenDlcIds` (`IHasDlcRestrictions`). `mod_info.yaml` `supportedContent` is deprecated in
  favour of `requiredDlcIds` / `forbiddenDlcIds`. Compared against `AC@744825/` only where noted in other files; these
  APIs are as found in U60 `[code: AC/IBuildingConfig.cs, AC/IEntityConfig.cs, AC/KMod/Mod.cs]`.
- `ElementLoader.CollectElementsFromYAML` uses `KYaml.LoadFile<ElementEntryCollection>` in both 744825 and U60
  (compared `AC@744825/ElementLoader.cs`). A Klei bug report says a YAML-loader change in a beta broke modded element
  loading `[web: https://forums.kleientertainment.com/klei-bug-tracker/oni_beta/elementloader-yaml-loader-change-breaks-modded-element-loading-r52663/, unverified]`.
- Workable callbacks take `WorkerBase` (not `Worker`) in U60 `[code: AC/Workable.cs]`; when that changed was not checked.
- Other recipes were checked against U60 only.

## Not investigated

- Compiling or running any example in game (all are desk-checked against the decompile).
- New critter species from scratch (brain, nav grids, anim requirements), codex entries.
- Element substance visuals, `SimHashes` name handling, element save compatibility (R4).
- New tech nodes (R18), key rebinding (R17), `IMultiSliderControl` / `ICheckboxListGroupControl` screens.
- What happens to saved effect/trait IDs and serialized component data of a removed mod beyond the skip paths in R10.
- Building custom side-screen UI without PLib.

## Sources

Decompile (U60): `AC/KMod/{Mod,UserMod2,DLLLoader,KModHeader,KModUtil,Directory,Manager}.cs`, `AC/Global.cs`,
`AC/Assets.cs`, `AC/LegacyModMain.cs`, `AC/Db.cs`, `AC/ModifierSet.cs`, `AC/EntityModifierSet.cs`, `AC/IBuildingConfig.cs`,
`AC/IEntityConfig.cs`, `AC/IMultiEntityConfig.cs`, `AC/BuildingTemplates.cs`, `AC/BuildingDef.cs`, `AC/BuildingConfigManager.cs`,
`AC/GeneratedBuildings.cs`, `AC/ModUtil.cs`, `AC/TUNING/{BUILDINGS,MATERIALS,DECOR,NOISE_POLLUTION,DUPLICANTSTATS,TRAITS,CREATURES}.cs`,
`AC/Database/{Techs,TechItems,ChoreTypes,Attributes,Amounts}.cs`, `AC/Tech.cs`, `AC/FloorLampConfig.cs`,
`AC/ManualGeneratorConfig.cs`, `AC/SmallSculptureConfig.cs`, `AC/LogicPorts.cs`, `AC/LogicOperationalController.cs`,
`AC/ElementLoader.cs`, `AC/ElementData/ElementEntry.cs`, `AC/EntityTemplates.cs`, `AC/EntityConfigManager.cs`,
`AC/HatchConfig.cs`, `AC/BabyHatchConfig.cs`, `AC/BaseHatchConfig.cs`, `AC/HatchTuning.cs`, `AC/ChoreTable.cs`, `AC/Diet.cs`,
`AC/FertilityMonitor.cs`, `AC/PrickleFlowerConfig.cs`, `AC/PrickleFruitConfig.cs`, `AC/Crop.cs`, `AC/StatusItem.cs`,
`AC/KSelectable.cs`, `AC/Notifier.cs`, `AC/Notification.cs`, `AC/NotificationType.cs`, `AC/OverlayModes.cs`,
`AC/DetailsScreen.cs`, `AC/SideScreenContent.cs`, the side screens and control interfaces listed in R8, `AC/Activatable.cs`,
`AC/ModsScreen.cs`, `AC/SaveLoadRoot.cs`, `AC/SaveManager.cs`, `AC/SaveGame.cs`, `AC/SaveLoader.cs`, `AC/LocString.cs`,
`AC/Localization.cs`, `AC/Game.cs`, `AC/SpeedControlScreen.cs`, `AC/GameClock.cs`, `AC/Klei.AI/{Effect,Effects,Modifier,
AttributeModifier,Trait,Traits,TraitUtil,Amount}.cs`, `AC/Workable.cs`, `AC/WorkChore.cs`, `AC/Chore.cs`,
`AC/StandardChoreBase.cs`, `AC/Prioritizable.cs`, `AC/GameUtil.cs`, `AC/Grid.cs`, `AC/SimMessages.cs`, `AC/CellEventLogger.cs`,
`AC/Substance.cs`, `AC/SandboxSpawnerTool.cs`, `AC/DebugHandler.cs`; `FP/{KMonoBehaviour,SimAndRenderScheduler,
StateMachineUpdater,ResourceSet,Resource,DlcManager,IHasDlcRestrictions,Strings,Debug,TagExtensions,Util}.cs`,
`FP/ISim*.cs`, `FP/IRender*.cs`, `FP/Klei/FileSystem.cs`, `FP/KSerialization/*`. Old build: `AC@744825/ElementLoader.cs`.
The retired research project's performance mod (not kept; patterns reproduced above): `PerfMod.cs`, `mod.yaml`, `mod_info.yaml`, `PerfMod.csproj`, `Runtime\PatchTargets.cs`,
`Settings\OptionsScreen.cs`, `ThirdParty\PLib\{Options\POptions.cs, Options\ConfigFileAttribute.cs, Options\OptionAttribute.cs,
Options\SingletonOptions.cs, Options\IOptions.cs, Options\LimitAttribute.cs, Core\PUtil.cs, UI\PUIUtils.cs}`,
`reports\build10-options-and-release.md`, `FINDINGS.md §5` (744825). Game files: `StreamingAssets\elements\liquid.yaml`,
`StreamingAssets\strings\`. Web: Neutronium (https://github.com/romen-h/Neutronium), Klei bug tracker r52663 (both unverified).
