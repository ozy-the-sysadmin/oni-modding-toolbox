# Power and Automation

Build: U60-763325 (public_testing, buildid 26714353). Verified: 2026-11-17; switches and toggle errands added the same day from the test mod work (code read); the test mod features built on them (InstantSwitchToggle, RefuelWhenDisabled) ran in game on 2026-11-18 (U60-763612). 2026-11-18 evening: Power Banks (the test mod's RoverRecharge, batch 7; dischargers in a rocket interior measured). 2026-11-19: generator output modifiers and the Manual Generator, battery leak values, `SendSignal` events and output ports on vanilla buildings (the test mod's AthleticGenerator, IncubatorSignal, MoreRooms findings; code read; AthleticGenerator and IncubatorSignal ran in game in batch 10, the Manual Generator's errand measured in batch 11a). Confidence: high (circuit tick, consumer/generator wiring, logic ports and events), medium (batteries/transformers detail, ribbons).
Read this when: a building must use or make power, store energy, or have automation (logic) input/output ports, or code must react to a logic signal.
Related: storage-conduits-conveyor.md, db-configs-and-buildings.md, entity-model.md, state-machines.md, frame-loop-and-scheduler.md, performance-and-threading.md, worlds-clusters-dlc.md.

## Summary

- Power input: set `BuildingDef.RequiresPowerInput = true`, `EnergyConsumptionWhenActive` (W) and `PowerInputOffset`. `BuildingLoader` adds `EnergyConsumer` and `RequireInputs`. Because `AddLogicPowerPort` defaults to true, it also adds a logic input port at (0,0) plus a `LogicOperationalController`.
- A consumer draws power only while `Operational.IsActive`. `EnergyConsumer.WattsUsed => operational.IsActive ? BaseWattageRating : 0`. Your building must call `operational.SetActive(true)` while it works; many vanilla buildings do this through state machines.
- `EnergyConsumer` sets the `Operational` requirement flag `powered` (`EnergyConsumer.PoweredFlag`). An unpowered building is not operational. After a brownout there is a 6 s lockout (`circuitOverloadTime = 6f`).
- Generator: add a `Generator` subclass (usually `EnergyGenerator` with a `Formula`) and set `GeneratorWattageRating`, `GeneratorBaseCapacity`, `RequiresPowerOutput = true` and `PowerOutputOffset`. Produce energy with `GenerateJoules(WattageRating * dt)` inside `EnergySim200ms(float dt)`.
- Power tick order, every 200 ms of game time at the end of `Game.StepTheSim`: `CircuitManager.Sim200msFirst` (rebuild if dirty), then `EnergySim.EnergySim200ms` (every generator, manual generator, battery and consumer `EnergySim200ms(dt)`), then `CircuitManager.Sim200msLast` (distribute joules, charge batteries, overload check). All main thread.
- Logic ports: set `BuildingDef.LogicInputPorts` / `LogicOutputPorts` to lists of `LogicPorts.Port` (use `LogicPorts.Port.InputPort(...)`/`OutputPort(...)`). `GeneratedBuildings.InitializeLogicPorts` copies them into a `LogicPorts` component.
- React to input: subscribe to `GameHashes.LogicEvent` (-801688580). The data is a pooled `LogicValueChanged { portID, newValue, prevValue }` and is **released right after the trigger**, so do not keep it. Test bit 0 with `LogicCircuitNetwork.IsBitActive(0, value)`.
- Send output: `GetComponent<LogicPorts>().SendSignal(portId, value)`. The wire network picks it up on the next logic clock tick.
- The logic clock is not a sim bucket. `LogicCircuitManager.RenderEveryTick(Time.deltaTime)` runs from `Game.Update` every rendered frame and propagates every `ClockTickInterval = 0.1f` of accumulated time (several ticks in one frame if needed). It does not tick while paused. Handlers run on the main thread, before that frame's sim sub-ticks.

## Power: objects and files

| Object | File | Role |
|---|---|---|
| `Game.Instance.circuitManager` | `AC/CircuitManager.cs` | per-circuit lists, distribution, queries |
| `Game.Instance.energySim` | `AC/EnergySim.cs` | sets of generators, manual generators, batteries, consumers; calls their `EnergySim200ms` |
| `Game.Instance.electricalConduitSystem` | `UtilityNetworkManager<ElectricalUtilityNetwork, Wire>` (`AC/UtilityNetworkManager.cs`) | wire topology; circuit id = network id |
| `EnergyConsumer` | `AC/EnergyConsumer.cs` | `IEnergyConsumer`, draws `WattsUsed` |
| `Generator` (+ `EnergyGenerator`, `SolarPanel`, `SteamTurbine`, `PowerTransformer`, `DevGenerator`, `ModuleGenerator`, ...) | `AC/Generator.cs`, `AC/EnergyGenerator.cs` | `IEnergyProducer`, holds `JoulesAvailable` up to `Capacity` |
| `ManualGenerator` | `AC/ManualGenerator.cs` | hamster wheel; a `RemoteWorkable`, registered separately with EnergySim |
| `Battery` (+ `BatterySmart`, `ModuleBattery`) | `AC/Battery.cs` | both consumer and producer; `capacity`, `chargeWattage`, `joulesLostPerSecond` |
| `PowerTransformer` | `AC/PowerTransformer.cs` | a `Generator` on its output circuit paired with a `Battery` (`battery.powerTransformer`) on its input circuit |
| `Wire` | `AC/Wire.cs` | `MaxWattageRating` (enum `Wire.WattageRating`) |
| `WireUtilityNetworkLink` | `AC/WireUtilityNetworkLink.cs` | wire bridges; grouped per rating in `CircuitInfo.bridgeGroups` |

`Wire.WattageRating` enum: `Max500, Max1000, Max2000, Max20000, Max50000, Max4000, NumRatings`. **`Max4000` comes after `Max50000`**, so do not compare ratings by enum order. Use `Wire.GetMaxWattageAsFloat(rating)`.

### BuildingDef fields (power)

| Field | Use |
|---|---|
| `RequiresPowerInput` | adds `EnergyConsumer`, `RequireInputs(power)`, and (if `AddLogicPowerPort`) the logic port and `LogicOperationalController` |
| `EnergyConsumptionWhenActive` | watts; becomes `EnergyConsumer.BaseWattageRating` in `OnPrefabInit` |
| `PowerInputOffset` / `PowerOutputOffset` | cell offsets (rotated with the building) for the wire connection; batteries use the input cell |
| `AddLogicPowerPort` | default true; set false if you do not want the automatic logic input |
| `RequiresPowerOutput` | marks a power output connection (generators, batteries) |
| `GeneratorWattageRating`, `GeneratorBaseCapacity` | `Generator.WattageRating = def.GeneratorWattageRating * Efficiency` (`Efficiency` from the `GeneratorOutput` attribute); capacity doubles for refined-metal builds (`Generator.CalculateCapacity`) |
| `ExhaustKilowattsWhenActive`, `SelfHeatKilowattsWhenActive` | heat while active (not power, but set alongside it) |

### Distribution algorithm (`CircuitManager.Sim200msLast`, verified)

1. It only runs when its own accumulator reaches 0.2 s.
2. For each circuit:
   - Sort batteries by `JoulesAvailable`, and collect generators with `JoulesAvailable > 0`.
   - The circuit "has power" if any generator, output transformer or battery has joules.
   - Consumers are sorted by `WattsNeededWhenActive`, smallest first (sorted in `Rebuild`). For each one, `WattsUsed * 0.2` joules are taken from active generators, then output transformers, then batteries (`PowerFromBatteries` spreads the draw across the powered batteries).
   - Each consumer then gets `SetConnectionStatus(Powered | Unpowered)`. A circuit with no source but with generators gives `Unpowered`; a circuit with neither gives `NotConnected`.
3. Leftover generator joules charge input transformers, then batteries (`ChargeBatteries`, limited by each battery's `ChargeCapacity = chargeWattage * dt`). Batteries then charge input transformers.
4. `CheckCircuitOverloaded(0.2f, id, wattsUsed)` updates wire overload timers through `ElectricalUtilityNetwork.UpdateOverloadTime` (which damages wires after sustained overload).

`CircuitManager.Refresh` (called by `Sim200msFirst` and by `RenderEveryTick`, which `Game.Update` calls every frame) runs `electricalConduitSystem.Update()` and `Rebuild()` only when the wire network or the manager is dirty. Building or removing wires or consumers rebuilds the circuit lists on the next frame.

Useful queries (all take `ushort circuitID`; `ushort.MaxValue` = `CircuitManager.INVALID_ID` = not connected): `GetCircuitID(int cell)`, `GetCircuitID(ICircuitConnected)`, `GetWattsUsedByCircuit`, `GetWattsNeededWhenActive`, `GetWattsGeneratedByCircuit`, `GetPotentialWattsGeneratedByCircuit`, `GetJoulesAvailableOnCircuit`, `GetGeneratorsOnCircuit`, `GetConsumersOnCircuit`, `GetBatteriesOnCircuit`, `GetTransformersOnCircuit`, `GetMinBatteryPercentFullOnCircuit`, `HasBatteries`, `HasGenerators`, `HasConsumers`, `GetMaxSafeWattageForCircuit`.

### Consumers (`EnergyConsumer`)

- `OnSpawn`: `PowerCell = building.GetPowerInputCell()`, then `circuitManager.Connect(this)` and `energySim.AddEnergyConsumer(this)`. `OnCleanUp` reverses this.
- `EnergySim200ms(dt)` refreshes `CircuitID`. If not connected, it clears `IsPowered`.
- `SetConnectionStatus`:
  - `NotConnected` gives `IsPowered = false`.
  - `Unpowered` while powered gives `IsPowered = false`, `circuitOverloadTime = 6`, plus the "overdraw" sound.
  - `Powered` gives `IsPowered = true` only once `circuitOverloadTime <= 0`.
- `IsPowered` reads and writes `Operational` flag `PoweredFlag` ("powered", `Flag.Type.Requirement`).
- To change draw at runtime, set `BaseWattageRating`. `WattsNeededWhenActive` falls back to `def.EnergyConsumptionWhenActive` when `BaseWattageRating <= 0`.
- Variants: `NonEssentialEnergyConsumer`, `EnergyConsumerSelfSustaining` (subclasses; not studied in detail).
- Virtual circuits (Spaced Out rocket interiors): `ICircuitConnected.IsVirtual` / `VirtualCircuitKey`, and `UtilityNetworkManager.AddToVirtualNetworks`. `GetCircuitID(ICircuitConnected)` uses the virtual key when `IsVirtual` is set.

### Generators

- `Generator.OnSpawn` calls `energySim.AddGenerator(this)` and `PowerCell = building.GetPowerOutputCell()`. It **connects to the circuit only while the object has all `connectedTags`** (default `{ GameTags.Operational }`), re-checked on `TagsChanged`.
- `EnergySim200ms(dt)` (virtual) checks the connection status and sets `generatorConnectedFlag`. Subclasses add energy with `GenerateJoules(float joules, bool canOverPower = false)` (clamped to `Capacity`, reported to `ReportManager`). Other calls: `ApplyDeltaJoules`, `AssignJoulesAvailable`, `ResetJoules`, `ConsumeEnergy`.
- `EnergyGenerator` (`AC/EnergyGenerator.cs`):
  - `formula` = `EnergyGenerator.Formula { inputs: InputItem(tag, kg/s, maxStoredMass)[], outputs: OutputItem(SimHashes, kg/s, store, offset, minTemp)[] }`. `EnergyGenerator.CreateSimpleFormula(...)` builds one.
  - Each `EnergySim200ms`, if operational and some battery on the circuit is below `batteryRefillPercent` (or there are no batteries, or `ignoreBatteryRefillPercent`), it consumes the inputs from `Storage`, emits the outputs, calls `GenerateJoules(WattageRating * dt)` and `operational.SetActive(true)`. Otherwise `SetActive(false)`.
  - It pauses an attached `ManualDeliveryKG` when the batteries are full enough: `delivery.Pause(!needsRefill, ...)`. This is only evaluated inside `if (operational.IsOperational)`, so a generator that is switched off (Smart Battery signal, no wire) **keeps whatever pause state it had** and, because of `ManualDeliveryKG.operationalRequirement`, gets no fuel either way. A generator behind a Smart Battery therefore starts each run on what was left in it. To refuel it while off, lower the delivery's requirement to `Functional` and clear the pause while `!operational.IsOperational` (storage-deliveries-and-requesters.md, ManualDeliveryKG). [code: AC/EnergyGenerator.cs EnergySim200ms; fix used by the test mod's RefuelWhenDisabled, which ran in game 2026-11-18 (harness `RefuelFabTest.cs`)]

- **Changing one generator's output:** add an `AttributeModifier` on its `GeneratorOutput` attribute (percent,
  additive): `Generator.WattageRating = def.GeneratorWattageRating * max(1 + GeneratorOutput / 100, 0)`. Everything reads
  `WattageRating`: the generator's own joule production (Manual, Energy, Module, Reef, Turbine, the Steam Turbine cap),
  the `Wattage` status item, the power-overlay label, circuit totals and the details panel. The game does this itself for
  Staterpillar (`wildMod`, hungry modifier) and Tune Up (`PowerTinker` effect); `BaseWattageRating` stays the def value.
  [code: AC/Generator.cs:64-94, AC/Staterpillar.cs] (modifier rules: attributes-traits-skills-effects.md)
