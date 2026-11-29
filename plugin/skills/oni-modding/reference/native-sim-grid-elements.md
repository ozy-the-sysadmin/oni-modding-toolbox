# Native sim, grid and elements

Build: U60-763325 (public_testing, buildid 26714353). Verified: 2026-11-17; natural backwall drawing and falling solids added 2026-11-18 (code read for the test mod; the features using them ran in game on U60-763612); loose gas/liquid chunks and `SpawnResource` merging added 2026-11-18 evening (the test mod's BottlerAutoDrop, batch 6). 2026-11-26: research-project pointers removed; line numbers re-checked in the 763796 decompile; SimDLL rendezvous (FrameSync), shipped PDB and the measured simulation wait added. Report names in evidence tags refer to the retired research project's reports (not kept); "744825" marks the old pre-U60 decompile, not kept. Confidence: high for the C# side; low for anything inside SimDLL (closed native code, names only).
Read this when: you read or change cell contents (element, mass, temperature, disease), do cell math, talk to SimDLL through `SimMessages`, or add/modify an element.
Related: frame-loop-and-scheduler.md (when the sim steps), worlds-clusters-dlc.md (Grid.WorldIdx, multiple asteroids), performance-and-threading.md (off-thread reads), save-load-and-serialization.md, db-configs-and-buildings.md.

## Summary

- Gas/liquid/solid cell physics (flow, heat, state changes, disease spread, radiation) runs in **SimDLL.dll** (native C++). C# talks to it only through `Sim` (`AC/Sim.cs`, the P/Invokes) and `SimMessages` (`AC/SimMessages.cs`, typed wrappers). [code]
- The whole map (all asteroids and rocket interiors) is **one grid** of `Grid.WidthInCells x Grid.HeightInCells` cells. A cell is an `int` index `x + y * WidthInCells`; `Grid.InvalidCell = -1`. [code: AC/Grid.cs XYToCell, CellToXY]
- Read cell physics with `Grid.Element[cell]` (managed `Element`), `Grid.ElementIdx`, `Grid.Mass` (kg), `Grid.Temperature` (Kelvin), `Grid.DiseaseIdx` (byte, 255 = none), `Grid.DiseaseCount`, `Grid.Radiation`, `Grid.Pressure`. Most are views over **raw native pointers with no bounds check**: always test `Grid.IsValidCell(cell)` first. [code: AC/Grid.cs indexers]
- Change cell physics **only through `SimMessages`** (`ModifyCell`, `AddRemoveSubstance`, `ReplaceElement`, `ModifyMass`, `ModifyEnergy`, `ConsumeMass`, `EmitMass`, `Dig`, ...). Writes are messages to the native sim; the visible `Grid` values change only after a later sim step. [code: AC/SimMessages.cs]
- The native sim is stepped every 0.2 game-s from `Game.UnsafeSim200ms` -> `Game.StepTheSim`, which re-points the `Grid` pointers and replays sim events (spawns, melts, callbacks) on the main thread. [code: AC/Game.cs StepTheSim]
- Elements are data: `StreamingAssets/elements/{gas,liquid,solid,special}.yaml` (216 entries), loaded by `ElementLoader` (`AC/ElementLoader.cs`). `SimHashes` values are `Hash.SDBMLower(elementId)`. Look elements up with `ElementLoader.FindElementByHash(SimHashes.X)`, `ElementLoader.GetElement(tag)`, `ElementLoader.GetElementIndex(hash)`. [code]
- Entities carry their own element/mass/temperature in `PrimaryElement` (`AC/PrimaryElement.cs`): `ElementID`, `Mass`, `Temperature`, `Units`, `DiseaseIdx/DiseaseCount`.
- Units: mass kg, temperature K (0..10000), energy kJ, sim max cell mass 10000 kg (`Sim.MaxMass`). [code: AC/Sim.cs constants]

## The native boundary

### Sim (AC/Sim.cs)

| Member | What it is |
|---|---|
| `[DllImport("SimDLL")] SIM_Initialize(GAME_MessageHandler)`, `SIM_Shutdown()` | lifetime; `SaveLoader.OnSpawn` initialises, then sends `CreateSimElementsTable` and `CreateDiseaseTable` |
| `SIM_HandleMessage(int sim_msg_id, int msg_length, byte* msg)` -> `IntPtr` | **the** entry point: every message is one synchronous P/Invoke |
| `SIM_HandleMessages(id, length, count, msg)` | batched variant |
| `SIM_BeginSave` / `SIM_EndSave`, `Sim.Save(BinaryWriter, x, y)`, `Sim.Load(IReader)` | sim state blob inside the save |
| `Sim.Start()` | first `GameDataUpdate`: sets `Grid.elementIdx/temperature/mass/...` pointers, `Grid.InitializeCells()` |
| `Sim.HandleMessage(SimMessageHashes, int, byte[])` | managed convenience wrapper (pins the array) |
| `Sim.DLL_MessageHandler` | native -> managed callback for sim crash reports (`KCrashReporter.ReportSimDLLCrash`) |
| Structs `Sim.GameDataUpdate`, `Sim.Element`, `Sim.PhysicsData`, `Sim.Cell`, `Sim.SolidInfo`, `Sim.SpawnOreInfo`, `Sim.MassConsumedCallback`, ... | blittable layouts shared with C++ (`PACKING_ALIGNMENT = 4`); never change them |
| Constants | `InvalidHandle = -1`, `QueuedRegisterHandle = -2`, `InvalidDiseaseIdx = 255`, `InvalidElementIdx = 65535`, `MaxTemperature 10000`, `MaxMass 10000`, `MinMass 1.0001`, `MIN_LIQUID_MASS 0.01`, `MIN_GAS_MASS 1e-9`, `StateTransitionEnergy 3`, `ChunkEdgeSize 32` |

### What a sim step does (Game.StepTheSim, AC/Game.cs:1078)

Called from `Game.UnsafeSim200ms(dt)` right after `SimMessages.NewGameFrame(dt, activeRegions)` (dt = 0.2 on every 12th sub-tick, 0 on frames without a sub-tick; see frame-loop-and-scheduler.md).

1. `Sim.HandleMessage(SimMessageHashes.PrepareGameData, Grid.Visible.Length, Grid.Visible)` returns a `Sim.GameDataUpdate*`.
2. Re-point the native views: `Grid.elementIdx`, `temperature`, `mass`, `radiation`, `properties`, `strengthInfo`, `insulation`, `diseaseIdx`, `diseaseCount`, `AccumulatedFlowValues`, `exposedToSunlight`, backwall data, property-texture buffers. **Do not cache these pointers across frames.**
3. Replay event arrays on the main thread, in this order: substance changes (updates managed `Grid.Element[]`), solid changes (`Grid.SetSolid`), callbacks, falling liquid particles, dig results (`WorldDamage.OnDigComplete`), spawned ore (`Substance.SpawnResource`), FX, unstable ground, world damage, removed mass (`ElementConsumer.AddMass`), mass-consumed/emitted, disease-consumption, component-state-changed and radiation-consumed callbacks, ore melts (`SimTemperatureTransfer.DoOreMeltTransition`), building overheat / no-longer-overheated / melt (`StructureTemperatureComponents.*`), cell melts (destroys layer-9 objects), backwall changes.
4. If dt > 0: conduit temperature/disease managers, gas/liquid/solid `ConduitFlow.Sim200ms`, `Accumulators`, `PlantElementAbsorbers`; `SimMessages.SetDebugProperties`; then power (`CircuitManager.Sim200msFirst`, `EnergySim.EnergySim200ms`, `CircuitManager.Sim200msLast`).

Then `UnsafeSim200ms` continues with `GeothermalVent.ProcessEmittedMass()`, and if `numFramesProcessed > 0`, `World.UpdateCellInfo(...)` (solid/liquid change callbacks) and `Pathfinding.Instance.UpdateNavGrids()`.

Threading model: SimDLL computes on its own threads (measured 33.7% + 4.8% of a core on a large save) and the main thread meets it in `PrepareGameData` [measured: FINDINGS.md §3, 744825]. That meeting is a **strict rendezvous**: disassembly of `FrameSync::GameSync` / `FrameSync::SimSync` shows a mutex plus condition variable (`_Mtx_lock`, `_Cnd_wait`, `_Cnd_signal`); the main thread blocks in `PrepareGameData` until the sim thread has parked, the two `GameData` buffers are swapped, and the sim thread is released. **The native sim cannot fall behind the game**; a slow native step makes the main thread wait instead, and that wait is inside `Game.StepTheSim` [disassembly with symbols, 744825; not re-checked on U60]. `Game.StepTheSim` exclusive time, which includes that wait, was 0.5-1.6 ms/frame [measured: FINDINGS.md §2, 744825].

How long the main thread waits depends on how fast the main thread is, not only on the native step. Timing `Sim.HandleMessage(SimMessageHashes, int, byte[])` (reached once per 0.2 game-s, i.e. 0.10-0.28 calls per frame; not inlined on either runtime): on the original player at ~46 fps on a 40-dupe colony it read < 0.01 ms per frame (the main thread was slower than SimDLL, so SimDLL was always done); under Moono at ~170 fps on the same colony it was 14-17 % of the frame and every stutter of a 60 s recording (247 of 247) was that wait; on a small cycle-1 colony it was 47 % of the frame. [measured: reports/mod-perf-port.md stages 3-4 and original-game test, U60-764025]

SimDLL ships with its PDB (`OxygenNotIncluded_Data\Plugins\x86_64\SimDLL.pdb`, ~17 MB), so function names are available to any PDB reader (e.g. the Rust `pdb` crate, `llvm-pdbutil`, `dumpbin /symbols`), and single functions can be disassembled by name (e.g. `iced-x86` over the PE section). Names seen: `SimFrameManager`, `FrameSync`, a `ParallelTaskQueue`, `SimUpdateTemperatureTask`, `UpdateCellSOATask`, `ConduitTemperatureManager` (native), and a `kprofiler` with an `httplib` HTTP listener and broadcaster thread (behaviour not verified). The source tree in the symbols is Klei's build server (`SimDLL\simlib`, `mathlib`, `util`, `kprofiler`).

### SimMessages (AC/SimMessages.cs): the write API

Every call builds a struct on the stack and calls `Sim.SIM_HandleMessage` immediately. **Main thread only** (no locking; off-thread calls are unverified and unsafe). Selected methods:

| Group | Methods |
|---|---|
| Cells | `ModifyCell(cell, ushort elementIdx, temperature, mass, diseaseIdx, diseaseCount, ReplaceType, do_vertical_solid_displacement, callbackIdx)`, `ReplaceElement(cell, SimHashes, CellElementEvent, mass, temperature=-1, ...)`, `ReplaceAndDisplaceElement(...)`, `AddRemoveSubstance(cell, SimHashes or ushort idx, CellAddRemoveSubstanceEvent, mass, temperature, diseaseIdx, diseaseCount, ...)`, `ModifyMass(cell, mass, diseaseIdx, diseaseCount, CellModifyMassEvent, temperature=-1, element=Vacuum)`, `ModifyEnergy(cell, kilojoules, max_temperature, EnergySourceID)`, `ConsumeMass(cell, SimHashes, mass, radius, callbackIdx)`, `EmitMass(cell, ushort elementIdx, mass, temperature, diseaseIdx, diseaseCount, callbackIdx)`, `Dig(cell, callbackIdx, skipEvent, backwall)`, `SetInsulation`, `SetStrength`, `SetCellProperties` / `ClearCellProperties`, `ModifyDiseaseOnCell`, `ConsumeDisease`, `ModifyRadiationOnCell`, `ModifyCellWorldZone`, `SetBackwallData` |
| Sim components (return a handle via callback) | `AddElementConsumer` / `SetElementConsumerData` / `RemoveElementConsumer`, `AddElementEmitter` / `ModifyElementEmitter` / `RemoveElementEmitter`, `AddRadiationEmitter` / `Modify...` / `Remove...`, `AddElementChunk` / `MoveElementChunk` / `SetElementChunkData` / `ModifyElementChunkEnergy` / `RemoveElementChunk` (items' heat exchange), `AddBuildingHeatExchange` / `ModifyBuildingHeatExchange` / `ModifyBuildingEnergy` / `RemoveBuildingHeatExchange`, building-to-building exchange, `AddDiseaseEmitter` / `ModifyDiseaseEmitter` / `RemoveDiseaseEmitter` |
| Setup | `CreateSimElementsTable(List<Element>)`, `CreateDiseaseTable(Diseases)`, `CreateElementInteractions`, `DefineWorldOffsets`, `SimDataInitializeFromCells`, `SimDataResizeGridAndInitializeVacuumCells`, `SimDataFreeCells`, `NewGameFrame`, `SetDebugProperties`, `SetSavedOptionValue`, `ModifyRadiationParams` |

Guard rails inside the wrappers: `ModifyCell` and `ConsumeMass` assert and return on invalid cells; `ModifyCell` clamps temperature outside 0..10000 K to the element default and replaces zero temperature with nonzero mass (warnings in Player.log). [code: SimMessages.ModifyCell]

Callbacks: methods with `callbackIdx` take an index from `Game.Instance.callbackManager.Add(new Game.CallbackInfo(System.Action cb, bool manually_release = false)).index`; mass consumption uses `Game.Instance.massConsumedCallbackManager.Add(...)` (e.g. `callbackManager` in AC/Door.cs:682, `massConsumedCallbackManager` in AC/BionicMassOxygenAbsorbChore.cs:385). The callback runs on the main thread during a later `StepTheSim` / `World.UpdateCellInfo`. [code]

```csharp
// Mod code: put 5 kg of 300 K oxygen into a cell (main thread, e.g. inside Sim200ms)
int cell = Grid.PosToCell(this);
if (Grid.IsValidCell(cell))
    SimMessages.AddRemoveSubstance(cell, SimHashes.Oxygen, CellEventLogger.Instance.ExhaustSimUpdate,
        5f, 300f, Sim.InvalidDiseaseIdx, 0);
```
(`CellEventLogger.Instance` (AC/CellEventLogger.cs) holds the `CellAddRemoveSubstanceEvent` instances, e.g. `ExhaustSimUpdate`, `SublimatesEmit`, `OxyrockEmit`, `ElementConsumerSimUpdate`; they appear to be logging/diagnostic tags [inferred], reuse the closest one.)

## Grid (AC/Grid.cs)

### Cell math

| Call | Result |
|---|---|
| `Grid.XYToCell(x, y)` | `x + y * WidthInCells` |
| `Grid.CellToXY(cell, out x, out y)` / `Grid.CellToXY(cell)` (Vector2I) | `x = cell % W`, `y = cell / W` |
| `Grid.PosToCell(Vector3 pos)` | `(int)(pos.y + 0.05) * W + (int)pos.x`; **no bounds check** (negative or off-map positions give garbage or another row) |
| `Grid.PosToCell(GameObject)`, `(StateMachine.Instance)` | from `transform` position |
| `Grid.PosToCell(KMonoBehaviour)` | U60: uses `KObject.cachedCell` / `pendingCell` when available, else the transform (cheaper) |
| `Grid.CellToPos(cell)` | bottom-left corner of the cell, z 0 |
| `Grid.CellToPosCCC(cell, Grid.SceneLayer layer)` | cell centre, z from the scene layer (also `CBC`, `CCF`, `LCC`, `RCC`, `CTC`, ...) |
| `Grid.CellAbove/Below/Left/Right(cell)`, `CellUpLeft` etc., `OffsetCell(cell, CellOffset)`, `OffsetCell(cell, dx, dy)`, `IsCellOffsetValid` | neighbours; the simple ones do no wrap or bounds check |
| `Grid.GetCellDistance(a, b)`, `GetCellRange(a, b)` | Manhattan / Chebyshev-like distances (see source) |
| `Grid.IsValidCell(cell)` | `0 <= cell < CellCount` |
| `Grid.IsWorldValidCell(cell)` | valid and `WorldIdx[cell] != 255` (inside some world) |
| `Grid.IsValidBuildingCell(cell)` | inside a world's bounds, below its top border (`Grid.TopBorderHeight = 2`) |
| `Grid.IsValidCellInWorld(cell, worldId)`, `AreCellsInSameWorld(a, b)`, `IsActiveWorld(cell)` | world checks (worlds-clusters-dlc.md) |

### Per-cell data

| Field | Type | Backing | Notes |
|---|---|---|---|
| `Grid.Element[cell]` | `Element` | managed array, updated from sim substance changes in `StepTheSim` | the usual way to read "what is in this cell" |
| `Grid.ElementIdx[cell]` | `ushort` | native `Grid.elementIdx` | index into `ElementLoader.elements` |
| `Grid.Mass[cell]` | float kg | native | |
| `Grid.Temperature[cell]` | float K | native | |
| `Grid.Pressure[cell]` | float | `mass * 101.3` | |
| `Grid.DiseaseIdx[cell]`, `Grid.DiseaseCount[cell]` | byte, int | native | 255 = no disease; index into `Db.Get().Diseases` |
| `Grid.Radiation[cell]` | float | native | Spaced Out (`Sim.IsRadiationEnabled()`) |
| `Grid.Properties[cell]`, `Grid.LiquidImpermeable`, `Grid.Transparent`, `Grid.Insulation`, `Grid.StrengthInfo`, `Grid.ExposedToSunlight`, `Grid.LightIntensity`, `Grid.AccumulatedFlow` | | native | |
| `Grid.Solid[cell]`, `Grid.Foundation`, `Grid.DupePassable`, `Grid.DupeImpassable`, `Grid.CritterImpassable`, `Grid.HasDoor`, `Grid.FakeFloor` | bool | managed `Grid.BuildMasks[]` bit flags | `Grid.SetSolid(cell, solid, CellSolidEvent)` updates the mask |
| `Grid.Revealed`, `Grid.Visible[]`, `Grid.PreventFogOfWarReveal`, `Grid.AllowPathfinding` | | `Grid.VisMasks[]`, `byte[]` | fog of war; `Grid.Reveal(cell)` |
| `Grid.HasLadder`, `HasPole`, `HasTube`, `HasNavTeleporter`, `HasTubeEntrance`, `HasSuitMarker`, `Reserved`, `PreventIdleTraversal` | bool | nav masks | see navigation-and-pathing.md |
| `Grid.Objects[cell, layer]` | `GameObject` | one `Dictionary<int, GameObject>` per `ObjectLayer` | get returns null when empty; layer ints map to `ObjectLayer` |
| `Grid.WorldIdx[cell]` | byte | managed | world id, 255 = no world |
| `Grid.Decor[]`, `Grid.Loudness[]`, `Grid.LightCount[]`, `Grid.Damage[]`, `Grid.Spawnable[]`, `Grid.GravitasFacility[]` | | managed | |

Raw pointers (`public unsafe static ushort* elementIdx`, `float* temperature`, `float* mass`, ...) are public; prefer the indexers. Reading them off the main thread is already done by vanilla workers without locks (a tolerated race) [FINDINGS.md §6]; the values can change mid-read when `StepTheSim` re-points them.

## Elements

### Data and loading

- YAML in `StreamingAssets/elements/`: `gas.yaml`, `liquid.yaml`, `solid.yaml`, `special.yaml` (Vacuum, Void, COMPOSITION). 216 `elementId` entries in this build; 202 have `dlcId: ""`, 10 have `dlcId: EXPANSION1_ID`. No element YAML exists under `StreamingAssets/dlc/*`. [measured: file scan, U60 install]
- Entry fields (match `ElementData.ElementEntry`): `elementId`, `specificHeatCapacity`, `thermalConductivity`, `molarMass`, `strength`, `hardness`, `maxMass`, `liquidCompression`, `speed` (viscosity), `minHorizontalFlow`, `minVerticalFlow`, surface-area multipliers, `lowTemp`/`lowTempTransitionTarget`/`lowTempTransitionOreId`/`...MassConversion`, `highTemp`/`highTempTransitionTarget`/`highTempTransitionOreId`/`...MassConversion`, `sublimateId`/`sublimateFx`/`sublimateRate`/`sublimateEfficiency`/`sublimateProbability`/`offGasPercentage`, `convertId`, `refinedMetalTarget`, `lightAbsorptionFactor`, `radiationAbsorptionFactor`, `radiationPer1000Mass`, `toxicity`, `defaultTemperature`/`defaultMass`/`defaultPressure`, `materialCategory`, `tags`, `buildMenuSort`, `isDisabled`, `state` (`Solid`/`Liquid`/`Gas`/`Vacuum`), `localizationID`, `description`, `dlcId`, `composition`. [code: AC/ElementLoader.cs CopyEntryToElement]
- `Assets.SubstanceListHookup` (AC/Assets.cs:384) builds `{ "": substanceTable, "EXPANSION1_ID": Expansion1Assets.SubstanceTable }` and calls `ElementLoader.Load(ref substanceList, substanceTablesByDlc)`.
- `ElementLoader.Load` (AC/ElementLoader.cs:71): `CollectElementsFromYAML()` reads every `*.yaml` under `streamingAssetsPath/elements/` through `Klei.FileSystem` (so mod file sources are included); for each entry: id = `Hash.SDBMLower(elementId)`; **skipped if that id was already added or if `entry.dlcId` has no substance table** (only `""` and `EXPANSION1_ID` exist); builds `Element`, `elementTable[id]`, `elementTagTable[tag]`, attaches a `Substance` (from the DLC's `SubstanceTable`, else a new blank one). Then `FinaliseElementsTable` (sets `TemperatureInsulated` when conductivity is 0, `Unbreakable` when strength is 0, resolves transitions, **sorts solids first then by id, assigns `Element.idx`**) and `WorldGen.SetupDefaultElements()`.
- Gas elements are forced to `defaultValues.mass = 1` and `maxMass = 1.8`. [code: CopyEntryToElement]
- `SaveLoader` / worldgen send the final list to the native side with `SimMessages.CreateSimElementsTable(ElementLoader.elements)`. `Element.idx` (the sort position) is what the native sim and `Grid.ElementIdx` use; `SimHashes` is what saves and code use.

### Lookup API

| Call | Returns |
|---|---|
| `ElementLoader.elements` | `List<Element>`, index = `Element.idx` |
| `ElementLoader.FindElementByHash(SimHashes)` | `Element` or null |
| `ElementLoader.GetElement(Tag)` / `FindElementByTag(Tag)` | `Element` or null |
| `ElementLoader.FindElementByName(string)` | via `Hash.SDBMLower(name)` |
| `ElementLoader.GetElementIndex(SimHashes)` / `SimMessages.GetElementIndex` | `ushort` idx, 65535 if missing |
| `ElementLoader.GetElementID(Tag)` | `SimHashes`, `Vacuum` if missing |
| `ElementLoader.FindElements(Func<Element,bool>)`, `FindElementsByTag(Tag)` (cached `Tag[]`, new in U60) | |
| `Element` members | `id`, `tag`, `idx`, `name`, `state` (`Element.State` flags: Vacuum 0, Gas 1, Liquid 2, Solid 3, Unbreakable 4, Unstable 8, TemperatureInsulated 16), `IsSolid`/`IsLiquid`/`IsGas`/`IsVacuum`, `specificHeatCapacity`, `thermalConductivity`, `lowTemp`/`highTemp`, `lowTempTransition`/`highTempTransition` (Element), `sublimateId`, `substance` (visuals: colours, anims, material), `materialCategory`, `oreTags`, `HasTag(tag)`, `defaultValues` (`Sim.PhysicsData`) |

`SimHashes` (AC/SimHashes.cs) is an enum whose values are SDBM hashes, e.g. `CarbonDioxide = 1960575215`. Mod-added elements have no enum member, so `SimHashes.ToString()` / `Enum.Parse` do not know them (`ElementLoader.GetID` uses `Enum.Parse`). [code]

### Adding an element (what the code requires)

Verified constraints a recipe must satisfy (mechanism only; full recipe in RECIPES.md):
1. An entry must reach `ElementLoader.Load`: either a YAML file the loader enumerates, or entries added by a Harmony patch on `ElementLoader.CollectElementsFromYAML` (postfix appending `ElementEntry`) or `ElementLoader.Load` (prefix). A mod folder named `elements/` is registered as layerable content (`KMod.Mod.AddDirectory` -> `Content.LayerableFiles`, its file system inserted at index 0 of `FileSystem.file_sources`), and `FileSystem.GetFiles` unions all sources; whether the mod source answers the absolute `streamingAssetsPath/elements/` query was not verified. [code: AC/KMod/Mod.cs:558 AddDirectory, FP/Klei/FileSystem.cs GetFiles] [inferred for the path mapping]
2. `dlcId` must be `""` or `EXPANSION1_ID`, otherwise the entry is silently skipped.
3. The id is `Hash.SDBMLower(elementId)`; the first entry with a given id wins, later duplicates are ignored. Because mod sources are enumerated first, a mod YAML entry reusing a vanilla `elementId` would replace it [inferred].
4. A `Substance` with a material and anims must exist for it to render; otherwise `ManifestSubstanceForElement` creates a blank `Substance` and adds it to the table. Community mods add substances to the `SubstanceTable` in a prefix on `ElementLoader.Load` [inferred: common practice, not checked in a mod's source here].
5. `localizationID` (and `description`) must resolve via `Strings.Get`; register strings before `Assets` loads (strings-and-localisation.md).
6. Saves store element hashes (`PrimaryElement.ElementID` is `[Serialize][HashedEnum]`); removing the mod leaves unknown hashes in saves.
7. Native limits (maximum element count, behaviour of unknown indices in SimDLL) were not investigated.

## PrimaryElement (AC/PrimaryElement.cs)

- `[Serialize][HashedEnum] SimHashes ElementID`; `Element` (cached lookup); `SetElement(SimHashes, bool addTags = true)`.
- `Mass` = `Units * MassPerUnit` (setter calls `SetMass`, fires `onDataChanged`); `Units` (count for discrete items); `SetMassTemperature(mass, temperature)`.
- `Temperature` reads through a callback (`getTemperatureCallback`): items in the sim use their element chunk (`SimTemperatureTransfer`), buildings use `StructureTemperatureComponents`; `InternalTemperature` is the raw serialized field. Setting `Temperature` routes through `SetTemperature`.
- Disease: `DiseaseIdx`, `DiseaseCount` (from `GameComps.DiseaseContainers`, or from the cell when `SetUseSimDiseaseInfo(true)`), `AddDisease(idx, delta, reason)`, `ModifyDiseaseCount(delta, reason)`.
- `KeepZeroMassObject`: when false, pickupables reaching zero mass are destroyed.
- Loose gas or liquid chunks (a dropped bottle) do not leak by themselves; they exchange heat like any debris and, past
  a phase-change temperature, `SimTemperatureTransfer.DoOreMeltTransition` turns them into world gas/liquid unless the
  item has `GameTags.Sealed` (a storage's Seal modifier applies only while stored) [code: AC/SimTemperatureTransfer.cs:90-93].
- `Substance.SpawnResource(pos, mass, ..., prevent_merge = false, ...)` absorbs new mass into a chunk of that element
  already on the cell, even one destroyed earlier the same frame (destruction is deferred): pass `prevent_merge: true`
  (PITFALLS #156) [code: AC/Substance.cs:130-134; measured: test batch 6].

## Germs in the native sim

Code read and measured on U60-763796 (2026-11-27, Spaced Out colony, sealed 2 kg/cell oxygen chamber at 300 K).
- `SimMessages.CreateDiseaseTable(Diseases)` sends, per disease: name, `id` hash, strength, temperature and pressure
  ranges and half-lives, radiation kill rate, and one `ElemGrowthInfo` per element. Exposure rules
  (`elemExposureInfo`) and tag rules are C# only. Cell germs follow the sim's copy: a Db change does nothing to cells
  until the table is sent again. [code: AC/SimMessages.cs CreateDiseaseTable]
- Sent from `SaveLoader.OnSpawn` (line 250), `SaveLoader.Load` (418, before `Sim.LoadWorld`) and
  `InitialiseNewWorld` (1063); worldgen sends its own `WorldGen.diseaseStats`. On a load both sends come before
  `Game.Load` (443), which deserializes `CustomGameSettings`. [code: AC/SaveLoader.cs]
- The sim accepts a re-send at any time (mid-game or from a `Game.Load` postfix) and keeps every cell's germs; rules
  apply from the next tick. The save holds no rules: a reload uses the table sent at load. Measured Slimelung in
  oxygen (`populationHalfLife`): vanilla 1201 s (want 1200); re-sent at 6000: 6015 s mid-game, 6026 s via `Game.Load`
  postfix, 6019 s after save and reload with that postfix; plain reload 1201 s. (PITFALLS #293)
- `Db` is not rebuilt between loads in one session: whatever a mod changed in `Db.Get().Diseases` is sent to the next
  colony loaded.
- Cell germs are saved by disease id and remapped on load: an id missing from the table becomes no germ (255, 0), a
  known id at another index follows it. A removed mod's germ therefore never leaves an out-of-range
  `Grid.DiseaseIdx`. C# containers save by id too (`PrimaryElement.diseaseID`, `ConduitFlow` `diseaseHash`).
  (PITFALLS #294)
- C# growth on items and buildings reads `elemGrowthInfo` live (`ElemGrowthInfo.CalculateDiseaseCountDelta`), but
  `DiseaseContainers.EvaluateGrowthConstants` caches `overpopulationCount` (from `maxCountPerKG`) and the tag growth
  rate per container until the count crosses that threshold or the container is re-added. [code: AC/DiseaseContainers.cs:232-238]

## Changed in U60

Compared `Grid.cs`, `Sim.cs`, `SimMessages.cs`, `Element.cs`, `ElementLoader.cs`, `SimHashes.cs`, `PrimaryElement.cs`, `Game.cs` against the pre-U60 744825 decompile (not kept).
- `SimHashes.cs` unchanged; `Sim.cs` codegen only.
- `Grid.PosToCell(KMonoBehaviour)` now uses the `KObject` cached/pending cell instead of always reading the transform.
- `ElementLoader.FindElementsByTag(Tag)` (cached) added; `CopyEntryToElement` now asserts the hash matches.
- `Element`: new `IsMoltenMetal`, `HasTransitionUp`; descriptions built with pooled `KleiStringBuilder`.
- `Game.UnsafeSim200ms` calls `GeothermalVent.ProcessEmittedMass()` after `StepTheSim`.
- `SimMessages.cs` and `PrimaryElement.cs` show larger diffs (253 and 84 lines) that were not reviewed line by line beyond the members listed above.

## Not investigated

- SimDLL internals (threading, message queue semantics, exact latency between a `SimMessages` call and its visible effect), maximum element count.
- `CellEventLogger` event catalogue and which event to use for which change.
- Disease simulation details beyond "Germs in the native sim" (how the sim combines element, temperature and pressure
  half-lives; diffusion), radiation rules.
- `World.UpdateCellInfo` and `GameScenePartitioner` cell-change layers (see entity-model.md).
- Backwall: how the native side stores and renders it, whether it is active without the Aquatic DLC, digging it (see "Natural backwall" below for what the C# side shows).

## Natural backwall

The background rock of a cell is per-cell sim data, not an object. [code: AC/BackwallManager.cs, AC/SimMessages.cs SetBackwallData]

- Read: `BackwallManager.At(cell)` gives `Element` (null when the index is `ushort.MaxValue`), `Mass`, `Temperature`; `BackwallManager.HasBackwall(cell)` is true when that element is solid. The arrays are pointers into the sim's frame data, refreshed by `BackwallManager.UpdateFromSim` each sim frame and null after `Clear()`: read them on the main thread, in a loaded game.
- Write: `SimMessages.SetBackwallData(cell, elementIdx, mass, temperature)`. Vacuum with mass 0 removes it. This is what the sandbox tools use, and the only write call.
- The backwall has its own temperature and changes state: when the sim reports a cell past the element's `highTemp`/`lowTemp`, `UpdateFromSim` rewrites the backwall to the transition element if that is solid, otherwise removes it and adds the new element to the cell (`AddRemoveSubstance`, `OreMelted` event), and spawns any secondary ore.
- A "buildable backwall" is therefore a building that only exists as a construction order: in the finished building's `OnSpawn`, call `SetBackwallData` with the build material's `PrimaryElement` (element idx, mass, temperature) and destroy the object. Nothing of the mod is left in the save. [written in the test mod project 2026-11-17; ran in game 2026-11-18 on U60-763612, harness test `BackwallBuildTest.cs`]
- Drawing: `GroundRenderer` draws the natural backwall with the element's own terrain material. Per solid element it
  clones `element.substance.material` four times (opaque, alpha, backwall, backwall-alpha); the backwall copies differ
  only in render queue (`RenderQueues.NaturalBackwall`), `_AlphaTestMap` and `_IsBackwallEdge`. There is no separate
  backwall texture. The terrain materials (`matSandStone`, ...) keep the rock image in `_MainTex` (also `_NormalNoise`,
  `_ShineMask`); the textures are 1024 square DXT1 with mips (some 2048), named e.g. `sand_stone`, `sedimentary_rock`,
  `granite`, and are not readable from script (PITFALLS #97). `rendering.BackWall` (a `Texture2DArray` on a material)
  is a different, unrelated object. [code: AC/GroundRenderer.cs ~600-696; asset names and sizes read from
  sharedassets0.assets headers]

## Falling solids (sand, regolith, snow...)

[code: AC/UnstableGroundManager.cs, AC/Game.cs StepTheSim, AC/Comet.cs; checked identical in 763612; read for the test mod
FallingSand, which ran in game on 2026-11-18]
- Start of a fall: the sim reports a `Sim.UnstableCellInfo` (fallingInfo 0 = StartedFalling); `Game.StepTheSim` calls
  `World.Instance.GetComponent<UnstableGroundManager>().Spawn(cell, element, mass, temp, diseaseIdx, diseaseCount)`.
  The cell is already empty in the sim. `Spawn` appends a pooled GameObject (with `UnstableGround` data) to the private
  `fallingObjects` list and adds it to `GameComps.Gravities`; a second pooled object plays the "sandPuff". The only other
  caller is `Comet.DepositTiles` (meteor tiles of an unstable element fall as such objects).
- Landing: `UnstableGroundManager.Update` (every frame, all falling objects) lands an object when the cell below is
  invalid, solid or has `Grid.Properties & 4`. It adds the cell to `pendingCells`, sends
  `SimMessages.AddRemoveSubstance(cell, ..., do_vertical_solid_displacement: true, callback)`, triggers -975551167
  (unstable-ground impact) on colliders in the 3x3 above, then `ReleaseGO(go)`. No event is raised for the landing
  itself; the private `ReleaseGO` is the hook point, but it is also called by `ClearCell` (sandbox/debug clearing) and
  by the pool's release when a puff ends. The solid appears in `Grid` only a sim step later.
- Falling objects are serialized (`serializedInfo`) and recreated by `SpawnOld` on load.
- Dig errands on falling material: duplicants-brains-chores.md "Dig errands and falling material"; placing a dig from
  code: PITFALLS #172.

## Entombed items and undiggable cells

[code: AC/Pickupable.cs 630-740 and 1147-1189, AC/EntombedItemManager.cs, AC/EntombedItemVisualizer.cs,
AC/WorldGenSpawner.cs 12-143, AC/GravityComponents.cs 48-157, AC/Diggable.cs, AC/ElementLoader.cs 374, AC/Comet.cs
270-328, FP/CellChangeMonitor.cs 328-369; StreamingAssets/elements/solid.yaml; U60-763796; read for the test mod's UnburyItems,
compiled 2026-11-20, not yet run in game]
- `Pickupable.TryToOffsetIfBuried` (from `OnSpawn`, the item's `solidChangedLayer` partitioner callback, and a worker
  starting on it) pushes an item out only of a **built tile** (`Solid && Foundation`) or a cell with any sim property
  (`Grid.Properties != 0`: doors, SimCellOccupier, MakeBaseSolid ...), to the first non-solid cell of up, down, right,
  left, diagonals (no world check). Natural rock never pushes: `HandleSolidCell` sets `IsEntombed` (`GameTags.Entombed`,
  unselectable). `OnCellChange` calls `HandleSolidCell` too; during it `cachedCell` is still the cell the item left.
- Three forms of a buried item: (1) a solid `ElementChunk` (ore, debris) is queued to `EntombedItemManager`, which on its
  next `Sim33ms` destroys it and keeps a `[Serialize]` data row (cell, element, mass, temperature, disease) - or adds the
  mass to the cell if it is the same element and fits; rows spawn back (`SpawnResource` at `CellToPosCCC(cell, Ore)`)
  only when the cell stops being solid (`World.OnSolidChanged`, or at load); (2) any other item (egg, seed, food,
  artifact, corpse) stays a live object, tagged Entombed; (3) a worldgen pickupable whose cell is solid when it would
  spawn stays an unspawned `WorldGenSpawner.Spawnable` with a solid-changed partitioner entry. All three show the
  ref-counted `EntombedItemVisualizer` bubble.
- Undiggable = `hardness == 255` (`Diggable` cancels, refuses and gives `float.MaxValue` dig time). In the base game only
  Unobtanium (Neutronium) has it, and it is the only solid with `strength: 0`, i.e. `Element.State.Unbreakable`.
  `Sim.Cell.Properties.Unbreakable` (8) is a different thing: a per-cell flag set by buildings.
- Falling never buries an item: `GravityComponents` steps at dt 2/60 with `maxVelocity` 28 (Tuning.json), under a cell
  per step, and lands an item on top of the solid cell under its new bottom point. That test comes before the side
  checks, so an item moving **sideways** into a wall is "landed" on top of the wall cell it entered, still inside the
  wall column: inside the wall when the wall is taller than one cell (code reading, not seen in game). Meteor ore is
  spawned up to ~1.3 cells from the impact point with velocity, which can be inside a wall.
- Asteroid borders: `WorldGen.DrawWorldBorder` paints Unobtanium 10 +/- 6 cells thick (worldgen/defaults.yaml
  `WorldBorderThickness`, `WorldBorderRange`) inside each world's rectangle, so border cells carry that world's
  `Grid.WorldIdx`. Rocket interiors have no Neutronium cells (vacuum region, `RocketWallTile` walls are built tiles).
- `Grid.WorldIdx` is 255 everywhere until `ClusterManager.InitializeWorldGrid` near the end of `SaveLoader.Load`, after
  objects were deserialized: a same-world test made during load must reject 255.
- A `SetPosition` inside a cell-change handler raises the next cell change on the next frame (`CellChangeMonitor` swaps
  its pending set before dispatching), not re-entrantly.

## Sources

- Decompile (U60): `AC/Sim.cs`, `AC/SimMessages.cs`, `AC/Game.cs` (StepTheSim, UnsafeSim200ms), `AC/Grid.cs`, `AC/Element.cs`, `AC/ElementLoader.cs`, `AC/SimHashes.cs`, `AC/PrimaryElement.cs`, `AC/Assets.cs` (SubstanceListHookup), `AC/SaveLoader.cs` (OnSpawn), `AC/KMod/Mod.cs` (AddDirectory), `FP/Klei/FileSystem.cs`, `AC/Door.cs`.
- Install: `StreamingAssets/elements/*.yaml` (scanned).
- Decompile location: `<refs>\game-src-u60-763796\` (AC = Assembly-CSharp, FP = Assembly-CSharp-firstpass); line numbers re-checked there 2026-11-26.
- Reports (retired research project, not kept; the facts used are above): `FINDINGS.md` §2, §3, §5 "Native sim boundary", §6 (744825); its SimDLL symbol dump and `FrameSync` disassembly (regenerate from the shipped `SimDLL.pdb`); `mod-perf-port.md` (U60-764025).
