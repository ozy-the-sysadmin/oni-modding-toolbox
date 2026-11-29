# Rooms, Plants and Critters

Build: U60-763325 (public_testing, buildid 26714353). Verified: 2026-11-17; wrangling/delivery and critter enumeration added the same day from the test mod work (code read); the test mod's WrangleAndCarry and CritterInventory ran in game on 2026-11-18 (U60-763612). 2026-11-18 evening: "Room effects, bonuses and lifecycle" (the test mod's MoreRooms; stomp behaviour and legend order measured in game). 2026-11-19: Bionic upkeep room parts, wash stations, legend DLC filter (MoreRooms round 2, batch 9) and the Incubator (the test mod's IncubatorSignal findings, code read; measured in batch 10); later that day Pip planting (the test mod's PipPlantNotice, code read and run in game). Confidence: high (rooms, plant/critter templates), medium (state-machine internals not read in full).
Read this when: adding or patching a room type or room constraint, a plant (crop, seed, irrigation), or a critter (config, diet, chore table, baby/egg, ranching).
Related: entity-model.md, state-machines.md, db-configs-and-buildings.md, duplicants-brains-chores.md, navigation-and-pathing.md, attributes-traits-skills-effects.md, strings-and-localisation.md, performance-and-threading.md, worlds-clusters-dlc.md.

## Summary

- Rooms are found by `RoomProber` (`AC/RoomProber.cs`), owned by `Game.Instance.roomProber`, ticked as `ISim1000ms` (main thread). A flood fill bounded by Solid/Foundation cells and doors builds `CavityInfo`s; cavities of at most `maxRoomSize` cells (128, `StreamingAssets/Tuning.json`) get a `Room`.
- A room's type is chosen by `Db.Get().RoomTypes.GetRoomType(room)` (`AC/Database/RoomTypes.cs`): first type in registration order whose primary and additional `RoomConstraints.Constraint`s all pass and that is not ambiguous with another type.
- Add a room type with a Harmony postfix on the `Database.RoomTypes` constructor calling `__instance.Add(new RoomType(...))`. Buildings join rooms by tag: add a `RoomConstraints.ConstraintTags.*` tag (or your own tag) to the building's `KPrefabID`.
- Buildings react to room changes through `GameHashes.UpdateRoom` (144050788, payload `Room` or null). `RoomTracker` is the stock component for "requires/recommends room X".
- Plants: `EntityTemplates.ExtendEntityToBasicPlant(go, Crop.CropVal harvest, ...)` + optional `ExtendPlantToIrrigated` / `ExtendPlantToFertilizable` + `CreateAndRegisterSeedForPlant` + `CreateAndRegisterPreviewForPlant` (`AC/EntityTemplates.cs`). Growth is the `Maturity` amount driven by `Growing` (`AC/Growing.cs`).
- U60 changed the crop API: `Crop.CropVal` is now a class with a `products` list; the `string crop_id` overload of `ExtendEntityToBasicPlant` is `[Obsolete]`; `Crop.cropId` is gone (use `primaryCropId`). Old plant mods will not compile unchanged.
- Critters: `EntityTemplates.ExtendEntityToBasicCreature` -> build a `ChoreTable.Builder` -> `EntityTemplates.AddCreatureBrain` -> `ExtendEntityToWildCreature` -> base `Trait` -> diet (`CreatureCalorieMonitor.Def` + `SolidConsumerMonitor.Def`) -> `ExtendEntityToFertileCreature` (adult) or `ExtendEntityToBeingABaby` (baby). Follow `AC/HatchConfig.cs` or the U60 `AC/SquirrelAquaticConfig.cs`.
- Critter behaviour = monitor SM toggles a behaviour tag (`State.ToggleBehaviour`), the matching `*States` chore in the chore table requires that tag (`ChorePreconditions.CheckBehaviourPrecondition`) and ends with `BehaviourComplete(tag)`.
- Gate content by DLC with `IHasDlcRestrictions` on the config class (`GetRequiredDlcIds()` -> e.g. `DlcManager.EXPANSION1`, `DlcManager.DLC5`). Plant mutations and radiation thresholds only exist when `DlcManager.FeaturePlantMutationsEnabled()` (= Spaced Out active).

## Rooms: mechanism

### Data flow (all main thread)

| Step | Where | What |
|---|---|---|
| Dirtying | `RoomProber.SolidChangedEvent(cell, ignoreDoors)` (from `World.OnSolidChanged`), `OnBuildingsChanged` (global partitioner listener on `objectLayers[1]` Building and `[2]` Backwall) | adds cell to `solidChanges`, sets `dirty` |
| Tick | `RoomProber.Sim1000ms` | if `dirty`, `Refresh()` -> `RefreshModule.Run()` |
| Flood fill | `RefreshModule.BuildNewCavities` | `FloodFill.DepthTraverse` from dirty cells; boundary = `IsCavityBoundary(cell)`: `Grid.BuildMasks` has `Solid` or `Foundation`, or `Grid.HasDoor[cell]` |
| Contents | `AddRoomContentsToCavities` | for cavities `<= maxRoomSize`, reads `Grid.Objects[cell, 1]` (Building layer) else `[cell, 38]` (AttachableBuilding); adds `KPrefabID` with `GameTags.RoomProberBuilding` to `cavity.buildings`, with `GameTags.Plant` to `cavity.plants` |
| Rooms | `RefreshRooms` -> `CreateRoom` | `room.roomType = Db.Get().RoomTypes.GetRoomType(room)`; `AssignBuildingsToRoom` assigns `Assignable`s (not the primary building, not `GameTags.NotRoomAssignable`) to the room |
| Notify | `RefreshRooms` | `Trigger(UpdateRoom, room)` on every building/plant of dirty cavities; `Trigger(UpdateRoom)` (null) on entities of condemned cavities |

[code: AC/RoomProber.cs RefreshModule.Run, IsCavityBoundary, RefreshRooms]

- Doors split rooms (`Grid.HasDoor`). `SolidChangedEvent(cell)` ignores door cells by default.
- `BuildingConfigManager.RegisterBuilding` adds `GameTags.RoomProberBuilding` to every building template [code: AC/BuildingConfigManager.cs:80]. Non-building entities need that tag themselves to count (e.g. `EscapePodConfig`, `PropClothesHanger` pass it in `additionalTags`).
- Creatures and eggs are not found by the flood fill. `OvercrowdingMonitor.UpdateRegion` adds them to `cavity.creatures` / `cavity.eggs` / `fishes` and calls `roomProber.UpdateRoom(cavity)` when a critter changes cavity [code: AC/OvercrowdingMonitor.cs UpdateRegion]. `UpdateRoom` clears and re-creates the room, which re-runs `GetRoomType` and re-triggers `UpdateRoom` on all its buildings and plants [code: AC/RoomProber.cs UpdateRoom]. Many critters crossing doors therefore re-identify rooms often [inferred].
- Query API: `Game.Instance.roomProber.GetCavityForCell(cell)`, `GetRoomOfGameObject(go)`, `IsInRoomType(go, roomType)`; `Room.buildings`, `plants`, `creatures`, `otherEntities`, `cavity.NumCells`, `cavity.minX/maxX/minY/maxY`, `Room.GetPrimaryEntities()`, `GetOwners()`.
- `MingleCellTracker`, `PlantablePlot`, `RoomTracker`, `OvercrowdingMonitor` and others subscribe to `UpdateRoom`.

### Room type selection

`RoomType` (`AC/RoomType.cs`) ctor: `RoomType(string id, string name, string description, string tooltip, string effect, RoomTypeCategory category, RoomConstraints.Constraint primary_constraint, RoomConstraints.Constraint[] additional_constraints, RoomDetails.Detail[] display_details, int priority = 0, RoomType[] upgrade_paths = null, bool single_assignee = false, bool priority_building_use = false, string[] effects = null, int sortKey = 0)`.

