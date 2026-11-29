# Save, load and serialization (KSerialization, SaveLoader, autosave)

Build: U60-763325 (public_testing, buildid 26714353). Verified: 2026-11-17; `MinionStorage` extensions and modded-story removal added the same day from the test mod work (code read); the test mod features using them ran in game on 2026-11-18 (U60-763612); the harness's `start -WithoutMod` exists to check that a colony made with the mod loads without it. 2026-11-18 evening: "Extra components and saves" (ordinal matching, lost items in an added storage, effects on removal, Rover battery saved; the test mod robot features and batch 7). 2026-11-19: removed personalities and accessories (code read), in-session load cleanup (seen, batch 9), `SkipSaveFileSerialization` inheritance; later that day "Leaving a colony" (`OnCleanUp` skipped on every scene change, `App.OnPreLoadScene`, the vanilla quit race; batches 11b-12) and the schedule-group and building rows of the mod-removal table; the colony-data recipe now clears its static in `OnForcedCleanUp`. Confidence: high (code paths), medium (mod-removal consequences outside the object table).
Read this when: you need to persist mod data in a save, understand what happens at save/autosave/load, or judge save compatibility when a mod is added or removed.
Related: entity-model.md (KMonoBehaviour lifecycle, SaveLoadRoot on prefabs), state-machines.md (SMI parameters saved by StateMachineController), db-configs-and-buildings.md, mod-loading-and-packaging.md (mod footprint), performance-and-threading.md (GC), native-sim-grid-elements.md (Sim blob), ui-screens-and-side-screens.md, strings-and-localisation.md.

## Summary

- To persist data on an object: put a `KMonoBehaviour` on a prefab that has a `SaveLoadRoot`, and mark fields `[Serialize]`. `KMonoBehaviour` already carries `[SerializationConfig(MemberSerialization.OptIn)]`, so only `[Serialize]` members are written [code: FP/KMonoBehaviour.cs]. Adding the attribute again on your subclass is harmless; adding a *different* config (`OptOut`) throws `ArgumentException` when the template is built [code: FP/KSerialization/SerializationTemplate.cs GetSerializationConfig].
- To persist colony-wide data: add a component to the `SaveGame` object (Harmony postfix on `SaveGame.OnPrefabInit`, `gameObject.AddOrGet<MyData>()`). `SaveGame` is always the first object written and read [code: AC/SaveManager.cs Save] [inferred: the AddOrGet pattern; the mechanism it relies on is verified below].
- Hooks: `[OnSerializing]`, `[OnSerialized]`, `[OnDeserializing]`, `[OnDeserialized]` are the **System.Runtime.Serialization** attributes; KSerialization finds them by reflection [code: FP/KSerialization/SerializationTemplate.cs ctor, DeserializationTemplate.cs]. `[OnDeserialized]` runs after OnPrefabInit and **before OnSpawn** of the loaded object [code: AC/SaveLoadRoot.cs Load; FP/KMonoBehaviour.cs Awake/Start].
- Removing a mod is mostly safe for the object table: unknown component type names, unknown prefab tags and unknown/retyped fields are skipped by length, with warnings in the log [code: AC/SaveLoadRoot.cs LoadInternal; AC/SaveManager.cs Load; FP/KSerialization/DeserializationMapping.cs]. Objects of a removed mod's prefab simply disappear.
- A field whose type changed between your mod versions is silently skipped (keeps its initializer value). Version your own data with a `[Serialize] int version` field and migrate in `[OnDeserialized]`.
- Save format version is `7.39` in U60 (`SaveManager.SAVE_MAJOR_VERSION`/`SAVE_MINOR_VERSION`), header build 763325. The load screen refuses saves whose minor version or header build is newer than the running game, which is why U60 saves cannot be loaded on build 744825 [code: AC/LoadScreen.cs IsSaveFileFromUnsupportedFutureBuild].
- Every save is synchronous on the main thread and ends with `GC.Collect()` [code: AC/SaveLoader.cs Save]. Measured on U60 (single frame, collection included): 7.78-8.39 s on the 40-dupe test colony (20 MB save), 8.5 s at 122 dupes, 10.85 s with 84k objects; ~0.8 GB transient memory; each save grows the Boehm heap ~307 MB [measured: reports/u60-port-1.md §4.2-4.3, test10-panels-jet.md, g0b-results.md, U60]. The preview PNG is now encoded off-thread; serialisation and `GC.Collect` are not; anatomy in performance-and-threading.md "Autosave". Old build: 8.5 s and 8.6 s freeze for a 19.1 MB file [measured: FINDINGS.md §7.6, 744825].
- Every save (manual or auto) also rewrites `RetiredColonies\<colony>\<colony>.json` and requests a preview PNG next to the save file [code: AC/SaveLoader.cs Save, AC/RetireColonyUtility.cs SaveColonySummaryData, AC/Timelapser.cs SaveColonyPreview].
- Do not mutate game state in `[OnSerializing]`; the game itself does in a few places (`Operational`, `OccupyArea`), so treat saving as able to change state.
- Leaving a colony skips every `OnCleanUp`: clear static references in `OnForcedCleanUp` or on `App.OnPreLoadScene`; a
  quit or load started while the game runs can stall it for good ("Leaving a colony").

## Where things live

| Type | File | Role |
|---|---|---|
| `SaveLoader` | `AC/SaveLoader.cs` | Singleton (`SaveLoader.Instance`). `Save(string, bool isAutoSave=false, bool updateSavePointer=true)`, `Load(string)`, `LoadHeader`, save paths, `GameInfo`, DLC checks for the current save |
| `SaveManager` | `AC/SaveManager.cs` | Component next to SaveLoader. Registry of `SaveLoadRoot`s by save tag; writes/reads the object table (`KSAV` block). Holds the `SAVE_*_VERSION` constants |
| `SaveLoadRoot` | `AC/SaveLoadRoot.cs` | Per-object root; registers in `OnSpawn`; writes transform + every eligible `KMonoBehaviour` component |
| `SaveGame` | `AC/SaveGame.cs` | Colony singleton object (`SaveGame.Instance`), header JSON (`GameInfo`), `GetSaveHeader`, autosave interval, timelapse resolution |
| `Game` | `AC/Game.cs` | `StartDelayedSave`, `DelayedSave` coroutine, `Save/Load(GameSaveData)`, `OnSave`/`OnLoad` delegates, `CanSave()` |
| `GameClock` | `AC/GameClock.cs` | Triggers autosave at a new cycle (`DoAutoSave`) |
| `KSerialization.*` | `FP/KSerialization/` | `Manager` (type directory), `Serializer`, `Deserializer`, `SerializationTemplate`, `DeserializationTemplate`, `DeserializationMapping`, `Helper` (value encoding), attributes `SerializationConfig`, `Serialize`, `CustomSerialize`, `CustomDeserialize` |
| `ISaveLoadable` / `ISaveLoadableDetails` | `AC` root (global namespace) | Marker interface / extra raw `Serialize(BinaryWriter)` + `Deserialize(IReader)` |
| `SkipSaveFileSerialization` | `AC` root | Attribute: component type is not written (not inherited: checked with `IsDefined(..., inherit:false)`) |
| `RetireColonyUtility` | `AC/RetireColonyUtility.cs` | Colony summary JSON written on each save |
| `Timelapser` | `AC/Timelapser.cs` | Preview PNG after save; timelapse screenshots at cycle milestones |
| `KPlayerPrefs` | `FP/KPlayerPrefs.cs` | Per-user YAML prefs (`kplayerprefs.yaml` in the Klei root folder), not per save |

