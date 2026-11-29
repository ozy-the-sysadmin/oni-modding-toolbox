# State machines (StateMachine, GameStateMachine, SMI, Defs)

Build: U60-763325 (public_testing, buildid 26714353). Verified: 2026-11-17; GoTo from an Enter action and `EnterTransition` re-entry added 2026-11-18 evening (code read; seen in game with the test mod's BottlerAutoDrop, U60-763612). Confidence: high (patching recipes: medium, see tags).
Read this when: you read or write a `GameStateMachine`, attach one to an entity, get an SMI from a GameObject, add a state/transition/status item to a vanilla machine, or debug "state machine stopped working".
Related: entity-model.md, db-configs-and-buildings.md, frame-loop-and-scheduler.md, duplicants-brains-chores.md, rooms-plants-critters.md, project-setup-and-harmony.md, save-load-and-serialization.md.

## Summary

- Most behaviour (building logic, critter monitors, duplicant monitors, chores) is a `GameStateMachine<SM, SMI, Master, Def>`
  (`AC/GameStateMachine.cs`, base `AC/StateMachine.cs`). The **state machine object is a per-type singleton**; per-entity
  data lives in the **instance (SMI)** and its parameter contexts. So anything a lambda in `InitializeStates` captures
  (a local `List`, a static scratch field) is shared by every instance: vanilla examples are `CritterEmoteMonitor`'s
  captured `cooldownsToRemove` and `GasLiquidExposureMonitor`'s static effect cache; harmless on the main thread, a data
  race off it. Keep per-instance scratch on the SMI. `StateMachineSerializer.Entry.Restore` matches saved entries by type
  only, so two instances of one type on one object (two sicknesses on a dupe) can swap states on load (not re-checked).
  [report: reports/trackS-s1-analysis.md §4, g0b-design.md §1.2]
- States and parameters are **public fields** on the SM class, created by reflection (`CreateStates`) and named after the
  field (`"root.on.working"`). The wiring is done once per type in `InitializeStates(out BaseState default_state)`.
- Attach to an entity in a config with `go.AddOrGetDef<MyMonitor.Def>()`; the SMI is created in `KPrefabID.OnPrefabInit`
  and started in `KPrefabID.OnSpawn`. Older style: a `StateMachineComponent<SMI>` component that calls `smi.StartSM()`.
- Get an SMI: `go.GetSMI<Rottable.Instance>()` (also on any `Component` or another SMI). Get a def: `go.GetDef<T>()`.
- To change vanilla behaviour, Harmony-**postfix the concrete SM's `InitializeStates`** and append to its states
  (`state.Enter(...)`, `.ToggleStatusItem(...)`, `.EventTransition(...)`). Add whole states with
  `sm.CreateStates(state); sm.BindState(sm.root, state, "name")` (what PLib's `PStateMachines.CreateState` does).
- **One exception inside any SM action disables every state machine in the process**: `StateMachine.Instance.error` is
  a static flag that is set and never cleared, after which every `GoTo`/`StopSM` returns early. Wrap mod callbacks in
  try/catch. It survives save loads in the same process, and saves taken afterwards store the frozen states
  (observed in game: dupes with 10-11 SMs instead of ~72; PITFALLS.md #69) [measured: reports/g0b-design.md §1.1, U60].
  An exception in an SMI *update* (bucket) is worse in another way: the bucket throws every frame and the sim runs one
  sub-tick per frame (frame-loop-and-scheduler.md, buckets). Repairing such a save: debugging-and-testing.md.
- `PushState` evaluates a state's transitions **before** its enter actions; restoring a save does `GoTo(saved state)`
  after loading parameters, so an Enter can be skipped and non-serialized data it sets stays null
  [code: AC/StateMachine.cs PushState; reports/g0b-design.md §1.2].
- The postfix runs again on every game load (`StateMachineManager.Clear()` drops the singletons); do not cache `State`
  objects across loads.
- Main thread only. `GoTo`, parameter `Set` and `Signal.Trigger` can run arbitrary enter/exit actions.

## Type map

| Type | File | Role |
|---|---|---|
| `StateMachine` | `AC/StateMachine.cs` | Non-generic base: `BaseState`, `BaseTransition`, `Parameter`, `BaseDef`, `Instance`, `SerializeType`, `CreateStates`, `InitializeStateMachine` |
| `StateMachine<SM,SMI,Master,Def>` | `AC/StateMachine.cs` | `GenericInstance`, `State` (has `protected SM sm`), `Transition`, typed `Parameter<T>` and `BoolParameter`, `FloatParameter`, `IntParameter`, `LongParameter`, `Vector3Parameter`, `EnumParameter<E>`, `TagParameter`, `ResourceParameter<R>`, `ObjectParameter<T>`, `AxialIParameter`, `TargetParameter`, `Signal`; `masterTarget`; `BindState`, `GetState(name)` |
| `GameStateMachine<SM,SMI,Master,Def>` | `AC/GameStateMachine.cs` | `GameInstance`, the fluent `State` API, `root` state, helper sub-states (`PreLoopPostState`, `WorkingState`, `ApproachSubState<T>`, `FetchSubState`, ...), condition helpers `And/Or/Not`, protected callbacks `IsTrue`, `IsFalse`, `IsZero`, `IsGTZero`, `IsNotNull`... |
| `GameStateMachine<SM,SMI,Master>` / `<SM,SMI>` | same file | Shorthands with `Def = object` (and `Master = IStateMachineTarget`) |
| `StateMachineController` | `AC/StateMachineController.cs` | Per-GameObject component holding Defs (`cmpdef.defs`) and running SMIs; `GetSMI`, `GetDef`, `AddDef`; serialises SMIs |
| `StateMachineComponent<SMI>` | `AC/StateMachineComponent.cs` | Component wrapper that lazily constructs `new SMI(this)` |
| `StateMachineManager` | `AC/StateMachineManager.cs` | Singleton cache `Type -> StateMachine`, SMI creation from Defs, scheduler |
| `StateMachineUpdater` | `FP/StateMachineUpdater.cs` | Update buckets per `UpdateRate` (frame-loop-and-scheduler.md) |
| Extensions | `AC/StateMachineControllerExtensions.cs`, `AC/EntityTemplateExtensions.cs`, `AC/StateMachineExtensions.cs` | `GetSMI`, `GetAllSMI`, `GetDef`, `GetDefs`, `AddOrGetDef`, `RemoveDef`, `IsNullOrStopped` |

## How a state machine is built (once per type per game session)

`StateMachineManager.CreateStateMachine(Type)` [code: AC/StateMachineManager.cs]:
1. `Activator.CreateInstance(type)`.
2. `CreateStates(sm)`: for every instance field (public or not, flattened) not marked `[StateMachine.DoNotAutoCreate]`:
   a field whose type derives from `BaseState` gets `new` + recursive `CreateStates` on it (sub-states are fields of a
   `State` subclass); a `Parameter` field is created if null, named after the field, given `idx`, appended to
   `parameters`; a field of a `StateMachine` subtype (each `State.sm`) is set to this SM. [code: AC/StateMachine.cs CreateStates]
3. `BindStates()`: `GameStateMachine` binds `root` then every State field under it. `BindState(parent, state, name)` sets
   `state.name = parent.name + "." + name`, `longName`, `parent`, `branch` (path from root) and grows `maxDepth`.
4. `InitializeStateMachine()` -> `InitializeStates(out default_state)` (your code), asserts non-null, stores
   `defaultState`.
5. Runs callbacks registered with `StateMachineManager.AddStateMachineCreatedCallback(Type, Action<StateMachine>)`
   (public; no vanilla callers found; the callback list survives `Clear()`).

Creation is lazy (first SMI of that type). `StateMachineManager.Clear()` runs from `Game.OnDestroy`
(`AC/Game.cs`) and `SceneInitializerLoader.Awake`, so each loaded game rebuilds every machine and re-runs
`InitializeStates` (and your postfixes). `StateMachineUpdater.Clear()` runs next to it. [code: AC/Game.cs:2192;
AC/SceneInitializerLoader.cs Awake]

## Writing a machine

```csharp
public class HeatAlarm : GameStateMachine<HeatAlarm, HeatAlarm.Instance, IStateMachineTarget, HeatAlarm.Def>
{
    public class Def : BaseDef { public float thresholdK = 350f; }

    public new class Instance : GameInstance          // "new" hides StateMachine.Instance, as vanilla does
    {
        [MyCmpGet] public PrimaryElement pe;          // [MyCmp*] works on SMI fields
        public Instance(IStateMachineTarget master, Def def) : base(master, def) { }
        public bool TooHot() => pe.Temperature > def.thresholdK;
    }

    public State cool;
    public State hot;
    public BoolParameter alarmed;                     // created and named by reflection

    public override void InitializeStates(out BaseState default_state)
    {
        default_state = cool;
        serializable = SerializeType.ParamsOnly;      // default is Never (nothing but [Serialize] SMI fields saved)
        cool.Transition(hot, smi => smi.TooHot(), UpdateRate.SIM_1000ms);
        hot.Enter(smi => alarmed.Set(true, smi))
           .Exit(smi => alarmed.Set(false, smi))
           .ToggleStatusItem(MyStatusItems.Overheat)       // your StatusItem, see "Status items on states"
           .Transition(cool, smi => !smi.TooHot(), UpdateRate.SIM_1000ms);
    }
}
// In a config: go.AddOrGetDef<HeatAlarm.Def>().thresholdK = 360f;
```

Rules verified in code:
- Def-based SMIs are constructed by `Activator.CreateInstance(instanceType, new object[] { master, def })` where
  `master` is the GameObject's `StateMachineController` [code: AC/StateMachineManager.cs CreateSMIFromDef;
  AC/StateMachineController.cs CreateSMIS]. So the Instance needs a `(IStateMachineTarget master, Def def)` constructor,
  and `Master` should be `IStateMachineTarget` for Def-based machines. [inferred: a narrower Master type would fail
  the constructor binding]
- `StateMachineComponent<SMI>` style: `SMI` has a `(MyComponent master)` constructor; the component calls
  `smi.StartSM()` in its `OnSpawn`. The wrapper re-starts it on `OnCmpEnable` (if spawned), stops it on
  `OnCmpDisable` and `OnCleanUp`. [code: AC/StateMachineComponent.cs]
- The `GenericInstance` constructor adds a `StateMachineController` to the GameObject if missing and registers itself.
- `StartSM()`: if not running, runs `MyAttributes.OnStart`, then either restores from the save
  (`StateMachineController.Restore`) or calls `PostParamsInitialized()` and `GoTo(defaultState)`.
- `GoTo(state)` descends `defaultState` links to a leaf, pops states not on the new branch (exit actions, unregister
  transitions/events/updates) and pushes the new ones (register events and transitions, add update buckets, evaluate
  transitions, then enter actions). More than 100 nested GoTos logs "Potential infinite transition loop" and errors
  the SM. `GoTo(null)` stops it. [code: AC/StateMachine.cs GenericInstance.GoTo/PushState/PopState]
- A `GoTo` from inside an Enter action is supported: `ExecuteActions` stops running the remaining actions once
  `gotoId` changes, and a transition that fires during `PushState`'s evaluation skips the state's enter actions
  entirely [code: AC/StateMachine.cs:833-884]. Consequence for `EnterTransition(target, cond)` on a parent: entering the
  parent (switching a building back on, loading) jumps straight to `target`, so an Enter action on `target` also fires
  on re-enable, not only on the "natural" path (measured on the Bottle Filler's `ready`, test batch 6;
  storage-deliveries-and-requesters.md "Canister and Bottle Fillers").
- Enter actions run in the order added; `Exit(...)` **inserts at the front**, so exit actions run in reverse order of
  declaration. [code: AC/GameStateMachine.cs State.Enter/Exit -> AddAction(add_to_end)]
- `DefaultState(child)` on a parent state makes `GoTo(parent)` land in `child`.
- `ReturnSuccess()` / `ReturnFailure()` set status and stop the SM (used by chore SMs).

### SMI API cheat sheet

`smi.sm` (the singleton, to reach states/params), `smi.def`, `smi.master`, `smi.gameObject`, `smi.GetComponent<T>()` /
`smi.Get<T>()`, `smi.GoTo(sm.hot)`, `smi.GoTo("root.hot")`, `smi.GetCurrentState()`, `smi.IsInsideState(sm.hot)`,
`smi.timeinstate`, `smi.IsRunning()`, `smi.StartSM()`, `smi.StopSM(reason)`, `smi.ScheduleGoTo(seconds, state)`,
`smi.Schedule(...)` (cancelled when the state exits), `smi.Subscribe/Unsubscribe/Trigger` (on the master's object),
`smi.GetSMI<OtherMonitor.Instance>()`, `smi.HasTag(tag)`, `smi.serializationSuffix`.

## Parameters

Declared as fields (`public FloatParameter temperature;`, optional default via `new FloatParameter(5f)`). Per-SMI value in
a `Parameter.Context`. `p.Get(smi)`, `p.Set(value, smi, silenceEvents = false)`; `FloatParameter.Delta/DeltaClamp`,
`IntParameter.Delta`. `Set` fires `onDirty` only if the value changed (`EqualityComparer<T>.Default`) and
`silenceEvents` is false; `onDirty` evaluates registered `ParamTransition`s immediately, i.e. **`Set` can `GoTo`**.
`Signal`: `isSignal = true`; `signal.Trigger(smi)` always fires `onDirty` (the signal context's `Set` skips the
equality check).
`TargetParameter` holds a `GameObject`: `Get(smi)`, `Get<T>(smi)`, `Set(GameObject|KMonoBehaviour, smi)`, `IsNull`,
`GetSMI<T>(smi)`, `AddOrGet<T>(smi)`; it tracks destruction of its target (see `TargetParameter.Context`).
`sm.masterTarget` is the built-in target pointing at the master GameObject. [code: AC/StateMachine.cs Parameter<T>,
Signal, TargetParameter]

What a `Set` costs and when it does real work [code: AC/StateMachine.cs Parameter<T>.Context.Set,
Parameter<T>.Transition.Register/Evaluate/Trigger, TargetParameter.Context.Set; measured: reports/threaded-sim-stage1b-results.md §3,
threaded-sim-stage1c-results.md, U60]:
- `onDirty` is filled by `Transition.Register` with `Delegate.Combine` when a state with `ParamTransition`s is entered:
  `Evaluate` (run the callback, `GoTo` if true) or, for a signal without callback, `Trigger` (always `GoTo`). Static
  call-graph tools do not see this edge, so they miss that a `Set` can run enter/exit actions.
- Only `TargetParameter.Context.Set` overrides the base (`GetComponent<KMonoBehaviour>()` and `Subscribe` on the new
  target); every other `Set` is plain managed code until a callback returns true.
- Parameter writes are frequent and almost always no-ops: about 2,400 `Set` calls per frame on a 40-dupe colony at
  speed 3 (`ReachabilityMonitor.UpdateReachability` 1,146 alone); after skipping unchanged values and evaluating
  provably pure callbacks, only ~60 per frame still had to run the real `Set`, most because a callback could not be
  proven pure, and ~6-10 because a transition actually fires.
  Callbacks that read attributes (`TemperatureVulnerable`'s `p > smi.master.TemperatureWarningHigh`, which sums
  modifiers in `AttributeInstance.GetTotalValue()`) are evaluated on every changed write, for every plant, each
  1000 ms slice. Keep `ParamTransition` callbacks cheap and side-effect free.

Serialisation: `SerializeType` = `Never` (default), `ParamsOnly`, `CurrentStateOnly_DEPRECATED`, `Both_DEPRECATED`.
Parameters are written with their field name and type and matched **by name** on load; unknown names are skipped
[code: AC/StateMachineSerializer.cs TrySerialize/Restore], so adding a parameter to an existing machine is save-safe
[inferred]. Vanilla counts (U60 grep of `serializable = SerializeType.X` in `AC/`): ParamsOnly 133, Both_DEPRECATED 74,
Never 23. More in save-load-and-serialization.md.

## State API (GameStateMachine.State), by purpose

All return the `State` for chaining. "Target" = `Target(param)` on this state or an ancestor, else `sm.stateTarget`,
else `sm.masterTarget` (`GetStateTarget`).

| Purpose | Methods |
|---|---|
| Actions | `Enter(cb)`, `Enter(name, cb)`, `Exit(...)`, `Toggle(name, enter, exit)`, `EnterGoTo(state)`, `GoTo(state)` (via an update), `TriggerOnEnter/OnExit(GameHashes)` |
| Polled update | `Update(cb, UpdateRate = SIM_200ms, load_balance = false)`, `Update(name, ...)`, `FastUpdate(name, IUpdater, ...)`, `BatchUpdate(...)` |
| Transitions | `Transition(state, cond, rate = SIM_200ms)` (checked on enter and every update), `UpdateTransition(state, (smi,dt)=>bool, ...)`, `EnterTransition(state, cond)` (enter only), `ParamTransition(param, state, (smi,v)=>bool)`, `OnSignal(signal, state)`, `EventTransition(GameHashes, state, cond = null)`, `EventTransition(GameHashes, smi => KMonoBehaviour globalSource, state, cond)`, `EventHandlerTransition(...)`, `TagTransition(tag(s), state, on_remove)`, `OnTargetLost(param, state)`, `OnAnimQueueComplete(state)`, `ScheduleGoTo(seconds, state)` |
| Events | `EventHandler(GameHashes, smi => ...)`, `EventHandler(GameHashes, (smi, data) => ...)`, global-source overloads |
| Status/UI | `ToggleStatusItem(StatusItem, object data = null)`, `ToggleStatusItem(item, smi => data)`, `ToggleStatusItem(item, cb, category)`, `ToggleStatusItem(smi => item, ...)`, `ToggleMainStatusItem(...)`, `ToggleCategoryStatusItem(category, item, data)`, `ToggleStatusItemIfCondition(item, cond, data)` (new in U60), `ToggleStatusItem(name, tooltip, icon, ...)` (creates an ad-hoc `StatusItem`), `ToggleNotification`, `DoNotification`, `RefreshUserMenuOnEnter` |
| Tags/effects | `ToggleTag(tag)`, `ToggleEffect(id)`, `AddEffect`, `RemoveEffect`, `ToggleAttributeModifier`, `ToggleOperationalFlag(flag)`, `InitializeOperationalFlag`, `ToggleComponent<T>()`, `ToggleBehaviour(tag, precondition)`, `ToggleUrge`, `ToggleThought`, `ToggleExpression` |
| Chores/work | `ToggleChore(smi => chore, target_state)` (create on enter, cancel on exit), `ToggleRecurringChore`, `ToggleWork`, `ToggleFetch`, `ToggleReactable`, `WorkableStart/Stop/CompleteTransition` |
| Animation/sound | `PlayAnim`, `QueueAnim`, `PlayAnims`, `ToggleAnims`, `ToggleLoopingSound`, `ToggleSnapOn` |
| Movement | `MoveTo(...)`, `MoveTo<IApproachable>(...)`, `StopMoving`, `Face` |
| Composition | `ToggleStateMachine(smi => otherSmi)`, `ToggleStateMachineList`, `ToggleFX` |

[code: AC/GameStateMachine.cs State.*]

Mechanics worth knowing:
- Each `Update`/`Transition` call creates its **own bucket(s)** in `StateMachineUpdater` at `InitializeStates` time;
  `load_balance: true` splits an update over `GetFrameCount(rate)` buckets. `UpdateRate` values: `RENDER_EVERY_TICK`,
  `RENDER_200ms`, `RENDER_1000ms`, `SIM_EVERY_TICK`, `SIM_33ms`, `SIM_200ms`, `SIM_1000ms`, `SIM_4000ms`.
  [code: AC/GameStateMachine.cs InternalUpdate; FP/UpdateRate.cs] Bucket timing: frame-loop-and-scheduler.md.
  "851 `GameStateMachine<>` subclasses; ~615 polled `.Transition(` sites" [FINDINGS.md section 5, 744825]. A
  `Transition(...)` bucket's cost includes the enter/exit actions its GoTo runs (e.g. `Transition(root.hatching_pre)`
  7.9 ms once per game-second) [measured: reports/trackS-s1-analysis.md section 1, 744825]. Prefer
  `EventTransition`/`ParamTransition`/`TagTransition` over polled `Transition` where an event exists.
- Exceptions: `ExecuteActions` catches exceptions from enter/exit callbacks, logs "Exception in: (Prefab).SM.state.action"
  once, and calls `Error()`, which sets the static `StateMachine.Instance.error = true` and `RestartWarning.ShouldWarn`.
  From then on `GoTo` and `StopSM` return immediately for **every** SMI and later exceptions are not logged. No code
  resets the flag (grep finds no assignment back to false). [code: AC/StateMachine.cs Instance.Error,
  GenericInstance.ExecuteActions/GoTo/StopSM] `UpdateBucketWithUpdater.Update` has no try/catch, so an exception in an
  `Update` callback propagates to the game loop. [code: FP/UpdateBucketWithUpdater.cs Update]
- `transitions` holds event, tag, condition **and** parameter transitions; each stores its list index (`idx`) and
  `PopTransition` unregisters by `state.transitions[context.idx]`. Never remove or reorder entries in a vanilla
  state's `transitions` list (PLib's `ClearTransitions` helper is only safe before any SMI exists, and despite its
  comment it also clears parameter transitions). [code: AC/StateMachine.cs PopTransition; AC/GameStateMachine.cs
  ParamTransition]
- `State`-level data (`CreateDataTableEntry`, `CreateUpdateTableEntry`) are sized on the SM at init; SMIs allocate
  `dataTable`/`updateTable` and their state stack (`maxDepth`) in the constructor. Therefore all modifications must
  happen before the first SMI of that type exists, i.e. in `InitializeStates` postfixes or the created-callback.
  [code: AC/StateMachine.cs GenericInstance ctor; AC/GameStateMachine.cs State.CreateDataTableEntry]

## Defs, controllers, getting SMIs

- `go.AddOrGetDef<T>()` (`AC/EntityTemplateExtensions.cs`): `AddOrGet<StateMachineController>()`, returns the existing
  def of type `T` or creates one, `AddDef`s it and calls `def.Configure(go)` (override `Configure` to add required
  components to the prefab). `go.RemoveDef<T>()` removes it.
- Defs live in a static list behind `DefHandle` (`FP/DefHandle.cs`): the prefab and all its instances share the
  **same Def object** (Unity copies only the int index). Treat Defs as read-only per-prefab config; mutating one at run
  time changes every instance of that prefab. [code: FP/DefHandle.cs; inferred consequence]
- `StateMachine.BaseDef.preventStartSMIOnSpawn = true` keeps `StartSMIS` from starting it; start it yourself.
- `go.GetSMI<T>()`: `StateMachineController.GetSMI(typeof(T))` returns the first registered SMI assignable to `T`
  (works with interfaces; null without a controller). SMIs register at construction (`OnPrefabInit` for Defs), so
  between `OnPrefabInit` and `OnSpawn` you can get an SMI that is not running yet (check `IsRunning()`). `GetAllSMI<T>()`, `go.GetDef<T>()`,
  `go.GetDefImplementingInterface<I>()`, `go.GetInterfaceSMIOrComponent<I>()`. A stopped SMI is removed from the
  controller unless the SM has `saveHistory`, so `GetSMI` normally returns null after `StopSM`.
  [code: AC/StateMachineController.cs GetSMI/RemoveStateMachineInstance]
- `StateMachineComponent<SMI>.smi` constructs on first access; `GetSMI()` returns null until then.

## Status items on states

Use `ToggleStatusItem(item, data)` in `InitializeStates`. Enter calls `state_target.Get<KSelectable>(smi).AddStatusItem(item,
data ?? smi)` and stores the `Guid` in the SMI data table; exit removes it. So `resolveStringCallback(string, object data)`
receives the SMI when you pass no data. [code: AC/GameStateMachine.cs State.ToggleStatusItem]

Creating a status item (strings must exist **before** construction, because the prefix constructor calls `Strings.Get`
immediately) [code: AC/StatusItem.cs ctor(id, composed_prefix)]:

```csharp
// "STRINGS.BUILDINGS.STATUSITEMS.MYMOD_OVERHEAT.NAME" and ".TOOLTIP" must already be registered (strings-and-localisation.md)
var item = new StatusItem("MYMOD_OVERHEAT", "BUILDINGS", "", StatusItem.IconType.Exclamation,
                          NotificationType.BadMinor, false, OverlayModes.None.ID);
item.resolveStringCallback = (str, data) => str.Replace("{Temp}", GameUtil.GetFormattedTemperature(
                                  ((HeatAlarm.Instance)data).pe.Temperature));
```

Or pass explicit text: `new StatusItem(id, name, tooltip, icon, iconType, notificationType, allow_multiples,
render_overlay)`. Vanilla sets live in `Db.Get().BuildingStatusItems`, `MiscStatusItems`, `CreatureStatusItems`,
`DuplicantStatusItems`, `RobotStatusItems` (`AC/Database/*StatusItems.cs`). Create mod status items once (e.g. in a
`Db.Initialize` postfix or a static lazy field), not per SMI. Display rules: ui-screens-and-side-screens.md.

## Patching vanilla state machines (Harmony)

`InitializeStates` is an ordinary `public override` on the concrete, non-generic SM class (e.g. `AgeMonitor`), so it is
directly patchable. States and parameters are usually public fields. [code: AC/AgeMonitor.cs]

### Append behaviour to an existing state

```csharp
[HarmonyPatch(typeof(AgeMonitor), nameof(AgeMonitor.InitializeStates))]
static class AgeMonitor_InitializeStates_Patch
{
    static void Postfix(AgeMonitor __instance)
    {
        __instance.alive
            .Enter("MyMod.OnAlive", smi => Safe(() => MyMod.OnAlive(smi.gameObject)))
            .ToggleTag(TagManager.Create("MyMod_Aging"));      // appended actions run after vanilla ones
    }
    static void Safe(System.Action a) { try { a(); } catch (System.Exception e) { Debug.LogException(e); } }
}
```

The try/catch matters because of the global `error` flag above.

### Add a new state

Verified pattern (PLib `PeterHan.PLib.Core.PStateMachines.CreateState`, `src/PerfMod/ThirdParty/PLib/Core/PStateMachines.cs`):
`var s = new GameStateMachine<SM, SMI, Master, Def>.State(); sm.CreateStates(s); sm.BindState(sm.root, s, "myState");`
`CreateStates(s)` sets `s.sm` (the protected field) and creates any nested state/parameter fields; `BindState` names it
`root.myState`, sets `branch` and updates `maxDepth`. Then wire it (`s.Enter(...)`, transitions in and out). PLib also
copies `sm.GetDefaultState()` into `s.defaultState`; inside an `InitializeStates` postfix that is still null (it is
assigned after `InitializeStates` returns), and a non-null `defaultState` on a leaf would redirect `GoTo(s)`, so leave
it null. [code: AC/StateMachine.cs InitializeStateMachine/BindState; inferred about the redirect hazard]

### Add a parameter (inferred, not tested)

`CreateStates` is what registers parameters; there is no public "add parameter" method. A new parameter must be
named, given `idx = parameters.Length` and appended to the protected `StateMachine.parameters` array before any SMI is
constructed (SMIs size `parameterContexts` from it). With Harmony's `Traverse`/`AccessTools` on field `parameters`
this is feasible; prefer keeping per-entity mod data in your own component instead.

### Changing what an existing lambda does

Vanilla machines pass lambdas to `Enter`, `Transition`, etc. The compiler turns these into methods named
`<InitializeStates>b__N_M` on the nested class `<>c` (non-capturing) or `<InitializeStates>b__N` on
`<>c__DisplayClassN_M` (capturing); 498 distinct `<InitializeStates>...` names appear in the U60 `Assembly-CSharp.dll`
string heap [code: string scan of Managed/Assembly-CSharp.dll]. The ordinals shift whenever Klei edits the method, so
patching them by name is fragile. Harmony 2.4.2 (the shipped `0Harmony.dll`; HarmonyX is not used) can patch them
via `AccessTools.Inner(typeof(SM), "<>c")` plus a name/IL match, but prefer one of these, in order:
1. Patch a **named** static method the lambda calls (many vanilla machines use method groups like `Die`, `TimeToDie`).
2. In an `InitializeStates` postfix, replace the data the lambda produced. Verified public fields:
   `StateMachine.Action.callback` (an `object`, cast to `State.Callback`) in `state.enterActions`/`exitActions`, each
   with a `name` such as `"AddStatusItem(<Id>)"` or the name given to `Enter(name, ...)`;
   `Transition.condition` (`ConditionCallback`, public) used by `EventTransitionData` (tag transitions test tags
   instead). Wrap the old delegate
   rather than dropping it. Polled `Transition(...)` stores its condition in a private `TransitionUpdater.condition`
   inside `state.updateActions[i].updater` **and** in an enter closure, so it needs reflection on both [inferred].
3. Transpile `InitializeStates` itself (project-setup-and-harmony.md).

### Hooking without Harmony

`Singleton<StateMachineManager>.Instance.AddStateMachineCreatedCallback(typeof(SM), sm => ...)` runs after
`InitializeStates` and after `defaultState` is set, every time the singleton is (re)built. [code:
AC/StateMachineManager.cs; inferred that it is a safe extension point, no vanilla user]

## New U60 state machine examples

`AC/Trampoline.cs` (`Trampoline : GameStateMachine<Trampoline, Trampoline.Instance, IStateMachineTarget, Trampoline.Def>`,
states `inoperational`, `notready`, `ready.{idle,working,post}`, `BoolParameter isFilled`, `hasBeenOperational`) is a
compact, current example of a Def-based building machine with a recreation chore.

## Changed in U60

Compared `AC/StateMachine.cs`, `AC/GameStateMachine.cs`, `AC/StateMachineManager.cs`, `AC/StateMachineController.cs`
with `AC@744825`.
- New `State.ToggleStatusItemIfCondition(StatusItem, Func<SMI,bool>, object data = null)` (condition checked on enter).
- `State.MoveTo(...)` overloads take `IReadOnlyList<CellOffset>` / `Func<SMI, IReadOnlyList<CellOffset>>` instead of
  `CellOffset[]`; default offsets now `OffsetGroups.Use`. Binary-breaking for mods calling those overloads.
  (`ApproachSubState.InitializeStates` still takes `CellOffset[]`.)
- `StateMachine.Instance.Unsubscribe(int hash, Action<object>)` is `[Obsolete]` (twin `Unsubscribe_obsolete`).
- `StateMachineController` subscribes with handles and gained `CollectDescriptorProviders(List<IGameObjectEffectDescriptor>)`;
  `GetDescriptors()` is `[Obsolete]`. Event transitions use a static dispatcher + context (no per-SMI closure).
- The rest of the diff is decompiler noise (unoptimised build: extra locals). Creation order, `error` flag, transition
  and parameter semantics unchanged.

## Not investigated

- `StateEvent`/`GameEvent` subscribe internals beyond `EventHandler` behaviour; `ToggleFetch`, `ToggleWork` internals.
- `StateMachineDebuggerSettings` / ImGui state machine debugger usage (debugging-and-testing.md).
- Exact behaviour of `Both_DEPRECATED` restore of the current state.
- A tested end-to-end Harmony patch of a `<>c` lambda on U60; the guidance above is from code reading.
- Whether the performance mod patches any state machine: no `InitializeStates` patches found in `src/PerfMod` (only PLib's helper).

## Sources

Decompile (U60): `AC/StateMachine.cs`, `AC/GameStateMachine.cs`, `AC/StateMachineManager.cs`,
`AC/StateMachineController.cs`, `AC/StateMachineControllerExtensions.cs`, `AC/StateMachineExtensions.cs`,
`AC/StateMachineComponent.cs`, `AC/StateMachineSerializer.cs`, `AC/StateMachineManagerAsyncLoader.cs`,
`AC/EntityTemplateExtensions.cs`, `FP/DefHandle.cs`, `FP/StateMachineUpdater.cs`, `FP/UpdateBucketWithUpdater.cs`,
`FP/UpdateRate.cs`, `AC/StatusItem.cs`, `AC/Database/BuildingStatusItems.cs`, `AC/AgeMonitor.cs`, `AC/Trampoline.cs`,
`AC/Game.cs` (OnDestroy), `AC/SceneInitializerLoader.cs`, `FP/KPrefabID.cs`. Old build 744825: same files (decompile not kept).
Binary: `<game install folder>\...\Managed\Assembly-CSharp.dll` (string scan for compiler-generated names). Project:
`FINDINGS.md` sections 5-6, `reports/trackS-s1-analysis.md` section 1 (744825), PLib `PStateMachines.cs` (MIT) in
`src/PerfMod/ThirdParty/PLib/Core/`.
