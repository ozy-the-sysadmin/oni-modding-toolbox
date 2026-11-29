# Storage deliveries and requesters

Build: U60-763325 (public_testing, buildid 26714353) for code; in-game observations on U60-763612. Split out of
storage-conduits-conveyor.md on 2026-11-18 evening, when the test mod BottlerAutoDrop and EfficientSupply additions took
that file past the ~400-line mark: "Food storages and freshness filtering", "ManualDeliveryKG" and "Fabricator
ingredient deliveries" moved here unchanged (code read 2026-11-17/18 for the test mod; the features using them ran in game on
2026-11-18); "FilteredStorage requests" and "Canister and Bottle Fillers" are new (code read, measured in game in the test mod
batches 6-7). 2026-11-19: Conveyor Loader manual use (batch 8, measured), receptacle deliveries (the test mod
IncubatorSignal findings, code read), emptiers. Confidence: high (code paths), medium where a line says reported.
Read this when: something must fill or empty a storage through Duplicant errands: a bin or fridge request, a
`ManualDeliveryKG` refill, a fabricator's ingredients, food freshness filters, or a Canister/Bottle Filler's output.
Related: storage-conduits-conveyor.md (`Storage`, filters, pipes, rails), duplicants-brains-chores.md "Fetching and
sweeping" and "How a delivery trip is decided", power-and-automation.md (generators pausing deliveries), PITFALLS #95,
#103, #170, #189-190.

## Summary

- `FilteredStorage` (bins, loaders, fridges) re-requests up to capacity once 0.5 kg is missing, and never shrinks an
  open request (measured). Conveyor Loaders take Duplicant deliveries only with Allow Manual Use ticked (measured).
- Receptacles (Incubator, planters) receive their item only while operational.
- `ManualDeliveryKG` requests `capacity - stored` below `refillMass`; its operational requirement and pause decide
  whether a switched-off building is refilled.
- Fabricators cancel their ingredient fetches when they stop being operational.
- Canister/Bottle Fillers offer the full item for pickup in place; dropping it from code is clean, and the dropped
  item loses the tag that emptiers' "Disable Auto-Bottle" relies on.

## FilteredStorage requests (bins, loaders, fridges)

[code: AC/FilteredStorage.cs:120-210; measured: test batch 6, U60-763612]
- `OnFilterChanged` cancels and re-creates the request for `capacity - stored` (capacity = `min(storage.capacityKg,
  UserMaxCapacity)`) once stored is below capacity minus `storage.storageFullMargin` (`STORAGE.STORAGE_LOCKER_FILLED_MARGIN`
  = 0.5 kg for lockers), with a filter set and the building `IsFunctional`. So a bin re-requests as soon as 0.5 kg is
  taken out. It runs on filter or user-setting changes, `FunctionalChanged`, fetch completion, and on a storage change
  **only while no request exists** (`fetchList == null`).
- Consequence, measured: once a request exists, storing items (by a Duplicant or by `Storage.Store` from code) never
  shrinks or re-evaluates it; a bin filled by hand from 0 to 990/1000 kg kept its 1000 kg request until a fetch
  completed or the filter/capacity changed.
- A partial `Pickupable.Take` from a stored element chunk does fire the storage's `OnStorageChange`, so a conveyor
  draining a loader 20 kg at a time is seen by `FilteredStorage`.
- Users: `StorageLocker` (+ Smart) and `SolidConduitInbox` (Conveyor Loader) and `LonelyMinionHouse` [StorageFetch],
  `Refrigerator` / `RationBox` [FoodFetch], `StorageTile`, `ObjectDispenser`, `MaskStation`, `OxidizerTank`,
  `TinkerStation`, `ElectrobankDischarger` [reported: EfficientSupply findings].
- Power is a Requirement flag, not Functional: a Smart Storage Bin or Conveyor Loader keeps its request while unpowered.
  A Conveyor Loader with no rail on its output is not functional ("No Conveyor Receptacle") and requests nothing.
  [measured: batch 6]