## File format (what one .sav contains)

Written by `SaveLoader.Save(string, ...)` [code: AC/SaveLoader.cs Save, Save(BinaryWriter), PrepSaveFile]:

1. Header, uncompressed: `uint buildVersion` (763325), `int headerSize`, `uint headerVersion` (1), `int compression` (1 = zlib), then `headerSize` bytes of UTF-8 JSON = `SaveGame.GameInfo` (cycles, dupe count, baseName, isAutoSave, originalSaveName, saveMajorVersion 7, saveMinorVersion 39, clusterId, worldTraits, sandboxEnabled, colonyGuid, dlcIds) [code: AC/SaveGame.cs GetSaveHeader, GameInfo ctor].
2. KSerialization type directory: `Manager.SerializeDirectory` writes every type template used by this save (type name + member names and type infos), uncompressed [code: FP/KSerialization/Manager.cs].
3. Body, zlib `BestSpeed` (`Ionic.Zlib`) [code: AC/SaveLoader.cs CompressContents]:
   - `"world"` string, then a `SaveFileRoot` (grid size, streamed `GridVisible`, `GridSpawnable`, `GridDamage`, `Camera`, and `active_mods` = labels of enabled mods);
   - `Game.SaveSettings` (`Game.Settings`: next unique id, game id);
   - `Sim.Save` (native sim blob);
   - `SaveManager.Save`: chars `KSAV`, ints 7 and 39, count of prefab groups, then per group: tag name, object count, byte length, objects. `SaveGame` first, then groups with a `SimCellOccupier`, then the rest; `UnderConstruction` and `StickerBomb` tags sorted late [code: AC/SaveManager.cs Save];
   - `Game.Save`: one `GameSaveData` (conduit flows, falling water, bubbles, unstable ground, world detail, custom game settings, story settings, `changelistsPlayedOn` gets 763325 added) [code: AC/Game.cs Save].

Per object (`SaveLoadRoot.Save`): position, rotation, scale, one byte 0, component count, then per component: `Type.ToString()` name, int byte length, `Serializer.SerializeTypeless(component)` and, for `ISaveLoadableDetails`, its own `Serialize(writer)` appended [code: AC/SaveLoadRoot.cs SaveWithoutTransform]. Every `KMonoBehaviour` on the object is written unless its type has `[SkipSaveFileSerialization]` (the decompiled filter `c is ISaveLoadableDetails || (object)c != null` is true for every non-null component). Components with zero `[Serialize]` fields still cost a name and a length. `ISerializableComponentManager` has no implementers in this build [code: AC/SaveLoadRoot.cs OnPrefabInit scans GameComps; report phase2a-build1.md §3.2 for 744825].

Items inside `Storage` are written nested by `Storage` (it is `ISaveLoadableDetails`), not as separate table entries [report: phase2a-build1.md §3.2, 744825].

## KSerialization rules (member selection and encoding)

- Config lookup walks the type and its base classes. No attribute anywhere = `MemberSerialization.OptOut` = **all public instance fields and all public properties with a public setter** [code: FP/KSerialization/SerializationTemplate.cs]. This matters for plain classes/structs you nest in a `[Serialize]` field.
- `OptIn`: fields and properties (any visibility) with `[Serialize]`. Properties need a public setter and no index parameters.
- `[NonSerialized]` (System) excludes a member in both modes.
- Order: declared fields then properties of the most-derived class, then base classes. Field identity on load is by **name + exact type info**; reordering fields is safe, renaming or retyping loses the value.
- Supported value kinds (`SerializationTypeInfo`, `FP/KSerialization/SerializationTypeInfo.cs`): sbyte, byte, bool, short, ushort, int, uint, long, ulong, float, double, string, enum (stored as int), `Vector2I`, `Vector2`, `Vector3`, `Color`, arrays, `List<>`, `Dictionary<,>`, `HashSet<>`, `Queue<>`, `KeyValuePair<,>`, and user-defined classes/structs (recursively, through their own template). Interfaces and `Nullable<T>` are not usable [report: phase2a-build2.md §3, 744825, read from Helper.cs].
- Callbacks: `onSerializing` -> fields -> properties -> `[CustomSerialize]` method -> `onSerialized`, per object, synchronous [report: phase2a-build2.md §3; code: FP/KSerialization/SerializationTemplate.cs]. Load side: `onDeserializing` -> fields -> `[CustomDeserialize]` -> `onDeserialized` [code: FP/KSerialization/DeserializationMapping.cs Deserialize].
- References to other objects: use `Ref<T>` (`T : KMonoBehaviour`); it stores only `[Serialize] private int id` = the referent's `KPrefabID.InstanceID`, refreshed in its `[OnSerializing]`, and `Get()` resolves the id lazily after load [code: FP/Ref.cs]. Do not store raw `GameObject`/component references in `[Serialize]` fields: a UserDefined class is written through its own template (a `KMonoBehaviour` reference would serialise that component's `[Serialize]` fields, not a link) [inferred from Helper/SerializationTemplate].
- `Tag` and `HashedString` fields are used with `[Serialize]` throughout the game (e.g. `SaveGame.expandedResourceTags`) [code: AC/SaveGame.cs].
- `KSerialization.Manager.Clear()` runs at the start of every save and load; templates are rebuilt per save [code: AC/SaveLoader.cs Save/Load].
- Main thread only. `IOHelper.WriteKleiString`/`WriteSingleFast` use static scratch buffers, so two threads writing at once corrupt each other [report: phase2a-build5.md §1.1, 744825].
- More traps for anyone writing objects off the main thread: `Manager.GetSerializationTemplate(Type)` inserts into static
  dictionaries on a miss (insertion order = the type-directory order in the file); `StateMachineSerializer.Serialize`
  wraps its loop in `catch (Exception)` + `Debug.LogError`, so an abort exception is swallowed and leaves short bytes;
  `OccupyArea.OnSerializing` may `KDestroyGameObject`. Object bodies do not depend on the directory (components are named
  by string) and every length is a back-patched position difference, so objects written into separate buffers can be
  stitched together in walk order without fix-ups. `Dictionary` members are written as count, then all values, then all
  keys; a field hiding a base field of the same name is written twice. [code: FP/KSerialization/Manager.cs,
  SerializationTemplate.cs; report: reports/phase2a-build5.md §1, phase2a-build2.md §3, 744825]

## Recipe: per-object data

```csharp
using KSerialization;

[SerializationConfig(MemberSerialization.OptIn)]   // optional on KMonoBehaviour subclasses, must not differ
public class MyCounter : KMonoBehaviour {
    [Serialize] public int count;
    [Serialize] private int dataVersion = 2;       // initializer = value for objects saved without the field
    [Serialize] public Ref<KPrefabID> linked = new Ref<KPrefabID>();

    [OnDeserialized] private void OnDeserialized() {
        if (dataVersion < 2) { count *= 10; dataVersion = 2; }   // migrate your own data
    }
}
// In the building config (IBuildingConfig.DoPostConfigureComplete): go.AddOrGet<MyCounter>();
```

