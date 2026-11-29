# Entity model: GameObjects, KMonoBehaviour, tags, events, prefabs

Build: U60-763325 (public_testing, buildid 26714353). Verified: 2026-11-17; 2026-11-19: scene-change and
scheduler-registration notes in "KMonoBehaviour lifecycle" (test batches 9-12). Confidence: high.
Read this when: you write a component, read/add tags, subscribe to or trigger game events, look up or spawn a prefab, or iterate all buildings/duplicants.
Related: state-machines.md, db-configs-and-buildings.md, duplicants-brains-chores.md, save-load-and-serialization.md, frame-loop-and-scheduler.md, performance-and-threading.md.

## Summary

- Every game entity is a Unity `GameObject` with a `KPrefabID` plus components derived from `KMonoBehaviour`
  (`FP/KMonoBehaviour.cs`). Override `OnPrefabInit` (Unity `Awake`) and `OnSpawn` (Unity `Start`), not `Awake`/`Start`
  (they are public non-virtual on `KMonoBehaviour`). Clean up in `OnCleanUp`.
- `[MyCmpGet]` / `[MyCmpReq]` / `[MyCmpAdd]` fields are filled by reflection before `OnPrefabInit` and again before
  `OnSpawn`. They also work on fields of a state machine `Instance` (see state-machines.md).
- Tags: `KPrefabID.AddTag/RemoveTag/HasTag` (or the `go.AddTag/HasTag` extensions). `AddTag(tag)` is **not saved**;
  use `AddTag(tag, serialize: true)` if it must survive a save. `HasTag` also matches the prefab id.
- Events: `Subscribe(int hash, Action<object, object> handler, object context)` with a static delegate is the U60
  preferred form; `Trigger((int)GameHashes.X, data)` calls handlers synchronously on the calling thread.
  Bool payloads arrive as `Boxed<bool>`, not `bool`: read them with `Boxed<bool>.Unbox(data)`.
- Global registries: `Components.BuildingCompletes`, `Components.LiveMinionIdentities`, etc. (`AC/Components.cs`,
  ~92 `Cmps<T>` lists). Iterate `.Items` or `GetWorldItems(worldId)`; do not add/remove while iterating.
- Prefabs: `Assets.GetPrefab(tag)` (warns if missing) / `Assets.TryGetPrefab(tag)`. Spawn with
  `GameUtil.KInstantiate(prefab, pos, Grid.SceneLayer.X)` then **`go.SetActive(true)`** (prefabs are inactive).
  Never use bare `Object.Instantiate` for entities. Destroy with `Util.KDestroyGameObject(go)` (deferred).
- An exception thrown in `OnPrefabInit`/`OnSpawn` is caught and logged by `KMonoBehaviour`; the entity keeps existing
  half-initialised. Check Player.log rather than assuming success.
- Everything here is main-thread only (Unity objects, event dispatch, tag sets). `KPrefabID.GetTagsHash()` mutates
  state on read (FINDINGS.md section 6).

## KMonoBehaviour lifecycle

Source: `FP/KMonoBehaviour.cs`. Class: `public class KMonoBehaviour : MonoBehaviour, IStateMachineTarget, ISaveLoadable, IUniformGridObject`, `[SerializationConfig(MemberSerialization.OptIn)]`.

| Unity callback | What KMonoBehaviour does | Override |
|---|---|---|
| `Awake` | `InitializeComponent()`: get/create the `KObject`, `MyAttributes.OnAwake(this)` (fill `[MyCmp*]` fields), then `OnPrefabInit()` inside try/catch (logs "Error in X.OnPrefabInit") | `OnPrefabInit` |
| `OnEnable` / `OnDisable` | `OnCmpEnable` / `OnCmpDisable` (disable skipped during scene load) | `OnCmpEnable`, `OnCmpDisable` |
| `Start` | `Spawn()`: sets `isSpawned`, registers with `SimAndRenderScheduler` if `autoRegisterSimRender` (default true), `MyAttributes.OnStart(this)`, then `OnSpawn()` in try/catch | `OnSpawn` |
| `OnDestroy` | `OnForcedCleanUp()` always; then returns if `App.IsExiting`; during scene load calls `OnLoadLevel()` instead; otherwise `OnCleanUp()` and `SimAndRenderScheduler.instance.Remove(this)` | `OnCleanUp`, `OnForcedCleanUp`, `OnLoadLevel` |

