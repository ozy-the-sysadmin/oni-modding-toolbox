# Db, entity configs and buildings

Build: U60-763325 (public_testing, buildid 26714353). Verified: 2026-11-17; rotation/mounting, material selector texts and compostable twins added the same day from the test mod work (code read; mod side not run); foundation re-check (corrected), build-tool rotation hooks and stale material effects added after the test mod review fixes (code read). 2026-11-18: rotation/mounting, build menu and material selector texts moved to buildings-placement-and-build-menu.md (file was past the split mark); fabricator ingredient requests added (code read for the test mod; the feature ran in game); the compostable-twin behaviour ran in game with the test mod's FilterableCompost. Confidence: high.
Read this when: you add a building, item, critter or other entity, register resources in `Db`, put a building in the tech tree, add fabricator recipes, or need to know when your config code runs. For placement, object layers, the build menu, icons and material texts: buildings-placement-and-build-menu.md.
Related: buildings-placement-and-build-menu.md, entity-model.md, state-machines.md, mod-loading-and-packaging.md, project-setup-and-harmony.md, strings-and-localisation.md, rooms-plants-critters.md, storage-conduits-conveyor.md, power-and-automation.md, ui-screens-and-side-screens.md.

## Summary

- The game **discovers configs by reflection over every loaded assembly, including mods**: any non-abstract class
  deriving from `IBuildingConfig` (an abstract class) or implementing `IEntityConfig` / `IMultiEntityConfig`
  (`IEquipmentConfig`, `IOreConfig` too) is instantiated with its public parameterless constructor and registered.
  No Harmony patch is needed to add a building or entity. [code: AC/LegacyModMain.cs Load; AC/GeneratedBuildings.cs;
  AC/EntityConfigManager.cs]
- Boot order (once per process, inside `Assets.OnPrefabInit` -> `CreatePrefabs`): `Db.Get()` (runs
  `Db.Initialize`) -> built-in prefabs -> `LegacyModMain.Load` (ores, **buildings**, element tweaks, **entities**,
  `IBuildingConfig.ConfigurePost`, equipment) -> `Db.PostProcess()` (`Techs.PostProcess`) ->
  `ComplexRecipeManager.PostProcess()`. Mod DLLs were already loaded in `Global.Awake`. [code: AC/Assets.cs CreatePrefabs;
  AC/Global.cs]
- Put your Db additions (status items, effects, tech unlocks, chore types...) in a **`Db.Initialize` postfix**. It runs
  before any config, which matters: a building is only gated by research if its id is in a `Tech.unlockedItemIDs` when
  its `BuildingDef.PostProcess` runs.
- Building = `IBuildingConfig` with `CreateBuildingDef()` (use `BuildingTemplates.CreateBuildingDef`),
  `ConfigureBuildingTemplate(go, tag)`, `DoPostConfigureComplete(go)`, optional `DoPostConfigurePreview`,
  `DoPostConfigureUnderConstruction`, `ConfigurePost`. Strings: `STRINGS.BUILDINGS.PREFABS.<ID upper>.NAME/DESC/EFFECT`.
- Build menu: `ModUtil.AddBuildingToPlanScreen("Oxygen", MyConfig.ID, "producers")` plus a `PLANSUBCATEGORYSORTING`
  entry (buildings-placement-and-build-menu.md). Research:
  `Db.Get().Techs.Get("FarmingTech").unlockedItemIDs.Add(MyConfig.ID)` in the `Db.Initialize` postfix.
- `ComplexRecipe`s must be constructed during config loading (vanilla: in `ConfigureBuildingTemplate`); recipes
  created after `ComplexRecipeManager.PostProcess` are never added to the manager.
- Duplicate prefab ids are dropped with a warning ("Tried loading prefab with duplicate tag, ignoring"). An exception in
  one building's `RegisterBuilding` is logged and that building skipped; exceptions in entity configs are not caught.

## Startup sequence (where your code runs)

| Step | Code | What a mod can hook |
|---|---|---|
| 1 | `Global.Awake`: `modManager.Load(Content.DLL)`, then strings | `UserMod2.OnLoad` (Harmony patches applied here; mod-loading-and-packaging.md) |
| 2 | `Assets.OnPrefabInit`: sprites, `LoadAnims()` (includes `Content.Animation` mod anims), then `CreatePrefabs()` | anims are available to `Assets.GetAnim` from here |
| 3 | `CreatePrefabs`: `Db.Get()` -> `Db.Initialize()` (first call only) | postfix `Db.Initialize` |
| 4 | `LegacyModMain.Load`: collect `AppDomain.CurrentDomain.GetAssemblies()[*].GetTypes()`, `EntityTemplates.CreateTemplates()` | prefix/postfix `LegacyModMain.Load` |
| 5 | `GeneratedOre.LoadGeneratedOre` (`IOreConfig`) | |
| 6 | `GeneratedBuildings.LoadGeneratedBuildings`: `RegisterBuilding` per `IBuildingConfig`, then prune `BUILDINGS.PLANORDER` | prefix to add plan-screen entries is optional (see below) |
| 7 | `ConfigElements()` (element decor/overheat mods) | |
| 8 | `EntityConfigManager.LoadGeneratedEntities` (`IEntityConfig`, `IMultiEntityConfig`), then `BuildingConfigManager.ConfigurePost()` | |
| 9 | `GeneratedEquipment.LoadGeneratedEquipment` (`IEquipmentConfig`) | |
| 10 | `AddCountableBuildMaterialCategories`, `Db.PostProcess()` (`Techs.PostProcess`, `Permits.PostProcess`), `ComplexRecipeManager.PostProcess()`, `SortPrefabsBySignificantDLC` | postfix `Assets.CreatePrefabs` for "all prefabs exist" logic |

