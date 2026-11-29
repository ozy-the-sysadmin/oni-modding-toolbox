# Storage, Conduits and Conveyor Rails

Build: U60-763325 (public_testing, buildid 26714353). Verified: 2026-11-17; optional pipe input, `ConduitConsumer` details and the unsaved delivery pause added the same day from the test mod work (code read; mod side not run); `IsConnected` / planned pipes / pipe shape added after the test mod review fixes (code read). 2026-11-18: food storages and freshness filtering, other delivery pauses, and fabricator ingredient deliveries (moved here from db-configs-and-buildings.md) added from the test mod feature findings (code read); the test mod features that use the delivery pause, optional pipe input and a port added to a vanilla building ran in game on 2026-11-18 (PITFALLS #144 came from that). 2026-11-18 evening: filters on just-spawned buildings and what Auto-Sweepers carry added (the test mod's BottlerAutoDrop and EfficientSupply; measured in game, batches 6-7); food storages, ManualDeliveryKG, fabricator deliveries and the new FilteredStorage-request and Bottler sections moved to storage-deliveries-and-requesters.md (split at the ~400-line mark). Confidence: high (storage, liquid/gas conduits), medium (conveyor, filters/bridges, secondary ports).
Read this when: a building must hold items, take or emit liquid/gas through pipes, move items on rails, or filter what it accepts. For delivery requests (bins, fridges, `ManualDeliveryKG`, fabricators, bottlers): storage-deliveries-and-requesters.md.
Related: storage-deliveries-and-requesters.md, power-and-automation.md, db-configs-and-buildings.md, entity-model.md, native-sim-grid-elements.md, frame-loop-and-scheduler.md, duplicants-brains-chores.md, performance-and-threading.md, ui-screens-and-side-screens.md.

## Summary

- A building's inventory is a `Storage` component (`AC/Storage.cs`). Put items in with `Store(go)`, or with `AddLiquid`/`AddGasChunk`/`AddOre`/`AddElement` for raw element mass. Take them out with `ConsumeAndGetDisease`/`ConsumeIgnoringDisease`, `Transfer`, `Drop`/`DropAll`. Every change fires `GameHashes.OnStorageChange` (-1697596308) on the storage object and calls the `Storage.OnStorageChange` delegate.
- `Storage.Store` does **not** check `storageFilters` or `capacityKg`. Filters and capacity only steer fetch chores and conduit consumers. Code that calls `Store` directly can overfill a storage or put anything in it.
- Liquid/gas input: set `BuildingDef.InputConduitType = ConduitType.Liquid|Gas` and `UtilityInputOffset`. `BuildingLoader` then adds `ConduitConsumer`, `RequireInputs` and `BuildingConduitEndpoints` itself. You still add a `Storage` and set `consumptionRate`/`capacityKG`/`capacityTag` on the `ConduitConsumer`.
- Liquid/gas output: set `OutputConduitType` and `UtilityOutputOffset`. The loader adds `RequireOutputs` and the endpoint but **not** a `ConduitDispenser`. Add `ConduitDispenser` yourself. It pushes from the building's `Storage`.
- Pipes step **once per game-second**. `ConduitFlow.Sim200ms` is called every 200 ms but returns early until 1 s has built up. Then it runs the network math on `JobManager` worker threads and calls every registered `AddConduitUpdater` callback serially on the main thread, with `dt = 1f`. Gas steps in a different 200 ms slot from liquid and solid (start offsets 0.25 s vs 0.75 s; liquid and solid share a slot).
- Pipe capacity per cell: liquid 10 kg (`ConduitFlow.MAX_LIQUID_MASS`), gas 1 kg (`MAX_GAS_MASS`), conveyor 20 kg (`SolidConduitFlow.MAX_SOLID_MASS`). The flow objects are `Game.Instance.liquidConduitFlow`, `gasConduitFlow` and `solidConduitFlow`.
- Rails (`SolidConduitFlow`) carry `Pickupable` GameObjects, not numbers. Their per-second step is serial. The item positions are lerped every render frame in `SolidConduitFlow.RenderEveryTick`.
- All storage and conduit-updater code is main-thread only. It touches GameObjects, `Trigger` handlers and `SimMessages`.
- Large storages are expensive in the UI. While selected, the details panel rebuilds the whole storage list every frame and again on every `OnStorageChange` event (no coalescing): 300 items ~9 fps, 1,000 items 4.5 fps, a 700-item drain one 5.3 s frame on U60 `[measured: reports/test10-panels-jet.md "Session A", U60; code: AC/SimpleInfoScreen.cs]` (ui-screens-and-side-screens.md, PITFALLS.md #79).

## Storage

File `AC/Storage.cs`: `public class Storage : Workable, ISaveLoadable, IStorage`. A building can have several `Storage` components (for example input and output). Tell them apart by `storageID` (Tag) or keep references from the config.

### Key fields (set in the building config)

| Field | Default | Meaning |
|---|---|---|
| `capacityKg` | 20000 | Used by `RemainingCapacity()`/`IsFull()`, fetch and conduit consumers. Not enforced by `Store`. |
| `storageFilters` | null | `List<Tag>` of categories or tags that the filter UI (`TreeFilterable`) and fetches may offer. |
| `showInUI` | true | Whether the details panel lists it (`ShouldShowInUI`). |
| `allowItemRemoval` | false | Lets dupes take items out (sweep or other fetches). |
| `fetchCategory` | `Building` | `Building`, `GeneralStorage` or `StorageSweepOnly`. |
| `storageNetworkID` | -1 | Set by `SolidConduitConsumer` to the connected rail network id. |
| `useWideOffsets`, `storageWorkTime` (1.5 s) | | Workable offsets and the time dupes take to deliver. |
| `defaultStoredItemModifers` (private, set via `SetDefaultStoredItemModifiers`) | `{Hide}` | What happens to stored items, see below. |

`Storage.StoredItemModifier` enum: `Insulate`, `Hide`, `Seal`, `Preserve`. The handlers (`Storage.MakeItem*`):
- `Hide`: disables the item's `KAnimControllerBase` and `KSelectable`.
- `Insulate`: disables `SimTemperatureTransfer`, so no heat exchange.
- `Seal`: adds `GameTags.Sealed`.
- `Preserve`: adds `GameTags.Preserved`.

Ready-made lists: `Storage.StandardSealedStorage` (Hide+Seal), `StandardFabricatorStorage` (Hide+Preserve) and `StandardInsulatedStorage` (Hide+Seal+Insulate).

### API (verified signatures, `AC/Storage.cs`)

- `GameObject Store(GameObject go, bool hide_popups = false, bool block_events = false, bool do_disease_transfer = true, bool is_deserializing = false)`.
  - It parents the item to the storage and moves it to the storage cell.
  - It tries `Pickupable.TryAbsorb` into a matching stack already stored, and returns the stack that ends up holding the mass.
  - It applies the stored-item modifiers.
  - Unless `block_events` is set, it fires `OnStore` (856640610) on the item, then `OnStorageChange` (-1697596308) and `OnStorageInteracted` (-778359855) on the storage, and the `OnStorageIncreased` C# event.
- `PrimaryElement AddLiquid / AddGasChunk / AddOre(SimHashes element, float mass, float temperature, byte disease_idx, int disease_count, bool keep_zero_mass = false, bool do_disease_transfer = true)`.
  - If a chunk of that element is already stored, the mass is merged into it (temperatures mixed).
  - Otherwise a new chunk is spawned and `Store`d.
  - `AddElement` dispatches on the element's state.
  - Watch out: `AddOre` returns `null` when it spawns a new chunk.
- `void ConsumeAndGetDisease(Tag tag, float amount, out float amount_consumed, out SimUtil.DiseaseInfo disease_info, out float aggregate_temperature)`, plus an overload with `out SimHashes mostRelevantItemElement`.
  - It takes `Units` from items with that tag in list order.
  - It destroys items that reach 0 unless `PrimaryElement.KeepZeroMassObject` is set.
  - It fires `OnStorageChange` for each item it touches.
  - `ConsumeIgnoringDisease(Tag, float)` and `ConsumeIgnoringDisease(GameObject)` are wrappers.
- `float Transfer(Storage dest, Tag tag, float amount, bool block_events = false, bool hide_popups = false)`, `bool TransferMass(...)`, `void Transfer(Storage target, ...)` (moves everything) and `bool Transfer(GameObject go, Storage target, ...)`.
- `GameObject Drop(GameObject go, bool do_disease_transfer = true)`, `Drop(Tag)`, `DropAll(bool vent_gas = false, bool dump_liquid = false, ...)` and `DropSome(Tag, float amount, ...)`. `vent_gas`/`dump_liquid` decide whether gas/liquid chunks go back into the sim as cells.
- Queries: `MassStored()` (rounded to grams), `ExactMassStored()`, `UnitsStored()`, `RemainingCapacity()`, `IsFull()`, `IsEmpty()`, `Has(Tag)`, `GetMassAvailable(Tag | SimHashes)`, `GetAmountAvailable(Tag[, Tag[] forbidden])`, `FindFirst(Tag)`, `FindFirstWithMass(Tag, float)`, `FindPrimaryElement(SimHashes)`, `GetAllIDsInStorage()`. Raw list: `items` (public `List<GameObject>`) or `GetItems()`.
- Cost: `MassStored`, `UnitsStored` and `GetMassAvailable` loop over all items with `GetComponent<PrimaryElement>()` on every call. Calling them every tick on a big storage costs real time. Keep a cached total and update it on `OnStorageChange` `[inferred]`.

### Events to subscribe to

| Hash | GameHashes name | Fired on | Data |
|---|---|---|---|
| -1697596308 | `OnStorageChange` | storage object | the item GameObject |
| -778359855 | `OnStorageInteracted` | storage object | the Storage |
| 856640610 | `OnStore` | the stored item | the Storage (or a boxed bool from rails) |
| -1197125120 | `UpdateStorageInfo` | storage object | triggered by `Rottable` on each rot update |
| 644822890 | `OnlyFetchMarkedItemsSettingChanged` | storage object | |

What `OnStorageChange`'s item is, by case [code: AC/Storage.cs Store/Remove/Transfer, AC/Pickupable.cs OnCleanUp,
AC/EntitySplitter.cs Split; seen: the test mod Pantry, batch 15]:
- `Store`: the stored item; when it merged into a stack already stored (`TryAbsorb`), the **absorbed incoming** item
  (now being destroyed), not the stack that holds the mass. Look the stack up in `items` if you need it.
- `Remove`/`Drop`/`Transfer`/consumption: the item, after it left `items` (so "is it still in `items`?" tells a store
  from a removal).
- A stored item that is destroyed (eaten, rotted, absorbed) raises it too: `Pickupable.OnCleanUp` calls
  `storage.Remove`.
- `EntitySplitter.Split` (a partial `Pickupable.Take`) makes the split part from the prefab, copying no runtime state
  (a modifier you added stays on the remainder only), and triggers the event with the original.
- On load items are stored with `block_events: true` and `Pickupable.OnStore(storage)` is called directly: no
  `OnStorageChange`, so anything attached per stored item must be re-attached from `items` after load. Items can also
  leave by `block_events` paths; check `pickupable.storage` when in doubt.

In U60 the event idiom is a static `Action<object, object>` handler plus `Subscribe(int hash, handler, this)`. The old `EventSystem.IntraObjectHandler<T>` overload still exists (`FP/KMonoBehaviour.cs`). See entity-model.md.

```csharp
public class MyBin : KMonoBehaviour
{
    [MyCmpReq] private Storage storage;
    private static readonly Action<object, object> OnStorageChangedHandler =
        (cmp, data) => ((MyBin)cmp).OnStorageChanged(data as GameObject);

    protected override void OnSpawn()
    {
        base.OnSpawn();
        Subscribe((int)GameHashes.OnStorageChange, OnStorageChangedHandler, this);
    }

    private void OnStorageChanged(GameObject item) { /* recompute cached mass, refresh meter */ }
}
```

### Pickupable and PrimaryElement (as far as storage cares)

- `Pickupable` (`AC/Pickupable.cs`) is the "can be carried and stored" component.
  - `storage` (property) is the current Storage or null.
  - `Take(float amount)`/`TakeUnit(float)` split a stack.
  - `TryAbsorb(Pickupable other, bool hide_effects, bool allow_cross_storage = false)` merges two stacks.
  - Reservations (`Reserve`/`Unreserve`) are used by fetch chores.
  - `prevent_absorb_until_stored` stops a fresh chunk from merging before it is stored.
- `PrimaryElement` holds `Mass`, `Units`, `MassPerUnit`, `Temperature`, `ElementID`, disease, and `KeepZeroMassObject` (keeps an empty chunk alive, as conduit consumers and dispensers do). See native-sim-grid-elements.md.

### Filters: TreeFilterable, Filterable, FilteredStorage

- `TreeFilterable` (`AC/TreeFilterable.cs`): the multi-select tag tree used by lockers and fridges.
  - It requires a `Storage` (`[MyCmpReq]`).
  - The serialized `acceptedTagSet` is exposed as `AcceptedTags`/`GetTags()`.
  - Methods: `AddTagToFilter`, `RemoveTagFromFilter`, `UpdateFilters(HashSet<Tag>)`.
  - Callback: `Action<HashSet<Tag>> OnFilterChanged`.
  - With `dropIncorrectOnFilterChange` (default true), a filter change drops stored items whose `PrefabTag` is no longer accepted.
  - Options: `storageToFilterTag` (which Storage, by `storageID`), `filterAllStoragesOnBuilding`, `ForbiddenTags`, `uiHeight`.
  - The UI options come from `storage.storageFilters` combined with `DiscoveredResources`.
  - `FlatTagFilterable` (a flat tag list with its own side screen, e.g. on oxidizer tanks) is a front end to a `TreeFilterable` and cannot exist without one (PITFALLS.md #105).
- `Filterable` (`AC/Filterable.cs`): a single selected tag, used by pipe/rail element filters and sensors.
  - `SelectedTag` (setter fires `onFilterChanged`).
  - `filterElementState` (`None|Solid|Liquid|Gas`) picks the option list.
  - It sets a `filterSelected` requirement flag on `Operational` (the building is not operational until a valid tag is chosen).
- `StorageLocker` (`AC/StorageLocker.cs`) shows the standard wiring.
  - It builds a `FilteredStorage(this, null, this, use_logic_meter, fetch_chore_type)` that reads the `TreeFilterable`, keeps a fetch request for accepted tags up to `UserMaxCapacity` (`IUserControlledCapacity`), and must be cleaned up (`filteredStorage.CleanUp()`).
  - `AC/StorageLockerConfig.cs` adds `Storage` (with `storageFilters = STORAGEFILTERS.STORAGE_LOCKERS_STANDARD`, `allowItemRemoval`, `fetchCategory = GeneralStorage`, capacity status item), `CopyBuildingSettings` and `StorageLocker`.
  - `FilteredStorage` adds the `TreeFilterable` itself (`root.FindOrAdd<TreeFilterable>()`).
- **A filter set from code on a building spawned the same frame loses undiscovered elements.** `TreeFilterable.OnSpawn`
  with `filterByStorageCategoriesOnSpawn` (default true) calls `RemoveIncorrectAcceptedTags`, which drops every accepted
  tag not in `DiscoveredResources.GetDiscoveredResourcesFromTag(category)`; the bin then requests nothing. Call
  `DiscoveredResources.Instance.Discover(tag, category)` first, or set the filter after spawn. [code: AC/TreeFilterable.cs:201-207;
  measured: test batch 6, U60-763612]
- A new Power Bank discharger has an empty bank filter ("Filters Not Designated") and requests nothing until the player
  ticks a bank type [measured: batch 7].

### FilteredStorage requests, food storages, ManualDeliveryKG, fabricator deliveries, Canister and Bottle Fillers (moved)

Moved on 2026-11-18 evening to `storage-deliveries-and-requesters.md` (same section names: "FilteredStorage requests",
"Food storages and freshness filtering", "ManualDeliveryKG", "Fabricator ingredient deliveries", "Canister and Bottle
Fillers").

## Liquid and gas conduits

### Objects and where they live

| Object | Type | Created in `Game.OnPrefabInit` (`AC/Game.cs`) |
|---|---|---|
| `Game.Instance.liquidConduitFlow` | `ConduitFlow(ConduitType.Liquid, cells, liquidConduitSystem, 10f, 0.75f)` | max 10 kg; starts at elapsed 0.75, so the first step is on the 2nd 200 ms call |
| `Game.Instance.gasConduitFlow` | `ConduitFlow(ConduitType.Gas, ..., 1f, 0.25f)` | max 1 kg; starts at elapsed 0.25, so the first step is on the 4th call |
| `Game.Instance.liquidConduitSystem` / `gasConduitSystem` | `UtilityNetworkManager<FlowUtilityNetwork, Vent>` | topology (which cells connect) |
| `Game.Instance.conduitTemperatureManager`, `conduitDiseaseManager` | | per-conduit temperature (native) and disease |
| `Game.Instance.liquidFlowVisualizer` / `gasFlowVisualizer` | `ConduitFlowVisualizer` | the moving blobs, rendered in `Game.LateUpdate` |

The 5th constructor argument is the starting `elapsedTime`. It staggers the gas step against the liquid and solid steps (solid also starts at 0.75) `[code: AC/Game.cs Game.OnPrefabInit; AC/ConduitFlow.cs ConduitFlow.Sim200ms]`. `elapsedTime` is not a `[Serialize]` field. I assume the stagger restarts on load because the flow objects are constructed again `[inferred]`.

Helpers: `Conduit.GetFlowManager(ConduitType)` and `Conduit.GetNetworkManager(ConduitType)` (static, `AC/Conduit.cs`). `ConduitType` enum (`AC/ConduitType.cs`): `None, Gas, Liquid, Solid, MAX`.

### Tick: what runs when

1. `Game.Update` calls `gasConduitSystem.Update()`/`liquidConduitSystem.Update()` every render frame. If the topology is dirty (a pipe was built or removed), this rebuilds the networks and the `ConduitFlow.OnUtilityNetworksRebuilt` listener rebuilds the flow graph on `JobManager`. U60 then fires `Game.Instance` event `ConduitFlowRebuilt` (2038377759) with a boxed `ConduitType`.
2. At the end of `Game.StepTheSim(dt)`, when `dt > 0`, the game calls in this order: `conduitTemperatureManager.Sim200ms(0.2f)`, `conduitDiseaseManager.Sim200ms`, `gasConduitFlow.Sim200ms(0.2f)`, `liquidConduitFlow.Sim200ms`, `solidConduitFlow.Sim200ms`, `accumulators.Sim200ms`. This happens every 12th sim sub-tick (= 200 ms game time) `[code: AC/Game.cs Game.StepTheSim]`.
3. `ConduitFlow.Sim200ms` adds `dt` to `elapsedTime` and returns until it reaches 1 s. Then:
   - `soaInfo.BeginFrame`.
   - Up to 4 passes of `UpdateNetworkTask` per network on `GlobalJobManager` (worker threads plus the main thread).
   - Sort updaters if dirty, then `soaInfo.EndFrame`.
   - **Serially on the main thread**, each `conduitUpdaters[k].callback(1f)`.

   Updaters are sorted by `ConduitFlowPriority` (`First = -100`, `Default = 0`, `Dispense = 50`, `LastPostUpdate = 100`). So consumers, valves, bridges and filters run before dispensers.
4. `ContinuousLerpPercent = Clamp01((Time.time - lastUpdateTime) / 1)` drives visual interpolation. After a long frame the blobs sit at the end of their lerp until the next step `[code: AC/ConduitFlow.cs]` (see `reports/fasttrack-triage.md`). Measured at speed 3: after any frame ≥ 333 ms `Time.time` jumps exactly 1.000 (`maximumDeltaTime` 0.333 × 3) while the sim advances 0.2 game-s, so blobs stay pinned for a pipe-only tail of 0-0.8 game-s (median ~150 ms real, max ~280 ms) that does not grow with the freeze; the flow step itself is never delayed or dropped (exactly 1 per game-second). Fix idea: store a sim-clock time in `lastUpdateTime` instead of `Time.time` (gas, liquid and `SolidConduitFlow`); do not lower `maximumDeltaTime` (it affects every `Time.time` user) `[measured: 744825]`.
   The lerp is read in exactly two places: `Game.LateUpdate` (the three visualisers) and
   `SolidConduitFlow.RenderEveryTick` (moves conveyor items' transforms; it runs **before** `SimEveryTick` in
   `Game.Update`). A sim-time clock that fixes the stall must advance at the start of `Game.Update` (by
   `Mathf.Min(Time.deltaTime, 0.2f)`, what `SimEveryTick` uses); swap it in at the call sites (transpiler), not in the
   tiny getter, which the JIT may inline. A flow step shows as `elapsedTime` decreasing around `Sim200ms`.
   `[code: AC/Game.cs Update/LateUpdate, AC/SolidConduitFlow.cs, 744825]`

Consequences for mod code:
- A conduit-updater callback runs about once per game-second with `dt == 1f`. `consumptionRate` and similar fields are per second.
- Never assume an updater runs on the same tick as your `ISim200ms` code. The order is fixed only within `StepTheSim`.
- `dirtyConduitUpdaters` is set by `AddConduitUpdater`/`RemoveConduitUpdater` and never cleared. Once anything registers, the updater list is re-sorted every step (`List.Sort` with a lambda) `[code: AC/ConduitFlow.cs ConduitFlow.Sim200ms]`. The project's survey lists a Workshop mod that replays the last sort order, gaining about 0.1 ms per game-second `[measured: reports/perf-mod-techniques.md (third-party claim), 744825]`.

### Low-level flow API (`ConduitFlow`, `AC/ConduitFlow.cs`)

- `ConduitContents GetContents(int cell)`, which has `element`, `mass`, `temperature`, `diseaseIdx`, `diseaseCount`. `SetContents(int cell, ConduitContents)`.
- `float AddElement(int cell, SimHashes element, float mass, float temperature, byte disease_idx, int disease_count)` returns the mass actually added (capped at `MaxMass - contents.mass`; it does not mix elements).
- `ConduitContents RemoveElement(int cell, float delta)`.
- `bool HasConduit(int cell)`, `IsConduitFull(int cell)`, `IsConduitEmpty(int cell)`, `GetConduit(int cell)` (struct `ConduitFlow.Conduit` with `idx`), `GetPermittedFlow(int cell)`, `EmptyConduit(int cell)`, `ForceRebuildNetworks()`.
- `void AddConduitUpdater(Action<float> callback, ConduitFlowPriority priority = Default)` and `RemoveConduitUpdater(Action<float>)`. Keep the delegate in a field so you can remove the same instance in `OnCleanUp`.
- `event System.Action onConduitsRebuilt`.

### ConduitConsumer (input port)

`AC/ConduitConsumer.cs`. It is `[SkipSaveFileSerialization]` (not saved). It requires `Operational` and `Building`, and uses `[MyCmpGet] Storage storage`.

| Field | Default | Meaning |
|---|---|---|
| `conduitType` | | `Liquid` or `Gas` (the loader sets it from `InputConduitType`) |
| `consumptionRate` | +inf | kg per second pulled from the input cell |
| `capacityKG` | +inf | stop when stored mass of `capacityTag` reaches this |
| `capacityTag` | `GameTags.Any` | element tag that counts as "right" input |
| `wrongElementResult` | `Destroy` | `Destroy`, `Dump` (back into the world at the building cell), `Store` |
| `alwaysConsume` | false | consume even when not operational |
| `forceAlwaysSatisfied`, `ignoreMinMassCheck`, `keepZeroMassObject` (true), `useSecondaryInput`, `isOn`, `OperatingRequirement` | | |

Each step it reads the input cell (`building.GetUtilityInputCell()`, or a secondary port). If the pipe has mass and `operational.MeetsRequirements(OperatingRequirement)` passes, it removes `min(rate*dt, space_remaining_kg)` and calls `storage.AddLiquid`/`AddGasChunk` with `do_disease_transfer: false`. A wrong element also triggers 1 HP of building damage (event -794517298). It fires `ConduitConnectionChanged` (-2094018600) with a boxed bool when the pipe is connected or disconnected. Read-only state: `IsConnected`, `IsSatisfied`, `IsEmpty`, `IsAlmostEmpty`, `MassAvailable`, `consumedLastTick`, `lastConsumedElement`.

Details read for the test mod (PipedSuperComputer) [code: AC/ConduitConsumer.cs]:
- `IsConnected` reads `Grid.Objects[utilityCell, 12 | 16]` (`ObjectLayer.GasConduit` = 12, `LiquidConduit` = 16); `utilityCell` is -1 until the consumer's own `OnSpawn`, so a sibling component that spawns earlier must compute the cell itself (`Building.GetUtilityInputCell()`).
- `IsSatisfied` means "the input pipe cell held mass on the last conduit tick" (set before the operational check), not "storage has enough"; it is also true when `!isConsuming` or `forceAlwaysSatisfied`.
- With the defaults (`OperatingRequirement = Operational`, `alwaysConsume = false`) nothing is drawn while the building is not operational.
- With `capacityTag` set, every tick that takes a wrong element deals 1 building damage (`BuildingHP.DamageSourceInfo`, `BAD_INPUT_ELEMENT`) whatever `wrongElementResult` is; `Dump` emits at the building's origin cell.
- It consumes from any pipe segment lying in the port cell, including a through-pipe that also serves other buildings
  (PITFALLS.md #110). `IsConnected` is only `Grid.Objects[cell, 12 | 16] != null && m_buildingComplete != null`: it
  does not check that the pipe is built or ends at the port, and it tests the consumer's *own* `BuildingComplete`. A
  planned pipe already fills that layer (`Constructable.MarkArea` marks `def.ObjectLayer`, `LiquidConduit` = 16 for
  liquid pipes), so a pipe order counts as "connected" before anything carries fluid. [code: AC/Constructable.cs
  MarkArea, AC/LiquidConduitConfig.cs]
- What stops removal: `ConduitUpdate` calls `Consume` only while `isConsuming && isOn` (`SetOnState(bool)` sets
  `isOn`); inside `Consume`, `!IsConnected`, an empty cell, the operational check (unless `alwaysConsume`) or
  `space_remaining_kg == 0`. Nothing else filters by element before `RemoveElement`.
- `ConduitConnectionChanged` comes from a scene-partitioner watch on the port cell, plus once in the consumer's `OnSpawn`.
- Pipe shape at a cell (which sides a pipe joins): `Game.Instance.liquidConduitSystem.GetConnections(cell,
  is_physical_building: false)` returns the drawn (visual) bits OR'ed with the physical bits; `UtilityConnections`
  `Left = 1, Right = 2, Up = 4, Down = 8`. The physical grid only keeps bits towards neighbours that are themselves
  physical nodes, i.e. built (`SetConnections` masks with `GetNeighboursAsConnections`). [code: AC/UtilityNetworkManager.cs
  GetConnections, SetConnections]
- An updater registered with `ConduitFlowPriority.First` runs before every `Default` consumer of the same step (sort
  above), so it can read or move pipe contents before vanilla consumers take them.

### ConduitDispenser (output port)

`AC/ConduitDispenser.cs`. It requires `Storage`. Fields:
- `conduitType`.
- `elementFilter` (`SimHashes[]`) and `invertElementFilter`.
- `alwaysDispense` (ignore `Operational.IsOperational`).
- `useSecondaryOutput`, `isOn`.

Read-only state: `blocked`, `empty`. It registers with `ConduitFlowPriority.Dispense`.

Each step it sets the `output_conduit` Functional flag on `Operational`. Then it picks the next stored item of the right state (round-robin via `elementOutputOffset`) and calls `AddElement` on the output cell with the item's **whole mass**. The pipe accepts at most its free capacity (10 kg or 1 kg). It reduces the stored mass and fires `OnStorageChange` and `OnConduitObjectDispensed` (2051543657) on the storage. Throttle output by controlling what is in storage, or with a valve downstream.

### RequireInputs / RequireOutputs

- `RequireInputs` (`AC/RequireInputs.cs`, `ISim200ms`) sets the Operational Requirement flags `inputConnected` and `pipesHaveMass` (and power, when `SetRequirements(power, conduit)` asks for it). The loader adds it when the def needs power or a liquid/gas input.
- **Optional pipe input** (the building runs with or without a pipe): `BuildingLoader.CreateBuildingComplete` calls `RequireInputs.SetRequirements(def.RequiresPowerInput, InputConduitType is Gas or Liquid)` before `DoPostConfigureComplete`, so the config (or a postfix on it) can call `SetRequirements(power: true, conduit: false)` afterwards; game precedent `FabricatedWoodMakerConfig`, `RailGunPayloadOpenerConfig`. With `conduit: false` the requirement checks never consult the `ConduitConsumer`, so neither "No liquid input" / "Pipe empty" nor the `inputConnected` / `pipesHaveMass` flags are touched. `requireConduitHasMass = false` alone is not enough: it still requires a connected pipe. [code: AC/BuildingLoader.cs CreateBuildingComplete, AC/RequireInputs.cs]
- **Adding a pipe port to a vanilla building:** a postfix on its `CreateBuildingDef` that sets `InputConduitType` and `UtilityInputOffset` makes the loader add `ConduitConsumer`, `BuildingConduitEndpoints`, `RequireInputs` and the port icons on preview, construction site and overlay; configure the consumer in a `DoPostConfigureComplete` postfix. Buildings already in a save get the port on load. `BuildingDef` defaults: `PowerInputOffset` (0,0), `UtilityInputOffset` (0,1), `UtilityOutputOffset` (1,0), relative to the origin cell (PITFALLS.md #109). [code: AC/BuildingLoader.cs, AC/BuildingDef.cs; technique used by the test mod's PipedSuperComputer, ran in game 2026-11-18; the pipe drains only while the building is operational, PITFALLS #144]
- `RequireOutputs` (`AC/RequireOutputs.cs`) sets `output_connected` and `pipesHaveRoom` (`ignoreFullPipe` skips the second). It is added when `OutputConduitType != None`.

### Secondary ports (a second pipe of any type)

- Add `ConduitSecondaryInput` or `ConduitSecondaryOutput` with `portInfo = new ConduitPortInfo(ConduitType.Liquid, new CellOffset(x, y))`. These are data plus `ISecondaryInput`/`ISecondaryOutput`; `BuildingCellVisualizer` reads them to draw the port icon.
- Then set `useSecondaryInput = true` on the consumer (or `useSecondaryOutput` on the dispenser).
- Vanilla users that move fluid through a secondary port also register a network endpoint themselves: `new FlowUtilityNetwork.NetworkItem(type, Endpoint.Sink|Source, cell, gameObject)` plus `Conduit.GetNetworkManager(type).AddToNetworks(cell, item, is_endpoint: true)`. Examples are `ElementFilter`, `ConduitPreferentialFlow` and `ConduitOverflow`. The primary ports get this from `BuildingConduitEndpoints`, which only knows the def's primary input and output.
- Whether flow reaches an unregistered secondary cell: not tested `[inferred: register it]`.
- **The game reads secondary ports from the def's `BuildingComplete` prefab, not from the instance** (U60-763796):
  `BuildingCellVisualizer` (port icons, AC/BuildingCellVisualizer.cs:80-138), `BuildingDef.MarkArea`/`UnmarkArea` (claim
  and release `Grid.Objects[cell, GasConduitConnection | LiquidConduitConnection | SolidConduitConnection]`,
  AC/BuildingDef.cs:880 MarkArea lines 949-989, :1027 UnmarkArea from line 1092) and the placement check
  (`IsValidConduitConnection`, AC/BuildingDef.cs:1672, refuses a cell whose connection layer 15/19/23 holds another
  object: "gas ports overlap"; called for secondary ports at lines 1494-1535) all call
  `def.BuildingComplete.GetComponents<ISecondaryInput/ISecondaryOutput>()`. So a secondary port must be on the
  prefab at load (a mod adds it in a `BuildingConfigManager.RegisterBuilding` postfix), and it cannot be toggled per
  session without leaving claimed cells behind (MarkArea and UnmarkArea must see the same components): a mod port is
  restart-only. Port colour: a gas secondary input uses `gasIOColours.input`, or `alternateIOColours.input` when the
  def's primary input is also gas (same rule for liquid and outputs).
- **Vanilla two-input pattern (JetSuitLocker, U60-763796):** the config adds `ConduitSecondaryInput` (data only) to the
  preview and construction site in `DoPostConfigurePreview`/`DoPostConfigureUnderConstruction`; the finished building's
  own `JetSuitLocker` implements `ISecondaryInput`, adds a second `ConduitConsumer` in `OnSpawn` with
  `useSecondaryInput = true`, and registers the Sink endpoint itself (`AddToNetworks`/`RemoveFromNetworks`).
  [code: AC/JetSuitLockerConfig.cs, AC/JetSuitLocker.cs:84-114]
- `ConduitConsumer.GetInputCell` with `useSecondaryInput` takes the first `ISecondaryInput` of the right type and
  applies its offset **without rotation** (`Grid.OffsetCell(building.NaturalBuildingCell(), offset)`); it is computed in
  `OnSpawn` (again each tick only when `Def.CanMove`). Use a secondary `ConduitConsumer` on unrotatable buildings only, or
  compute the cell yourself with `Building.GetRotatedOffset`. [code: AC/ConduitConsumer.cs:208-225]
- **A second `ConduitConsumer` on a building is ambiguous:** `RequireInputs.Bind` takes `GetComponent<ConduitConsumer>()`
  when its field is unset, and many building classes do the same (`Desalinator`, `HandSanitizer`, `HotTub`,
  `OilRefinery`, `FuelTank`, `ElementFilter`, `DevAutoPlumber`). `GetComponent` returns the first added (the config's),
  so a consumer added later is usually ignored by them, but mod code doing the same may pick either. The test mod
  PipedSodaFountain therefore moves the gas with its own conduit updater (`RemoveElement` + `Storage.AddGasChunk`)
  instead of a second consumer. [code: AC/RequireInputs.cs:110-122]
- Those readers test each `ConduitType` of each component separately, so **one component may declare a solid and a
  liquid port at once** (`HasSecondaryConduitType` true for both, `GetSecondaryConduitOffset` per type). Klei's
  `ConduitSecondaryOutput` holds one `portInfo`, so a preview needs one per type (`RailGunPayloadOpenerConfig.AttachPorts`
  adds three). [code: U60-763796 AC/BuildingCellVisualizer.cs:117-137, AC/BuildingDef.cs:969-985]
- **Adding outputs to a building that must keep working unconnected:** do not add the game's dispensers. Both
  `ConduitDispenser` and `SolidConduitDispenser` set the Functional flag `output_conduit` false while nothing is
  connected (PITFALLS #65), take from the **first** `Storage` (`[MyCmpReq]`), and are saved. Write a small
  `[SkipSaveFileSerialization]` component implementing `ISecondaryOutput` that registers a `Source` endpoint per port and
  a conduit updater (`ConduitFlowPriority.Dispense`), and copy the dispense steps: liquid
  `AddElement(cell, element, item.Mass, T, idx, germs)` returns the mass taken (0 if the cell holds another element or
  is full); then germs in proportion, `Mass -= taken`, `Trigger(OnStorageChange)`, or `Storage.ConsumeIgnoringDisease(go)`
  when taken whole. Solid: `IsConduitEmpty`, then `Pickupable.Take(max(20, MassPerUnit))` for a bigger stack and
  `AddPickupable`, which removes a whole item from its storage itself (`storage.Remove` -> OnStorageChange, then OnStore
  true, which cancels a sweep mark); a split piece is not in the storage, so fire `OnStorageChange` for the lighter
  stack yourself. [code: U60-763796 AC/ConduitDispenser.cs:131-160, AC/SolidConduitFlow.cs:1107-1137, AC/Storage.cs:1334,1530]
  Used by the test mod's SuitTrashOutput (rail port ran in game; gas port on all suit docks and liquid port on the Jet Suit
  Dock added 2026-11-20, not yet run) and SweepyDockPorts (not yet run).
- `Conduit.GetFlowManager(type)` / `Conduit.GetNetworkManager(type)` return the gas manager for `Gas` and the **liquid
  manager for anything else, Solid included** (AC/Conduit.cs:194-210): use them for gas/liquid only.
- **Feeding a pipe from a loose item in the world** (not stored anywhere; the test mod's SuitTrashOutput drains a dropped oxygen
  canister): same `AddElement(cell, element.ElementID, element.Mass, T, idx, germs)`; it already caps the mass at the
  cell's room (`MaxMass - contents.mass`, 1 kg gas / 10 kg liquid, AC/ConduitFlow.cs:2208-2235) and adds germs in
  proportion itself, so remove germs in proportion from the item, then `element.Mass -= taken`, or
  `Util.KDestroyGameObject` when taken whole. `PrimaryElement.Mass = 0` would destroy the object too unless
  `KeepZeroMassObject` (AC/PrimaryElement.cs:329-341). A gas canister is `Element.IsGas && MassPerUnit == 1`.
- **Two ports of different conduit types may share a cell.** Gas, liquid and solid ports are claimed on separate layers
  (`GasConduitConnection` 15, `LiquidConduitConnection` 19, `SolidConduitConnection` 23) and `IsValidConduitConnection`
  only compares within the type (AC/BuildingDef.cs:1672-1709); `EntityCellVisualizer.DrawIcons` draws only the current
  overlay's port types (AC/EntityCellVisualizer.cs:218-240), so the two icons never show together. Two ports of the same
  type in one cell are refused ("gas ports overlap"). Vanilla precedent for different kinds sharing: power and gas input
  at (0,0) on every suit dock.
- **Trap in the placement check:** `BuildingDef.AreConduitPortsInValidPositions` (AC/BuildingDef.cs:1474) assigns `flag = IsValidConduitConnection(...)`
  for every secondary port in turn inside the loops (AC/BuildingDef.cs:1497-1535), so a later port that passes overwrites
  an earlier port that failed; only the primary ports and the last secondary port checked are really enforced at
  placement. `MarkArea` still tags the building `HasInvalidPorts` on a real overlap. Give each extra port a cell no other
  building's port of that type can reach.
- **A secondary gas output on a building whose primary port is a gas input** uses the normal gas output colours
  (`alternateIOColours` only when the primary *output* is gas, AC/BuildingCellVisualizer.cs:122-126).

### Valves, bridges, filters, sensors

All of these are conduit updaters that move mass between two cells with `AddElement`/`RemoveElement`:

- `ValveBase` (`AC/ValveBase.cs`): moves `min(contents.mass, currentFlow * dt)` from input to output each step. `maxFlow` is the cap. A `Game.Instance.accumulators` handle tracks the average flow. Changing a manual valve's setting queues a `ChoreTypes.Toggle` errand from `Valve.ChangeFlow` (power-and-automation.md "Switches and toggle errands").
- `ConduitBridge` (`AC/ConduitBridge.cs`, base `ConduitBridgeBase`): moves everything that fits. Optional delegates `desiredMassTransfer` and `OnMassTransfer` let subclasses limit or observe the transfer. It implements `IBridgedNetworkItem` so both networks count it.
- `ElementFilter` (`AC/ElementFilter.cs`): reads `Filterable.SelectedTag`. Matching contents go to the secondary output (`portInfo`), the rest to the main output. Works for gas, liquid and solid.
- `ConduitOverflow`, `ConduitPreferentialFlow`, `ConduitSensor` (and its subclasses), `ContactConductivePipeBridge`: same pattern; read them as examples.

### Element consumers, converters, emitters (world side)

- `ElementConsumer` (`AC/ElementConsumer.cs`, a `SimComponent`): the native sim takes gas or liquid from cells around `sampleCellOffset` within `consumptionRadius`, at `consumptionRate` kg/s. It is registered through `SimMessages.AddElementConsumer`. With `storeOnConsume` the mass is put into `storage`. Events: `OnElementConsumed`. `EnableConsumption(bool)`.
- `ElementConverter` (`AC/ElementConverter.cs`, a `StateMachineComponent`): `consumedElements` (`ConsumedElement(Tag, kg/s)`) become `outputElements` (`OutputElement(kg/s, SimHashes, minTemp, useEntityTemperature, storeOutput, offsetX, offsetY)`). It runs `ConvertMass` in a `SIM_1000ms` load-balanced update. Outputs either go to storage (`storeOutput`) or are emitted with `SimMessages.AddRemoveSubstance`. U60 adds rate boosts: `AddRateBoost(providerID, name, multiplier)`, `RemoveRateBoost`, `GetTotalRateBoost`.
- `ElementEmitter` (`AC/ElementEmitter.cs`): a native emitter (`SimMessages.ModifyElementEmitter`), driven by `SetEmitting(bool)`. `ForceEmit(mass, ...)` does a one-off `AddRemoveSubstance`.

## Conveyor rails (solid conduits)

- `Game.Instance.solidConduitFlow` (`AC/SolidConduitFlow.cs`, created with start offset 0.75 s) and `Game.Instance.solidConduitSystem` (`UtilityNetworkManager<FlowUtilityNetwork, SolidConduit>`).
- `SolidConduitFlow.Sim200ms` is called from `StepTheSim` and steps once per game-second. It walks `pathList` (source-to-sink paths), runs `UpdateConduit` for every conduit **serially on the main thread**, then calls the updaters (`dt = 1f`).
- `SolidConduitFlow.RenderEveryTick` (called from `Game.Update` every frame) sets each moving item's `transform` position by lerp.
- A cell holds a `pickupableHandle` into `conveyorPickupables`.
  - `AddPickupable(int cell, Pickupable)` removes the item from its storage and fires `OnStore` with `BoxedBools.True`. If the cell is full or has no rail, it dumps the item with a warning.
  - `RemovePickupable(int cell)` fires `OnStore` with `false` and returns the `Pickupable`.
  - Other calls: `GetContents(cell)`, `GetPickupable(handle)`, `IsConduitFull/Empty`, `HasConduit`.
- `SolidConduitConsumer` (`AC/SolidConduitConsumer.cs`): stores the item at the input cell when the building is operational (or `alwaysConsume`) and capacity allows (`capacityTag`, `capacityKG`, `storage.capacityKg`). It sets `storage.storageNetworkID`.
- `SolidConduitDispenser` (`AC/SolidConduitDispenser.cs`): takes up to `max(20 kg, MassPerUnit)` from a stored item (`Pickupable.Take`) and calls `AddPickupable`. Options: `elementFilter`, `invertElementFilter`, `alwaysDispense`, `solidOnly`, `useSecondaryOutput`. It registers with `ConduitFlowPriority.Dispense`.
- Also see `SolidConduitBridge`, `SolidConduitInbox`/`SolidConduitOutbox` (loader/receptacle), and `SolidTransferArm` (`AC/SolidTransferArm.cs`). The transfer arm is a `StateMachineComponent` with `ISim1000ms` and `IRenderEveryTick`; its `BatchUpdate` runs the per-arm pickup search on `GlobalJobManager`.
- **Auto-Sweepers and Conveyor Loaders never move gas or liquid bottles in vanilla.** `SolidTransferArm` only takes
  prefabs in `Assets.SolidTransferArmConeyableTags` (built from `STORAGEFILTERS.SOLID_TRANSFER_ARM_CONVEYABLE`: seeds,
  locker materials, food, rail-gun payloads); gas/liquid chunks carry Liquid/Breathable/Unbreathable tags, not in it. The
  Conveyor Loader's filter list is STORAGE_LOCKERS_STANDARD + FOOD. Arms scan both `pickupablesLayer` and
  `storedPickupablesLayer`, so they also take conveyable items out of storages that allow removal. [code:
  AC/SolidTransferArm.cs, AC/Assets.cs:91-335, AC/TUNING/STORAGEFILTERS.cs, AC/SolidConduitInboxConfig.cs]
- **Letting bottles and canisters onto automation** (what blocks each link; read and measured for the test mod
  BottleTransport, batch 8, U60-763612):
  - The only link that refuses them is the arm's scan: `SolidTransferArm.AsyncUpdateVisitor` (job threads) first checks
    `Assets.IsTagSolidTransferArmConveyable(prefabTag)`, a per-prefab-tag `HashSet` filled in `Assets.AddPrefab`.
    Elements whose tags already name a locker category (e.g. `MoltenIron`) were conveyable in vanilla. Adding the chunk
    prefab tags to that set at run time is enough for arms; removing them restores vanilla at once. Postfix
    `Assets.AddPrefab`, not `Assets.RegisterOnAddPrefab`: `Assets.ClearOnAddPrefab()` runs in `Game.OnDestroy`, so a
    callback registered at mod load is gone after the first return to the menu (PITFALLS #220). [code: AC/Assets.cs:91,325-336,543]
  - Loader filter: adding `STORAGEFILTERS.LIQUIDS` and `GASES` to the prefab's `storageFilters` shows "Liquid",
    "Breathable Gas", "Unbreathable Gas" in its side screen. Loaded without that change, `TreeFilterable.OnSpawn` ->
    `RemoveIncorrectAcceptedTags` removes the ticks and `UpdateFilters` drops the bottles on the floor beside the loader
    (measured).
  - Rails, filters, sensors are element-state agnostic: `SolidConduitDispenser` splits anything over 20 kg with
    `Pickupable.Take` (25 kg canister -> 20 + 5; 50 kg bottle -> 20 + 20 + 10, measured); `ElementFilter` matches
    `PrefabTag == SelectedTag`; the Solid Filter and rail element sensor lists come from `DiscoveredResources` over
    `GameTags.MaterialCategories`, which already includes Liquid, Breathable, Unbreathable. `SolidConduitSerializer`
    saves rail contents generically. Rail items are tagged Stored + StoredPrivate, so nothing fetches them. A bottle on a
    rail is drawn inside the conveyor crate sprite.
  - Conveyor Chute (`SolidVent` + `SolidConduitDropper`) calls `storage.DropAll()` (`vent_gas: false`): canisters land as
    items, no gas is released. The Conveyor Receptacle keeps them (100 kg, `allowItemRemoval`) and merges arriving
    packets into one stack. Gas is released only by `Storage.OnQueueDestroyObject` -> `DropAll(vent_gas: true)` (any
    storage holding a canister that is deconstructed or destroyed, an arm mid-carry included) and `OnDeath`: vanilla
    behaviour for every gas-holding storage.
  - Containers offered in place carry `GameTags.LiquidSource` / `GasSource` and allow removal, so arms could take them:
    a Bottler in `ready`, the Pitcher Pump (`LiquidPumpingStation`), the Ice Liquefier (`IceKettleWorkable`). Other
    fetchable fluid sources: Sweepy's dock (`SweepBotStation`, mopped liquids) and the Conveyor Receptacle; reservoirs,
    emptiers, Duplicants' hands and a filling Bottler are StoredPrivate. The test mod excludes the Source-tagged ones with a
    postfix on `Pickupable.CouldBePickedUpByTransferArm(int)` (the visitor calls it only after the tag check), a
    `FetchAreaChore.StatesInstance.Begin` postfix on `fetchables`, and `FilteredStorage.forbiddenTags = {LiquidSource,
    GasSource}` on loaders (measured: a sweeper took a loose canister and left the filler's).
- Path rebuild cost: `SolidConduitFlow.TryAdd` is a path search run on every rail edit. Workshop authors report 50-510 ms per edit in big bases `[measured: reports/perf-mod-techniques.md (third-party claim, not measured by the project), 744825]`. Measured on McBench (4,215 rail segments, 121 solid networks): building or removing one `SolidConduit` costs **318-350 ms** in `SolidConduitFlow.OnUtilityNetworksRebuilt`, and the load-time rebuild ~320 ms. Chain: `RebuildConnections` -> `FindSinksInternal` (depth-first search) -> `FoundSink` -> `TryAdd`; `TryAdd` scans every kept path with `FindIndex` closures to drop duplicates, remove empty or shorter kept runs, and strip shared conduits whose permitted flow is a power of two (also true for 0). An exact index reproducing those steps cut an edit to **6.4-6.8 ms** (0 mismatches in 1,020 live and 466k fuzzed calls; longest frame 427 -> 76 ms) `[measured: reports/test7-fixes.md §5, build7-fixes.md §4, 744825]`.

## Recipe: give a building pipe input, pipe output and storage

```csharp
public override BuildingDef CreateBuildingDef()
{
    var def = BuildingTemplates.CreateBuildingDef("MyPurifier", 2, 2, "waterpurifier_kanim",
        30, 30f, TUNING.BUILDINGS.CONSTRUCTION_MASS_KG.TIER3, TUNING.MATERIALS.ALL_METALS,
        800f, BuildLocationRule.OnFloor, TUNING.BUILDINGS.DECOR.PENALTY.TIER1, TUNING.NOISE_POLLUTION.NOISY.TIER1);
    def.InputConduitType = ConduitType.Liquid;   // loader adds ConduitConsumer + RequireInputs + endpoint
    def.UtilityInputOffset = new CellOffset(0, 0);
    def.OutputConduitType = ConduitType.Liquid;  // loader adds RequireOutputs + endpoint, NOT the dispenser
    def.UtilityOutputOffset = new CellOffset(1, 1);
    def.ViewMode = OverlayModes.LiquidConduits.ID;
    return def;
}

public override void ConfigureBuildingTemplate(GameObject go, Tag prefab_tag)
{
    Storage storage = go.AddOrGet<Storage>();
    storage.capacityKg = 20f;
    storage.SetDefaultStoredItemModifiers(Storage.StandardInsulatedStorage);

    ConduitConsumer consumer = go.AddOrGet<ConduitConsumer>();
    consumer.conduitType = ConduitType.Liquid;
    consumer.consumptionRate = 5f;                       // kg per second (applied once per game-second)
    consumer.capacityKG = 10f;
    consumer.capacityTag = GameTags.Water;
    consumer.wrongElementResult = ConduitConsumer.WrongElementResult.Dump;

    ConduitDispenser dispenser = go.AddOrGet<ConduitDispenser>();
    dispenser.conduitType = ConduitType.Liquid;
    dispenser.elementFilter = new[] { SimHashes.Water };
}
```

Vanilla references: `AC/ElectrolyzerConfig.cs` (input + converter + insulated storage), `AC/GasPumpConfig.cs` (ElementConsumer + ConduitDispenser), `AC/StorageLockerConfig.cs`.

## Changed in U60

Compared U60 against `AC@744825/` for `ConduitFlow`, `SolidConduitFlow`, `Storage`, `Conduit`, `ConduitConsumer`, `ConduitDispenser`, `ConduitFlowVisualizer`, `TreeFilterable`, `Filterable`, `Pickupable`, `ElementConverter`, `BuildingLoader`. The U60 assemblies are compiled unoptimised, so many line diffs are only decompiler noise (more locals, explicit defaults).

- **New `ConduitDamageFeedback`** (`AC/ConduitDamageFeedback.cs`). Added by all vanilla gas/liquid pipe configs. It listens for `ConduitContentsFrozen` (-700727624) and `ConduitContentsBoiling` (-1152799878). It shows a serialized status item (`LiquidPipeFrozenDamaged`, `LiquidPipeBoiledDamaged`, `GasPipeCondensedDamaged`) explaining why the pipe broke, and clears it on broken/repaired. Custom pipe configs copied from older vanilla code lack it.
- **New `ConduitFlowKAnimVisualizer`** (`AC/ConduitFlowKAnimVisualizer.cs`). On each pipe segment it packs permitted flow directions, display connections, has-sink and is-sink bits into `KBatchedAnimController.customShaderParameters`. This is shown when the liquid/gas overlay's "view conduit flow" option is on (`OverlayModes.ConduitMode.IsViewConduitFlowEnabled`). It refreshes on `Game` event `ConduitFlowRebuilt` (2038377759, new, fired by `ConduitFlow` after a rebuild).
- `Conduit` now subscribes to `ConduitFlowRebuilt` and shows `LiquidPipeNetworkNoSink`/`GasPipeNetworkNoSink` status items. `ConduitFlowVisualizer` gained a flow-visualisation mode and `SetLayer(bool displayBehindPipes)`.
- `IGameObjectEffectDescriptor.GetDescriptors(GameObject)` was replaced by `void CollectDescriptors(GameObject, List<Descriptor>)`. The old method is now an `[Obsolete]` default interface method. `Storage`, `ElementConverter`, `EnergyConsumer`, `Battery` and `LogicPorts` override `CollectDescriptors`. **Harmony patches targeting `Storage.GetDescriptors` and similar no longer find a method on those classes.**
- Events: handlers are static `Action<object, object>` plus `Subscribe(hash, handler, this)` instead of `EventSystem.IntraObjectHandler<T>` (old overload kept).
- `Storage`: new private `TryTransferPartialChunkByMerge` (partial `Transfer` merges into an existing chunk in the destination) and `TransferDiseaseWithChunk`. `OnDeath` now takes `TagChangedEventData`.
- `Filterable` implements the new `IReconstructableState` (`Save/LoadReconstructableState`, key `Filterable.selectedTag`).
- `ElementConverter` gained rate boosts (above). `Pickupable` cell-change handler id changed from `ulong` to `int`.
- Flow algorithm (`ConduitFlow.Sim200ms`, `UpdateConduit`) and `SolidConduitFlow.Sim200ms`: no behavioural change found.

## Not investigated

- `FlowUtilityNetwork` internals (sources/sinks lists) and the exact `ConduitFlow.UpdateConduit` mass-splitting rules.
- `FilteredStorage` logic meter, `FetchList2` internals (request lifetime: "FilteredStorage requests" above).
- `Storage` serialization details (`Serialize`/`Deserialize`, `ShouldSaveItems`), see save-load-and-serialization.md.
- Rocket conduit ports (`RocketConduitSender/Receiver`), warp conduits, rail guns (Spaced Out).
- Radiant/insulated pipe thermal behaviour (native `ConduitTemperatureManager`).
- `ConduitDiseaseManager`, `accumulators` API beyond `Add/Accumulate/GetAverageRate`.

## Sources

- Decompile (U60): `AC/Storage.cs`, `AC/Pickupable.cs`, `AC/TreeFilterable.cs`, `AC/Filterable.cs`, `AC/StorageLocker.cs`, `AC/ManualDeliveryKG.cs`, `AC/ConduitFlow.cs`, `AC/ConduitFlowPriority.cs`, `AC/ConduitType.cs`, `AC/ConduitConsumer.cs`, `AC/ConduitDispenser.cs`, `AC/ConduitSecondaryInput.cs`, `AC/ConduitPortInfo.cs`, `AC/BuildingConduitEndpoints.cs`, `AC/ValveBase.cs`, `AC/ConduitBridge.cs`, `AC/ElementFilter.cs`, `AC/ElementConsumer.cs`, `AC/ElementConverter.cs`, `AC/ElementEmitter.cs`, `AC/SolidConduitFlow.cs`, `AC/SolidConduitConsumer.cs`, `AC/SolidConduitDispenser.cs`, `AC/SolidTransferArm.cs`, `AC/RequireInputs.cs`, `AC/RequireOutputs.cs`, `AC/UtilityNetworkManager.cs`, `AC/IUtilityNetworkMgr.cs`, `AC/ObjectLayer.cs`, `AC/GameHashes.cs`, `AC/Game.cs` (OnPrefabInit, Update, StepTheSim, LateUpdate), `AC/BuildingLoader.cs`, `AC/ConduitDamageFeedback.cs`, `AC/ConduitFlowKAnimVisualizer.cs`, `AC/IGameObjectEffectDescriptor.cs`, `AC/ElectrolyzerConfig.cs`, `AC/GasPumpConfig.cs`, `FP/KMonoBehaviour.cs`, `AC/Constructable.cs` (MarkArea), `AC/LiquidConduitConfig.cs`, `AC/UtilityConnections.cs`; 2026-11-18 evening: `AC/Bottler.cs`, `AC/GasBottlerConfig.cs`, `AC/LiquidBottlerConfig.cs`, `AC/BottleEmptier.cs`, `AC/FilteredStorage.cs`, `AC/TUNING/STORAGE.cs`, `AC/Assets.cs`, `AC/TUNING/STORAGEFILTERS.cs`, `AC/SolidConduitInboxConfig.cs`; the test mod's BottlerAutoDrop/EfficientSupply findings and batches 6-7.
- Old build: `AC@744825/` same files (signature and line diffs).
- Project: `FINDINGS.md` §5 "Other per-tick systems"; `reports/fasttrack-triage.md` (conduit lerp note); `reports/build3-panels-and-verify.md` §A.1; `reports/build9-preview-and-lists.md` §3; `reports/perf-mod-techniques.md` (conveyor and sort rows).