- The prefab must have a `SaveLoadRoot` (buildings and most entities get one from the templates; see entity-model.md). Objects without one are never saved.
- Components are matched on load by `Type.ToString()` (namespace + class name). **Renaming or moving the class to another namespace orphans existing data.**
- Several components of the same type on one object are matched in order of occurrence [code: AC/SaveLoadRoot.cs LoadInternal].
- `SaveLoadRoot.DeclareOptionalComponent<T>()` lets a prefab re-create a component on load that is not on the prefab but was saved (only one instance per type) [code: AC/SaveLoadRoot.cs].
- Unity's `[SerializeField]` is not KSerialization's `[Serialize]`; such fields are not saved (`ManualDeliveryKG.paused`, PITFALLS.md #103).

### Duplicants in MinionStorage

Read from U60 code for the test mod (SkillQueue); the mod's extension compiles and has not been run [code: AC/MinionStorage.cs, AC/StoredMinionIdentity.cs, AC/StoredMinionConfig.cs].
- A Duplicant put in `MinionStorage` (base-game rockets and other storages; Spaced Out rocket interiors keep live Duplicants) is destroyed and replaced by a `StoredMinion` prefab object with `StoredMinionIdentity`; restoring instantiates a fresh Duplicant from its model prefab. Other components are **not** carried over.
- To carry per-Duplicant mod data, implement `StoredMinionIdentity.IStoredMinionExtension` on a component of the Duplicant prefab: `PushTo(StoredMinionIdentity)` is called on the live Duplicant's components when it is stored, `PullFrom(StoredMinionIdentity)` on the new Duplicant's components when it is restored (after `SetActive(true)`, before its `OnSpawn`). Put the same component on the StoredMinion prefab (postfix `StoredMinionConfig.CreatePrefab`) so the stored copy is saved and loaded; `StoredMinionConfig.OnPrefabInit` only calls `AddStoredMinionGameObjectRequirements` for extensions found on the Bionic prefab.

## Recipe: colony-wide (global) data

```csharp
[HarmonyPatch(typeof(SaveGame), "OnPrefabInit")]
static class SaveGame_OnPrefabInit_Patch {
    static void Postfix(SaveGame __instance) => __instance.gameObject.AddOrGet<MyColonyData>();
}

public class MyColonyData : KMonoBehaviour {
    public static MyColonyData Instance;
    [Serialize] public Dictionary<int, float> perWorld = new Dictionary<int, float>();
    protected override void OnPrefabInit() { Instance = this; }
    // OnCleanUp is skipped when the colony is left (scene change); OnForcedCleanUp always runs.
    protected override void OnForcedCleanUp() { Instance = null; base.OnForcedCleanUp(); }
}
```

Why it works [code]: the SaveGame object is instantiated from its prefab both for a new game (`SceneInitializer.NewSaveGamePrefab`) and on load (`SaveManager.Load` -> `SaveLoadRoot.Load` -> `Util.KInstantiate`), so `OnPrefabInit` runs in both cases and your component exists before deserialization matches components by type name [code: AC/SceneInitializer.cs, AC/SaveManager.cs, AC/SaveLoadRoot.cs]. `SaveGame` is written first and read first, so during its `[OnDeserialized]` other world objects do not exist yet; resolve cross-object things in `OnSpawn` or later.

Alternatives: `Game.OnSave`/`Game.OnLoad` (`Action<GameSaveData>`) are called around `GameSaveData`, but `GameSaveData` is a fixed Klei class, so you cannot add fields to it [code: AC/Game.cs Save/Load]. A side file next to the save (keyed by `SaveLoader.GetActiveSaveFilePath()` or `GameInfo.colonyGuid`) survives mod removal without touching the .sav but is not copied with the save [inferred].

## What happens when a mod is removed (or added)

| Situation | Result on load | Evidence |
|---|---|---|
| Mod component on a vanilla prefab | Name not found among the object's components -> `SkipBytes(len)`. Vanilla data intact | [code: AC/SaveLoadRoot.cs LoadInternal] |
| Objects of a mod-only prefab (building, item, critter) | `Could not find prefab '<tag>'` warning, whole group skipped; the objects vanish | [code: AC/SaveManager.cs Load] |
| Mod type in the type directory | `Failed to find type named: X` warning; template still parsed | [code: FP/KSerialization/Manager.cs DeserializeDirectory, GetType] |
| Field removed/renamed/retyped | `Tried to deserialize field 'f' on type T but it no longer exists` warning; value skipped | [code: FP/KSerialization/DeserializationMapping.cs] |
| Exception inside a component's deserialization | Wrapped and rethrown; `SaveLoadRoot.Load` catches only `ArgumentException`; other exceptions abort `SaveManager.Load` -> load fails, back to front end | [code: AC/SaveLoadRoot.cs Load, AC/SaveManager.cs Load, AC/SaveLoader.cs Load] |
| Mod list differs from `active_mods` in the save | `MatchFootprint` warning in the log; the front end shows a dialog that pauses the game (observed on 744825) | [code: AC/SaveLoader.cs Load(IReader)] [report: FINDINGS.md §8] |
| Modded story trait (`Database.Story`) placed in the save | Loads: `WorldContainer.m_storyTraitIds` and `StoryInstance.storyId` are resolved only on demand (`StoryInstance.GetStory`, used only by `CompleteStoryEvent`), and `StoryManager.OnGameLoaded` uses `TryGetValue` | [code: AC/StoryManager.cs, AC/StoryInstance.cs] (worlds-clusters-dlc.md "Story traits") |
| Mod effect on a Duplicant (`Effects`, saved by id) | Skipped cleanly: `Effects.OnDeserialized` drops ids `Db.Get().effects.Exists` does not know | [code: AC/Klei.AI/Effects.cs:75-88] |
| Second component of a vanilla type added by a mod (e.g. an extra `Storage`) | Components of one type are matched **by ordinal**; the extra saved block is skipped, items in it included: they are lost (PITFALLS #203) | [code: AC/SaveLoadRoot.cs:230-296] |
| Duplicant whose personality the game no longer has (a mod personality, even one made of vanilla parts) | **Crash screen**: `Accessorizer.OnSpawn` -> `Personalities.Get(personalityResourceId)` logs `Debug.LogError("Could not find Personality")` (PITFALLS #1), then `CreateBodyData(null)` throws. Other unguarded `Personalities.Get` callers: SkillsScreen, MinionTodoChoreEntry, SpeechMonitor, MinionBrowserScreen, outfit screens, JoyResponseOutfitTarget, AssignPilotAndCrewSideScreen; `Grave` uses `TryGet` | [code: AC/Accessorizer.cs, FP/ResourceSet.cs Get] |
| Duplicant wearing a mod accessory | `Accessorizer.accessories` is `List<ResourceRef<Accessory>>`; an unknown id resolves to null (and is not written at the next save). Missing **hair or mouth**: crash screen (`MinionIdentity.OnSpawn` dereferences their `symbol` and `HatHair.Lookup("hat_" + hair)`; `FaceGraph.ApplyShape`, `CrewPortrait`, `FullBodyUIMinionWidget` likewise). Missing head shape or body part: the slot shows `body_comp_default`'s default picture (none of the others checked exhaustively) | [code: AC/MinionIdentity.cs OnSpawn, FP/ResourceRef.cs, AC/Accessorizer.cs] |
| Construction sites of a mod building (`<id>UnderConstruction`) | Vanish like the building, with the materials already delivered | [code: AC/SaveManager.cs Load] |
| A mod building a Duplicant was assigned to | Nothing dangles: assignment is saved only on the `Assignable` (`assignee_identityRef`, `assignee_slotInstanceID`) | [inferred: AC/Assignable.cs fields] |
| Schedule blocks with a mod's schedule group id | **Crash screen** and a half-initialised `ScheduleManager` (no Duplicant assigned, NRE every in-game hour); keep mod group ids out of the save (attributes-traits-skills-effects.md "Adding a shift", PITFALLS #250) | [code: AC/ScheduleManager.cs OnSpawn, AC/Schedule.cs Tick] |
| Mod-defined elements, sim-side state, chores in progress, other Db resources (traits, techs) referenced by id | **Not investigated** here; ids that no longer resolve are handled per system | |

Safe design for modded Duplicant looks (not built): keep only vanilla ids in the save. Each mod personality names a
vanilla "carrier" of the same model; around serialisation (`[OnSerializing]`/`[OnSerialized]` patches on
`MinionIdentity`, `Accessorizer`, `StoredMinionIdentity`; `MinionStorage` copies `personalityResourceId` between them)
the vanilla fields hold the carrier's personality id, `nameStringKey` and accessories, while the mod's choices live in
its own `[Serialize]` component and are restored in memory before `OnSpawn`. Without the mod the Duplicant loads with
the carrier's look and bio and keeps its name, traits and skills. Needs an in-game check, including a Duplicant in a
rocket or in storage.

Load-time repair (built in the test mod's HairstyleContent, 2026-11-20, compiled, not run): the other approach, for content
the mod does not own (Dupery-format hairstyle mods, which save their real ids). A prefix on `Accessorizer.OnDeserialized`
(private, `[OnDeserialized]`) runs before anything spawns, and the same object's `MinionIdentity` is already
deserialized there (the game's own method reads `nameStringKey`); `StoredMinionIdentity.OnDeserializedMethod` (private,
`[Obsolete]`) is the equivalent for stored Duplicants (postfix, after its own clothing conversion). There an unresolvable
`personalityResourceId` can be replaced by a base personality of the same `model`, and missing hair / head shape /
mouth / eyes / torso filled from `CreateBodyData(personality)` (keep `hat_<hair>` in step). It protects only while the
repairing mod is installed; the carrier design above also survives removing the mod.

### Extra components and saves

- `SaveLoadRoot.LoadInternal` walks the saved component list; for each type name it takes the n-th component of that
  type on the object (n = how many of that name it has already loaded) and skips the block when there is none. So a mod
  may add a second `Storage` to an entity: `GetComponent<Storage>()` keeps returning the first one added, and a save
  loads without the mod (the extra block is skipped). Items in it are lost then; moving them into the vanilla storage's
  `items` list while the save body is written ("Hooking the save body" below) makes a mod-less load keep them (a robot's
  `dropOnLoad` drops them beside it) [seen: the test mod's RobotBoosters, batch 15: without the mod the booster lay on the
  floor at the robot's cell, no error].
- The same skip makes an **option that adds a saved component only while it is on** safe: a save made with it on loads
  with it off (or without the mod) with no warning, and the next save drops the data (to keep it instead, see
  "Keeping an option's saved data" below). Adding the component at run time
  (`AddOrGet` on the prefab from `Assets.TryGetPrefab` and on every live object of it, e.g. from
  `KPrefabIDTracker.Get().prefabIdMap`, copied first) lets the option be turned on in game: `Awake` runs `OnPrefabInit` at
  once and `OnSpawn` comes next frame, even paused [measured: the test mod test session 1 follow-up, 2026-11-22: SkillQueueList,
  freshness slider, suit-dock parts, SaveGame data components, asteroid name holder; 0 log lines]. Not for an extra
  `Storage`: blocks are matched by position among same-named components, so storages added later in another order than
  at load would swap contents; add those only at start-up. A `Storage` subclass is no way out: KSerialization finds
  `[OnDeserialized]` with `type.GetMethods(Instance|Public|NonPublic)`, which does not return the base class's private
  `Storage.OnDeserialized` [code: FP/KSerialization/Helper.cs:625].
- Keeping a mod's `IBuildingConfig` out of the game when its option is off: `GeneratedBuildings.LoadGeneratedBuildings`
  registers every non-abstract `IBuildingConfig` type it finds, and `IBuildingConfig.ForbidFromLoading()` is never read
  (U60). `BuildingConfigManager.RegisterBuilding` returns early when `!DlcManager.IsCorrectDlcSubscribed(config)`, so
  `GetForbiddenDlcIds() => off ? new[] { DlcManager.VANILLA_ID } : null` ("forbidden with the base game", always
  subscribed) skips it whatever DLC is on; nothing of the def or prefab is made [measured: the test mod, same session: no
  `MyMod_*` def or asset with the option off]. Unknown prefabs in a save are then skipped as for a removed mod.
  (the test mod no longer does this: the owner wants buildings already built to stay, see the next bullets.)
- **Keeping an option's saved data while it is off, without adding it to colonies that never used it:**
  `SaveLoadRoot.DeclareOptionalComponent<T>()` (used by the game only in `ClustercraftConfig`) puts `T`'s type name in
  the root's `[SerializeField] m_optionalComponentTypeNames` (copied to every instance by `Instantiate`). In
  `LoadInternal`, a saved block whose type the object lacks is matched against that list, and the component is created
  with `gameObject.AddComponent(Type.GetType(name))` and deserialised (Awake/OnPrefabInit, fields, `[OnDeserialized]`,
  later OnSpawn, as usual). Only objects whose save has the block get it; one instance per type
  [code: AC/SaveLoadRoot.cs:60-63,270-284]. Catch for mods: `Type.GetType(string)` without an assembly name looks in
  the calling assembly (Assembly-CSharp) and mscorlib only, so a mod type resolves to null; `AddComponent(null)` is then
  expected to throw `ArgumentException`, which `SaveLoadRoot.Load` catches, logging an error and dropping the rest of
  that object's components [inferred]. The test mod replaces that one call with a transpiler (its resolver tries the mod's
  declared types, then `typeof(SaveLoadRoot).Assembly.GetType`, then `Type.GetType`) [code: the test mod
  `Core/PrefabComponents.cs`, compiled 2026-11-22, not yet run in game]. A component on the SaveGame object is declared
  per instance in a `SaveGame.OnPrefabInit` postfix (it runs before `LoadInternal`). A component kept this way must be
  inert by itself while its feature is off: its `OnSpawn`, `[OnDeserialized]`, `ISim*` callbacks and event handlers run.
- **Keeping player-built objects of a mod building while its option is off:** register the def anyway and hide it with
  `ShowInBuildMenu = false` and no `ModUtil.AddBuildingToPlanScreen` / tech entry. The plan screen, the research tree and
  the codex's building pages list only `TUNING.BUILDINGS.PLANORDER` entries or `ShowInBuildMenu` defs
  [code: AC/CodexEntryGenerator.cs:276-283,388-392,1278; AC/PlanScreen.cs:777]; `PlanScreen`'s per-frame round-robin
  over `Assets.BuildingDefs` skips defs not in its category map. `BuildingDef.Deprecated = true` (the game's own way to
  keep retired buildings loadable) also hides it, but puts a "deprecated" status item on every built one
  [code: AC/Building.cs:292-296]. Building names are read after `IBuildingConfig.CreateBuildingDef` returns, so a
  config can add its `STRINGS.BUILDINGS.PREFABS.<ID>.*` there whatever the option [code: AC/BuildingConfigManager.cs
  RegisterBuilding, AC/BuildingDef.cs Name].
- `Storage` writes its items inline in its own block (`Storage.Serialize`).
- `KPrefabID.AddTag(tag)` is not saved unless `serialize: true` (`serializedTags`) [reported: MoreRooms findings].
- Rooms are not saved (rebuilt by `RoomProber`); a Rover's battery amount is: 81 144 J before save and after load,
  with and without the test mod [measured: test batch 7, U60-763612] (the monitor's constructor sets max, the saved value
  is applied after).
- Every saved object of a prefab is listed in `SaveLoader.Instance.saveManager.GetLists()` (by prefab tag; construction
  sites as `<id>UnderConstruction`) [code: AC/SaveManager.cs:122].
- Measured: a customised colony (asteroids added and removed, a rocket landed on an added asteroid) saved, reloaded and
  loaded without the test mod with no errors (worlds-clusters-dlc.md) [measured: leftovers batch].

### Hooking the save body (save-time swaps)

A mod that keeps its own ids out of the save (schedule groups, extra storages) changes state just before the body is
written and undoes it just after. Where to hook [code: AC/SaveLoader.cs Save(BinaryWriter), PrepSaveFile; AC/Game.cs Save]:
- `SaveLoader.Save(BinaryWriter)` is: `WriteKleiString("world")`, `Serializer.Serialize(PrepSaveFile())`,
  `Game.SaveSettings`, `Sim.Save`, `saveManager.Save` (every object), `Game.Instance.Save(writer)`. `PrepSaveFile()` and
  `Game.Save(BinaryWriter)` have no other caller in the game, so a **prefix on `PrepSaveFile`** and a **finalizer on
  `Game.Save(BinaryWriter)`** bracket exactly the object pass.
- Do not patch `SaveLoader.Save(BinaryWriter)` itself. The performance mod's compiled/sliced autosave walker re-implements that body
  (calls `loader.PrepSaveFile()` first and `Game.Instance.Save(writer)` last, never the original), so a patch there is
  skipped on its path; the performance mod also counts any foreign patch on it (any kind) and then takes the game's slow path for
  every autosave (PITFALLS #232, #242). The PrepSaveFile/Game.Save pair runs on both paths.
- Make the prefix undo a previous unfinished bracket first: a failed save calls `PrepSaveFile` with no `Game.Save`
  after it, and the performance mod's fallback after a failed walk calls `SaveLoader.Instance.Save(writer)`, i.e. `PrepSaveFile`
  twice. Seen: `PrepSaveFile` called alone left the swapped state in place; the next save's prefix undid it and that save
  ended clean.
- Under the performance mod 0.13.1 only autosaves (`Game.DelayedSave`) are held and compiled ("held, compiled, 56 frame(s)", ~2 s);
  pause-menu saves (`SaveLoader.Save(path, false, false)`) take the game's path. During a held autosave the bracket stays
  open for ~55 rendered frames, but with `Time.timeScale == 0` and the game clock unchanged in all of them; no Duplicant
  changed chore (PITFALLS #240). The performance mod's after-load save comparison (`compared=71247 mismatches=0`) leaves the bracket
  closed. [seen: the test mod's GymSchedule and RobotBoosters, batch 15, U60-763796, the performance mod 0.13.1]

Adding a mod to an existing save: new components have no saved block, so they keep initializer values; `[OnDeserialized]` is not called for them (there is nothing to deserialize) [inferred from LoadInternal: deserialization is driven by the saved component list].

## Save step by step (manual and autosave)

Autosave trigger [code: AC/GameClock.cs]:
1. On the first tick of a new cycle, if `SaveGame.Instance.AutoSaveCycleInterval > 0` and `cycle % interval == 0`, `GameClock.DoAutoSave(cycle)` runs. It returns at once if `GenericGameSettings.instance.disableAutosave`.
2. Path: active save path (or `GetAutosaveFilePath()`), stripped of any ` Cycle N`, + ` Cycle <cycle+1>`, placed in `SaveLoader.GetActiveAutoSavePath()` (`auto_save` folder next to the active save); ` (n)` appended if the file exists.
3. `Game.Instance.StartDelayedSave(path, isAutoSave: true, updateSavePointer: false)`.

`Game.StartDelayedSave` / `DelayedSave` coroutine [code: AC/Game.cs]:
4. If `SaveActive` registered callbacks (`Game.SetAutoSaveCallbacks`, done by the `SaveActive` screen), the pre-callback plays the indicator's `working_pre` anim and starts the coroutine when it completes.
5. Wait while the player is dragging a tool, cancel drag, disable dragging, wait 1 frame, play `working_loop`, wait 1 frame, wait until `Game.CanSave()` (`ClusterManager.CanSave`).
6. `SaveLoader.Instance.Save(filename, isAutoSave, updateSavePointer)` (below), then `working_pst`, 5 frames, dragging re-enabled.

`SaveLoader.Save` [code: AC/SaveLoader.cs Save], all in one frame on the main thread:
7. `KSerialization.Manager.Clear()`; create the folder.
8. `ReportSaveMetrics` (Klei metrics if enabled).
9. `RetireColonyUtility.SaveColonySummaryData()`: writes `<Klei root>\RetiredColonies\<baseName>\<baseName>.json` (colony stats, achievements, dupes) and, with Spaced Out, migrates old per-world screenshot folders; up to 5 attempts with `Thread.Sleep(n*100)`. This calls `GetEntry` on past daily reports, which appends report entries [report: phase2a-build2.md §4, 744825].
10. Autosave only, unless `GenericGameSettings.instance.keepAllAutosaves`: deletes this colony's (same `colonyGuid`) oldest autosaves and their `.png`, keeping 9 before the new one (`MAX_AUTOSAVE_FILES = 10`).
11. Serialise the body into a `MemoryStream` pre-sized to 1.1x the last body size (steps in "File format"). All `[OnSerializing]`/`[OnSerialized]` callbacks run here.
12. Open the file, write header, type directory, compressed body. `UnauthorizedAccessException` or `IOException` -> confirm dialog "save failed", returns the old path; other exceptions propagate.
13. If `updateSavePointer`, `SetActiveSaveFilePath(filename)` (autosaves do not move the pointer).
14. `Game.Instance.timelapser.SaveColonyPreview(filename, isInitialSave)`: only sets flags; the capture happens at end of frame in the following frames (camera moved and zoomed to the start world, overlay off, render to texture, PNG written as `<save>.png`; with `isInitialSave` also as the first timelapse image).
15. `GC.Collect()`.

Measured costs on 744825 [measured: FINDINGS.md §7.6, 744825]: direct save 8.5 s and 8.6 s for 19.1 MB; exclusive time `SaveManager.Save` ~4.1 s, `SaveLoader.Save` own code ~2.6 s (includes the `GC.Collect()` and file write), `CompressContents` ~1.6 s, `Game.Save` + `Sim.Save` + header under 0.05 s together. Vanilla autosave longest frame 8.35-8.50 s on the McBench colony, plus a 283-326 ms preview capture frame [measured: phase2a-test1.md §5, 744825]. On that colony the `SaveGame` object was 31.45 MB of a ~40 MB body, 30.72 MB of it `ReportManager` notes [measured: phase2a-build2.md §4, 744825]. Saving also grew the managed heap (~4.5 GB to ~5.45 GB after three saves) [measured: FINDINGS.md §7.6, 744825].
Size scaling (744825, Fast Save on): 80k → 120k objects (40 → 138 dupes, uncompressed body 261 → 366 MB, file only
20.0 → 21.8 MB because stamped copies compress well) took `SaveLoader.Load` 65.6 → 114 s and load-to-ready 87 → 141 s;
a synchronous save of the larger colony took 11.6-12.5 s. [measured: g0-stress-colony.md §3.2, 744825]

**The preview capture (step 14) takes two end-of-frame steps of `Timelapser.Render`** (unchanged in U60). Step 1:
`ReadPixels` of the screen into a freeze picture shown over everything; `DebugHandler.SetTimelapseMode(true, world)`,
which calls `ClusterManager.TimelapseModeOverrideActiveWorld` and writes the `[Serialize] activeWorldIdx` directly, with no
event; UI hidden; `SetPostionAndOrtho` loops over every `BuildingComplete` to zoom out; overlay off. The next frame
renders zoomed out behind the freeze picture. Step 2: `ReadPixels`, `RenderForTimelapser`, `WriteToPng`, restore. Cost
(744825): step 1 175-203 ms (`SetTimelapseMode` 55-60), the zoomed-out frame ~197 ms, step 2 240-330 ms; under Moono on
U60 the two frames were 285 and 305 ms around a 1.55 s autosave (the same autosave froze 8.17 s on the original player).
An async readback saved only ~47 ms. Pitfalls: anything reading the active world or camera in those frames sees the
override; `activeWorldBeforeOverride` is a static, so overlapping calls (daily timelapse plus preview) are the likely
cause of a session saved on the wrong world (seen once); a manual save requested before an autosave's capture overwrites
`previewSaveGamePath`, so that autosave gets no PNG. [code: AC/Timelapser.cs Render, AC/DebugHandler.cs SetTimelapseMode;
measured: reports/build9-preview-and-lists.md §1-2, test9-builds-9-10.md §2, 744825; reports/mod-perf-port.md,
U60-764025]

**An incremental or cached save does not pay.** Between consecutive autosaves only ~5 % of object-serialisation time is
spent on byte-identical objects: `Operational.OnSerializing` restamps start times on every building (tiles and ladders
included) and `PrimaryElement._Temperature` drifts on 83-89 % of objects; re-encoding only those two fields would still
cover just 84-87 %. Body 249-261 MB uncompressed (file ~20 MB); objects are 98.6 % of the blocking time. A save stream
grown by doubling from 4 MB allocates ~508 MB per save and forces a collection at a doubling (1.3-1.5 s of a 5.5 s save):
presize it as vanilla does (`lastUncompressedSize x 1.1`) or reuse one buffer. A faster save writer should check itself
(third-party pattern): write the first N saves of each launch both ways, compare bytes, switch the fast path off for good
on a mismatch and fall back to vanilla for one save on any exception. [measured: reports/phase2a-census.md,
phase2a-build5.md §4, 744825; report: reports/perf-mod-techniques.md §2.2]

## Load step by step

`SaveLoader.Load(string)` [code: AC/SaveLoader.cs Load]:
1. `Manager.Clear()`, read the whole file, parse header (`SaveGame.GetHeader`), log build/save versions; pre-7.4 saves change the type-info mask.
2. `Manager.DeserializeDirectory` (all templates), decompress if needed.
3. `Load(IReader)`: `SaveFileRoot`; mod footprint check (`KMod.Manager.MatchFootprint`, warning only); load world/cluster settings; `Game.LoadSettings`; grid reset; sim initialised and `Sim.LoadWorld`; `SceneInitializer.PostLoadPrefabs`; `SaveManager.Load` (version check `7` and minor `<= 39`, else fail; objects instantiated from prefabs by tag and deserialised); grid visibility/damage; `Game.Load` (GameSaveData, `Game.OnLoad`); camera; world offsets.
4. Loaded an autosave: the active save pointer is set to `save_files\<baseName>\<originalSaveName>`, so the next manual save goes to the colony folder [code: AC/SaveLoader.cs Load; report test8-soak.md §D].
5. `GC.Collect()`.

Per object, order is: `Util.KInstantiate(prefab, ...)` active (Awake -> `OnPrefabInit`), then `LoadInternal` (field values, `[OnDeserialized]`), then later Unity `Start` -> `OnSpawn` (which registers the `SaveLoadRoot` with `SaveManager`).

## Versioning and compatibility gates

- Save format: `SaveManager.SAVE_MAJOR_VERSION = 7`, `SAVE_MINOR_VERSION = 39` (`SAVE_MINOR_VERSION_DISEASE_HASHES`); the constants list each historical bump [code: AC/SaveManager.cs].
- Game code gates migrations with `SaveLoader.Instance.GameInfo.IsVersionOlderThan(7, 39)` (e.g. `BubbleManager`, `DiseaseEmitter`, `EntombedItemManager`, `PrimaryElement`, `Turbine`, `SteamTurbine`, `GeothermalVent`) [code: those files]. Mods cannot bump these numbers; use their own version field.
- Future-save refusal [code: AC/LoadScreen.cs IsSaveFileFromUnsupportedFutureBuild, CheckSaveVersion; AC/MainMenu.cs]: a save is "too new" if major > 7, or minor > 39, or `header.buildVersion > 763325`. The load screen shows `UI.FRONTEND.LOADSCREEN.SAVE_TOO_NEW`; the main menu hides its "Resume game" button when the latest save fails this test (or its DLC set does not match). Build 744825 has the same check with 38/744825, so a U60 save (7.39, build 763325) is refused there [code@744825: SaveGame.cs saveMinorVersion 38, buildVersion 744825]. Saves with major < 7 are refused as too old.
- DLC: `GameInfo.dlcIds` vs active content (`IsCompatableWithCurrentDlcConfiguration`); loading a save of the other content set offers to restart with DLC toggled [code: AC/SaveGame.cs, AC/LoadScreen.cs Load].
- `Game.changelistsPlayedOn` records every build that wrote the save (logged at load as "Played on").

## Other persistent stores

- `KPlayerPrefs` (`FP/KPlayerPrefs.cs`): YAML file `kplayerprefs.yaml` in `Util.RootFolder()` (`Documents\Klei\OxygenNotIncluded` on Windows). Global per user, not per save. Every `SetInt/SetFloat/SetString` rewrites the file synchronously, so do not call it per frame. Key `AutoResumeSaveFile` makes the main menu load that save [report: FINDINGS.md §8].
- Mod settings: a JSON file in the mod folder (PLib `POptions` / `[ConfigFile]`, as the performance mod does) [code: src/PerfMod/Settings/OptionsScreen.cs].
- `GenericGameSettings.instance` (`disableAutosave`, `keepAllAutosaves`, dev flags) is a developer settings object, not saved per colony.

## Pitfalls seen in practice

- `Operational.OnSerializing` folds elapsed active/inactive time into its fields and restamps start times; `OccupyArea.OnSerializing` may destroy an off-grid object; `PrimaryElement.OnSerializing` sanitises mass/temperature [report: phase2a-build1.md §3.2, 744825]. Saving is not read-only.
- `ColonyAchievementTracker.RenderEveryTick` increments a `[Serialize]` field every rendered frame even while paused, and `GameClock` advances `frame`/`timePlayed`; two saves of a paused game differ in bytes [report: phase2a-build5.md §5, 744825]. Do not fingerprint saves by hash.
- Running the save callbacks again **at the loaded instant** is a no-op: `Game.OnSpawn` always pauses
  (`SpeedControlScreen.Instance.Pause`, `Time.timeScale = 0`) and `GameClock` advances only in `Sim33ms`, so until the
  first unpause the colony sits at the saved instant. `Operational` then folds `time − start = 0f` (start times were
  stamped by the save itself), `PrimaryElement._Temperature` equals the loaded value, and the other `[OnSerializing]`
  fields (ConduitFlow, FallingWater, LogicPorts, Repairable, Research, Effects, AttributeLevels, ...) are save-only. A
  save-and-compare pass done right after load must stop the moment game time moves (extra folds then change float
  rounding). [code: AC/Game.cs OnSpawn, AC/GameClock.cs, all 20 `[OnSerializing]` methods read, 744825]
- **A plain pause does not freeze saved state** (matters for a save spread over frames). Still running while paused
  and writing serialised state: `UnsafeSim200ms(0)` → `StepTheSim(0)` every frame (mass consumed/emitted, dig
  completion and ore spawns, solid changes, unstable ground); `SolidConduitDropper.Update` → `DropAll()` (the dropped
  item re-registers in `SaveManager`, so it could be saved twice or not at all); `GameClock.LateUpdate` `frame++`;
  render-rate updaters on unscaled time; a pending timelapse capture (`activeWorldIdx` for one frame); deferred
  destroys and `WarpPortal`'s end-of-frame warp; player tools and UI. A held save must skip or block these (or wait a
  couple of settle frames), and treat any `SaveManager.Register/Unregister` mid-walk as a reason to fall back.
  With those closed, a body written in ~480 slices equalled a single-frame body of the same held instant 5 of 5 times,
  and repeated saves of one instant are byte-identical (`Operational` folds before its fields are written, then adds 0).
  [code: AC/Game.cs, AC/GameClock.cs, AC/SolidConduitDropper.cs, AC/Timelapser.cs; measured: 744825]
- `ReportManager` notes are never pruned; on a cycle-2200 colony they were 30 MB of the save [measured: phase2a-build2.md §4, 744825].
  Of `ReportManager`'s 30.72 MB only 0.64 MB were the ~20 kept daily reports; 30.08 MB was `NoteStorage` (552,136
  note-entry dictionaries, 2.85 M notes of 9 bytes) written by `NoteEntries.Serialize` with three `BinaryWriter` calls per
  note (~8.5 M `Stream.Write` calls): per-call I/O, not reflection, so a compiled serializer alone does not help; a typed
  writer straight into the buffer does. Caching past `DailyReport` bytes is unsafe: `GetEntry` from `RetiredColonyData`,
  `Tutorial` and `TuneUpGenerator` appends to past reports. The game's per-object save path allocates ~6-7 kB per object
  (component array, `Type.ToString()` per component, boxed values), ~0.4-0.5 GB per walk of 71k objects [estimate from
  code, 744825].
- Loading a save from inside a running game leaked ~3 GB per load in the project's tests (old scene kept until a collection) [measured: test8-soak.md §D, 744825].
- Static lists of colony objects outlive the colony: see "Leaving a colony" below (PITFALLS #211).
- `[SkipSaveFileSerialization]` is checked with `IsDefined(..., inherit: false)`: put it on every concrete class, not on
  an abstract base, or the component is saved (PITFALLS #215). [code: AC/SaveLoadRoot.cs:119,136]
- A component type that is not on the loaded prefab is skipped silently, and an unknown saved Effect id is dropped
  silently, so "saved with a mod feature, loaded with it off" never errors (mod-loading-and-packaging.md "Per-feature
  toggles") [code: AC/SaveLoadRoot.cs:285-289, AC/Klei.AI/Effects.cs:88].
- An object spawned (`BuildingDef.Build`, `TryPlace`, `KInstantiate` + `SetActive`) and saved **in the same frame** is not in
  the save: `SaveManager.Save` writes only `sceneObjects`, which a `SaveLoadRoot` joins in its `OnSpawn` (a frame or more later).
  No warning. Wait a few frames before saving from code. [measured: the test mod test session 2, 2026-11-22; code: AC/SaveLoadRoot.cs
  OnSpawn, AC/SaveManager.cs Save/Register]

## Leaving a colony: scene changes, static lists and the quit race

[code: FP/KMonoBehaviour.cs:90-136, FP/App.cs:134-159, AC/Components.cs:40,229, AC/Game.cs StopBE, AC/SaveManager.cs;
seen: test batches 9, 11b, 12, U60-763612]
- `KMonoBehaviour.OnDestroy` always calls `OnForcedCleanUp()`, then, while `KMonoBehaviour.isLoadingScene` (set by
  `App.LoadScene`), `OnLoadLevel()` **instead of** `OnCleanUp()`. So every scene change (main menu, another save,
  in-session load) skips `OnCleanUp`: static lists filled in `OnSpawn` and emptied in `OnCleanUp` keep destroyed entries
  (an NRE on the next colony's first use was seen). Clear statics in `OnForcedCleanUp`, or on `App.OnPreLoadScene`.
- `App.LateUpdate` with a load pending: `SimAndRenderScheduler.instance.Reset()`, `App.OnPreLoadScene()`, then
  `SceneManager.LoadScene`. `App.OnPreLoadScene` is a static `System.Action`; `Components.Cmps<T>` / `CmpsByWorld<T>`
  and `Game` combine their `Clear` into it, and a mod can too (`App.OnPreLoadScene = (System.Action)Delegate.Combine(
  App.OnPreLoadScene, new System.Action(MyClear))`) to empty its statics before the next colony's objects exist.
  the test mod wraps this as `Feature.ForgetOnSceneLoad(Action)`; after an in-session load of a second save, 160 of its
  static fields held no destroyed object.
- **The vanilla quit race (not guarded by the test mod; decision pending).** An `Object.Destroy` of a saved object requested
  in `Game.Update` (seen: `CellChangeMonitor.RenderEveryTick` -> `Pickupable.OnCellChange` -> `TryAbsorb` -> `Absorb` ->
  `Util.KDestroyGameObject` of a Crude Oil chunk) is carried out before `App.LateUpdate` of the same frame. If
  `App.LoadScene` runs in between (anything in Update calling `PauseScreen.TriggerQuitGame` or `LoadScreen.DoLoad` while
  the game runs), that OnDestroy sees `isLoadingScene`, skips `OnCleanUp`, and the `SaveLoadRoot` (it unregisters from
  `saveManager` only there) stays in `saveManager.GetLists()`. `Game.StopBE` (in `App.OnPreLoadScene`) then throws NRE
  on `item.gameObject`, `App.LateUpdate` never reaches `isLoading = false`, and every frame repeats
  `UnloadUnusedAssets` + `GC.Collect` + `StopBE` (plus `GameScheduler.Update` NREs): about 1 fps in "loading" for good
  (PITFALLS #230, #120). Seen only when quitting or loading **unpaused** (1 and 3 stale roots in two runs, a stall with
  3); the pause-menu route, which runs paused, quit cleanly every time. Destroys made by `StopBE` itself run after
  `App.LateUpdate`. The quitting frame once also threw NRE in `BatteryTracker.UpdateData` (from `TrackerTool.Update`).
  A mod that starts a scene change from code should pause first and let pending destroys finish (PITFALLS #120).
- **A guard that makes the unpaused route safe (the performance mod `QuitStallFix`, 2026-11-19):** a handler put **first** in
  `App.OnPreLoadScene` at mod load (no Harmony patch; `Game` appends `StopBE` to that list at every colony start, so the
  handler stays ahead of it) removes `SaveManager` list entries whose `SaveLoadRoot` is Unity-null, without unregister
  events, and logs the count. It runs only while a scene load is pending, removes only already-destroyed objects (which
  vanilla removes itself through `OnCleanUp` on the paused route), and no save can be written after that point, so it
  cannot change a save or gameplay. It stands down if another mod patches `Game.StopBE` or `SaveManager.Unregister`.
  The `Scheduler.Update` NREs seen during the stall are a consequence (old-scene objects keep getting `Update` after
  `GameScheduler.OnLoadLevel` freed the scheduler), not a cause. Session J hit the stall once (quit unpaused with a
  monitor live; the game still exited on a forced quit). **Not measured in game with the guard on the released build**
  (the feature audit left it undecided). [report: perfmon-port.md §8, §12.3; sessionJ-perfmon-and-preloader.md;
  feature-audit-results.md row 17]
- **Do not unpause from an application-quit handler.** A mod that held the game paused (an autosave hold) and called
  `SpeedControlScreen.Instance.Unpause()` from its `Application.quitting` path threw NRE at shutdown:
  `SpeedControlScreen.Instance` is still non-null, but `Unpause` touches objects already gone. Skip game calls when the
  application is quitting (`App.IsExiting`, set in `App.OnApplicationQuit`, or your own `Application.quitting` flag);
  reset only your own state. That fix ran 9 quits in game with 0 errors. [seen: sessionX-rejudge.md §7,
  sessionY-0.16.0.md §3, the performance mod 0.15.1-0.16.0, 764025; code: FP/App.cs OnApplicationQuit]

## Changed in U60

Compared `SaveLoader`, `SaveGame`, `SaveManager`, `SaveLoadRoot`, `Timelapser`, `RetireColonyUtility`, `KSerialization/Manager`, `Serializer`, `Deserializer` with `AC@744825`:
- Save minor version 38 -> 39 (`SAVE_MINOR_VERSION_DISEASE_HASHES`); header build constant 744825 -> 763325 [code: AC/SaveManager.cs, AC/SaveGame.cs].
- `Timelapser.SaveColonyPreview(string)` -> `SaveColonyPreview(string, bool includeInitialTimelapse = false)`; `SaveLoader` gained `isInitialSave` (set by `InitialSave`) and passes it [code: AC/Timelapser.cs, AC/SaveLoader.cs].
- Timelapser rewritten: `CapturePng` uses `AsyncGPUReadback` (sync fallback) and `QueueEncodeAndWrite` encodes the PNG and writes it on `Task.Run`; `FlushPendingScreenshots` waits for pending writes (called from `OnForcedCleanUp`). On 744825 `EncodeToPNG` + `File.WriteAllBytes` ran on the main thread [code: AC/Timelapser.cs; code@744825: Timelapser.cs].
- `SaveLoader.MoveCorruptFile` gained a try/catch with `File.Replace`. Otherwise `SaveLoader.Save/Load`, `DelayedSave`, `GC.Collect()` after save and load, and KSerialization are unchanged apart from decompiler differences (U60 assemblies are compiled unoptimised) [code: both trees; report: u60-port-1.md §2.2-2.3].

## Not investigated

- What exactly `Sim.Save`/`Sim.LoadWorld` contain, and what happens to cells of a removed mod's element (see native-sim-grid-elements.md).
- `StateMachineController` / SMI parameter serialisation details (`StateMachineSerializer`), see state-machines.md.
- Cloud saves (`cloud_save_files`, `GetCloudSavePrefix`) beyond the path helpers.
- Save cost on U60 (all numbers above are 744825; the code path is unchanged, so similar costs are expected [inferred]).
- `WorldGenSpawner` and `EntombedItemManager` storage of not-yet-spawned and entombed items.

## Sources

- U60: `AC/SaveLoader.cs`, `AC/SaveGame.cs`, `AC/SaveManager.cs`, `AC/SaveLoadRoot.cs`, `AC/Game.cs` (Save, Load, StartDelayedSave, DelayedSave), `AC/GameClock.cs` (DoAutoSave), `AC/SaveActive.cs`, `AC/LoadScreen.cs`, `AC/MainMenu.cs`, `AC/SceneInitializer.cs`, `AC/Timelapser.cs`, `AC/RetireColonyUtility.cs`, `FP/KMonoBehaviour.cs`, `FP/KPlayerPrefs.cs`, `FP/Util.cs`, `FP/KSerialization/{Manager,Serializer,Deserializer,SerializationTemplate,DeserializationMapping,SerializationConfig,Serialize,SerializationTypeInfo,MemberSerialization}.cs`, `ISaveLoadable.cs`, `ISaveLoadableDetails.cs`, `SkipSaveFileSerialization.cs`.
- 744825: `SaveLoader.cs`, `SaveGame.cs`, `Timelapser.cs`, `KSerialization/Manager.cs`.
- Reports of the retired research project (not kept; the facts are written above): `FINDINGS.md` §7.6, §7.7, §8; `reports/phase2a-build1.md` §3; `phase2a-build2.md` §2-4; `phase2a-build5.md` §1, §3, §5; `phase2a-test1.md` §5-6; `test8-soak.md` §D; `u60-port-1.md` §2.2-2.3; `src/PerfMod/Settings/OptionsScreen.cs`.