- `isSatisfactory(room)` returns `primary_unsatisfied`, `primary_satisfied` (some additional constraint failed) or `all_satisfied`.
- `GetRoomType` iterates `resources` in insertion order, skips `Neutral`, takes the first `all_satisfied` type unless `HasAmbiguousRoomType` with any other type returns true. Ambiguity rules [code: AC/Database/RoomTypes.cs HasAmbiguousRoomType]:
  - both fully satisfied: the other wins if it has higher `priority` or is in this type's `upgrade_paths`; two equally
    ranked mod types both fully met: registration order decides (seen, batch 13: 32 tiles with two plain artworks and two
    Refrigerators are a Pantry (priority 1), not a Gallery (0); at 68 tiles Miscellaneous, past the Gallery's 64 maximum);
  - the other's primary at least satisfied and primary constraints differ: ambiguous (room becomes Neutral, "conflict") unless this type's primary constraint or one of its additional constraints lists the other's primary in `stomp_in_conflict`, or is that primary.
- `upgrade_paths` must reference already-created types (asserted in the ctor), so register the upgrade target first.
- `effects` are `Db.Get().effects` ids. They are applied only when some building code calls `roomType.TriggerRoomEffects(triggerer, effects)` with a triggerer that matches the primary constraint. Callers in U60: `Bed`, `ToiletWorkableUse`, `EatChore`, `ParkSign`, `OilChangerWorkableUse`, `GunkEmptierWorkable`, `DefragmentationZone`. A new room type with `effects` needs its own caller [code: grep TriggerRoomEffects].
- `single_assignee` / `priority_building_use` feed assignment and "room-priority" use; `category` is a `Db.Get().RoomTypeCategories` entry (`None, Food, Sleep, Recreation, Bathroom, Bionic (DLC3 only), Hospital, Industrial, Agricultural, Park, Science`) [code: AC/Database/RoomTypeCategories.cs].

Registered room types in U60 (in order): Neutral, PlumbedBathroom, Latrine, Private Bedroom (id has a space), Bedroom, Barracks, BanquetHall, GreatHall, MessHall, Kitchen, MassageClinic, Hospital, PowerPlant, Farm, CreaturePen, Laboratory, RecRoom, NatureReserve, Park. `MachineShop` is constructed but never `Add`ed, so it is not a live room type [code: AC/Database/RoomTypes.cs:239]. `RoomConstraints` defines `BIONICUPKEEP`, `BIONIC_LUBRICATION`, `BIONIC_GUNKEMPTIER` but no registered room type uses them in this build [code: grep].

### Constraints

`RoomConstraints.Constraint` (`AC/RoomConstraints.cs`): fields `name`, `description`, `times_required`, `Func<Room,bool> room_criteria`, `Func<KPrefabID,bool> building_criteria`, `creature_criteria` (unused by `isSatisfied`), `List<Constraint> stomp_in_conflict`. `isSatisfied` checks `room_criteria` first, then counts buildings **and plants** matching `building_criteria` until `times_required`.

Useful statics: `MINIMUM_SIZE_12/24/32`, `MAXIMUM_SIZE_64/96/120`, `CEILING_HEIGHT_4/6`, `NO_INDUSTRIAL_MACHINERY`, `NO_COTS`, `DECORATIVE_ITEM(_2)`, `REC_BUILDING`, `IS_BACKWALLED`, `WILDPLANT(S)`, `WILDANIMAL(S)`, `FARM_STATION`, `RANCH_STATION`. Tags live in `RoomConstraints.ConstraintTags` (`RecBuilding`, `IndustrialMachinery`, `FarmStationType`, `RanchStationType`, `Park`, `Decoration` = `GameTags.Decoration`, `SupportBuilding` (new), `MultiMinionDiningTableType` (new), ...). Label text for a tag: `STRINGS.ROOMS.CRITERIA.<TAG>.NAME` via `ConstraintTags.GetRoomConstraintLabelText`.

### Room effects, bonuses and lifecycle

Read in U60-763325 (game data from the installed 763612) for the test mod's MoreRooms; the mod's Workshop, Gallery and Private
Washroom ran in game on U60-763612 (batches 6-7).
- **Room effect values are data, not code.** `ModifierSet.modifiersFile` is a CSV `TextAsset` in
  `OxygenNotIncluded_Data/resources.assets` (header `Id,Type,Attribute,Value,Units,Multiplier,Duration,ShowInUI,Tier,
  Disabled,Notes,StompGroup,StompPriority,...`; Duration in cycles, x600 in `LoadEffects`); `ModifierSet.CreateRoomEffects()`
  is empty in U60 [code: AC/ModifierSet.cs:222; the CSV found by a raw search of the asset file, reported]. Section
  `### ROOMS` (Morale, flat): RoomLatrine +1 / RoomBathroom +2 (1.1 cycles, stomp group Bathroom); RoomMessHall +3 /
  RoomGreatHall +4 / RoomBanquetHall +6 (1.1, MessHall); RoomBarracks +1 / RoomBedroom +2 / RoomPrivateBedroom +3
  (1.1, Bedroom); RoomPark +3 / RoomNatureReserve +6 (0.4 cycles, Park, stomp priority 0 / 1). Yardsticks: Showered +3
  (0.9 cycles); Decor1..5 = +1/+3/+6/+9/+12. Measured durations: 240 s and 660 s. [reported: MoreRooms findings]
- Stomp groups decide which room effect a Duplicant keeps (`Effects.Add`, attributes-traits-skills-effects.md
  "Effects"): measured, a Gallery visit (Park group, priority 0) replaced RoomPark; with RoomNatureReserve (priority 1)
  present the Gallery effect was refused; Private Washroom (Bathroom group) replaced RoomBathroom.
- More `TriggerRoomEffects` details: `GunkEmptierWorkable` forces `timeRemaining = 1800` s on the result; the Gunk
  Extractor carries `ToiletType` and `FlushToiletType`, so it counts as a toilet for Latrine/Washroom [reported]. Park
  bonus: `RoomMonitor` (Duplicants, on `PathAdvanced`) calls `cavity.OnEnter(dupe)` on a room change, which triggers
  `GameHashes.ChangeRoom` with the Duplicant on every building of the cavity; `ParkSign` listens and triggers the effect.
- Room work bonuses: Laboratory +0.10 and light +0.15 in `Workable.GetEfficiencyMultiplier`; U60's support buildings
  (Workshop/Forge/Kitchen Tools: recipe time x0.85 for compatible fabricators, non-stacking; Research Archives +5 %
  research each, stacking): attributes-traits-skills-effects.md "Work efficiency boosts".
- **Ambiguity makes new room types dangerous to vanilla rooms:** a new type whose primary building also appears in a
  vanilla room turns that room "Conflicted" (see the rules above). A prefix on `RoomTypes.HasAmbiguousRoomType` that
  decides only the pairs involving mod types keeps vanilla rooms typed [technique used by the test mod's MoreRooms, ran in
  game].
- Rooms are not saved; `RoomProber` rebuilds them. `RoomProber.UpdateRoom(cavity)` re-types one room on demand (clears
  and re-creates it); safe from a main-thread options change for a list of cavities copied first (it edits `rooms`)
  [code: AC/RoomProber.cs:602].
- `CavityInfo.buildings` / `Room.buildings` hold only `GameTags.RoomProberBuilding` objects; to find every building in a
  room compare `roomProber.GetCavityForCell(Grid.PosToCell(go))` with the room's cavity.
- `Artable.RefreshDecorTag` (U60): an artwork carries `GameTags.Decoration` only once finished and calls
  `roomProber.TriggerBuildingChangedEvent` when that changes, so a room re-evaluates when a sculpture is completed
  [code: AC/Artable.cs:213-228].
- Codex and the Rooms overlay legend list every `Db.Get().RoomTypes` entry of a fixed category, sorted by `sortKey`
  (vanilla 1..19, 16 unused) with an unstable sort; equal keys come out in no fixed order and no integer lies between
  Washroom (2) and Barracks (3) (PITFALLS #194) [measured].
- Achievement "Get a Room" (`VarietyOfRooms`) needs a room of exactly each type now; an upgrade room hides its base type
  (the game's Private Bedroom already does this to Luxury Barracks) [reported].
- Cut content still in U60: `ROOMS.TYPES.PRIVATE_BATHROOM` and `BIONIC_UPKEEP` strings, the Bionic constraints above,
  category `Bionic` (DLC3 only) [reported]. `ROOMS.CRITERIA.BIONICUPKEEP` reads "Requires at least one Lubrication
  Station and one Gunk Extractor", but only the Lubrication Station (`OilChangerConfig`) carries
  `ConstraintTags.BionicUpkeepType`, and the `ROOMS.TYPES.BIONIC_UPKEEP` strings are empty. [code: STRINGS/ROOMS.cs,
  OilChangerConfig.cs, GunkEmptierConfig.cs]
- A room type whose primary building is the Lubrication Station gets its effects with no extra code:
  `OilChangerWorkableUse.OnStartWork` calls `roomType.TriggerRoomEffects(lubricationStation, worker)`. Bionic oil for
  scale: tank 200 kg, base drain 1/30 kg/s (10 cycles), refill below 20 %; "Fresh Oil" effect +3 morale (Crude Oil,
  Tallow) or +2 (Phyto Oil) and -1/60 or -1/120 stress per s for 4800 s. [code: AC/OilChangerWorkableUse.cs:32-38,
  AC/BionicOilMonitor.cs:161-195]
- Constraint inputs that surprise: an empty Flower Pot (`FlowerVase`) has no `GameTags.Decoration` (decor-item
  criterion false), a finished sculpture has [seen: batch 9]; a blank sculpture has not either (`PlantablePlot` and
  `Artable` remove the tag), a Crown Moulding keeps it (PITFALLS #225) [seen: batch 11a]; the Decontamination Shower carries `HandSanitizer` (15 s
  per use), so it counts wherever a wash station is counted [code: configs; seen]. Wash times: Wash Basin / Sink 5 s,
  Hand Sanitizer 1.8 s, Ore Scrubber 10.2 s, Shower 15 s; `HandSanitizer.Work` scales water and germs per tick by
  `dt / workTime`, so an efficiency boost shortens the wash without changing per-use totals. [code: AC/HandSanitizer.cs:186-215,
  AC/StandardWorker.cs:232]
- The Rooms overlay legend lists every `RoomType` with no DLC filter (`OverlayModes.Rooms.GetCustomLegendData`), so a
  DLC-only mod room shows in a save without that DLC unless the mod skips registering it. [code: AC/OverlayModes.cs]
- Safety check of new room types, measured (the test mod's MoreRooms round 2 on a full test colony, all DLCs): with the mod's
  types on (Locker Room, Gym, Bathhouse, Substation, Service Bay among them) every vanilla room-type count equalled the
  count with them off; only five Miscellaneous rooms changed type (Neutral 459 on / 464 off). [measured: batches 9, 13]
- `Assets.CreatePrefabs` calls `Db.Get()` (room types) before `LegacyModMain.Load` registers buildings [reported].

### Recipe: add a room type

```csharp
public static class MyRooms {
  public static RoomType Workshop;
  public static readonly Tag WorkbenchTag = TagManager.Create("MyWorkbench");
  public static readonly RoomConstraints.Constraint HAS_WORKBENCH = new RoomConstraints.Constraint(
      bc => bc.HasTag(WorkbenchTag), null, 1, "Workbench", "Requires a workbench");
}

[HarmonyPatch(typeof(Database.RoomTypes), MethodType.Constructor, typeof(ResourceSet))]
static class RoomTypes_Ctor_Patch {
  static void Postfix(Database.RoomTypes __instance) {
    MyRooms.Workshop = __instance.Add(new RoomType("MyWorkshop",
        "Workshop", "desc", "tooltip", "effect text",
        Db.Get().RoomTypeCategories.Industrial,
        MyRooms.HAS_WORKBENCH,
        new[] { RoomConstraints.MINIMUM_SIZE_12, RoomConstraints.MAXIMUM_SIZE_96 },
        new[] { RoomDetails.SIZE, RoomDetails.BUILDING_COUNT },
        priority: 1, sortKey: 30));
  }
}
// In the building config: go.GetComponent<KPrefabID>().AddTag(MyRooms.WorkbenchTag);
// Optional: var rt = go.AddOrGet<RoomTracker>(); rt.requiredRoomType = MyRooms.Workshop.Id;
//           rt.requirement = RoomTracker.Requirement.Recommended;   (do this after Db init, i.e. in ConfigureBuildingTemplate)
```

- `Db.Get().RoomTypeCategories` is constructed just before `RoomTypes` in `Db.Initialize` [code: AC/Db.cs:189-190], so it is available in the postfix.
- Use real `LocString`s (`STRINGS.ROOMS.TYPES.<ID>.NAME` etc.) for localisation; see strings-and-localisation.md.
- `RoomTracker.OnPrefabInit` asserts `requiredRoomType` is set and is not Neutral [code: AC/RoomTracker.cs OnPrefabInit].
- `RoomDetails.Detail` has two ctor forms: `(Func<Room,string>)` and a `KleiStringBuilder` appender form [code: AC/RoomDetails.cs].

## Plants

### Components added by `ExtendEntityToBasicPlant`

`ExtendEntityToBasicPlant(GameObject template, Crop.CropVal harvest, float temperature_lethal_low = 218.15f, float temperature_warning_low = 283.15f, float temperature_warning_high = 303.15f, float temperature_lethal_high = 398.15f, SimHashes[] safe_elements = null, bool pressure_sensitive = true, float pressure_lethal_low = 0f, float pressure_warning_low = 0.15f, bool can_drown = true, bool can_tinker = true, bool require_solid_tile = true, bool require_Backwall_Foundation = false, bool should_grow_old = true, float max_age = 2400f, float min_radiation = 0f, float max_radiation = 2200f, string baseTraitId = null, string baseTraitName = null)` [code: AC/EntityTemplates.cs:233].

- Always: tag `GameTags.Plant`, `EntombVulnerable`, `PressureVulnerable`, `WiltCondition`, `Prioritizable`, `Uprootable`, `Effects`, `PollinationVFXMonitor.Def`, `ReceptacleMonitor`, `Notifier`, `TemperatureVulnerable`, `OccupyArea` on `ObjectLayer.Building`; `UprootedMonitor` if `require_solid_tile`; `DrowningMonitor` if `can_drown`; farm `Tinkerable` if `can_tinker`.
- If `harvest != null`: asserts `baseTraitId`/`baseTraitName` non-null; adds `YieldFactor` attribute and `Maturity` amount; trait sets `Maturity.max = harvest.cropDuration / 600` (cycles) and `YieldFactor = 1`; `ConfigureCrop` (Crop component, re-applied per instance in `prefabInitFn`); `Growing` (`shouldGrowOld`, `maxAge`), `Harvestable`, `HarvestDesignatable`; overlay registration in `OverlayScreen.HarvestableIDs`.
- Spaced Out only (`DlcManager.FeaturePlantMutationsEnabled()`): `MinRadiationThreshold`/`MaxRadiationThreshold` attributes, `RadiationVulnerable.Def`, `MutantPlant` (+ symbol override controller).
- `require_Backwall_Foundation`: `ExtendPlantEntityToRequireBackwall` uses `BackwallManager.HasBackwall` and the backwall partitioner layer.

### Growth (`Growing`)

- `Growing` is a `StateMachineComponent` with states `growing.wild`, `growing.planted`, `stalled`, `grown.idle` [code: AC/Growing.cs States.InitializeStates].
- Rates: `GROWTH_RATE = 0.0016666667` (1 maturity per 600 s = per cycle), `WILD_GROWTH_RATE = 0.00041666668` (x0.25), applied as attribute modifiers on `Maturity.deltaAttribute` while in `planted` / `wild`. Wild vs planted comes from `ReceptacleMonitor` (`IsWildPlanted`).
- `growing -> stalled` on `GameHashes.Wilt` (if wilting) or `GameHashes.CropSleep` (if `CustomGrowStallCondition_IsStalled` returns true); back on `WiltRecover` / `CropWakeUp`. Ripeness checks are `Update(..., UpdateRate.SIM_4000ms)`.
- In `grown`, `OldAge` accumulates; at max age the plant self-harvests (`Harvestable.Harvest`) and resets maturity.
- Wilting is aggregated by `WiltCondition` from the vulnerabilities (temperature, pressure, entombed, drowning, irrigation, fertilization, light). There is no `CropSleepingMonitor` class in U60; light/dark requirements use `IlluminationVulnerable` (e.g. `SetPrefersDarkness()`) [code: grep].

### Crop (`Crop`, `Crop.CropVal`)

- `new Crop.CropVal(string crop_id, float crop_duration, int num_produced = 1, bool renewable = true)` or `new Crop.CropVal(List<ProductInfo> products, float cropDuration, bool renewable = true)` [code: AC/Crop.cs]. Convention in U60: each plant config holds `public static Crop.CropVal HARVEST`, and `TUNING.CROPS.CROP_TYPES` lists those fields. `CROP_TYPES` is only read by the obsolete string overload [code: grep CROP_TYPES].
- On harvest `Crop.SpawnConfiguredFruit` spawns each product with `quantity * YieldFactor`; `Crop.primaryCropId` = `products[0].cropId`.
- `CropVal` is no longer `[Serializable]`; it is configured per instance. `Crop.OnSpawn` logs an error if `cropVal` is null ("Use EntityTemplates.ConfigureCrop or EntityTemplates.ExtendEntityToBasicPlant").

### Irrigation and fertilization

- `ExtendPlantToIrrigated(go, PlantElementAbsorber.ConsumeInfo[] consume_info)` adds a `ManualDeliveryKG` per input (capacity 3 cycles, refill at 0.5 cycle, chore type `FarmFetch`) and `IrrigationMonitor.Def` (`wrongIrrigationTestTag = GameTags.Liquid`). `ExtendPlantToFertilizable` is the solid equivalent with `FertilizationMonitor.Def` [code: AC/EntityTemplates.cs:903-958]. `ConsumeInfo { tag, massConsumptionRate }` is kg/s.
- Consumption only happens when replanted: `IrrigationMonitor` starts in `wild`, moves on when a planter storage is set, and in `replanted.irrigated.absorbing` registers a `PlantElementAbsorber` with `Game.Instance.plantElementAbsorbers.Add(storage, consumedElements)` [code: AC/IrrigationMonitor.cs:386-431].
- `PlantElementAbsorbers.Sim200ms` runs inside `Game.StepTheSim` after the conduit managers, iterating every absorber and subtracting mass [code: AC/Game.cs:1322, AC/PlantElementAbsorbers.cs]. Measured: 2.7% of wall time, ~1.9 ms per call in the 744825 baseline colony [measured: FINDINGS.md §4, 744825].

### Seeds, previews, planting

- `CreateAndRegisterSeedForPlant(GameObject plant, IHasDlcRestrictions dlcRestrictions, SeedProducer.ProductionType productionType, string id, string name, string desc, KAnimFile anim, string initialAnim = "object", int numberOfSeeds = 1, List<Tag> additionalTags = null, SingleEntityReceptacle.ReceptacleDirection planterDirection = Top, Tag replantGroundTag = default, int sortOrder = 0, string domesticatedDescription = "", ...)` creates a loose pickupable seed with `PlantableSeed` (`PlantID = new Tag(plant.name)`), a compostable twin, tags `GameTags.Seed` and `PedestalDisplayable`, and adds/configures `SeedProducer` on the plant. `...AsFood` variant also makes it edible [code: AC/EntityTemplates.cs:986-1031].
- `additionalTags` is iterated without a null check: pass a list (e.g. `new List<Tag> { GameTags.CropSeed }`), never null [code: AC/EntityTemplates.cs:1004].
- `SeedProducer.ProductionType`: `Hidden, DigOnly, Harvest, Fruit, Sterile, Crop, HarvestOnly`.
- `CreateAndRegisterPreviewForPlant(seed, previewId, anim, initialAnim, width, height)` sets `PlantableSeed.PreviewID` (build-placement ghost).
- Planters are `PlantablePlot : SingleEntityReceptacle`. Back-wall seeds carry `GameTags.BackwallSeed` (`PlantableSeed.requireBackWallPlantable`).
- Branching plants use `PlantBranchGrower.Def` (`BRANCH_OFFSETS`, `MAX_BRANCH_COUNT`, `BRANCH_PREFAB_NAME`) on the trunk and `PlantBranch.Def` on branches [code: AC/PlantBranchGrower.cs, AC/PlantBranch.cs].
- Pip planting [code: AC/SeedPlantingStates.cs, AC/SeedPlantingMonitor.cs, AC/PlantableSeed.cs]: `SeedPlantingMonitor`
  (`WantsToPlantSeed`, next search after a random 60-300 s of `Time.time`) starts `SeedPlantingStates` for adult Pips
  and Cuddle Pips (`canPlantBackWall: false`) and DLC5's `SquirrelAquaticConfig` (`true`). The plant is made in private
  static `PlantComplete`, the **Exit** handler of `planting` (also on an early exit or teardown): `plot.ForceDeposit` on
  a `PlantablePlot`, else `PlantableSeed.TryPlant(allow_plant_from_storage: true)`, which `KInstantiate`s the plant;
  its `OnSpawn` and `Grid.Objects` entry come later, so to get the plant transpile that call in `TryPlant` (only caller:
  `PlantComplete`). Seen: a Pip planted within 3 s of `nextSearchTime = 0` [batch 11b].

### Recipe: add a plant (pattern of `AC/PrickleFlowerConfig.cs`)

```csharp
public class MyPlantConfig : IEntityConfig, IHasDlcRestrictions {
  public const string ID = "MyPlant", SEED_ID = "MyPlantSeed";
  public static Crop.CropVal HARVEST = new Crop.CropVal("MyFruit", 3600f, 1);   // 6 cycles
  public string[] GetRequiredDlcIds() => null;
  public string[] GetForbiddenDlcIds() => null;
  public string[] GetAnyRequiredDlcIds() => null;   // net48: see PITFALLS.md #8
  public GameObject CreatePrefab() {
    var go = EntityTemplates.CreatePlacedEntity(ID, "My Plant", "desc", 1f,
        Assets.GetAnim("my_plant_kanim"), "idle_empty", Grid.SceneLayer.BuildingFront, 1, 2,
        TUNING.DECOR.BONUS.TIER1);
    EntityTemplates.ExtendEntityToBasicPlant(go, HARVEST, 218.15f, 278.15f, 308.15f, 398.15f,
        new[] { SimHashes.Oxygen, SimHashes.CarbonDioxide },
        baseTraitId: ID + "Original", baseTraitName: "My Plant");
    EntityTemplates.ExtendPlantToIrrigated(go, new[] {
        new PlantElementAbsorber.ConsumeInfo { tag = GameTags.Water, massConsumptionRate = 1f / 60f } });
    go.AddOrGet<StandardCropPlant>();                 // anim driver for normal crops
    var seed = EntityTemplates.CreateAndRegisterSeedForPlant(go, this, SeedProducer.ProductionType.Harvest,
        SEED_ID, "My Seed", "desc", Assets.GetAnim("seed_my_plant_kanim"), "object", 1,
        new List<Tag> { GameTags.CropSeed });
    EntityTemplates.CreateAndRegisterPreviewForPlant(seed, ID + "_preview", Assets.GetAnim("my_plant_kanim"), "place", 1, 2);
    return go;
  }
  public void OnPrefabInit(GameObject inst) { }
  public void OnSpawn(GameObject inst) { }
  public string[] GetDlcIds() => null;   // net48: default member must be declared (CS8702), PITFALLS.md #8
}
```

- The fruit (`"MyFruit"`) must be its own registered prefab (usually an `IEntityConfig` with `ExtendEntityToFood`).
- `IEntityConfig` classes in a mod assembly are picked up by `EntityConfigManager.LoadGeneratedEntities`, sorted by `[EntityConfigOrder(n)]` (default 0, ascending) and skipped when `IHasDlcRestrictions` does not match the active DLCs [code: AC/EntityConfigManager.cs:42-89]. Mod loading details: mod-loading-and-packaging.md.

## Critters

### Template chain (adult, from `AC/HatchConfig.cs` / `AC/BaseHatchConfig.cs`)

1. `EntityTemplates.CreatePlacedEntity(id, name, desc, mass, anim, "idle_loop", Grid.SceneLayer.Creatures, 1, 1, decor)`.
2. `EntityTemplates.ExtendEntityToBasicCreature(bool isWarmBlooded, go, anim_filename, build_filename, symbol_override_prefix, FactionManager.FactionID faction, initialTraitID, NavGridName = "WalkerNavGrid1x1", NavType navType = Floor, max_probing_radius = 32, moveSpeed = 2f, onDeathDropID = "Meat", onDeathDropCount = 1f, drownVulnerable, entombVulnerable, warnLow, warnHigh, lethalLow, lethalHigh)`. Adds `GameTags.Creature`, `Modifiers` (initial trait, HitPoints, CritterTemperature), `Pickupable` (sortOrder from `TUNING.CREATURES.SORTING.CRITTER_ORDER[prefabId]` else -1), `Health.isCritter`, `FactionAlignment`, `Effects`, `CritterTemperatureMonitor.Def`, `DeathMonitor.Def`, `CreatureThoughtGraph.Def`, `AnimInterruptMonitor.Def`, `Butcherable` drops, and a `Navigator` with `updateProber = true` [code: AC/EntityTemplates.cs:515-616]. Warm-blooded adds `WarmBlooded` + `CreatureSimTemperatureTransfer`.
3. Species-specific components/defs: `Trappable`, `CreatureFallMonitor.Def`, `ThreatMonitor.Def`, `go.AddWeapon(...)`, `EntityTemplates.CreateAndRegisterBaggedCreature(go, must_stand_on_top_for_pickup, allow_mark_for_capture)`, a movement tag (`GameTags.Creatures.Walker`, `Swimmer`, ...).
4. `ChoreTable.Builder` (below) then `EntityTemplates.AddCreatureBrain(go, builder, GameTags.Creatures.Species.XSpecies, symbolPrefix)`: adds `CreatureBrain`, `ChoreConsumer` with the built table, tag `GameTags.CreatureBrain`, and calls `Game.BrainScheduler.PrioritizeBrain` on spawn [code: AC/EntityTemplates.cs:651-677].
5. `EntityTemplates.ExtendEntityToWildCreature(go, spaceRequiredPerCreature)`: `AgeMonitor`, `HappinessMonitor`, `WildnessMonitor` (wild/tame effects), `OvercrowdingMonitor.Def` (removed if space is 0), `FixedCapturableMonitor` [code: AC/EntityTemplates.cs:361-386]. Space tiers: `TUNING.CREATURES.SPACE_REQUIREMENTS.TIER1..4` = 4/8/12/16.
6. Base trait: `Db.Get().CreateTrait(BASE_TRAIT_ID, ...)` with modifiers on `Amounts.Calories.maxAttribute`, `Calories.deltaAttribute` (`-kcalPerCycle / 600`), `HitPoints.maxAttribute`, `Age.maxAttribute`. Pass the same id as `initialTraitID` in step 2.
7. Diet: build `Diet.Info(HashSet<Tag> consumed_tags, Tag produced_element, float calories_per_kg, float produced_conversion_rate = 1f, string disease_id = null, float disease_per_kg_produced = 0f, bool produce_solid_tile = false, FoodType food_type = EatSolid, ...)`, wrap in `new Diet(infos)` and set it on `CreatureCalorieMonitor.Def.diet` (+ `minConsumedCaloriesBeforePooping`) and `SolidConsumerMonitor.Def.diet`; see `BaseHatchConfig.SetupDiet` [code: AC/BaseHatchConfig.cs:158]. `FoodType`: `EatSolid, EatPlantDirectly, EatPlantStorage, EatPrey, EatButcheredPrey`. Gas/liquid eaters use other consumer monitors (e.g. `GasAndLiquidConsumerMonitor`).
8. Adult only: `EntityTemplates.ExtendEntityToFertileCreature(go, this as IHasDlcRestrictions, eggId, eggName, eggDesc, eggAnim, eggMass, babyId, fertilityCycles, incubationCycles, List<FertilityMonitor.BreedingChance> eggChances, eggSortOrder, is_ranchable = true, ...)`: creates and registers the egg via `EggConfig.CreateEgg` (`IncubationMonitor.Def`, egg-cracker recipe), sets `FertilityMonitor.Def`, adds `RanchableMonitor.Def` if ranchable [code: AC/EntityTemplates.cs:403-447].

Baby config: same base builder with `is_baby: true` (baby nav grid, baby-only chores), then `EntityTemplates.ExtendEntityToBeingABaby(go, adultId)`: removes `FertilityMonitor`, adds `BabyMonitor.Def` (`adultPrefab`, `adultThreshold = 5` by default), `IncubatorMonitor`, `CreatureSleepMonitor`, `CallAdultMonitor`, and copies the adult `Pickupable.sortOrder + 1` [code: AC/EntityTemplates.cs:462-478]. Mark the baby config `[EntityConfigOrder(n)]` higher than the adult (stock babies use 3; Hatch adult uses 1) because it reads `Assets.GetPrefab(adultId)`.

### Chore tables and behaviours

- `ChoreTable.Builder.Add(StateMachine.BaseDef def, bool condition = true, int forcePriority = -1)`; `PushInterruptGroup()` / `PopInterruptGroup()`; `CreateTable()` asserts groups are balanced [code: AC/ChoreTable.cs]. Entries earlier in the list get higher priority (10000 - 100 per entry); entries inside one interrupt group share an interrupt priority, so they cannot interrupt each other.
- Each entry becomes a `ChoreTableChore<SM, SMI>` created by `ChoreTable.Instance` when `ChoreConsumer` spawns [code: AC/ChoreConsumer.cs:186].
- Stock order (Hatch): `DeathStates, AnimInterruptStates, [ExitBurrow], GrowUpStates(baby), TrappedStates, IncubatingStates(baby), BaggedStates, FallStates, StunnedStates, DrowningStates, DebugGoToStates, FleeStates, AttackStates`, then interrupt group `{CreatureSleepStates, FixedCaptureStates, RanchedStates(adult), LayEggStates(adult), EatStates, DrinkMilkStates, PoopStates, CallAdultStates(baby), CritterCondoStates(adult), CritterEmoteStates(adult)}`, then `IdleStates` last.
- Behaviour contract [code: AC/GameStateMachine.cs:1209-1280, AC/EatStates.cs]:
  - a monitor (Def on the prefab) does `state.ToggleBehaviour(GameTags.Creatures.WantsToEat, smi => condition)`: adds the tag and registers a behaviour precondition on the `ChoreConsumer`;
  - the `*States.Instance` ctor adds `chore.AddPrecondition(ChorePreconditions.instance.CheckBehaviourPrecondition, GameTags.Creatures.WantsToEat)`;
  - the states SM ends with `.BehaviourComplete(tag)` (fires `GameHashes.BehaviourTagComplete`, then `GoTo(null)`).
  - Examples: `RanchableMonitor` -> `WantsToGetRanched`; `CreatureCalorieMonitor` -> `Poop`; `BabyMonitor` -> `GrowUpBehaviour`.
- To add a custom behaviour: write a monitor `GameStateMachine<..., Def>` with `ToggleBehaviour(myTag, ...)`, a states SM whose Instance ctor adds the precondition and which ends in `BehaviourComplete(myTag)`, add the monitor Def to the prefab and the states Def to the builder. State-machine basics: state-machines.md.
- `CreatureBrain` (`AC/CreatureBrain.cs`) only sets `CreaturePathFinderAbilities` (or robot abilities) and runs `Navigator.UpdateProbe()` in `onPreUpdate`. Unchanged in U60. `BrainScheduler` runs 5 critter brains per frame (1 dupe brain) [measured: FINDINGS.md §4, 744825; code read in reports/phase3-brains-build.md §1.1].

### Ranching, wildness, overcrowding, eggs

- Ranch stations: `RanchStation.Def` on the building (`IsCritterEligibleToBeRanchedCb`, `OnRanchCompleteCb`, `OnRanchWorkBegins`, `OnRanchWorkTick`, `WorkTime = 12`, `RequiresRoom = true`), tag `ConstraintTags.RanchStationType`, `RoomTracker` requiring `CreaturePen` [code: AC/RanchStation.cs, AC/RanchStationConfig.cs, AC/ShearingStationConfig.cs]. Critters need `RanchableMonitor.Def` and `RanchedStates.Def` in the chore table. Grooming applies the `"Ranched"` effect in `RanchStationConfig`.
- `WildnessMonitor` toggles `Wild<Prefab>` / `Tame<Prefab>` effects built in `ExtendEntityToWildCreature`; `WildnessMonitor.Instance.Tame()` exists in U60.
- `OvercrowdingMonitor` (SIM_1000ms, load balanced) sets tags `GameTags.Creatures.Overcrowded`, `Confined`, `Expecting` and effects `Overcrowded`, `Confined`, `FutureOvercrowded` from cavity size vs summed `spaceRequiredPerCreature`; `Burrowed`/`Digger` are immune to confinement; fish use `FishOvercrowdingMonitor` ponds [code: AC/OvercrowdingMonitor.cs].
- `IncubationMonitor` (egg): `incubating` checks `Transition(hatching_pre, IsReadyToHatch, UpdateRate.SIM_1000ms)` per egg; `hatching_pre` drops the egg from storage and plays the hatch anim [code: AC/IncubationMonitor.cs:141-147]. `Transition(root.hatching_pre)` was a ~7.9 ms once-per-game-second spike (2.2% of wall) in the baseline colony; the cost includes the GoTo work [measured: FINDINGS.md §4, 744825; reports/trackS-s1-analysis.md §1].
- **The Incubator's power only buys the lullaby.** An egg incubates at the same rate powered or not:
  `IncubationMonitor.incubating` toggles the "Incubating" effect (base rate) whenever the egg is not suppressed, and
  `isSuppressed = stored && incubator == null`, so an egg in an Incubator never is. The SM parameter `incubatorIsActive`
  is set in `UpdateIncubationState` but read by nothing. [code: AC/IncubationMonitor.cs]
- The lullaby is Effect `"EggSong"` ("Lullabied", 600 s, Incubation delta x(1+4), i.e. +400 %), added with
  `should_save: true` by `IncubationMonitor.Instance.ApplySongBuff()` (`HasSongBuff()` tests it); its timer runs down in
  `Effects.Sim1000ms` whatever the Incubator does, and losing power does not remove it. The `EggSing` errand:
  `EggIncubator.Sim1000ms -> UpdateChore()` creates a `WorkChore<EggIncubatorWorkable>` (15 s, needs
  `CanWrangleCreatures`) only while `operational.IsOperational && EggNeedsAttention()` (occupant with an
  `IncubationMonitor.Instance` and no EggSong), and cancels it otherwise. [code: AC/ModifierSet.cs ~267, AC/EggIncubator.cs,
  AC/EggIncubatorWorkable.cs]
- The Incubator (2x3) has its power input and automatic enable port both at offset (0,0); (1,0) is free. It draws its
  240 W only while occupied, and receives its egg only while operational (storage-deliveries-and-requesters.md
  "Receptacle deliveries"). [code: AC/SingleEntityReceptacle.cs; port offsets reported: IncubatorSignal findings]
- Measured unpowered: incubation 0.00833/s unsung, 0.0408/s lullabied (x5); a hatched baby stays inside (`InIncubator`,
  Deliverable) until something such as a Critter Drop-Off asks for it (still there after 60 s) [seen: batch 10].
- `RanchStation.Instance.FindRanchable` ("FindRanachable" bucket) is 1.2% of wall time in the same profile [measured: FINDINGS.md §4, 744825].

### Wrangling and delivery to a Critter Drop-Off

Read from U60 code for the test mod (WrangleAndCarry); the mod's "carry the critter at once" logic compiles and has not been run [code: AC/Baggable.cs, AC/Capturable.cs, AC/FixedCaptureChore.cs, AC/FishPickUpConfig.cs, AC/BaggedStates.cs, AC/FetchableMonitor.cs, AC/CreatureDeliveryPoint.cs, AC/BaggableCritterCapacityTracker.cs].
- Every wrangle ends in `Baggable.SetWrangled()` (adds `GameTags.Creatures.Bagged`, plays the bagged anim). Callers: `Capturable.OnCompleteWork(WorkerBase)` (Wrangle tool, and the land Critter Pick-Up through `FixedCaptureChore`'s `ToggleWork<Capturable>`); the `FixedCaptureChore` `precaptureanim` Exit lambda (Fish Pick-Up: `FishPickUpConfig` sets `preCaptureAnimName = "working_pst"`, so there is no `Capturable` work and no worker argument; the rancher is `chore.smi.sm.rancher`, the critter `chore.smi.sm.creature`); `Baggable.OnSpawn` (save load, egg incubator); `CargoBay`; `SpecialCargoBayClusterReceptacle`.
- Bagged is not fetchable. `GameTags.Creatures.Deliverable` is toggled by `BaggedStates.bagged` (the critter's own brain must pick its BaggedStates chore), `TrappedStates` and `IncubatingStates`, and `FetchableMonitor.IsFetchable` rejects any `GameTags.Creature` without it. After a wrangle there is a window, until the critter's next brain update, in which no fetch can target it; `Game.BrainScheduler.PrioritizeBrain(brain)` on the critter shortens it, as `Trappable` does (PITFALLS.md #108).
- `CreatureDeliveryPoint` (Critter Drop-Off) posts `FetchOrder2(ChoreTypes.CreatureFetch, filterTags, MatchCriteria.MatchID, requiredTag: GameTags.Creatures.Deliverable, ..., Operational.State.Operational)`, one open order at a time, up to `BaggableCritterCapacityTracker.creatureLimit - storedCreatureCount`. The capacity lives in `BaggableCritterCapacityTracker` (room cavity count, excluding Bagged and Trapped critters); `CreatureDeliveryPoint.creatureLimit` is `[Obsolete]` and migrated on load. `SpecialCargoBayClusterReceptacle` also uses `CreatureFetch`. How the fetch itself is chosen: duplicants-brains-chores.md "Fetching and sweeping".

### Enumerating critters

[code: AC/Components.cs, AC/Brain.cs, AC/CreatureBrain.cs, AC/WildnessMonitor.cs, AC/BabyMonitor.cs, AC/IncubationMonitor.cs, AC/ClusterUtil.cs]
- `Components.Brains` (`Cmps<Brain>`) holds every spawned brain: Duplicants' `MinionBrain` and every `CreatureBrain`. Robots (Sweepy, rovers, Flydo) also use `CreatureBrain` but carry `GameTags.Robot`. `Brain` registers in `OnSpawn`, unregisters in `OnCleanUp`; `Cmps<T>.Items` returns the internal list (no allocation; PITFALLS.md #55 for removal order).
- `CreatureBrain.species` is the species tag (all morphs share it); the morph is `KPrefabID.PrefabTag`.
- Wild: `WildnessMonitor` toggles `GameTags.Creatures.Wild` in its `wild` state (`wildness > 0`). A critter without a `WildnessMonitor.Def` never gets the tag, so "no Wild tag" alone does not mean tame.
- Baby -> adult: `prefab.GetDef<BabyMonitor.Def>().adultPrefab`; `GameTags` has no Baby tag.
- Eggs: `Components.IncubationMonitors` (registered on the SMI's root Enter/Exit); `smi.def.spawnedCreature` is the baby prefab. An egg has a Wildness amount that `IncubationMonitor.SpawnBaby` copies to the baby, so `Db.Get().Amounts.Wildness.Lookup(egg)` tells whether it will hatch tame.
- `ClusterUtil.GetMyWorldId` has overloads for `KMonoBehaviour`, `GameObject` and `StateMachine.Instance`.

### Status items

- Critter/plant status items are in `Db.Get().CreatureStatusItems` (`AC/Database/CreatureStatusItems.cs`), e.g. `Hungry`, `Growing`, `WiltingNonGrowing`. `new StatusItem("MyId", "CREATURES", icon, StatusItem.IconType.Info, NotificationType.Neutral, false, OverlayModes.None.ID)` reads `STRINGS.CREATURES.STATUSITEMS.MYID.NAME/TOOLTIP` [code: AC/StatusItem.cs:195]. Create custom ones after `Db` init and show them with `State.ToggleStatusItem` or `KSelectable.AddStatusItem`. Display: ui-screens-and-side-screens.md.

### Recipe: add a critter (skeleton)

```csharp
public class MyCritterConfig : IEntityConfig {
  public const string ID = "MyCritter", BABY_ID = "MyCritterBaby", EGG_ID = "MyCritterEgg", TRAIT = "MyCritterBaseTrait";
  public static GameObject Create(string id, string name, string anim, bool baby) {
    var go = EntityTemplates.CreatePlacedEntity(id, name, "desc", 100f, Assets.GetAnim(anim), "idle_loop",
        Grid.SceneLayer.Creatures, 1, 1, TUNING.DECOR.BONUS.TIER0);
    EntityTemplates.ExtendEntityToBasicCreature(false, go, anim, null, null, FactionManager.FactionID.Pest, TRAIT,
        baby ? "WalkerBabyNavGrid" : "WalkerNavGrid1x1", NavType.Floor, 32, 2f, "Meat", 1f, true, false,
        283.15f, 313.15f, 228.15f, 373.15f);
    go.AddOrGet<Trappable>(); go.AddOrGetDef<CreatureFallMonitor.Def>();
    EntityTemplates.CreateAndRegisterBaggedCreature(go, true, true);
    go.GetComponent<KPrefabID>().AddTag(GameTags.Creatures.Walker);
    var table = new ChoreTable.Builder().Add(new DeathStates.Def()).Add(new AnimInterruptStates.Def())
        .Add(new GrowUpStates.Def(), baby).Add(new TrappedStates.Def()).Add(new IncubatingStates.Def(), baby)
        .Add(new BaggedStates.Def()).Add(new FallStates.Def()).Add(new StunnedStates.Def())
        .Add(new DebugGoToStates.Def()).Add(new FleeStates.Def())
        .PushInterruptGroup().Add(new CreatureSleepStates.Def()).Add(new FixedCaptureStates.Def())
        .Add(new RanchedStates.Def(), !baby).Add(new LayEggStates.Def(), !baby).Add(new EatStates.Def())
        .Add(new CallAdultStates.Def(), baby).PopInterruptGroup().Add(new IdleStates.Def());
    EntityTemplates.AddCreatureBrain(go, table, GameTags.Creatures.Species.HatchSpecies /* or your own tag */, null);
    EntityTemplates.ExtendEntityToWildCreature(go, TUNING.CREATURES.SPACE_REQUIREMENTS.TIER2);
    var trait = Db.Get().CreateTrait(TRAIT, name, name, null, false, null, true, true);
    trait.Add(new AttributeModifier(Db.Get().Amounts.Calories.maxAttribute.Id, 1000000f, name));
    trait.Add(new AttributeModifier(Db.Get().Amounts.Calories.deltaAttribute.Id, -100000f / 600f, name));
    trait.Add(new AttributeModifier(Db.Get().Amounts.HitPoints.maxAttribute.Id, 25f, name));
    trait.Add(new AttributeModifier(Db.Get().Amounts.Age.maxAttribute.Id, 100f, name));
    var diet = new Diet(new Diet.Info(new HashSet<Tag> { SimHashes.Dirt.CreateTag() }, SimHashes.Clay.CreateTag(), 1000f, 0.5f));
    go.AddOrGetDef<CreatureCalorieMonitor.Def>().diet = diet;
    go.AddOrGetDef<SolidConsumerMonitor.Def>().diet = diet;
    return go;
  }
  public GameObject CreatePrefab() => EntityTemplates.ExtendEntityToFertileCreature(
      Create(ID, "My Critter", "my_critter_kanim", false), this as IHasDlcRestrictions, EGG_ID, "My Egg", "desc",
      "egg_my_critter_kanim", 2f, BABY_ID, 60f, 20f,
      new List<FertilityMonitor.BreedingChance> { new FertilityMonitor.BreedingChance { egg = EGG_ID.ToTag(), weight = 1f } }, 0);
  public void OnPrefabInit(GameObject inst) { }
  public void OnSpawn(GameObject inst) { }
  public string[] GetDlcIds() => null;   // net48: default member must be declared (CS8702), PITFALLS.md #8
}
[EntityConfigOrder(3)]
public class MyCritterBabyConfig : IEntityConfig {
  public GameObject CreatePrefab() => EntityTemplates.ExtendEntityToBeingABaby(
      MyCritterConfig.Create(MyCritterConfig.BABY_ID, "My Critter Baby", "baby_my_critter_kanim", true), MyCritterConfig.ID);
  public void OnPrefabInit(GameObject inst) { }
  public void OnSpawn(GameObject inst) { }
  public string[] GetDlcIds() => null;   // net48: default member must be declared (CS8702), PITFALLS.md #8
}
```

- Order matters: `ExtendEntityToFertileCreature` reads `prefab.GetComponent<CreatureBrain>().symbolPrefix`, so call `AddCreatureBrain` first [code: AC/EntityTemplates.cs:422].
- Values above are placeholders; real tuning lives in per-species classes (`HatchTuning`, `SquirrelTuning`) and `TUNING.CREATURES`.
- U60 worked example with DLC gating, swim nav and a fish overcrowding monitor: `AC/SquirrelAquaticConfig.cs` (`IHasDlcRestrictions` -> `DlcManager.DLC5`, `"SwimmerNavGrid"`, `NavType.Swim`, `FishOvercrowdingMonitor.Def`, `LureableMonitor.Def`) and `AC/BabySquirrelAquaticConfig.cs` (`[EntityConfigOrder(3)]`).

## DLC gating in this area

- Config classes: implement `IHasDlcRestrictions` (`GetRequiredDlcIds`, `GetForbiddenDlcIds`); `EntityConfigManager` skips non-matching configs. `GetDlcIds()` is obsolete and logs a dev error when it returns non-null (net48 mods must still declare it, returning null; PITFALLS.md #8) [code: AC/EntityConfigManager.cs:66-81]. Pass `this as IHasDlcRestrictions` to the seed/egg helpers so the seed/egg prefab gets the same `requiredDlcIds`/`forbiddenDlcIds`.
- DLC ids: `EXPANSION1_ID` (Spaced Out), `DLC2_ID`..`DLC5_ID` and arrays `DlcManager.EXPANSION1`, `DLC2`..`DLC5` [code: FP/DlcManager.cs:62-86]. `Trampoline` (rec building, `RecBuilding` tag, recommends `RecRoom`) and `SquirrelAquatic` require DLC5 [code: AC/TrampolineConfig.cs, AC/SquirrelAquaticConfig.cs].
- Spaced Out only: plant mutations, plant radiation thresholds, `Db.Get().PlantMutations` [code: AC/Db.cs:208-210]. Bionic room category only with `DLC3_ID` subscribed.

## Changed in U60

Compared U60 against `AC@744825/` for RoomProber, Room, RoomType, RoomTypes, RoomConstraints, CavityInfo, CreatureBrain, ChoreTable, Growing, Crop, SeedProducer, PlantableSeed, Uprootable, IrrigationMonitor, FertilizationMonitor, ReceptacleMonitor, TUNING.CROPS, EntityTemplates, OvercrowdingMonitor, CreatureCalorieMonitor, Diet, BabyMonitor, RanchStation, WildnessMonitor, IncubationMonitor, FertilityMonitor. Most diff lines are decompiler noise (U60 is compiled unoptimised).

- **Crop API**: `Crop.CropVal` struct (`cropId`, `numProduced`) -> class with `List<ProductInfo> products`; `Crop.cropId` -> `primaryCropId`; attribute `PlantAttributes.YieldAmount` -> `YieldFactor` (multiplier, base 1); new `ExtendEntityToBasicPlant(go, Crop.CropVal harvest, ...)`, string overload `[Obsolete]`; `TUNING.CROPS.CROP_TYPES` now references each config's `HARVEST` field [code@744825: AC/Crop.cs, AC/EntityTemplates.cs].
- **Descriptors**: `IGameObjectEffectDescriptor` now has default-implemented `CollectDescriptors(GameObject, List<Descriptor>)` and an `[Obsolete]` `GetDescriptors`; stock components (Crop, Growing, SeedProducer, monitors) implement `CollectDescriptors`. Mods that call `GetDescriptors` on stock components get the default bridge [code: AC/IGameObjectEffectDescriptor.cs].
- **Event handlers**: stock components switched from `EventSystem.IntraObjectHandler<T>` to `static Action<object, object>` + `Subscribe(hash, handler, this)` (see entity-model.md).
- `RoomConstraints.MULTI_MINION_DINING_TABLE` is now tag based (`ConstraintTags.MultiMinionDiningTableType`) instead of prefab id/name; new tag `ConstraintTags.SupportBuilding` (added by `BuildingTemplates.ExtendBuildingToSupportBuilding`); room criteria text built with `KleiStringBuilder` (`AppendRoomCriteriaString`).
- `Growing`: grown state now handles `GameHashes.ConsumePlant` (bite) by returning to `growing`; new `RandomizeMaturityOnNewGameSpawn`.
- `PlantableSeed.requireBackWallPlantable` (from `GameTags.BackwallSeed`); `SeedProducer.SimulateCropPicked(worker, canMutate)` gained a parameter.
- `RoomProber`, `CreatureBrain`, `ChoreTable`, `PlantElementAbsorbers`, `OvercrowdingMonitor` logic: no behavioural change found.

## Not investigated

- Full state lists of `CreatureCalorieMonitor`, `FertilityMonitor` (breeding-chance modifiers in `TUNING.CREATURES.EGG_CHANCE_MODIFIERS`), `BabyMonitor`, `LayEggStates`, `IdleStates`.
- `FishOvercrowingManager` pond detection; `CritterCondo`; critter navigation grids (see navigation-and-pathing.md).
- `MutantPlant` / `PlantMutations` details; `PlantablePlot` acceptance rules; `HarvestDesignatable`; `DirectlyEdiblePlant_*`.
- How codex/`CodexEntryGenerator_Plants` (new in U60) picks up mod plants.
- Private Washroom bonus was triggered through the game's call (`TriggerRoomEffects`) in the test mod test, not by a real
  toilet use. Pip planting into a farm tile, and in fog of war, not seen.

## Sources

Decompile (U60): AC/RoomProber.cs, Room.cs, CavityInfo.cs, RoomType.cs, RoomTracker.cs, RoomDetails.cs, RoomConstraints.cs, Database/RoomTypes.cs, Database/RoomTypeCategories.cs, Db.cs, BuildingConfigManager.cs, BuildingTemplates.cs, GameHashes.cs, OvercrowdingMonitor.cs, EntityTemplates.cs, EntityConfigManager.cs, Growing.cs, Crop.cs, TUNING/CROPS.cs, PrickleFlowerConfig.cs, IrrigationMonitor.cs, PlantElementAbsorbers.cs, Game.cs, SeedProducer.cs, PlantBranch.cs, PlantBranchGrower.cs, IGameObjectEffectDescriptor.cs, HatchConfig.cs, BaseHatchConfig.cs, SquirrelAquaticConfig.cs, BabySquirrelAquaticConfig.cs, ChoreTable.cs, ChoreConsumer.cs, CreatureBrain.cs, EatStates.cs, GameStateMachine.cs, Diet.cs, EggConfig.cs, IncubationMonitor.cs, RanchStation.cs, RanchableMonitor.cs, RanchStationConfig.cs, ShearingStationConfig.cs, TrampolineConfig.cs, TUNING/CREATURES.cs, StatusItem.cs, Database/CreatureStatusItems.cs; FP/DlcManager.cs. Old build: same files under AC@744825.
Wrangling and enumeration (the test mod findings, 2026-11-17): Baggable.cs, Capturable.cs, FixedCaptureChore.cs, FishPickUpConfig.cs, BaggedStates.cs, TrappedStates.cs, IncubatingStates.cs, FetchableMonitor.cs, CreatureDeliveryPoint.cs, BaggableCritterCapacityTracker.cs, Components.cs, Brain.cs, WildnessMonitor.cs, BabyMonitor.cs, ClusterUtil.cs.
Room effects (the test mod's MoreRooms findings and batches 6-7, 2026-11-18): ModifierSet.cs, Artable.cs, RoomMonitor.cs, ParkSign.cs, GunkEmptierWorkable.cs, OverlayModes.cs (Rooms legend), CodexEntryGenerator.cs.
Pip planting and the Incubator (the test mod's PipPlantNotice findings, batches 10-12, 2026-11-19): SeedPlantingStates.cs, SeedPlantingMonitor.cs, PlantableSeed.cs, IncubatingStates.cs.
Game data: StreamingAssets/Tuning.json (`maxRoomSize`); the modifiers CSV in `OxygenNotIncluded_Data/resources.assets`.
Project: FINDINGS.md §4 and line 110; reports/trackS-s1-analysis.md §1; reports/phase3-brains-build.md §1.1; reports/fasttrack-triage.md (BackgroundRoomRebuild: Fast Track's threaded room prober gave no gain, RoomProber.Refresh 0.21 vs 0.22, measured on 744825).