- `ManualGenerator` makes its power in `EnergySim200ms(dt)` (`GenerateJoules(WattageRating * dt)` while
  `operational.IsActive`), not in `OnWorkTick`, which only decides when to stop (battery full, no consumers) and gives
  Athletics experience; `OnStartWork` / `OnStopWork` / `OnCompleteWork` switch `SetActive`. Not tinkerable. Capacity
  `GeneratorBaseCapacity` = 400 J (refined metal does not apply: `OnSpawn` passes a null element); at 500 W it adds
  100 J per 200 ms tick, and what the circuit does not draw beyond 400 J is reported wasted. `Workable.StopWork` (hence
  `OnStopWork`) also runs after `CompleteWork` (`StandardWorker.CompleteWork` ends with `InternalStopWork`), so one
  postfix on `OnStopWork` sees every end of work. [code: AC/ManualGenerator.cs, AC/StandardWorker.cs:126-153, 281-306;
  read for the test mod's AthleticGenerator, which ran in game (batch 10)]
- Measured with a `GeneratorOutput` modifier from the runner's Athletics (batch 10): 440 W at Athletics 8, 500 W at 30
  (cap 25 %), 550 W at a 50 % cap, 400 W at cap 0 or negative Athletics; a Bionic at 16: 480 W. The circuit total
  (`CircuitManager.GetWattsGeneratedByCircuit`) and the Wattage status follow at once.
- The Generate Power errand (`WorkChore<ManualGenerator>(ChoreTypes.GeneratePower, this)`: Work shift, basic class, the
  building's priority; private field `chore`, also its `RemoteDockChore`) is created and cancelled in `EnergySim200ms`:
  created while the circuit has consumers and no batteries, or the emptiest battery is below `batteryRefillPercent`, and
  the generator is not already running; cancelled ("No refill needed") otherwise. So it exists only while nobody runs
  the wheel (seen: with both wheels busy no errand appeared, with one free a Work-shift Duplicant took it). The run ends
  when `OnWorkTick` returns true (batteries full, or no consumers without batteries); `OnCompleteWork` cancels `chore`
  whichever errand was done. It generates its wattage whatever the circuit draws. Each tick gives Athletics
  `ALL_DAY_EXPERIENCE`, plus Machinery (`MachinerySpeed` converter) and Technicals skill experience as a Workable; no
  effect, calorie or stamina cost. [code: AC/ManualGenerator.cs, AC/EnergySim.cs; seen: batch 11a]

### Batteries and transformers

- `Battery` implements both `IEnergyConsumer` and `IEnergyProducer`. It is registered in `CircuitManager` as a consumer, and `Rebuild` sorts it into `batteries` or (if `powerTransformer != null`) `inputTransformers`.
- `EnergySim200ms(dt)`: `ChargeCapacity = chargeWattage * dt`, then leak `joulesLostPerSecond * dt` (a plain, unsaved
  instance field: Battery 1.67, Jumbo 3.33, Smart 0.67 J/s; `ModuleBattery` and `BatterySmart` derive from `Battery`,
  transformers carry one with `powerTransformer` set; `ElectrobankDischarger` is a `Generator`) [code: AC/Battery.cs, configs]. `SetConnectionStatus` sets `Operational.SetActive(IsOperational && JoulesAvailable > 0)`.
- `PowerTransformer` is a `Generator` (counted as an output transformer on its output circuit). It uses its sibling `Battery` as storage on the input circuit. It sets the battery's `joulesLostPerSecond` to `3.3333333f` while not operational, 0 otherwise. The transformer sits on two circuits at once; this is why the project did not parallelise circuits (below).

### Power Banks (`Electrobank`, DLC3)

[code: AC/Electrobank.cs; read for the test mod's RoverRecharge, which ran in game on U60-763612]
- Every `Electrobank` holds 120 000 J (`static capacity`). Types: `Electrobank` (eco, rechargeable),
  `DisposableElectrobank_RawMetal`, `DisposableElectrobank_UraniumOre` (Spaced Out), `SelfChargingElectrobank` (atomic:
  +60 J/s for 90 000 s). An emptied rechargeable bank becomes `EmptyElectrobank` (`EmptyPortableBattery`);
  `RemovePower(j, dropWhenEmpty: true)` drops it out of its storage, a disposable one destroys itself. Banks have no
  `EntitySplitter`, so `Pickupable.Take(any amount)` returns the whole bank. DLC check:
  `Game.IsDlcActiveForCurrentSave(DlcManager.DLC3_ID)`. [reported for the recipes and the atomic rate]
- The dischargers and the charger can be built inside rocket interiors and work there (measured; rockets-and-cluster-map.md
  "Rocket interiors"). A new discharger has an empty bank filter and requests nothing until a bank type is ticked.
- Robots that run on banks (Flydo) and the Rover recharge use: robots-bionics-and-remote-work.md.
- Buildings that never draw although listed with a wattage: the Remote Worker Dock and Remote Controller never call
  `SetActive(true)`, so they use 0 W (measured); Bionic boosters cost 0 W in U60 (robots-bionics-and-remote-work.md).

## Automation (logic)

### Objects and files

| Object | File | Role |
|---|---|---|
| `Game.Instance.logicCircuitManager` | `AC/LogicCircuitManager.cs` | clock, propagation, bridge refresh, overload |
| `Game.Instance.logicCircuitSystem` | `UtilityNetworkManager<LogicCircuitNetwork, LogicWire>` | logic wire topology |
| `LogicCircuitNetwork` | `AC/LogicCircuitNetwork.cs` | per-network `senders`, `receivers`, `OutputValue` |
| `LogicPorts` | `AC/LogicPorts.cs` | building component holding `inputPortInfo` / `outputPortInfo` |
| `LogicEventSender` / `LogicEventHandler` | `AC/LogicEventSender.cs`, `AC/LogicEventHandler.cs` | internal per-port endpoint objects created by `LogicPorts.CreatePhysicalPorts` |
| `LogicValueChanged` | `AC/LogicValueChanged.cs` | event payload, `UnityEngine.Pool.ObjectPool` |
| `LogicOperationalController` | `AC/LogicOperationalController.cs` | standard "enable/disable building" input (`PORT_ID = "LogicOperational"`) |
| `LogicWire` | `AC/LogicWire.cs` | `MaxBitDepth`: `LogicWire.BitDepth { OneBit, FourBit, NumRatings }` |

### Clock and propagation (`LogicCircuitManager.Refresh`, verified)

- If the wire topology is dirty: `conduitSystem.Update()`, then `PropagateSignals(force_send_events: true)` (every receiver gets its current value), and the clock resets.
- Otherwise, if `SpeedControlScreen.Instance` is not paused: `elapsedTime += dt`; `while (elapsedTime > ClockTickInterval)` it calls `PropagateSignals(false)` and then `onLogicTick`. Every `BridgeRefreshInterval = 1f` it updates the bridge lists (half the networks per refresh, alternating even and odd ids).
- `PropagateSignals` first runs `UpdateLogicValue` on all networks: each sender's `LogicTick()`, then `OutputValue = OR of all senders' GetLogicValue()`. Then `SendLogicEvents` on all networks: only when `OutputValue != previousValue` (or forced), each receiver gets `ReceiveLogicEvent(outputValue)`.
- Several outputs on one network are **OR-ed** together.
- Overload: `GetBitsUsed()` returns 4 when `OutputValue > 1`, else 1. A network whose wires or bridges are 1-bit but carry a value > 1 builds up `timeOverloaded`. After 6 s, a random wire or bridge is damaged.
- `dt` is `Time.deltaTime`. The sim clamps its own `dt` to 0.2 s per frame (`Game.SimEveryTick`); the logic clock has no such clamp, so a long frame can run many logic ticks back-to-back `[code: AC/Game.cs Game.Update; AC/LogicCircuitManager.cs]`. Logic therefore keeps a 0.1 s game-time period only as far as `Time.deltaTime` follows game speed `[inferred]`.

### Port definition (`LogicPorts.Port`)

```csharp
// public static Port InputPort(HashedString id, CellOffset cell_offset, string description,
//     string activeDescription, string inactiveDescription, bool show_wire_missing_icon = false, bool display_custom_name = false)
// OutputPort / RibbonInputPort / RibbonOutputPort have the same parameters.
```

- `LogicPortSpriteType` enum: `Input, Output, ResetUpdate, ControlInput, RibbonInput, RibbonOutput`.
- `cellOffset` is relative to the building origin and rotated by `Rotatable`.
- `show_wire_missing_icon` (stored as `requiresConnection`) shows the `NoLogicWireConnected` status item while the port has no network.
- Descriptions are plain strings (pass `LocString`s from your STRINGS class; see strings-and-localisation.md).
- Defining ports in `CreateBuildingDef` is the normal route. `GeneratedBuildings.InitializeLogicPorts(go, def)` (`AC/GeneratedBuildings.cs`) runs for the complete, under-construction and preview prefabs (`AC/BuildingLoader.cs`). It does `go.AddOrGet<LogicPorts>()` and **overwrites** `inputPortInfo` (or `outputPortInfo`).
- Defining `LogicInputPorts` on a powered building therefore replaces the automatic power-port list. Vanilla powered buildings that want the enable/disable port put `LogicOperationalController.CreateSingleInputPortList(offset)` into their own list (for example `AC/GasPumpConfig.cs`, `AC/ElectrolyzerConfig.cs`) and also `go.AddOrGet<LogicOperationalController>()`.
- If you set `LogicInputPorts` without the `LogicOperational` port while the loader-added `LogicOperationalController` is still present, `GetPortCell` returns -1 for its port. What happens then was not tested `[inferred: include the port or set AddLogicPowerPort = false]`.
- `BuildingDef.AlwaysOperational = true` removes `Operational`, `BuildingEnabledButton` and `LogicPorts`. `GeneratedBuildings.MakeBuildingAlwaysOperational` warns if the def has logic ports.

### Runtime behaviour of `LogicPorts`

- On a complete building (`isPhysical`), `OnSpawn` calls `CreatePhysicalPorts()`. It creates one `LogicEventSender` per output and one `LogicEventHandler` per input and adds each to `logicCircuitSystem` as an endpoint (`AddToNetworks(cell, obj, is_endpoint: true)`).
  - Output values come back from the serialized `serializedOutputValues`, or are set to 0.
  - **Restoring an output value fires `LogicEvent` on the building during spawn** (prevValue is `-16`, `LogicCircuitNetwork.UNINITIALIZED_LOGIC_STATE`).
- Previews and under-construction prefabs only create visualizers (`LogicPortVisualizer`). A preview registers `IRenderEveryTick` to follow the cursor.
- `void SendSignal(HashedString port_id, int new_value)` sets the sender's value at once and fires `LogicEvent` on **this** building with that output port's id. Receivers on the network see it at the next clock tick. `LogicEventSender.SetValue` calls its change callback unconditionally, so `LogicEvent` fires **even when the value is unchanged**: compare with `GetOutputValue` first when polling. `GetOutputValue` throws while `outputPorts` is still null (before `CreatePhysicalPorts`); `SendSignal` creates the ports itself in that case (PITFALLS #219). [code: AC/LogicEventSender.cs, AC/LogicPorts.cs]
- **Adding an output port to a vanilla building:** a postfix on its `IBuildingConfig.CreateBuildingDef` that appends to `__result.LogicOutputPorts` is enough; `BuildingLoader` copies it into the complete, preview and under-construction prefabs and the placement overlap check covers it. It leaves the automatic enable input alone (`InitializeLogicPorts` overwrites `inputPortInfo` only when `LogicInputPorts` is set). Mod removed: `CreatePhysicalPorts` drops `serializedOutputValues` when the building has no output ports, so saves load cleanly. [code: AC/BuildingLoader.cs, AC/GeneratedBuildings.cs, AC/LogicPorts.cs; read for the test mod's IncubatorSignal, not run]
- `int GetInputValue(HashedString port_id)` returns the last received value (0 if none). `GetOutputValue`, `GetPortCell`, `IsPortConnected`, `GetConnectedWireBitDepth`, `TryGetPortAtCell`.
- When a receiver is disconnected from a network it gets `ReceiveLogicEvent(0)`, so an unplugged input reads 0. `LogicOperationalController.unNetworkedValue = 1` makes an unwired building default to enabled.
- U60 made `CreatePhysicalPorts(bool forceCreate = false)` and `DestroyPhysicalPorts()` public. `OnMove()` re-creates the ports for movable buildings.

### Reacting to an input in mod code

```csharp
public class MyLogicDoorThing : KMonoBehaviour
{
    public static readonly HashedString INPUT_PORT = "MyMod_Input";
    public static readonly HashedString OUTPUT_PORT = "MyMod_Output";

    [MyCmpGet] private LogicPorts ports;
    [MyCmpGet] private Operational operational;

    private static readonly Action<object, object> OnLogicHandler =
        (cmp, data) => ((MyLogicDoorThing)cmp).OnLogicValueChanged((LogicValueChanged)data);

    protected override void OnSpawn()
    {
        base.OnSpawn();
        Subscribe((int)GameHashes.LogicEvent, OnLogicHandler, this);
        Apply(ports.GetInputValue(INPUT_PORT));             // initial state
    }

    private void OnLogicValueChanged(LogicValueChanged e)    // pooled: copy fields, never store e
    {
        if (e.portID != INPUT_PORT) return;                  // also fires for our own output port
        Apply(e.newValue);
    }

    private void Apply(int value)
    {
        bool on = LogicCircuitNetwork.IsBitActive(0, value);
        operational.SetActive(on);
        ports.SendSignal(OUTPUT_PORT, on ? 1 : 0);           // propagates on next 0.1 s logic tick
    }
}

// In CreateBuildingDef:
// def.LogicInputPorts = new List<LogicPorts.Port> {
//     LogicPorts.Port.InputPort(MyLogicDoorThing.INPUT_PORT, new CellOffset(0, 0),
//         STRINGS.MYMOD.PORT_IN, STRINGS.MYMOD.PORT_IN_ACTIVE, STRINGS.MYMOD.PORT_IN_INACTIVE, true) };
// def.LogicOutputPorts = new List<LogicPorts.Port> {
//     LogicPorts.Port.OutputPort(MyLogicDoorThing.OUTPUT_PORT, new CellOffset(1, 0),
//         STRINGS.MYMOD.PORT_OUT, STRINGS.MYMOD.PORT_OUT_ACTIVE, STRINGS.MYMOD.PORT_OUT_INACTIVE) };
```

Vanilla sensor pattern: compute a bool in a sim update and call `SendSignal(PORT_ID, on ? 1 : 0)`, as `AC/LogicSwitch.cs` does (`PORT_ID = "LogicSwitch"`). Vanilla code compares the hash as an int literal (`Trigger(-801688580, ...)`); mod code can write `(int)GameHashes.LogicEvent`.

### Ribbons (4-bit)

- Ribbon wires have `LogicWire.BitDepth.FourBit`. Values are 0-15 (`LogicCircuitNetwork.VALID_LOGIC_SIGNAL_MASK = 15`). Helpers: `LogicCircuitNetwork.IsBitActive(int bit, int value)` and `GetBitValue(int bit, int value)`.
- Ribbon ports use `Port.RibbonInputPort`/`RibbonOutputPort` (sprite type only; the value is just an int).
- `LogicRibbonWriter` / `LogicRibbonReader` (`AC/LogicRibbonWriter.cs`, `AC/LogicRibbonReader.cs`) map one bit to and from a 1-bit network. `LogicRibbonBridge` and `LogicUtilityNetworkLink` (bridges, `bitDepth`) join networks; bridges are grouped by depth in `LogicCircuitManager.bridgeGroups`.
- Sending a value > 1 into a network containing 1-bit wire overloads and damages it (see Clock above).

## Switches and toggle errands

Read from U60 code for the test mod (InstantSwitchToggle); the mod's instant-toggle patch compiles and has not been run.
- **Power Switch, Signal Switch and Power Shutoff have no Duplicant errand.** `SwitchConfig` (`CircuitSwitch`) and
  `LogicSwitchConfig` (`LogicSwitch`) set `manuallyControlled = false`, and `OperationalControlledSwitch.OnPrefabInit`
  forces it false. With it false `Switch.OnSpawn` never subscribes `OnRefreshUserMenu`, so there is no "Turn On/Off"
  user-menu button; the player toggles them through `PlayerControlledToggleSideScreen` (`IPlayerControlledToggle`,
  instant while running, a pending request applied in the building's `Sim33ms` while paused; ui-screens-and-side-screens.md).
  The screen is hidden for a Power Shutoff whose logic port is wired (`OperationalControlledSwitch.IsLogicWired()`).
  [code: AC/SwitchConfig.cs, AC/LogicSwitchConfig.cs, AC/OperationalControlledSwitch.cs, AC/PlayerControlledToggleSideScreen.cs]
- **Who still queues a Toggle errand through `Toggleable`:** every `Switch` subclass left at the default
  `manuallyControlled = true`: `Gantry`, `ObjectDispenser` (Automatic Dispenser; both hide the button while automated),
  and, as a vanilla quirk, `LogicHammer` and `LogicClusterLocationSensor` (their configs never set it false). All other
  sensors set it false. Non-switch `IToggleHandler`s: `BuildingEnabledButton` (Disable Building, every building) and
  `ConnectionManager` (geothermal vent reconnect, `Toggleable` subclass `ToggleGeothermalVentConnection`).
  [code: AC/Switch.cs; grep of `manuallyControlled` in AC/*Config.cs]
- **Path of a switch's button:** `Switch.OnMinionToggle` (private, bound only as the user-menu delegate, so a safe
  prefix target) -> `Toggleable.Toggle(idx)` -> `QueueToggle` (a `WorkChore<Toggleable>` with `ChoreTypes.Toggle` and
  `BuildingStatusItems.PendingSwitchToggle`) or `CancelToggle` if one is queued; a second click cancels, and the button
  text does not show the pending state. On completion `Toggleable.OnCompleteWork` calls `IToggleHandler.HandleToggle()`;
  `Switch.HandleToggle` -> virtual `Toggle()` -> `SetState`, which updates the status item, fires `OnToggle` and
  refreshes the user menu. `DebugHandler.InstantBuildMode` skips the chore and calls `Toggle()` / `HandleToggle()`
  directly. Pending switch toggles are not saved (`Toggleable.targets` is not serialized); `BuildingEnabledButton` and
  `ConnectionManager` save their own `queuedToggle` and re-queue in `OnSpawn`. [code: AC/Switch.cs, AC/Toggleable.cs,
  AC/BuildingEnabledButton.cs]
- Manual Gas/Liquid Valves are not `Toggleable`: `Valve.ChangeFlow` makes its own `WorkChore<Valve>(ChoreTypes.Toggle)`
  and `UpdateFlow()` applies the flow and cancels it. Doors, GeoTuner and StorageTile also use `ChoreTypes.Toggle` with
  their own workables. [code: AC/Valve.cs]

## Tick summary: which callback runs when

| Callback | Rate | Thread | Called from |
|---|---|---|---|
| `ConduitFlow` / `SolidConduitFlow` updaters (`AddConduitUpdater`) | once per game-second (`dt = 1`) | main (network math on JobManager first) | `Game.StepTheSim`, see storage-conduits-conveyor.md |
| `Generator/Battery/EnergyConsumer/ManualGenerator.EnergySim200ms(dt)` | every 200 ms game time (`dt = 0.2`) | main | `EnergySim.EnergySim200ms` in `Game.StepTheSim` |
| `IEnergyConsumer.SetConnectionStatus` | every 200 ms | main | `CircuitManager.Sim200msLast` |
| circuit/wire rebuild (`CircuitManager.Refresh`) | every render frame when dirty | main | `Game.Update` -> `circuitManager.RenderEveryTick` |
| logic propagation, `LogicEvent` handlers, `ILogicEventSender.LogicTick`, `onLogicTick` | every 0.1 s of `Time.deltaTime`, checked each render frame; not while paused | main | `Game.Update` -> `logicCircuitManager.RenderEveryTick` (before `SimEveryTick`) |
| `RequireInputs.Sim200ms` | 200 ms bucket | main | `StateMachineUpdater` (ISim200ms) |
| `ElementConverter.ConvertMass` | 1000 ms bucket, load balanced | main | its state machine `Update(..., UpdateRate.SIM_1000ms, load_balance: true)` |

None of these can be called from a worker thread: they touch `Operational` flags, `Trigger`, status items, FMOD sounds, `ReportManager`, `Storage` and `SimMessages`. The project measured `EnergySim.EnergySim200ms` at 1.5% of wall time, about 1.1 ms per call `[measured: FINDINGS.md §4, 744825]`. The 200 ms step that includes `StepTheSim`, conduits and power was 2.99 ms per frame (12%) `[measured: FINDINGS.md §4, 744825]`.

## Why circuits and logic stay serial (project evidence)

- `CircuitManager.Sim200msLast` is serial per circuit through virtual calls. `EnergySim200ms` updates meters and sounds. Fast Track rejected parallel circuits because transformers sit on two grids and status changes trigger `GetComponent` and UI work `[FINDINGS.md §5, 744825]`.
- Logic "is driven by render frames with a 0.1 s clock and calls straight into building code" `[FINDINGS.md §5]`. Fast Track keeps circuits and logic on the main thread `[FINDINGS.md §6]`. Its `ENetOpts` option changed battery/transformer draw order and reporting, and its LogicUpdates option changed a detector signal, so the project dropped both as not exact `[reports/fasttrack-triage.md]`.
- A side-screen cost to know: once opened, `TimerSideScreen` / `LogicBitSelectorSideScreen` keep running `RenderEveryTick` while hidden `[reports/fasttrack-triage.md (SideScreenOpts), read in 744825 code]`.

## Recipe hooks: power + logic for a new building

```csharp
// CreateBuildingDef
def.RequiresPowerInput = true;
def.EnergyConsumptionWhenActive = 240f;
def.PowerInputOffset = new CellOffset(0, 0);
def.LogicInputPorts = LogicOperationalController.CreateSingleInputPortList(new CellOffset(0, 1));
// DoPostConfigureComplete
go.AddOrGet<LogicOperationalController>();   // turns bit 0 of the port into Operational flag "LogicOperational"
go.AddOrGet<EnergyConsumer>();               // loader adds it too; harmless
// at runtime: operational.SetActive(isWorking) to actually draw the 240 W
```

Generator variant: `def.GeneratorWattageRating = 800f; def.GeneratorBaseCapacity = 1000f; def.RequiresPowerOutput = true; def.PowerOutputOffset = ...;` plus `go.AddOrGet<EnergyGenerator>().formula = EnergyGenerator.CreateSimpleFormula(fuelTag, kgPerSec, maxStored)`, a `Storage` and usually a `ManualDeliveryKG`. Vanilla references: `AC/GeneratorConfig.cs`, `AC/HydrogenGeneratorConfig.cs`, `AC/BaseBatteryConfig.cs`.

## Changed in U60

Compared `CircuitManager`, `EnergyConsumer`, `Generator`, `Battery`, `Wire`, `EnergySim`, `LogicCircuitManager`, `LogicCircuitNetwork`, `LogicPorts`, `LogicEventSender/Handler`, `LogicValueChanged`, `LogicOperationalController`, `BuildingLoader`, `BuildingDef` against `AC@744825/`. Most line diffs come from the unoptimised U60 compile.

- No change found in the power distribution algorithm or the logic clock and propagation.
  - `LogicCircuitManager.PropagateSignals` and `Refresh` now loop `IList` by index instead of `foreach`.
  - `CircuitManager.GetWattsNeededWhenActive` now uses pooled `HashSetPool`/`DictionaryPool` instead of new collections.
- `IGameObjectEffectDescriptor`: `GetDescriptors` was replaced by `CollectDescriptors(GameObject, List<Descriptor>)` (old method is an obsolete default interface method). `EnergyConsumer`, `Battery` and `LogicPorts` changed accordingly. Patches on `EnergyConsumer.GetDescriptors`, `Battery.GetDescriptors` or `LogicPorts.GetDescriptors` break.
- `LogicPorts.CreatePhysicalPorts` and `DestroyPhysicalPorts` went from private to public. Port descriptors are memoized.
- Event handlers moved to `Action<object, object>` plus `Subscribe(hash, handler, this)` (old `IntraObjectHandler` overload still exists, see entity-model.md).
- `BuildingDef` gained `ResolveCustomResearchDescriptionString`, string-key caching, and foundation-check overloads with forbidden-tag parameters. The power, conduit and logic port fields are unchanged.

## Not investigated

- `ElectricalUtilityNetwork.UpdateOverloadTime` / `GetMaxSafeWattage` details (damage timing, bridge handling).
- `BatterySmart` logic output thresholds, `SolarPanel`/`SteamTurbine` specifics.
- Rocket virtual circuits beyond the `IsVirtual` flag (worlds-clusters-dlc.md, rockets-and-cluster-map.md).
- Logic gates internals (`LogicGate*`), `LogicRibbonReader/Writer` bit-selection details, timer and clock sensors, the overlay (`OverlayModes.Logic`).
- What happens when a `LogicOperationalController` has no matching port (see the inferred note above).
- Whether `Time.deltaTime` exactly follows game speed (Unity `timeScale`) in all speed modes.

## Sources

- Decompile (U60): `AC/CircuitManager.cs`, `AC/EnergySim.cs`, `AC/EnergyConsumer.cs`, `AC/Generator.cs`, `AC/EnergyGenerator.cs`, `AC/Battery.cs`, `AC/PowerTransformer.cs`, `AC/ManualGenerator.cs`, `AC/Wire.cs`, `AC/WireUtilityNetworkLink.cs`, `AC/IEnergyConsumer.cs`, `AC/IEnergyProducer.cs`, `AC/Operational.cs`, `AC/RequireInputs.cs`, `AC/LogicCircuitManager.cs`, `AC/LogicCircuitNetwork.cs`, `AC/LogicPorts.cs`, `AC/LogicEventSender.cs`, `AC/LogicEventHandler.cs`, `AC/LogicValueChanged.cs`, `AC/LogicPortSpriteType.cs`, `AC/LogicWire.cs`, `AC/LogicOperationalController.cs`, `AC/LogicSwitch.cs`, `AC/GeneratedBuildings.cs`, `AC/BuildingLoader.cs`, `AC/BuildingDef.cs`, `AC/Game.cs` (OnPrefabInit, Update, SimEveryTick, StepTheSim), `AC/GameHashes.cs`, `AC/GasPumpConfig.cs`, `AC/ElectrolyzerConfig.cs`, `AC/IGameObjectEffectDescriptor.cs`, `FP/KMonoBehaviour.cs`.
- Old build: `AC@744825/` same files.
- Project: `FINDINGS.md` §4, §5 "Other per-tick systems", §6; `reports/fasttrack-triage.md`; `reports/perf-mod-techniques.md` (drained-generator skip row).