[code: AC/Global.cs (lines ~341-355); AC/Assets.cs OnPrefabInit/LoadAnims/CreatePrefabs; AC/LegacyModMain.cs Load]

Notes:
- Prefabs (and `BuildingDef`s, `Db`) are built **once per process** and survive across save loads. Changing a mod's
  config requires a game restart.
- `LegacyModMain.Load` calls `assembly.GetTypes()` without a try/catch [code: AC/LegacyModMain.cs Load]. [inferred] A mod
  assembly with an unresolvable type (missing dependency) throws `ReflectionTypeLoadException` here and aborts prefab
  loading for everyone.
- Activator needs a public parameterless constructor; abstract classes and interfaces are skipped. A base config class
  you do not want registered must be `abstract`.

## Db and ResourceSet

`AC/Db.cs`: `public class Db : EntityModifierSet` (-> `ModifierSet`), singleton via `Db.Get()` (loads the `Db` asset
and calls `Initialize()` on first use). Fields are `ResourceSet<T>` subclasses (namespace `Database`, files in
`AC/Database/`): `ChoreTypes`, `ChoreGroups`, `Techs`, `TechItems`, `TechTreeTitles`, `BuildingStatusItems`,
`MiscStatusItems`, `CreatureStatusItems`, `RobotStatusItems`, `DuplicantStatusItems`, `StatusItemCategories`,
`Skills`, `SkillGroups`, `SkillPerks`, `RoomTypes`, `RoomTypeCategories`, `Diseases`, `Sicknesses`, `Urges`,
`Thoughts`, `Emotes`, `Expressions`, `Deaths`, `Personalities`, `Accessories`, `AccessorySlots`, `ScheduleBlockTypes`,
`ScheduleGroups`, `SpaceDestinationTypes`, `ArtifactDropRates`, `ColonyAchievements`, `Quests`, `GameplayEvents`,
`GameplaySeasons`, `Stories`, `PlantMutations` (only if `DlcManager.FeaturePlantMutationsEnabled()`),
`OrbitalTypeCategories`, `ArtableStatuses`, `Permits` (facades, artables...), `Spices`, `SupportBuildingBoosts` (new),
plus inherited `Attributes`, `Amounts`, `effects`, traits etc. from `ModifierSet` (attributes-traits-skills-effects.md).

`Db.Initialize` order (abridged): base modifier set -> Urges ... StatusItemCategories -> SupportBuildingBoosts ->
TechTreeTitles/Techs/TechItems (tree file chosen by `DlcManager.IsExpansion1Active()`) -> ... -> status item sets ->
ChoreTypes -> Quests/Events/Stories -> PlantMutations -> Permits -> Spices -> `CollectResources(Root, ResourceTable)`.
[code: AC/Db.cs Initialize]

ResourceSet (`FP/ResourceSet.cs`, `FP/Resource.cs`):
- `new MyResource(id, parentSet)` **adds itself** to the parent (`Resource(string id, ResourceSet parent, string name)`
  calls `parent?.Add(this)`). `ResourceSet<T>.Add(T)` also exists.
- `Get(string id)` logs an error and returns null when missing; `TryGet(id)` is silent; `Exists(id)`. All are linear scans:
  cache results, do not call in hot loops.
- `Db.ResourceTable` (used by `Db.GetResource<T>(ResourceGuid)`, i.e. by `ResourceRef<T>` and
  `StateMachine.ResourceParameter<T>` when deserialising) is filled at the **end** of `Initialize`. [inferred] Resources
  you add in a postfix are not in it, so a save that stores them through `ResourceRef`/`ResourceParameter` would not
  resolve them on load; check before relying on that path. [code: AC/Db.cs CollectResources; AC/ResourceRef.cs]

```csharp
[HarmonyPatch(typeof(Db), nameof(Db.Initialize))]
static class Db_Initialize_Patch
{
    static void Postfix(Db __instance)
    {
        __instance.Techs.Get("FarmingTech").unlockedItemIDs.Add(MyPlanterConfig.ID);   // research gate
        MyStatusItems.Init(__instance.BuildingStatusItems);                              // see state-machines.md
    }
}
```

## Building configs

Interface: `AC/IBuildingConfig.cs`, `public abstract class IBuildingConfig : IHasDlcRestrictions`.