- A Conveyor Loader's request exists but no Duplicant takes it until the player ticks **Allow Manual Use**
  (`Automatable.automationOnly` defaults to true; duplicants-brains-chores.md "How a delivery trip is decided",
  PITFALLS #204) [measured: batch 8].
- `storageFullMargin` is 0.5 kg on bins and food storages and 0 on reservoirs and the Storage Tile: a bin at 59,990 of
  60,000 kg is not "full" (meter 99.98 %). The request size is `FetchList2.FetchOrders[i].TotalAmount`
  (`GetRemaining()` read 0 right after the request was made) [measured: batch 11a].
- What re-creates the request: `OnFilterChanged` runs on `UserSettingsChanged`, a functional change, a change of
  "only fetch marked", its own `OnFetchComplete`, and `OnStorageChanged` when no request exists. `TreeFilterable.
  UpdateFilters` with an empty filter **drops every stored item** that no longer matches. [code: AC/FilteredStorage.cs,
  AC/TreeFilterable.cs; seen: batch 11a]

## Changing a storage building's capacity

[code: AC/Storage.cs:71, AC/StorageLocker.cs, AC/StorageLockerSmart.cs, AC/Refrigerator.cs, AC/RationBox.cs,
AC/ObjectDispenser.cs, AC/StorageTile.cs:22,116, AC/ConduitConsumer.cs:106-113, AC/Reservoir.cs, AC/SmartReservoir.cs,
AC/CapacityControlSideScreen.cs, AC/CargoBayCluster.cs; read for the test mod's StorageCapacity, which ran in game (batch 11a)]
- `Storage.capacityKg` is a plain field, not `[Serialize]`d: every building, new or loaded, copies it from its prefab, so
  changing the prefab's value changes all later spawns and leaves saves untouched. Measured at 1x: the nine storage
  prefabs (component lists, `capacityKg`, reservoir `ConduitConsumer.capacityKG`, `StorageTile.Def.MaxCapacity`,
  descriptors) are identical with and without the mod.
- Read live from it: `StorageLocker` / Smart, `Refrigerator` (incl. Mini Fridge), `RationBox`, `ObjectDispenser`,
  `StorageTile.Instance`: `UserMaxCapacity => Mathf.Min(userMaxCapacity, storage.capacityKg)` with the saved
  `userMaxCapacity` defaulting to `float.PositiveInfinity` (untouched = follows capacity) and `MaxCapacity =>
  storage.capacityKg`; `FilteredStorage` capacity, meter and `IsFull`; the Smart Bin's `PercentFull`; `Reservoir`'s meter
  and `SmartReservoir.PercentFull`; the capacity status item; the "Storage capacity" descriptor (memoized by value).
- Two copies do not follow it: `ConduitConsumer.capacityKG` (reservoir configs copy `storage.capacityKg` at config
  time; space left = `min(storage.RemainingCapacity(), capacityKG - stored)`), and `StorageTile.Def.MaxCapacity` (the
  tile's slider maximum). SMI defs are shared by every instance through `DefHandle`, so changing the prefab's def
  changes all tiles at once.
- `CapacityControlSideScreen` saves exactly `slider.maxValue` when dragged to the end: a limit "at max" is stored as a
  number (e.g. 20000), not infinity, and does not follow a later capacity increase (PITFALLS #251).
- Refresh after a change: trigger `GameHashes.UserSettingsChanged` (-543130682) on each storage (only `FilteredStorage`
  listens: it re-creates the request and updates the meter); logic outputs need their own refresh
  (`StorageLockerSmart.UpdateLogicAndActiveState`, `Refrigerator.UpdateLogicCircuit`, `Reservoir.OnStorageChange(null)`,
  `StorageTile.Instance.RefreshAmountMeter`; the Smart Reservoir re-reads in `Sim200ms`).
- **Over capacity** (capacity lowered, or the mod removed): nothing is dropped or deleted. `Storage.Store` never checks
  capacity, `FilteredStorage` requests `Max(0, ...)`, `ConduitConsumer.Consume` takes nothing while its allowance is
  <= 0, meters clamp, the status reads e.g. "35,000/20,000 kg", a Smart Bin's percent goes above 100 (signal on). The
  building accepts nothing until it holds less.
- Exceptions: `CargoBayCluster` (Spaced Out cargo bays) saves `userMaxCapacity` (set to `capacityKg` in
  `OnPrefabInit`) and does **not** clamp it, `RemainingCapacity => userMaxCapacity - MassStored()`: scaled down, saved
  bays still believe they have room (PITFALLS #251). `WoodStorage` (Frosty Planet; not player-built) copies capacity
  into its `ManualDeliveryKG` at config time. `ObjectDispenser` (Automatic Dispenser) is a 20 t `FilteredStorage` bin in
  the `GameTags.StorageLocker` copy group, but its `OnCopySettings` reads only another `ObjectDispenser` (no capacity
  copied from a bin) [seen + code: batch 11a].
- Codex pages are built from `CollectDescriptors` at start-up, so a changed capacity shows in the build menu and info
  panel at once, in the Codex only after a restart [inferred].

## Receptacle deliveries (Incubator, planters, pedestals)

- `SingleEntityReceptacle.CreateFetchChore` uses the `FetchChore` default `operational_requirement =
  Operational.State.Operational`, which adds `ChorePreconditions.IsOperational` for any destination with an
  `Operational`. An unpowered or logic-disabled Incubator (or any other receptacle that is not operational) never
  receives its item (PITFALLS #221). `GetActiveRequest` (public) returns the pending `fetchChore`. [code: AC/FetchChore.cs
  ctor, AC/SingleEntityReceptacle.cs]
- An `Automatable` on the receptacle makes the order automation-only too (PITFALLS #146).
- Power draw of a receptacle: `SingleEntityReceptacle.UpdateActive` sets `operational.SetActive(IsOperational &&
  occupyingObject != null)`, so an empty Incubator draws 0 W and an occupied one (egg or hatched baby) its full 240 W.
  What the Incubator's power buys: rooms-plants-critters.md "Ranching, wildness, overcrowding, eggs".

## Food storages and freshness filtering

[code: AC/RefrigeratorConfig.cs, AC/RationBoxConfig.cs, AC/MiniFridgeConfig.cs, AC/FoodStorage.cs, AC/Rottable.cs,
AC/FetchManager.cs; read for the test mod's WasteNot, which ran in game on 2026-11-18]
- Food storages: Refrigerator and Ration Box (base game), Mini Fridge (DLC5 Aquatic Planet Pack; has `Refrigerator` and
  `FoodStorage`). `FoodStorage`'s "spiced only" uses `FilteredStorage.AddForbiddenTag` plus `Storage.DropHasTags`, so
  toggling it drops the contents. None of the three has an `ISingleSliderControl`, so a mod can add one and get the
  vanilla slider screen (ui-screens-and-side-screens.md; give it a title, PITFALLS #158).
- Freshness: `Fetchable.freshness = (int)(4 * Rottable.Instance.RotValue)` (absolute rot units, refreshed every
  1000 ms), not a percentage; the UI shows `RotConstitutionPercentage * 100` = `RotValue / def.spoilTime`. Fresh, Stale,
  Refrigerated and DeepFrozen are tags (`GameTags.RotModifierTags.*`), so they split stacks into separate fetch groups.
  The Stale state only toggles a status item and the tag (read only by `SimpleInfoScreen`): stale food has no effect on
  the eater. Rottable items merge in storage when `IsRotLevelStackable` (fractions within 0.1); merging averages the
  rot by units (`OnAbsorb`).
- Filtering what may be delivered: `FetchManager.IsFetchablePickup(pickup, chore, destination)` is on every path
  (fetch preconditions, Duplicants' `FindFetchTarget`, the static `FindFetchTarget(list, ...)` the Auto-Sweeper uses,
  and `FetchAreaChore`'s check of extra stored items), but its `destination` argument is the Duplicant's storage in the
  precondition (PITFALLS #170): read `chore.destination`. Extra loose items a `FetchAreaChore` gathers within 9x9 are
  only tag-checked (index 0 of its private `fetchables` list is the root target; `ReservePickupables` takes them on
  entering the fetching state). How Duplicants choose food: duplicants-brains-chores.md "Food choice".

## ManualDeliveryKG (dupes refill a storage)

`AC/ManualDeliveryKG.cs`. Fields: `RequestedItemTag`, `capacity` (100), `refillMass` (10), `MinimumMass`, `choreTypeIDHash` (for example `Db.Get().ChoreTypes.FetchCritical.IdHash`), `operationalRequirement`, `allowPause`, `FillToCapacity`, `RoundFetchAmountToInt`, `ForbiddenTags`. Call `SetStorage(storage)`. It subscribes to the storage's `OnStorageChange`. It runs `Sim1000ms`, and when stored mass drops below `refillMass` it calls `RequestDelivery()`, which creates a `FetchList2`. Chores themselves: duplicants-brains-chores.md.

Two things stop deliveries, both in `UpdateFetchList`:

- `operationalRequirement` (`Operational.State`, default `Operational`): the request is cancelled while `!operational.MeetsRequirements(operationalRequirement)`. `Operational` means every flag is set, so a building switched off by automation, unpowered or unwired is **not refilled**. `Functional` only looks at `Flag.Type.Functional` flags (broken, entombed, disabled by the player), so setting `operationalRequirement = Operational.State.Functional` keeps deliveries coming to a building that automation has switched off. The field is public and can be changed on a live object. [code: AC/ManualDeliveryKG.cs UpdateFetchList, AC/Operational.cs MeetsRequirements]
- `Pause(bool, reason)` / `IsPaused`: a separate switch, used by the player's "Disable/Enable delivery" button (`allowPause`) and by `EnergyGenerator` (power-and-automation.md, Generators). `Pause(true, ...)` cancels the current fetch. The field behind it, `paused`, is `[SerializeField]` only, not `[Serialize]`: a pause set by a mod is not saved and must be recomputed on spawn; the player's `userPaused` is `[Serialize]`d (PITFALLS.md #103). [code: AC/ManualDeliveryKG.cs Pause]
  No vanilla config sets `allowPause = true` in U60-763796 (searched `allowPause = true` over AC: no hit), so the
  "Disable delivery" button is unused by the base game; `userPaused` stays false unless a mod turns the button on.
  A mod that pauses for its own reason (a pipe feeding the storage) can still test `userPaused` before un-pausing.
  [code: AC/ManualDeliveryKG.cs:42,118,132,301; the test mod's PipedSuperComputer and PipedSodaFountain]

- Other `ManualDeliveryKG` pauses tied to operation [code: AC/RailGunPayloadOpener.cs, AC/Reactor.cs,
  AC/ManualDeliveryKG.cs; read for the test mod's RefuelWhenDisabled, which ran in game]: `RailGunPayloadOpener` pauses with
  reason "no_power" when it enters its unoperational state (power only; its requirement is `None`); the Research
  Reactor has a dedicated `CONTROL_FUEL_DELIVERY` logic port that aborts delivery and sets `refillMass` to -1 (a player
  control, not a side effect of being off). `ManualDeliveryKG` subscribes to `OperationalChanged` only; with a
  `Functional` requirement, a building that becomes non-functional has its request cancelled at the next `Sim1000ms`.

### Recreation buildings: piped inputs and hand deliveries (U60-763796)

Read for the test mod's PipedSodaFountain. Each building's `ConduitConsumer` and `ManualDeliveryKG` in its config:

| Building (prefab id) | Piped | Hand-delivered (`ManualDeliveryKG`, capacity / refill) | Per use |
|---|---|---|---|
| Soda Fountain (`SodaFountain`, 2x2) | Water, input (1,1), `capacityKG` 20, wrong liquid `Dump` | Carbon Dioxide 4 / 1 kg (`MinimumMass` 0.5, `MachineFetch`) | 5 kg Water + 1 kg CO2 (`SodaFountainWorkable` consumes both; the CO2's germs are injected by Digestion) |
| Espresso Machine (`EspressoMachine`, 3x3) | Water, input (1,2) | Pincha Peppernut (`SpiceNut`) 10 / 5 | |
| Juicer (`Juicer`, 3x4) | Water, input (1,1) | Mushroom, Bristle Berry, Meal Lice: three deliveries, 10 / 5 each | Water 1 kg |
| Hot Tub (`HotTub`, 5x2) | Water in (-1,0), Water out | Bleach Stone 100 / 10 | |
| Mechanical Surfboard (`MechanicalSurfboard`) | Water, input (1,0) | none | |
| Sauna (`Sauna`) | Steam (gas input) | none | |
| Water Cooler (`WaterCooler`, 2x2) | none | the chosen beverage (`ChosenBeverage`, Water by default) 10 / 9 | |
| Beach Chair, Arcade, Jukebot (`Phonobox`), Vertical Wind Tunnel | none | none | |

Only the Soda Fountain (a gas) and the Water Cooler (a liquid) hand-deliver something a fluid pipe could carry; the
Espresso Machine, Juicer and Hot Tub take solids (a conveyor input would be the analogue). [code: AC/SodaFountainConfig.cs:17-50,
AC/SodaFountainWorkable.cs:52-58, AC/EspressoMachineConfig.cs:16-43, AC/JuicerConfig.cs:24-85, AC/HotTubConfig.cs:32-65,
AC/MechanicalSurfboardConfig.cs:20-36, AC/SaunaConfig.cs:24-43, AC/WaterCoolerConfig.cs:44-47, AC/WaterCooler.cs:182-193]

## Fabricator ingredient deliveries, and what switching a fabricator off does

[code: AC/ComplexFabricator.cs; read for the test mod's RefuelWhenDisabled (fabricator part), which ran in game on 2026-11-18]
- `ComplexFabricator.UpdateOpenOrders` (called only from `RefreshQueue`) builds one `FetchList2` per missing tag
  (`UpdateFetches`, de-duplicated by `HasPendingFetch`) and records the shortfall in `MaterialNeeds`
  (`UpdateMaterialNeeds` / `materialNeedCache`). Prefetch depth is `Mathf.Min(2, remaining queue)` per recipe.
- `RefreshQueue` runs from `RefreshAndStartNextOrder` (only while `IsOperational`; called from `Sim1000ms`,
  `OnFetchComplete`, `CompleteWorkingOrder`) when `queueDirty`, and unconditionally from `SetRecipeQueueCount`,
  `Increment/DecrementRecipeQueueCount`, `OnCopySettings` and `OnDroppedAll`. So in vanilla, changing the queue of a
  switched-off fabricator does create fetches, which then persist until the next operational change.
- `OnOperationalChanged(false)` -> `CancelAllOpenOrders()` (zeroes `openOrderCounts`, `ClearMaterialNeeds`,
  `CancelFetches`) and `UpdateChore()` (cancels the work chore). The working order and its ingredients in
  `buildStorage` are kept; nothing is dropped (`DropExcessIngredients` only drops items no queued recipe uses).
- Orders start only in `RefreshAndStartNextOrder` (guarded by `IsOperational`); fabricators without a Duplicant
  operator progress only in `Sim200ms`, which returns early when not operational.
- Fabricator fetches use `FetchOrder2` with `Operational.State.None`, so the `FetchChore` has no operational
  precondition; it still gets `IsNotMarkedForDisable` and the `Automatable` precondition.
- `ComplexFabricator` subscribes to `OperationalChanged` only, not `FunctionalChanged` (-1852328367);
  `Operational.SetFlag` updates the functional state (and triggers `FunctionalChanged`) before the operational state.
- Fabricator storages use `Storage.StandardFabricatorStorage` = Hide + Preserve: stored food gets `GameTags.Preserved`
  and does not rot while waiting in a switched-off cooker.
- Subclasses (`CookingStation`, `GourmetCookingStation`, `Deepfryer`, `SushiBar`, `GammaRayOven`, `MicrobeMusher`,
  `Apothecary`, `AdvancedApothecary`, `GlassForge`, `LiquidCooledRefinery`, `UraniumCentrifuge`, `DataMiner`,
  `FossilMine`) do not override the queue/fetch/operational logic. `GourmetCookingStation` ("gourmet_cooking_station",
  no gas) and `LiquidCooledRefinery` ("coolantOutputPipeEmpty") add their own Requirement-type operational flags.
- Generators and other `ManualDeliveryKG` users: "ManualDeliveryKG" above and PITFALLS #95.

## Canister and Bottle Fillers (`Bottler`)

[code: AC/Bottler.cs, AC/GasBottlerConfig.cs, AC/LiquidBottlerConfig.cs, AC/BottleEmptier.cs; read for the test mod
BottlerAutoDrop; drops measured in game on U60-763612, batch 6]
- Canister Filler = `GasBottler`, Bottle Filler = `LiquidBottler` (base game): `Bottler` (Workable,
  `IUserControlledCapacity`) + `ConduitConsumer` + one 200 kg `Storage` (Hide, plus Seal for liquid) + `DropAllWorkable`
  ("Empty Storage", shown only while not empty). Default fill (`userMaxCapacity`, the slider): gas 25 kg, liquid 200 kg.
- `Bottler.Controller` (private SM): nonoperational -> operational {empty, filling, ready}. `operational` has
  `EnterTransition(ready, IsFull)`, so a full filler re-enters `ready` when switched back on or loaded: an Enter action
  on `ready` fires on re-enable as well as after filling [measured]. ready -> empty when no longer full.
- In `ready` the bottle is offered for pickup **in place**: `storage.allowItemRemoval = true`, each item gets
  `targetWorkable = Bottler`, the building's `GasSource` / `LiquidSource` tag and a reservation hook; leaving `ready` or
  an item leaving the storage calls `ReleaseBottledPickupable`. So a plain `storage.Drop(item)` from outside cleans up by
  itself (Empty Storage does this).
- Measured drop: the item lands at the building's origin cell (bottom-middle of the 3x2 footprint) on the floor;
  successive drops of the same element merge (`Absorb`): 4 canisters of 5 kg became one 20 kg Oxygen chunk, 5 bottles
  of 20 kg one 100 kg Water chunk. The dropped item has `targetWorkable == itself`, no Source tag, and the filler's
  `ChoreProvider` holds no chore afterwards.
- Emptiers' "Disable Auto-Bottle" works only through the Source tag (FetchChore forbidden tags): a bottle dropped from a
  filler has lost it, so every emptier fetches it whatever that setting says.
- Dropped gas/liquid chunks do not leak by themselves; past a phase-change temperature they turn into world gas/liquid
  unless tagged `Sealed`, and the filler's Seal applies only while stored (native-sim-grid-elements.md).
- `Storage.DropSome(tag, kg)` without `dumpLiquid` leaves a liquid as a bottle (a pickupable chunk) on the storage's
  cell [reported: RemoteWork findings].
- Emptiers (`BottleEmptier`) never give items back (StoredPrivate) and create their `StorageFetch` chore only in
  `waitingfordelivery`, i.e. once completely empty, so a pile builds up beside them while one load empties. Their
  forbidden tags (`GasSource`/`LiquidSource` unless Auto-Bottle is allowed) are on the fetch chore, so Auto-Sweepers obey
  them too. Bottles on rails and arms: storage-conduits-conveyor.md "Conveyor rails". [code: AC/BottleEmptier.cs]

## Suit docks and checkpoints

Moved here from duplicants-brains-chores.md on 2026-11-19. Read from U60 code for the test mod (AutoSuitDelivery); the mod's re-request logic ran in game on 2026-11-18 (harness
test `AutoSuitTest.cs`: dock states, delivery, checkpoint buttons, Copy Settings, a returned suit) [code: AC/SuitLocker.cs, AC/SuitMarker.cs, AC/SuitLockerSideScreen.cs].
- `SuitLocker.States`: `empty` (substates `notconfigured`, `configured`), `waitingforsuit` (a sibling of `empty`, not a substate), `charging.*`, `suitfullycharged`. The player's setup is two `BoolParameter`s, `isConfigured` and `isWaitingForSuit` (read as `locker.smi.sm.isConfigured.Get(locker.smi)`).
- Side screen buttons (lambdas in `SuitLockerSideScreen.SetTarget`; patch the `SuitLocker` methods instead): "Deliver Suit" -> `ConfigRequestSuit()` (configured + waiting), "Leave Empty" / "Cancel Request" -> `ConfigNoSuit()` (configured, not waiting), "Undock Suit" -> `DropSuit()`. `OnRequestOutfit` / `OnCancelRequest` have no callers. `ConfigRequestSuit` is also called by `UnequipFrom` when the returned suit is worn out.
- `waitingforsuit` creates a `FetchChore` (EquipmentFetch, `MatchID` on `OutfitTags`, forbids `GameTags.Assigned`) on Enter and clears `isWaitingForSuit` on Exit, i.e. as soon as any suit is stored. "Deliver Suit" is therefore one-shot: once a Duplicant takes the suit, the dock sits in `empty.configured` waiting for a drop-off and never requests a suit again by itself (why docks drift empty in vanilla). The "return your suit" chores (`ReturnSuitWorkable`: `ReturnSuitUrgent`, personalNeeds class, and `ReturnSuitIdle`, idle class) are created on Enter of `empty` and cancelled on its Exit, so they exist only in `empty`; `ConfigRequestSuit` moves the dock to `waitingforsuit` (a sibling) and so cancels them.
- `CanDropOffSuit()` = configured && !waiting && no stored suit. A dock waiting for a delivery refuses a suit handed in at the checkpoint (`SuitMarker.UnequipSuitReactable.Run`); if no attached dock accepts, the suit is unassigned and dropped with a "suit dropped" notification. `SuitMarker.Update` counts `CanDropOffSuit` docks into `Grid.UpdateSuitMarker` (pathing for "Clearance: Vacancy").
- "Clearance: Vacancy" is `SuitMarker.onlyTraverseIfUnequipAvailable` (serialized private field; the private property `OnlyTraverseIfUnequipAvailable` asserts against the grid flags, so read the field).
- A dock does not store its checkpoint: `SuitLocker.suitMarkerState` (private enum) only says HasMarker / NoMarker / WrongSide / NotOperational. To find the marker walk `Grid.Objects[cell, (int)ObjectLayer.Building]` left and right through consecutive `SuitLocker`s until a `SuitMarker`, as `UpdateSuitMarkerStates` does. `SuitMarker.GetAttachedLockers` skips docks whose `BuildingEnabledButton.EnabledFlag` is false (test that flag as in PITFALLS.md #104).
- Copy Settings (`SuitLocker.OnCopySettings`, `GameHashes.CopySettings` -905833192) sets the two parameters directly, not through `ConfigRequestSuit` / `ConfigNoSuit`.
- Which checkpoint a dock belongs to: `SuitLocker.UpdateSuitMarkerStates` (run on spawn/cleanup of a dock or marker and on marker `OperationalChanged`) groups consecutive docks in a row and calls `SetSuitMarker` with the marker just left of the row, else the one just right; `SetSuitMarker` keeps only the state enum, not the marker. `SuitMarker.GetAttachedLockers` walks one way only (right when rotated, left otherwise). Atmo/Jet/Lead docks are 2 wide (Oxygen Mask docks 1 wide), so a cell walk meets the same dock twice; all are on `ObjectLayer.Building`.
- The Clearance button: `SuitMarker.OnRefreshUserMenu` (subscribed to `RefreshUserMenu` 493375141 in `OnSpawn`) adds one `ButtonInfo("action_clearance", ...)` with the default sort order 1; the label names the state the click switches to ("Clearance: Vacancy" while Always). Checkpoint configs (`SuitMarkerConfig`, `JetSuitMarkerConfig`, `LeadSuitMarkerConfig`, `OxygenMaskMarkerConfig`) add `SuitMarker` in `ConfigureBuildingTemplate` and have no `CopyBuildingSettings`, so checkpoints have no Copy Settings button; a mod must add one (copy works only between equal `PrefabID`s unless `copyGroupTag` is set on both). [technique used by the test mod (AutoSuitDelivery checkpoint toggle), ran in game 2026-11-18]
- Consequence for a mod that re-requests suits automatically (PITFALLS.md #113): do not call `ConfigRequestSuit` or set `isWaitingForSuit` while the dock should also accept returns. In `waitingforsuit` the return chores are gone and `CanDropOffSuit` is false, so a Duplicant arriving at the checkpoint has the suit unassigned and dropped ("Suit dropped"). Keep the dock in `empty.configured` and own a fetch chore built like private `SuitLocker.CreateFetchChore` (`new FetchChore(ChoreTypes.EquipmentFetch, dock storage, OutfitMass, new HashSet<Tag>(OutfitTags), MatchID, Tag.Invalid, new[] { GameTags.Assigned }, ...)` with `allowMultifetch = false`); cancel it when a suit is stored or the player changes the setting. [technique used by the test mod (AutoSuitDelivery), ran in game 2026-11-18]
- **Dock footprints and ports (U60-763796, origin = bottom-left cell, none rotatable):** Atmo Suit Dock 1x3, gas input
  and power (0,0); Jet Suit Dock 2x4, gas input and power (0,0), fuel liquid input (0,1) as a `ConduitSecondaryInput`;
  Lead Suit Dock 2x4 (Spaced Out only), power (0,0), gas input (0,2); Oxygen Mask Dock 1x2, gas input (0,0), no power.
  Oxygen capacity (`ConduitConsumer.capacityKG`, `capacityTag` Oxygen, wrong gas dumped): 200 / 200 / 80 / 30 kg. Suit
  tanks (`SuitTank.capacity`, `elementTag` Breathable): Atmo and Jet 75 kg, Lead 40 kg, mask 20 kg. A worn-out suit
  (`Durability.ConvertToWornObject`) drops its storage (`DropAll`, no venting) as items: oxygen as a gas canister, a
  jet suit's fuel as a liquid bottle (`JetSuitTank.amount` re-added as `lastFuelUsed` or Petroleum first).
  [code: AC/SuitLockerConfig.cs:12-31, AC/JetSuitLockerConfig.cs:13-49, AC/LeadSuitLockerConfig.cs:16-36,
  AC/OxygenMaskLockerConfig.cs:11-27, AC/Durability.cs:103-125, AC/AtmoSuitConfig.cs:105]
  the test mod's SuitTrashOutput adds a rail output at Atmo (0,1), Jet (1,0), Lead (1,0), Mask (0,1) and a gas output at Atmo
  (0,2), Jet (1,2), Lead (1,3), Mask (0,1), and on the Jet dock only a liquid output at (1,3) for the fuel bottle
  (storage-conduits-conveyor.md "Secondary ports"). `JetSuitTank.FUEL_CAPACITY` = 100 kg.
- The saved vanilla state cannot tell "Leave Empty" from "the dock's suit is out with a Duplicant": both are `isConfigured = true`, `isWaitingForSuit = false`, no stored suit (`empty.configured`). A mod that needs the difference must save its own flag.
- Cancelling a `FetchChore` while a Duplicant carries the item drops it: `FetchAreaChore.OnFetchChoreCancelled` stops the whole `FetchAreaChore` when that was its only delivery (otherwise it fails or removes that delivery), the Duplicant keeps the item in its own storage, and the next chore the Duplicant begins drops it where the Duplicant stands (duplicants-brains-chores.md "Carried items"). A mod that cancels its own fetch (e.g. when the player changes a setting) should expect a dropped item rather than a returned one. [code: AC/FetchAreaChore.cs OnFetchChoreCancelled, AC/MinionModifiers.cs OnBeginChore]

## Sources

- Decompile (U60-763325): `AC/FilteredStorage.cs`, `AC/TUNING/STORAGE.cs`, `AC/ManualDeliveryKG.cs`, `AC/Operational.cs`,
  `AC/RailGunPayloadOpener.cs`, `AC/Reactor.cs`, `AC/ComplexFabricator.cs`, `AC/RefrigeratorConfig.cs`, `AC/RationBoxConfig.cs`,
  `AC/MiniFridgeConfig.cs`, `AC/FoodStorage.cs`, `AC/Rottable.cs`, `AC/FetchManager.cs`, `AC/Bottler.cs`,
  `AC/GasBottlerConfig.cs`, `AC/LiquidBottlerConfig.cs`, `AC/BottleEmptier.cs`.
- The test mod findings 2026-11-17/18 (WasteNot, RefuelWhenDisabled, BottlerAutoDrop, EfficientSupply) and harness batches
  6-7 (`tools\tests\B6Test.cs`, `B7Test.cs`), U60-763612.