[code: FP/KMonoBehaviour.cs Awake/InitializeComponent/Spawn/OnDestroy]

Notes:
- "During scene load" covers every exit from a colony (main menu, another save): `OnCleanUp` never runs then, so clear
  static references in `OnForcedCleanUp` or on `App.OnPreLoadScene`; a quit started while the game runs can leave a
  stale `SaveLoadRoot` and stall the game (save-load-and-serialization.md "Leaving a colony", PITFALLS #211, #230).
- `isSpawned` is true from the start of `Spawn()`; `IsInitialized()` is true after `InitializeComponent`.
- `autoRegisterSimRender` (protected bool, default true) and `simRenderLoadBalance`: a component implementing
  `ISim200ms`, `ISim1000ms`, `IRender1000ms`, etc. is ticked automatically after spawn. Set
  `autoRegisterSimRender = false` in the constructor/`OnPrefabInit` to opt out. Details: frame-loop-and-scheduler.md.
  Registration happens **before** `OnSpawn`, so `SimAndRenderScheduler.instance.Remove(this)` in `OnSpawn` takes the
  component off its tick and `Add(this, simRenderLoadBalance)` puts it back (`Add` ignores one already registered): a
  component that must stay on a prefab can be fully idle while a mod feature is off [code: FP/KMonoBehaviour.cs:129-136].
- `Util.KDestroyGameObject(go)` -> `go.DeleteObject()` (`FP/TracesExtesions.cs`): triggers
  `GameHashes.QueueDestroyObject` (1502190696) immediately, unregisters from `CellChangeMonitor`, then
  `Object.Destroy(go)`, so `OnCleanUp` runs at end of frame. `KPrefabID.OnCleanUp` then triggers
  `GameHashes.ObjectDestroyed` (1969584890). [code: FP/TracesExtesions.cs DeleteObject; FP/KPrefabID.cs OnCleanUp]
- Sibling components clean up in no order you control. `KSelectable.OnCleanUp` (also run from its `OnLoadLevel`)
  destroys its status item group and nulls it; afterwards `AddStatusItem`, `RemoveStatusItem`, `ReplaceStatusItem` and
  `HasStatusItem` return quietly, but `GetStatusItem(category)` throws NRE. A component of a building that touches
  status items in its own `OnCleanUp` should check `GetStatusItemGroup() != null` first (PITFALLS #238)
  [code: AC/KSelectable.cs:312-375; seen: batch 13, a suit dock destroyed with a test mod request open].
- `KMonoBehaviour.PreInit()` (`FP/Util.cs PreInit`) runs `InitializeComponent` with `isPoolPreInit = true`: fields get
  resolved but `OnPrefabInit` is skipped. Building prefabs get this (`AC/BuildingLoader.cs CreateBuildingComplete`).

Minimal component:

```csharp
[SerializationConfig(MemberSerialization.OptIn)]   // vanilla components repeat this on each class
public class MyHeaterBoost : KMonoBehaviour, ISim1000ms
{
    [MyCmpReq] private Operational operational;   // error logged at spawn if missing
    [MyCmpGet] private KSelectable selectable;      // null if missing, no error
    [Serialize] private float stored;               // saved fields: see save-load-and-serialization.md
    private int opHandle = -1;

    private static readonly Action<object, object> OnOpChanged =
        (ctx, data) => ((MyHeaterBoost)ctx).Refresh(Boxed<bool>.Unbox(data));

    protected override void OnSpawn()
    {
        base.OnSpawn();
        opHandle = Subscribe((int)GameHashes.OperationalChanged, OnOpChanged, this);
    }
    protected override void OnCleanUp()
    {
        Unsubscribe(ref opHandle);
        base.OnCleanUp();
    }
    public void Sim1000ms(float dt) { if (operational.IsOperational) stored += dt; }
    private void Refresh(bool on) { }
}
```

## [MyCmpGet] / [MyCmpReq] / [MyCmpAdd]

Attributes: `FP/MyCmpGet.cs`, `FP/MyCmpReq.cs`, `FP/MyCmpAdd.cs` (empty sealed attributes). Resolver: `FP/MyCmp.cs`
registered into `FP/MyAttributes.cs`, implemented by `FP/MyAttributeManager.cs`.

| Attribute | At Awake (`OnAwake`, before `OnPrefabInit`) | At Start (`OnStart`, before `OnSpawn`) |
|---|---|---|
| `[MyCmpGet]` | `GetComponent<T>()`; null if absent | same, if field still null |
| `[MyCmpReq]` | `GetComponent<T>()`, no error | if still null: `RequireComponent<T>()` logs "requires a component of type T" and leaves null |
| `[MyCmpAdd]` | `FindOrAddComponent<T>()`: **adds** the component if absent | same |

[code: FP/MyCmp.cs FindComponent/RequireComponent/FindOrAddComponent; FP/MyAttributeManager.cs OnAwake/OnStart]

Details that matter:
- Only instance fields (public or private) of the concrete type and its base classes up to (not including)
  `KMonoBehaviour` are scanned; the field list is cached per type. A field already non-null is left alone at Awake.
- At Start, for every resolved field whose value is a `KMonoBehaviour`, `Util.SpawnComponent` calls its `Spawn()`
  first. So a component you reference with `[MyCmp*]` has its `OnSpawn` run **before** yours. [code: FP/MyCmp.cs Init
  registers Util.SpawnComponent; FP/MyAttributeManager.cs OnStart]
- Resolved components also get `InitializeComponent()` (so their `OnPrefabInit` runs before yours if it had not yet).
  [code: FP/Util.cs FindComponent<T>/RequireComponent<T> call InitializeComponent]
- The same resolver runs on state machine instances: `StateMachineController.AddStateMachineInstance` calls
  `MyAttributes.OnAwake(smi, controller)` and `StateMachine.Instance.StartSM` calls `MyAttributes.OnStart`.
  [code: AC/StateMachineController.cs AddStateMachineInstance; AC/StateMachine.cs Instance.StartSM]

## KPrefabID: identity and tags

Source: `FP/KPrefabID.cs`. One per entity; a `KMonoBehaviour`.

| Member | Meaning |
|---|---|
| `Tag PrefabTag` / `PrefabID()` | The prefab id ("Hatch", "Electrolyzer"). Also `go.PrefabID()` extension (`AC/KPrefabIDExtensions.cs`) |
| `[Serialize] int InstanceID` | Unique per spawned instance, assigned by `Util.KInstantiate` (`KPrefabID.GetUniqueID()`), registered in `KPrefabIDTracker`; `-1` = none |
| `AddTag(Tag, bool serialize = false)` | Adds to the live set; triggers `GameHashes.TagsChanged` (-1582839653) with `Boxed<TagChangedEventData>` only if newly added. Only `serialize: true` tags go into the save |
| `RemoveTag(Tag)` | Removes from live and serialized sets; triggers `TagsChanged` if it was present |
| `HasTag`, `HasAnyTags`, `HasAllTags` | All treat `PrefabTag` as a tag too |
| `GetTagsHash()` | XOR of tag hashes (ignores the tag "Preserved"); recomputes and writes a cached field when dirty: a mutating read |
| `pendingDestruction` | Set in `OnCleanUp` / on `ObjectDestroyed` |
| `instantiateFn`, `prefabInitFn`, `prefabSpawnFn` | Per-prefab callbacks. `EntityConfigManager.RegisterEntity` hooks `IEntityConfig.OnPrefabInit/OnSpawn` here |

[code: FP/KPrefabID.cs AddTag/RemoveTag/HasTag/UpdateTagsHash/OnPrefabInit/OnSpawn]

Order inside `KPrefabID`: `OnPrefabInit` = subscribe to ObjectDestroyed, init tags, run `prefabInitFn` (your
`IEntityConfig.OnPrefabInit`), then `StateMachineController.CreateSMIS()` (create SMIs from Defs). `OnSpawn` = init
tags, `StartSMIS()` (start them unless `def.preventStartSMIOnSpawn`), then `prefabSpawnFn` (your `IEntityConfig.OnSpawn`).
The callbacks are nulled after running, so they run once per instance. [code: FP/KPrefabID.cs]

Tag type (`FP/Tag.cs`): a struct of `name` + `hash` where `hash = Hash.SDBMLower(name)`. Equality, `GetHashCode` and
`CompareTo` use only the hash; comparison is therefore case-insensitive. `implicit operator Tag(string)` exists.
`TagManager.Create(string)` / `Create(string, properName)` (`FP/TagManager.cs`) also registers a display name used by
`TagManager.GetProperName`. `Tag.Invalid` has hash 0. `GameTags` (`AC/GameTags.cs`, ~1,100 lines) holds the standard
tags as `static readonly Tag` fields (e.g. `GameTags.Operational`, `GameTags.Dead`, `GameTags.Stored`,
`GameTags.Entombed`, `GameTags.UnderConstruction`, `GameTags.BaseMinion`, `GameTags.Creatures.*`). Prefer reusing these.

Example: listen for one tag being added.

```csharp
private static readonly Action<object, object> OnTagsChanged = (ctx, data) =>
{
    var e = Boxed<TagChangedEventData>.Unbox(data);
    if (e.added && e.tag == GameTags.Entombed) ((MyCmp)ctx).OnEntombed();
};
```

## EventSystem: Subscribe and Trigger

Sources: `FP/EventSystem.cs`, `FP/KMonoBehaviour.cs` (instance wrappers), `FP/EventExtensions.cs` and
`FP/KMonoBehaviourExtensions.cs` (`go.Subscribe`, `go.Trigger`, `go.Unsubscribe` extensions). Event ids are ints;
`AC/GameHashes.cs` is `public enum GameHashes` with ~500 named ids (decompiled game code shows the raw ints, e.g.
`Subscribe(1969584890, ...)` = `GameHashes.ObjectDestroyed`).

API (all on `KMonoBehaviour`, returning an int handle):

| Call | Use |
|---|---|
| `Subscribe(int hash, Action<object,object> h, object ctx)` | Preferred: static delegate + context, no closure allocation |
| `Subscribe(int hash, Action<object> h)` | Plain handler (often a lambda) |
| `Subscribe(GameObject target, int hash, ...)` | Listen to **another** object; registered on the subscriber so its cleanup unsubscribes from the target |
| `Unsubscribe(int handle)` / `Unsubscribe(ref int handle)` | Preferred removal (the `ref` form sets it to -1) |
| `Unsubscribe(int hash, Action<object>)`, `Subscribe<T>(int, IntraObjectHandler<T>)` | `[Obsolete]` in U60, still work |
| `Trigger(int hash, object data = null)` | Dispatch on this object's EventSystem |
| `BoxingTrigger<T>(int hash, T value)` | Wraps in a pooled `Boxed<T>`, triggers, then **releases** the box |

Dispatch semantics [code: FP/EventSystem.cs Trigger/RemoveEntry/Subscribe]:
- Synchronous, on the calling thread, in subscription order: obsolete intra-object handlers first, then the rest.
- Handlers added during a dispatch of the same hash are not called in that dispatch (count captured up front).
- Unsubscribing during a dispatch is deferred: the entry is nulled and removed when the outermost `Trigger` ends.
- Handlers can do anything (spawn, destroy, change state machines, trigger more events). FINDINGS.md section 6:
  "`Trigger()` runs arbitrary handlers"; never trigger from a worker thread.
- `Game.Instance` is a `KMonoBehaviour` too and is used as a global bus, e.g.
  `Game.Instance.Trigger((int)GameHashes.BuildingStateChanged, go)` from `Operational`. [code: AC/Operational.cs]

Payload conventions: many bools are sent as `BoxedBools.Box(b)` which returns a `Boxed<bool>` (`FP/BoxedBools.cs`,
`FP/Boxed.cs`). `(bool)data` throws `InvalidCastException`; use `Boxed<bool>.Unbox(data)`. `BoxingTrigger` payloads are
pooled and released right after the call; do not keep a reference to `data`.

Useful ids (verified in `AC/GameHashes.cs`): `ObjectDestroyed` 1969584890, `QueueDestroyObject` 1502190696,
`TagsChanged` -1582839653, `OperationalChanged` -592767678, `FunctionalChanged` -1852328367, `ActiveChanged` 824508782,
`OperationalFlagChanged` 187661686, `NewBuilding` -1661515756, `OnStorageChange` -1697596308, `RefreshUserMenu`
493375141, `CopySettings` -905833192, `NewDay` 631075836, `Died` 1623392196, `SelectObject` -1503271301,
`DestinationReached` 387220196, `AnimQueueComplete` -1061186183, `NewGameSpawn` 1119167081. Write
`(int)GameHashes.X` in mod code, not the literal.

## Components lists (global registries)

Source: `AC/Components.cs`. `public class Components` holds `public static Cmps<T>` fields, e.g.
`LiveMinionIdentities` (`Cmps<MinionIdentity>`), `MinionIdentities`, `BuildingCompletes` (`Cmps<BuildingComplete>`),
`Pickupables`, `Brains`, `Notifiers`, `LiveRobotsIdentities` (`Cmps<RobotAi.Instance>`), plus
`LiveMinionIdentitiesByModel` (dictionary by model tag) and `CmpsByWorld<T>` variants.

- Entities add themselves in `OnSpawn` and remove in `OnCleanUp`/death, e.g. `BuildingComplete.OnSpawn` ->
  `Components.BuildingCompletes.Add(this)`; `MinionIdentity` adds to `LiveMinionIdentities` and removes on death.
  [code: AC/BuildingComplete.cs; AC/MinionIdentity.cs]
- `Cmps<T>` API: `Items` (the backing `List<T>`), `Count`, indexer, `Add`, `Remove`, `OnAdd`/`OnRemove` events,
  `Register(onAdd, onRemove)` / `Unregister`, `GetWorldItems(worldId, checkChildWorlds)` and overloads that fill a
  caller list (prefer those; they avoid allocation).
- Backing store is `HybridListHashSet<T>`; `Remove` is `RemoveAtSwap`, so order is not stable and removing while
  iterating forward skips an element. Copy first or iterate backwards. [code: FP/HybridListHashSet.cs Remove]
- `Register(onAdd, ...)` invokes the **whole** `OnAdd` multicast (every subscriber, not only the new one) once per
  existing item. [code: AC/Components.cs Cmps.Register] Under Publicizer `OnAdd`/`OnRemove` are ambiguous with their
  backing fields (CS0229); subscribe with `add_OnAdd`/`remove_OnAdd` by reflection and walk `Items` for the existing
  ones (PITFALLS #178) [measured: the test mod's MaterialFinder build, 2026-11-18]. Nothing in the game subscribes to
  `Components.BuildingCompletes` events. Seen in game: vanilla `RemoteWorkerDock` registers one handler per dock on
  `Components.RemoteDockWorkTargets`, so each later dock (and each load) replays the earlier docks' handlers and they
  list their targets twice; handlers passed to `Register` must tolerate repeats [measured: test batch 7, U60-763612].
- Every list (and its `OnAdd`/`OnRemove` subscribers) is cleared on `App.OnPreLoadScene`: subscribe again per game.
- To add your own registry, a mod can declare its own `static Cmps<MyCmp>` (the constructor hooks the scene clear);
  [inferred] nothing requires it to live in `Components`.

## KComponents / GameComps (struct-of-arrays managers)

`AC/GameComps.cs` (`GameComps : KComponents`) holds static managers that store per-entity data in
`KCompactedVector`s instead of MonoBehaviours: `Gravities`, `Fallers`, `ElementSplitters`, `OreSizeVisualizers`,
`StructureTemperatures`, `DiseaseContainers`, `RequiresFoundations`, `WhiteBoards`. (`Fallers` is item gravity: a
`Pickupable` without `Health` keeps `handleFallerComponents` and gets one while loose, and it adds a `Gravities` entry whenever the cell under the object is not solid,
ladder cells included; navigation-and-pathing.md "Nav grids by id", PITFALLS #227.) Each is a
`KGameObjectComponentManager<T>` (`FP/KGameObjectComponentManager.cs`): `Add(GameObject, T data)` returns a
`HandleVector<int>.Handle`, `GetHandle(go)`, `Remove(go)`; virtual `Sim200ms`/`RenderEveryTick`/`FixedUpdate` run for
all entries. Ticked through `KComponentSpawn` (`FP/KComponentSpawn.cs`): the managers' "FixedUpdate" is called from
its `Sim33ms` (SIM_33ms group), not from Unity's `FixedUpdate`, which only performs a one-shot spawn
(frame-loop-and-scheduler.md). Buildings get default managers via
`BuildingConfigManager.AddBuildingCompleteKComponents` (`RequiresFoundation` by default; opt out per building with
`IgnoreDefaultKComponent`). Modders rarely add a manager; typical use is reading, e.g.
`GameComps.StructureTemperatures.GetHandle(go)`. The constructor builds managers by reflecting over the static fields
of `GameComps` itself, so a mod cannot add a field there; [inferred] a new manager would need its own ticking.

## Selected core components

- `KSelectable` (`AC/KSelectable.cs`): name (`SetName`/`GetName`), selectability, status items:
  `AddStatusItem(item, data)` -> `Guid`, `RemoveStatusItem(guid|item)`, `ToggleStatusItem(item, bool on, data)`,
  `ToggleStatusItem(item, guid, show, data)`, `SetStatusItem(category, item, data)` (one per category),
  `ReplaceStatusItem`, `HasStatusItem`. Selection fires `SelectObject` (-1503271301). Status items on SM states:
  state-machines.md. Display: ui-screens-and-side-screens.md.
- `Operational` (`AC/Operational.cs`): building on/off model. `Operational.Flag(name, Flag.Type.Requirement|Functional)`;
  `SetFlag(flag, bool)` triggers `OperationalFlagChanged`; `IsOperational` = all flags true (adds/removes
  `GameTags.Operational`, triggers `OperationalChanged`); `IsFunctional` = all Functional flags true;
  `SetActive(bool)` sets `IsActive` (triggers `ActiveChanged` with the `Operational` as data). Uptime is tracked in
  `[Serialize]` fields. Its `[OnSerializing] OnSerializing()` calls `AddTimeData(IsActive)`, folding elapsed time into
  `activeTime`/`inactiveTime` and stamping both start times with `GameClock.GetTime()`: saving mutates the component
  (idempotent for repeat saves at the same game time). [code: AC/Operational.cs OnSerializing/AddTimeData;
  reports/phase2a-build1.md section 3.2, 744825] Buildings with `BuildingDef.AlwaysOperational = true` have no
  `Operational`; utilities (`isUtility`) also do not get one. [code: AC/GeneratedBuildings.cs; AC/BuildingLoader.cs]
- `Workable` (`AC/Workable.cs`, overview only): base for anything a duplicant works on. Fields `workTime`,
  `overrideAnims`, `requiredSkillPerk`, `faceTargetWhenWorking`; `SetWorkTime`, `SetOffsets`/`SetOffsetTable`;
  virtual hooks `OnStartWork`, `OnWorkTick` (return true to finish early), `OnCompleteWork`, `OnStopWork`,
  `OnAbortWork`, `GetEfficiencyMultiplier`. Chores (`WorkChore<T>`) target a workable. Full treatment:
  duplicants-brains-chores.md.

## Prefabs, Assets and spawning

`AC/Assets.cs` (a `KMonoBehaviour` singleton loaded at boot). Prefabs persist for the process (DontDestroyOnLoad); they
are **inactive** GameObjects built by configs (db-configs-and-buildings.md).

| API | Behaviour |
|---|---|
| `Assets.GetPrefab(Tag)` | Lookup in `PrefabsByTag`; logs "Missing prefab: X" and returns null if absent |
| `Assets.TryGetPrefab(Tag)` | Same, silent |
| `Assets.GetPrefabsWithTag(Tag)` | Prefabs whose tag set contains the tag (index built at `AddPrefab`) |
| `Assets.GetPrefabsWithComponent<T>()` | Linear scan of `Assets.Prefabs` |
| `Assets.Prefabs` | `List<KPrefabID>` of all prefabs |
| `Assets.AddPrefab(KPrefabID)` | Registers; a duplicate `PrefabTag` logs "duplicate tag, ignoring" and is dropped |
| `Assets.RegisterOnAddPrefab(Action<KPrefabID>)` | Called for every existing prefab and every later one |
| `Assets.GetBuildingDef(string id)` | Linear search of `Assets.BuildingDefs` |

Spawning [code: FP/Util.cs KInstantiate; AC/GameUtil.cs KInstantiate]:
- `Util.KInstantiate(GameObject original, Vector3 pos, Quaternion rot, GameObject parent = null, string name = null,
  bool initialize_id = true, int gameLayer = 0)`: `Object.Instantiate`, then on the `KPrefabID`: new `InstanceID`
  (+ tracker registration), copy the prefab's tags, copy `instantiateFn/prefabInitFn/prefabSpawnFn`, run
  `instantiateFn`. Plain `Object.Instantiate` skips all of that, so config `OnPrefabInit/OnSpawn` would not run and
  the entity has no instance id. [inferred for the consequence; the copying is verified]
- `GameUtil.KInstantiate(GameObject original, Vector3 pos, Grid.SceneLayer layer, string name = null, int gameLayer = 0)`
  sets `pos.z = Grid.GetLayerZ(layer)` and calls `Util.KInstantiate`.
- The copy is inactive like the prefab; `Awake`/`OnPrefabInit` run when you call `SetActive(true)`, `OnSpawn` at the
  next Unity `Start`. Vanilla pattern:

```csharp
GameObject go = GameUtil.KInstantiate(Assets.GetPrefab("Hatch"), Grid.CellToPosCBC(cell, Grid.SceneLayer.Creatures),
                                      Grid.SceneLayer.Creatures);
go.SetActive(true);
```

- Buildings are normally created through `BuildingDef.Build(...)` / `TryPlace(...)` rather than raw instantiation
  (db-configs-and-buildings.md).

## GameScenePartitioner (spatial index by cell and layer)

[code: AC/GameScenePartitioner.cs, AC/ScenePartitioner.cs; measured as cited, U60]
- `GameScenePartitioner.Instance.Add(name, obj, extents | cell | x,y,w,h, layer, Action<object,object> callback,
  context)` returns a `HandleVector<int>.Handle`; `UpdatePosition(handle, ...)` moves it (withdraw + insert);
  `Free(ref handle)` removes it. Layers are fields on the instance (`objectLayers[]`, `solidChangedLayer`,
  `pickupablesLayer`, ...). Query with `GatherEntries(extents, layer, list)`; notify a region with
  `TriggerEvent(cell/extents, layer, data)`, which calls the entries' callbacks. The `Action<object>` overloads are
  `Add_obsolete` twins in U60. Main thread only (`DevOnly.Assert(Game.IsOnMainThread())` in Insert/Withdraw/Remove).
- **Removal is lazy.** `Remove` does not take the handle out of the cell nodes: it marks every node of the entry's
  extents dirty and nulls the entry's object and callback. `Insert` also marks its nodes dirty. Once per game-second
  `ScenePartitioner.Sim1000ms` walks **every entry of every dirty node** and drops handles whose `Lookup` fails;
  queries (`TriggerEventInternal`) also drop dead handles they meet. Cost grows with the occupancy of dirty nodes,
  not with the number of frees: on the 40-dupe test colony ~1,760 removes and ~600 dirty nodes per game-second make it
  scan ~181k entries to remove ~2.5k, 9-10 ms in one frame once per game-second (8.9 ms on 744825). Handle versions
  are one byte, so a freed slot can validate again after 256 reuses. U60 pools `ScenePartitionerEntry` objects.
  [code: ScenePartitioner.Remove, Insert, Sim1000ms, TriggerEventInternal; GameScenePartitioner.Lookup, Free]
  [measured: reports/packA-exact-fixes.md §1-1.2, test12-packA.md §1.2, m0-engine-time.md §2.2, U60]
- For mods: entries with large extents that are freed and re-added often (moving big objects) make the next
  cleanup expensive; keep extents small and avoid churn. Do not keep a handle after `Free`.

## Changed in U60

Compared `KMonoBehaviour`, `KPrefabID`, `EventSystem`, `Util`, `Assets`, `Components`, `Operational`,
`StateMachineController`, `KSelectable`, `Workable` against `AC@744825` / `FP@744825`.
- EventSystem: `Subscribe(int, Action<object,object>, object)` is now the documented path; the
  `IntraObjectHandler<T>` overloads and `Unsubscribe(hash, handler)` forms are `[Obsolete]` with `*_obsolete` twins.
  Vanilla components moved to static `Action<object,object>` + context. `EventSystem.Unsubscribe<T>(int,
  IntraObjectHandler<T>, bool)` was **renamed** `Unsubscribe_2<T>` (binary break only for code calling `EventSystem`
  directly; the `KMonoBehaviour` wrapper kept its name). Internal storage changed from `List<Entry>` to
  `SBOVector4<Entry>`. [code: FP/EventSystem.cs]
- `KMonoBehaviour.KObj` property added.
- `Workable.GetOffsets(int)` / `GetOffsets()` now return `IReadOnlyList<CellOffset>` (were `CellOffset[]`): mods that
  override or call them need recompiling/updating. Same for `GameStateMachine.State.MoveTo` offset parameters.
- `Assets.CreatePrefabs` now sorts `Prefabs` and the per-tag lists by most significant DLC after loading
  (`SortPrefabsBySignificantDLC`) and adds `AddCountableBuildMaterialCategories`.
- `ScenePartitioner` entries store `eventCallback` + `callbackContext` (nulled by `Remove`); entries are pooled;
  main-thread asserts added. [code: AC/ScenePartitioner.cs, AC/GameScenePartitioner.cs]
- `Util.IsDestroyed<T>(T)` added. `KSelectable` gained static `hoverColor`/`selectedColor`.
- `KPrefabID`, `KMonoBehaviour` lifecycle, `Components.Cmps<T>` semantics: no behavioural change found.

## Not investigated

- `KObject` / `KObjectManager` internals beyond their role in owning the `EventSystem`.
- `KPrefabIDTracker` conflict handling on load (`conflicted` flag) beyond reading `OnDeserializedMethod`.
- Exact Unity `Start` ordering between sibling components other than the `[MyCmp*]` forced-spawn rule.
- Whether a mod-defined `Cmps<T>` interacts with any vanilla iteration (none expected).
- `Scenes` / scene-loading internals (see frame-loop-and-scheduler.md, save-load-and-serialization.md).

## Sources

Decompile (U60): `FP/KMonoBehaviour.cs`, `FP/KPrefabID.cs`, `FP/MyCmp.cs`, `FP/MyAttributes.cs`,
`FP/MyAttributeManager.cs`, `FP/MyCmpGet.cs`, `FP/MyCmpReq.cs`, `FP/MyCmpAdd.cs`, `FP/Util.cs`, `FP/EventSystem.cs`,
`FP/EventExtensions.cs`, `FP/KMonoBehaviourExtensions.cs`, `FP/TracesExtesions.cs`, `FP/Tag.cs`, `FP/TagManager.cs`,
`FP/Boxed.cs`, `FP/BoxedBools.cs`, `FP/HybridListHashSet.cs`, `FP/KGameObjectComponentManager.cs`,
`FP/KComponentManager.cs`, `FP/KComponents.cs`, `FP/KComponentSpawn.cs`, `AC/GameComps.cs`, `AC/Components.cs`,
`AC/GameHashes.cs`, `AC/GameTags.cs`, `AC/KPrefabIDExtensions.cs`, `AC/Assets.cs`, `AC/GameUtil.cs`,
`AC/Operational.cs`, `AC/KSelectable.cs`, `AC/Workable.cs`, `AC/BuildingComplete.cs`, `AC/MinionIdentity.cs`,
`AC/BuildingLoader.cs`, `AC/GeneratedBuildings.cs`, `AC/StateMachineController.cs`. Old build: same files under
the 744825 decompile (not kept). Retired research project (facts folded in above): `FINDINGS.md` section 6; `reports/phase2a-build1.md` section 3.2 (744825).