| Member | Called | Use |
|---|---|---|
| `abstract BuildingDef CreateBuildingDef()` | 1st | Create and fill the def |
| `virtual void ConfigureBuildingTemplate(GameObject go, Tag prefab_tag)` | 2nd, on the template before the Complete prefab is built | Components shared by complete/preview/under-construction (storage, conduit consumers, recipes) |
| `abstract void DoPostConfigureComplete(GameObject go)` | after the Complete prefab exists and `def.PostProcess()` ran | Behaviour components, `AddOrGetDef<...>()` |
| `virtual void DoPostConfigurePreview(BuildingDef def, GameObject go)` | if buildable | Placement visualisers |
| `virtual void DoPostConfigureUnderConstruction(GameObject go)` | if buildable | |
| `virtual void ConfigurePost(BuildingDef def)` | after **all** entities are registered (`BuildingConfigManager.ConfigurePost`) | Cross-references to other prefabs |
| `GetRequiredDlcIds()` / `GetForbiddenDlcIds()` | before anything | DLC gating, e.g. `DlcManager.EXPANSION1` (worlds-clusters-dlc.md); `GetDlcIds()` is `[Obsolete]` |
| `ForbidFromLoading()` | no caller in U60 | ignore |

`BuildingConfigManager.RegisterBuilding(IBuildingConfig)` (`AC/BuildingConfigManager.cs`), in order: DLC check ->
`CreateBuildingDef()` -> instantiate the shared `baseTemplate` (inactive; has `KPrefabID`, `KSelectable`, `Modifiers`,
`PrimaryElement`, `InfraredPrimaryElement`, `BuildingComplete`, `StateMachineController`, `Deconstructable`,
`Reconstructable`, `SaveLoadRoot`, `OccupyArea`, `DecorProvider`, `Operational`, `BuildingEnabledButton`,
`Prioritizable`, `BuildingHP`, `LoopingSounds`, `InvalidPortReporter`) -> set `PrefabTag`, add `GameTags.RoomProberBuilding`
-> `ConfigureBuildingTemplate` -> `BuildingLoader.CreateBuildingComplete(template, def)` (turns **the template itself**
into the Complete prefab, adds components implied by the def, calls `Assets.AddPrefab` and `PreInit`) -> create
UnderConstruction (`<id>UnderConstruction`) and Preview prefabs (skipped for `Headquarters`) -> `def.PostProcess()`
(craft recipe, tech item) -> `DoPostConfigureComplete` -> add `Submergible` constraint tag if not floodable ->
`DoPostConfigurePreview` / `DoPostConfigureUnderConstruction` -> `Assets.AddBuildingDef(def)` (replaces an existing def
with the same `PrefabID`). [code: AC/BuildingConfigManager.cs RegisterBuilding; AC/BuildingLoader.cs]

Components `CreateBuildingComplete` adds or removes from def fields [code: AC/BuildingLoader.cs CreateBuildingComplete]:
`EnergyConsumer` (`RequiresPowerInput`), `RequireInputs`, `RequireOutputs`, `ConduitConsumer`
(gas/liquid `InputConduitType`), `BuildingConduitEndpoints`, `Rotatable` (`PermittedRotations`), `Breakable`,
`Floodable`, `Disinfectable`+`AutoDisinfectable`, `Overheatable` (`OverheatTemperature`, `FatalHot`), `Structure`
(`Entombable`), `Repairable`, `DecorProvider` (`BaseDecor != 0`), `AttachableBuilding`, `LogicOperationalController`
+ a logic input port (`RequiresPowerInput && AddLogicPowerPort`), `BuildingCellVisualizer`, `KBatchedAnimController`,
`KBoxCollider2D`; removes `Operational` for `isUtility`. `AlwaysOperational = true` removes `Operational`,
`BuildingEnabledButton` and `LogicPorts`; `LogicInputPorts`/`LogicOutputPorts` lists become `LogicPorts`.
[code: AC/GeneratedBuildings.cs InitializeLogicPorts]

### BuildingDef and BuildingTemplates

`BuildingTemplates.CreateBuildingDef(string id, int width, int height, string anim, int hitpoints, float
construction_time, float[] construction_mass, string[] construction_materials, float melting_point,
BuildLocationRule build_location_rule, EffectorValues decor, EffectorValues noise, float
temperature_modification_mass_scale = 0.2f)` (`AC/BuildingTemplates.cs`) creates the `ScriptableObject`, sets mass,
size, HP, materials, `AnimFiles = { Assets.GetAnim(anim) }`, offsets, decor/noise, and `ContinuouslyCheckFoundation`
(false for `Anywhere`, `Tile` and three other rules). Other helpers: `CreateStandardBuildingDef`,
`CreateFoundationTileDef`, `CreateLadderDef`, `CreateElectricalBuildingDef`, `CreateRocketBuildingDef`,
`CreateDefaultStorage`, `CreateComplexFabricatorStorage`, `DoPostConfigure`, `ExtendBuildingToRocketModule(Cluster)`,
`ExtendBuildingToClusterCargoBay`, `ExtendBuildingToGravitas`, `ExtendBuildingToSupportBuilding` (new).

Frequently set `BuildingDef` fields (`AC/BuildingDef.cs`): `RequiresPowerInput`, `EnergyConsumptionWhenActive`,
`PowerInputOffset`, `GeneratorWattageRating`, `ExhaustKilowattsWhenActive`, `SelfHeatKilowattsWhenActive`,
`InputConduitType`/`OutputConduitType`, `UtilityInputOffset`/`UtilityOutputOffset`, `LogicInputPorts`/`LogicOutputPorts`,
`ViewMode` (overlay), `AudioCategory`, `AudioSize`, `Floodable`, `Entombable`, `Overheatable`, `OverheatTemperature`,
`PermittedRotations`, `ObjectLayer`, `SceneLayer`, `DefaultAnimState` ("off"), `AlwaysOperational`, `OnePerWorld`,
`ShowInBuildMenu`, `Deprecated`, `DebugOnly`, `RequiredSkillPerkID`, `POIUnlockable`, `AttachmentSlotTag`,
`ResolveCustomResearchDescriptionString` (new), `ExtendCodexEntry`. Text: `Name`, `Desc`, `Effect` read
`STRINGS.BUILDINGS.PREFABS.<PREFABID upper>.NAME/.DESC/.EFFECT` (cached `StringKey`s in U60); `Flavor` reads `.FLAVOR`;
`ResearchDesc` reads `.EFFECT_RESEARCH` when `ResolveCustomResearchDescriptionString` is set, else `.EFFECT`.
Placing in code: `def.Build(cell, orientation, storage, selected_elements, temperature, ...)` (complete) or
`def.TryPlace(...)` (construction order). `Building.GetBottomLeftCell()` actually returns the origin cell (PITFALLS.md
#109).

### Rotation and mounting on any side (moved)

Moved on 2026-11-18 to buildings-placement-and-build-menu.md "Rotation and mounting on any side" (foundation re-check,
build-tool rotation hooks, `OnFoundationRotatable`). Object layers, replacement and placement checks are there too.

### Minimal building

```csharp
public class MyHeaterConfig : IBuildingConfig
{
    public const string ID = "MyHeater";   // strings: STRINGS.BUILDINGS.PREFABS.MYHEATER.NAME/DESC/EFFECT

    public override BuildingDef CreateBuildingDef()
    {
        BuildingDef def = BuildingTemplates.CreateBuildingDef(ID, 1, 2, "spaceheater_kanim",
            TUNING.BUILDINGS.HITPOINTS.TIER1, TUNING.BUILDINGS.CONSTRUCTION_TIME_SECONDS.TIER2,
            TUNING.BUILDINGS.CONSTRUCTION_MASS_KG.TIER3, TUNING.MATERIALS.ALL_METALS, 1600f,
            BuildLocationRule.OnFloor, TUNING.BUILDINGS.DECOR.BONUS.TIER1, TUNING.NOISE_POLLUTION.NOISY.TIER2);
        def.RequiresPowerInput = true;
        def.EnergyConsumptionWhenActive = 120f;
        def.SelfHeatKilowattsWhenActive = 4f;
        def.ViewMode = OverlayModes.Power.ID;
        def.AudioCategory = "Metal";
        return def;
    }

    public override void DoPostConfigureComplete(GameObject go)
    {
        go.AddOrGet<MyHeaterBoost>();          // your KMonoBehaviour (entity-model.md)
        go.AddOrGetDef<HeatAlarm.Def>();       // your state machine (state-machines.md)
    }
}
// Elsewhere (OnLoad or a Db.Initialize postfix): ModUtil.AddBuildingToPlanScreen("Utilities", MyHeaterConfig.ID, "temperature");
```

(Check the exact `TUNING` member names you use; `HITPOINTS`, `CONSTRUCTION_TIME_SECONDS`, `CONSTRUCTION_MASS_KG`,
`DECOR.BONUS`, `NOISE_POLLUTION.NOISY` tiers exist in `AC/TUNING/BUILDINGS.cs` and `AC/TUNING/NOISE_POLLUTION.cs`.
The subcategory string must match a `TUNING.BUILDINGS.PlanSubcategoryName` value or the item lands in "uncategorized".)

## Build menu (plan screen) (moved)

Moved on 2026-11-18 to buildings-placement-and-build-menu.md: "Build menu (plan screen)" (`ModUtil.AddBuildingToPlanScreen`,
`PLANORDER`), "Plan-screen subcategories" (`PLANSUBCATEGORYSORTING`), "Build-menu icons" and "Material selector texts".

## Research (tech tree)

`AC/Database/Techs.cs` (`Techs : ResourceSet<Tech>`), `AC/Tech.cs`, `AC/Database/TechItems.cs`. `Techs.Init()` builds 109
techs with literal item-id lists (`new Tech("FarmingTech", new List<string> { "AlgaeHabitat", ... }, this)`), plus
`InitBaseGameOnly` / `InitExpansion1` DLC additions; `Load(tree_file)` positions nodes from the research tree asset.

How gating works [code: AC/BuildingDef.cs PostProcess; AC/Database/TechItems.cs AddTechItem/IsTechItemComplete;
AC/Database/Techs.cs IsTechItemComplete/PostProcess]:
1. `BuildingDef.PostProcess` (during `RegisterBuilding`) calls `Db.Get().TechItems.AddTechItem(PrefabID, Name,
   ResearchDesc, ...)`. It creates a `TechItem` only if some `Tech.unlockedItemIDs` already contains the id.
2. No tech item -> `IsTechItemComplete(id)` returns true -> the building is available from the start.
3. `Techs.PostProcess` (after all configs) rebuilds each `Tech.unlockedItems` from `unlockedItemIDs`.

So add ids in a `Db.Initialize` postfix: `Db.Get().Techs.Get("<TechId>").unlockedItemIDs.Add(id)` or
`tech.AddUnlockedItemIDs(id)`. Find tech ids in `Techs.Init` (`"FarmingTech"`, `"Agriculture"`, `"Ranching"`,
`"HighTempForging"`, ...). The same mechanism gates non-building items that get a `TechItem`.
An id added this way is listed in the research tree, the side bar and the "research complete" message even when the
def has `ShowInBuildMenu = false` (that hides only the build menu and codex), so gate the `unlockedItemIDs.Add` itself
on your option [code: AC/Database/Techs.cs:570-583, AC/CodexEntryGenerator.cs:1278; reported: the test mod options audit].
The research queue and screen: ui-hud-overlays-and-game-screens.md "Research queue and the Research screen".

## Entity configs (items, critters, plants, misc)

`AC/IEntityConfig.cs`: `GameObject CreatePrefab()`, `void OnPrefabInit(GameObject inst)`, `void OnSpawn(GameObject inst)`
(per instance), obsolete default `GetDlcIds()`. `AC/IMultiEntityConfig.cs`: `List<GameObject> CreatePrefabs()` + the
same two hooks. DLC gating for `IEntityConfig`: implement `IHasDlcRestrictions` (`GetRequiredDlcIds`,
`GetForbiddenDlcIds`); `IMultiEntityConfig` must not implement it (asserts) - check DLCs inside `CreatePrefabs`.
**net48 mods:** `GetDlcIds()` and `IHasDlcRestrictions.GetAnyRequiredDlcIds()` are default interface methods; a net48
compile must declare them (`public string[] GetDlcIds() => null;`) or fails with CS8702. Return `null` from `GetDlcIds`:
a non-null value makes `EntityConfigManager` log "implements GetDlcIds, which is obsolete".
[measured: compile test (a throwaway project), U60 DLLs; code: AC/EntityConfigManager.cs]
Ordering: `[EntityConfigOrder(int)]` attribute (default 0; sorted with an unstable `List.Sort`). Registration:
`EntityConfigManager.RegisterEntity` sets the DLC ids on `KPrefabID`, hooks `prefabInitFn += config.OnPrefabInit`,
`prefabSpawnFn += config.OnSpawn`, `Assets.AddPrefab`. A null prefab is skipped. [code: AC/EntityConfigManager.cs]

`EntityTemplates` (`AC/EntityTemplates.cs`) builds the GameObjects. Base templates are created inactive in
`CreateTemplates()` (`unselectableEntityTemplate` -> `selectableEntityTemplate` -> `baseEntityTemplate` with
`KBatchedAnimController`, `SaveLoadRoot`, `StateMachineController`, `PrimaryElement`, `SimTemperatureTransfer`,
`InfoDescription`, `Notifier` -> `placedEntityTemplate` adding `KBoxCollider2D`, `OccupyArea`, `Modifiers`,
`DecorProvider`). Factories:

| Kind | Calls |
|---|---|
| Plain entity | `CreateEntity(id, name, is_selectable)`, `CreateBasicEntity(id, name, desc, mass, unitMass, anim, initialAnim, sceneLayer, element, additionalTags, defaultTemperature)` |
| Placed object / critter body | `CreatePlacedEntity(id, name, desc, mass, anim, initialAnim, sceneLayer, width, height, decor, noise, element, additionalTags, defaultTemperature)` (+ rotation overload) |
| Loose item | `CreateLooseEntity(id, name, desc, mass, unitMass, anim, initialAnim, sceneLayer, CollisionShape, width, height, isPickupable, sortOrder, element, additionalTags)`; `ExtendEntityToFood`, `ExtendEntityToMedicine` |
| Critter | `ExtendEntityToBasicCreature(...)` (several overloads, or `ExtendEntityToBasicCreatureData`), `AddCreatureBrain(prefab, ChoreTable.Builder, speciesTag, symbolPrefix)`, `ExtendEntityToWildCreature(prefab, spacePerCreature)`, `ExtendEntityToFertileCreature(prefab, dlcRestrictions, eggId, ...)`, `ExtendEntityToBeingABaby(prefab, adultId, ...)`, `CreateAndRegisterBaggedCreature` |
| Plant | `ExtendEntityToBasicPlant(...)`, `ExtendPlantToIrrigated`, `ExtendPlantToFertilizable`, `CreateAndRegisterSeedForPlant(...)`, `CreateAndRegisterPreviewForPlant` |

`ConfigEntity` registers the display name: `kPrefabID.PrefabTag = TagManager.Create(id, name)`. Vanilla critter
pattern (`AC/HatchConfig.cs`, `AC/BaseHatchConfig.cs`): `CreatePlacedEntity` -> `ExtendEntityToBasicCreature` ->
components and `AddOrGetDef<...Monitor.Def>()` -> `ChoreTable.Builder` -> `AddCreatureBrain` -> diet ->
`ExtendEntityToWildCreature` -> `ExtendEntityToFertileCreature` (which registers the egg). Babies are a separate
config. Behaviour details: rooms-plants-critters.md.

Compostable items are pairs of prefabs [code: AC/EntityTemplates.cs CreateAndRegisterCompostableFromPrefab,
AC/Compostable.cs, AC/RotPileConfig.cs, AC/CompostConfig.cs; read for the test mod (FilterableCompost), which ran in game on 2026-11-18]:
- `EntityTemplates.CreateAndRegisterCompostableFromPrefab(original)` adds `Compostable` to the original and registers a
  twin prefab `"Compost" + id` (name from `STRINGS.MISC.TAGS.COMPOST_FORMAT`) carrying `GameTags.Compostable`. Both
  hold `originalPrefab` and `compostPrefab`; `isMarkedForCompost` is false on the original, true on the twin. Called for
  rottable foods (`ExtendEntityToFood` when `foodInfo.CanRot`), seeds that are not rottable food, egg/crab/snail
  shells, Nori, Plant Fibre and the Swamp Lily flower.
- "Compost" / "Cancel Compost" (private `Compostable.OnToggleCompost`) converts the whole stack with
  `EntitySplitter.Split(pickupable, TotalAmount, compostPrefab or originalPrefab)` (dropping it from storage first) and
  selects the new stack with `SelectTool.Instance.SelectNextFrame`; the old object reaches 0 mass and is destroyed.
  Rot Piles carry `GameTags.Compostable` directly (no twin, no button). The Compost building requests
  `GameTags.Compostable` (`CompostConfig.COMPOST_TAG`) through `ManualDeliveryKG`. Vanilla U60 has no automatic
  composting setting.
- `Compostable` subscribes `RefreshUserMenu` (493375141) and `OnStore` (856640610) in `OnSpawn`; `OnStore` fires both
  when stored (data = the `Storage`) and when dropped back into the world (`Storage.MakeWorldActive`, data null). Its
  `[OnDeserialized]` method marks a stack loaded from a save before its `OnSpawn`.

## Fabricator recipes (ComplexRecipe)

`AC/ComplexRecipe.cs`, `AC/ComplexRecipeManager.cs`, fabricator `AC/ComplexFabricator.cs`. Vanilla pattern
(`AC/KilnConfig.cs`): in `ConfigureBuildingTemplate`, `go.AddOrGet<ComplexFabricator>()`,
`BuildingTemplates.CreateComplexFabricatorStorage(go, fab)`, then for each recipe:

```csharp
var inputs  = new[] { new ComplexRecipe.RecipeElement(SimHashes.Clay.CreateTag(), 100f) };
var outputs = new[] { new ComplexRecipe.RecipeElement(SimHashes.Ceramic.CreateTag(), 100f,
                          ComplexRecipe.RecipeElement.TemperatureOperation.Heated) };
new ComplexRecipe(ComplexRecipeManager.MakeRecipeID(ID, inputs, outputs), inputs, outputs)
{
    time = 40f,
    description = "...",
    fabricators = new List<Tag> { TagManager.Create(ID) },
    nameDisplay = ComplexRecipe.RecipeNameDisplay.Result,
};
```

The constructor registers itself in `ComplexRecipeManager.Get().preProcessRecipes` unless post-processing is running.
`ComplexRecipeManager.PostProcess()` (end of `Assets.CreatePrefabs`) derives the real recipes: it drops material
options with no prefab (`Assets.TryGetPrefab`) and expands alternatives. A `ComplexRecipe` created after that point
lands in `preProcessRecipes` only and never reaches `recipes`. [code: AC/ComplexRecipe.cs ctor;
AC/ComplexRecipeManager.cs PostProcess/Add] Other fields: `requiredTech`, `sortOrder`, `consumedHEP`/`producedHEP`,
`runTimeDescription`, `customName`, `RecipeElement.inheritElement`/`storeElement`/`doNotConsume`. Renamed recipe ids:
`AddObsoleteIDMapping`.

Ingredient requests and what switching a fabricator off does: storage-deliveries-and-requesters.md "Fabricator ingredient
deliveries".

## TUNING

Namespace `TUNING`, folder `AC/TUNING/` (34 files). Building-related: `BUILDINGS` (`CONSTRUCTION_MASS_KG.TIER0..7`,
`HITPOINTS`, `CONSTRUCTION_TIME_SECONDS`, `MELTING_POINT_KELVIN`, `OVERHEAT_TEMPERATURES`, `DECOR.BONUS/PENALTY.TIERn`,
`DECOR.NONE`, `ENERGY_CONSUMPTION_WHEN_ACTIVE`, `SELF_HEAT_KILOWATTS`, `EXHAUST_ENERGY_ACTIVE`, `WORK_TIME_SECONDS`,
`FABRICATION_TIME_SECONDS`, `ROCKETRY_MASS_KG`, `PLANORDER`, `PLANSUBCATEGORYSORTING`, `PlanSubcategoryName`),
`MATERIALS` (category arrays like `ALL_METALS = {"Metal"}`, `REFINED_METALS`, `RAW_MINERALS = {"BuildableRaw"}`,
`RAW_MINERALS_OR_METALS = {"BuildableRaw&Metal"}`, `PLASTICS`, `GLASSES`, `ANY_BUILDABLE`; `&` means either),
`DECOR` (`TUNING.DECOR.NONE`, `BONUS`, `PENALTY`), `NOISE_POLLUTION` (`NONE`, `NOISY.TIER0..6`, `CREATURES.TIER0..`),
plus `CREATURES`, `PLANTS`, `CROPS`, `FOOD`, `STORAGE`, `POWER`, `DUPLICANTSTATS`, `ROCKETRY`, `EQUIPMENT`, `ITEMS`,
`SKILLS`, `TRAITS`. Values are `static readonly` fields: read them; patching them after configs ran has no effect on
already-built defs. `EffectorValues` = `{ amount, radius }`.

## Assets registry

`Assets.AddPrefab`, `GetPrefab`, `TryGetPrefab`, `GetPrefabsWithTag`, `GetPrefabsWithComponent<T>`,
`Assets.BuildingDefs` / `Assets.GetBuildingDef(id)` (linear), `Assets.AddBuildingDef` (replaces same id),
`Assets.GetAnim(HashedString)` / `TryGetAnim`, `Assets.GetSprite`, `Assets.RegisterOnAddPrefab`. Details and spawning:
entity-model.md.

## New in U60 (what they are, whether they matter)

- **Support buildings** (`AC/SupportBuilding.cs`, `SupportBuildingPreview.cs`, `SupportBuildingReceptor.cs`,
  `SupportBuildingBoost*.cs`, `AC/Database/SupportBuildingBoosts.cs`): buildings (`KitchenToolsConfig`,
  `ForgeToolsConfig`, `WorkshopToolsConfig`, `ResearchArchivesConfig`) that boost nearby "receptor" buildings within a
  rectangle (`RangeMin/RangeMax`, blocked by solid cells by default). `Db.Get().SupportBuildingBoosts` holds
  `KitchenSpeedBoost`, `ForgeSpeedBoost`, `ResearchSpeedBoost`, `WorkshopSpeedBoost` (abstract `SupportBuildingBoost :
  Resource` with `ApplyBoost/RemoveBoost`). A receptor is a building with `SupportBuildingReceptor`; compatibility is by
  receptor **PrefabID** listed via `boost.AddCompatibleReceptorTag(id)` (vanilla fabricator configs do this).
  Modder relevance: to let a modded fabricator receive a boost, add `SupportBuildingReceptor` and register its id with
  the boost [inferred from vanilla configs]; a new boost type is a new `SupportBuildingBoost` added to the set.
  `BuildingTemplates.ExtendBuildingToSupportBuilding(template, boostID, origin, rangeMin, rangeMax, isPreview,
  isUnderConstruction)` wires the provider side.
- **Trampoline** (`AC/Trampoline.cs`, `TrampolineConfig.cs`, `TrampolineWorkable.cs`, `RecreationWorkable.cs`): a
  recreation building consuming rubber; a good small current example of a Def-based SM building.
- **`IReconstructableState`** (`AC/IReconstructableState.cs`): `SaveReconstructableState(Dictionary<string,string>)` /
  `LoadReconstructableState(...)`. When a building is rebuilt with another material (`Reconstructable`), components
  implementing it save settings before and restore them on the new building after construction
  (`Constructable`). Implemented by `Filterable`, `Grave`. Relevant if your component has player settings that should
  survive "reconstruct". [code: AC/Reconstructable.cs; AC/Constructable.cs]
- **`IValidationTest` / `ValidationTests`**: `RunPostEntityConfigTests`/`RunPostGameLoadTests` are
  `[Conditional("UNITY_EDITOR")]`, so they are compiled out of calls in the shipped game. Not relevant to mods.
- `ITurboModeControl` (`SpaceHeater`, `AstronautTrainingCenter`, `TurboModeSideScreen`): optional boost toggle
  interface for buildings; see the side screen if you want one.

## Changed in U60

Compared `BuildingDef`, `BuildingConfigManager`, `BuildingTemplates`, `GeneratedBuildings`, `ModUtil`, `Db`,
`EntityConfigManager`, `LegacyModMain`, `Assets`, `Database/Techs.cs`, `ComplexRecipe(Manager)` with `AC@744825`.
- `BuildingConfigManager`, `IBuildingConfig`, `IEntityConfig`: identical.
- `Db`: new `SupportBuildingBoosts` set (created before `TechTreeTitles`).
- `BuildingDef`: new `ResolveCustomResearchDescriptionString`, `HasCustomResearchInfo`, `ResearchDesc`
  (`.EFFECT_RESEARCH` key); tech items now use `ResearchDesc`. `Name/Desc/Effect` cache their `StringKey`.
  `PostProcess` now calls `TagManager.Create(category, name)` only for combined categories containing `&`.
  New `CheckFoundation`/`CheckBaseFoundation`/`CheckWallFoundation`/`CheckBackWallFoundation` overloads with an
  `optionalFoundationForbiddenTag`; `CheckBaseFoundation` now also accepts a foundation building **under
  construction** below as support. Placement on `Unobtanium` now reports `HELP_BUILDLOCATION_IMPENETRABLE`.
- `BuildingTemplates.CreateFoundationTileDef`: `ObjectLayer.Backwall` / `GameTags.Backwall` removed from the tile
  replacement candidate layers/tags. New `ExtendBuildingToSupportBuilding`.
- `ModUtil.CreateSubstance` also sets `substance.Anims`. `AddBuildingToPlanScreen` unchanged.
- `Assets.CreatePrefabs` gained `AddCountableBuildMaterialCategories` and `SortPrefabsBySignificantDLC`.
- `Techs`: same 109 tech ids; new U60 items added to lists (Trampoline, KitchenTools, ForgeTools, WorkshopTools,
  ResearchArchives, SandboxBuilding appear only in U60).
- `ComplexRecipe` pre/post-processing: same mechanism in both builds.

## Not investigated

- `EquipmentConfigManager` / `IEquipmentConfig` and `IOreConfig` details.
- `BuildingDef` placement rules (`IsValidPlaceLocation` etc.) beyond the diff and buildings-placement-and-build-menu.md.
- `Permits`/facades, `BuildingFacade`, codex entry generation (`ExtendCodexEntry`).
- What exactly the plan screen does with `hideIfNotResearched` and DLC-restricted `PlanInfo`s.
- Behaviour when two mods register the same building id (only the code paths were read: def replaced, prefab dropped).

## Sources

Decompile (U60): `AC/Db.cs`, `AC/EntityModifierSet.cs`, `FP/ResourceSet.cs`, `FP/Resource.cs`, `AC/ResourceRef.cs`,
`AC/Assets.cs`, `AC/Global.cs`, `AC/LegacyModMain.cs`, `AC/GeneratedBuildings.cs`, `AC/GeneratedOre.cs`,
`AC/GeneratedEquipment.cs`, `AC/EntityConfigManager.cs`, `AC/EntityConfigOrder.cs`, `AC/IEntityConfig.cs`,
`AC/IMultiEntityConfig.cs`, `AC/IBuildingConfig.cs`, `FP/IHasDlcRestrictions.cs`, `FP/DlcManager.cs`,
`AC/BuildingConfigManager.cs`, `AC/BuildingLoader.cs`, `AC/BuildingDef.cs`, `AC/BuildingTemplates.cs`, `AC/ModUtil.cs`,
`AC/PlanScreen.cs` (PlanInfo), `AC/TUNING/BUILDINGS.cs`, `MATERIALS.cs`, `DECOR.cs`, `NOISE_POLLUTION.cs`,
`AC/Database/Techs.cs`, `AC/Tech.cs`, `AC/Database/TechItems.cs`, `AC/ComplexRecipe.cs`, `AC/ComplexRecipeManager.cs`,
`AC/KilnConfig.cs`, `AC/EntityTemplates.cs`, `AC/EntityTemplateExtensions.cs`, `AC/HatchConfig.cs`,
`AC/BaseHatchConfig.cs`, `AC/SupportBuilding*.cs`, `AC/Database/SupportBuildingBoosts.cs`, `AC/KitchenToolsConfig.cs`,
`AC/Trampoline.cs`, `AC/IReconstructableState.cs`, `AC/Reconstructable.cs`, `AC/Constructable.cs`,
`AC/IValidationTest.cs`, `AC/ValidationTests.cs`, `AC/ITurboModeControl.cs`; the test mod review fixes: `AC/RequiresFoundation.cs`,
`AC/BuildTool.cs`, `AC/BuildToolRotateButtonUI.cs`, `AC/BuildToolHoverTextCard.cs`, `AC/MaterialSelector.cs`,
`AC/MaterialSelectionPanel.cs`, `AC/DetailsScreenMaterialPanel.cs`, `AC/ProductInfoScreen.cs`. Old build 744825: same files (decompile not kept).
