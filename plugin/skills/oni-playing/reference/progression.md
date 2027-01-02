# How an advanced player runs a colony

Read this when: you pilot a colony and need the next goal; you judge whether a feature fits the phase it lands in; you
build a test colony that should look like a real one. Phases and cycle ranges are **[est]**: anecdotes from players,
creators and the three colonies of [players.md](players.md), not rules. Building names, rates and temperatures were read
in the decompiled game (U60-763796); the class is named where it matters.

## Summary

- Each phase solves the problem that would kill the colony next: air, water and toilets, food, power, heat, then
  scale. An advanced player solves each one with a known design, built once and copied.
- The order: survive the start biome (cycles 1-10), stabilise (10-50), self-powered oxygen and first cooling (50-150),
  industry: plastic, steel, oil, insulation (100-300), tame geysers and volcanoes, rockets and other asteroids
  (150-600), megabase (500+).
- The tools of every phase are the same: dig, drag-build lines, place buildings with a chosen material, overlays,
  copy building, filters on storage and pipes, a few automation sensors.

## Numbers to plan with (read in the game)

| Fact | Value | Where |
|---|---|---|
| One cycle | 600 s of game time | `DUPLICANTSTATS` (calories per second = per cycle / 600) |
| A Duplicant breathes | 100 g/s oxygen | `DUPLICANTSTATS.OXYGEN_USED_PER_SECOND` |
| A Duplicant eats | 1,000 kcal per cycle (default difficulty) | `DUPLICANTSTATS.CALORIES_BURNED_PER_CYCLE` |
| Speed 3 | time scale 3 (debug "ridiculous speed" is 10) | `SpeedControlScreen.ultraSpeed` |
| Manual Generator / Coal Generator | 400 W / 600 W | `ManualGeneratorConfig`, `GeneratorConfig` |
| Oxygen Diffuser | 120 W, 500 g/s oxygen from algae (5 Duplicants) | `MineralDeoxidizerConfig` |
| Electrolyzer | 120 W, 1 kg/s water into 888 g/s oxygen and 112 g/s hydrogen at 70 °C; stops when the gas in its cell is over 1.8 kg | `ElectrolyzerConfig` |
| Hydrogen Generator | 800 W from 100 g/s hydrogen | `HydrogenGeneratorConfig` |
| Gas Pump / Liquid Pump | 240 W; 0.5 kg/s / 10 kg/s | `GasPumpConfig`, `LiquidPumpConfig` |
| Thermo Aquatuner | 1,200 W, cools the liquid through it by 14 °C; the heat goes into the building | `LiquidConditionerConfig` |
| Steam Turbine | 5x3, takes up to 2 kg/s of steam at 125 °C or more (full 850 W at 200 °C), returns water at 95 °C; stops when the turbine itself is over 100 °C | `SteamTurbineConfig2`, `SteamTurbine` |
| Food | stops rotting at -18 °C or colder (deep frozen), rots slower under 4 °C; a sterile atmosphere (carbon dioxide, hydrogen, chlorine, vacuum, steam and some others) stops atmosphere rot, polluted oxygen speeds it | `Rottable`, `TUNING.FOOD` |

Derived **[est]**: one Electrolyzer covers about 8 Duplicants; its hydrogen runs about one Hydrogen Generator; one
cycle at speed 3 takes about 200 s of real time when the game keeps up (late colonies run slower).

## Phases

### 0. Embark

- The advanced player picks a Spaced Out cluster (or a classic one with Spaced Out enabled) and usually all packs,
  default difficulty. Duplicant selection: rerolls for useful interests and traits.

### 1. Start biome (cycles 1-10 [est])

- Dig out living space near the Printing Pod; ladders for access.
- Outhouse and Wash Basin, Cots (one bed and one toilet per Duplicant is the first achievement 70 % of owners get).
- Research Station; Manual Generator and a Battery; first research toward power, food and oxygen.
- Food: what is buried and grows wild, for tens of cycles on many maps; exploring finds more. A farm (Mealwood, Bristle Blossom) when the
  known food no longer covers the time it takes to grow: the trigger in [deciding.md](deciding.md). One experienced player's base at cycle
  150-200 has hardly any farms.
- Exploring: one or two diggers outward from the first cycles on; a new Duplicant at nearly every offer.
- Carbon dioxide: a pit dug below the base and floors that let gas through.
- Oxygen: Oxygen Diffuser (algae) or Algae Terrarium as a stopgap.
- Set once: the priority matrix (L) for the first jobs, Proximity on or off.

### 2. Stabilise (cycles 10-50 [est])

- Lavatory and Sink plumbed; Water Sieve for polluted water.
- Coal Generator (Hatches turn rock into coal), batteries with automation on generators.
- Ranching starts: Hatches; later stables with Grooming Station, Critter Feeder, Critter Drop-Off.
- Electrolyzer oxygen replaces algae; carbon dioxide stays in its pit, dug larger when needed.
- Skills (J) as points arrive; staggered shifts in the schedule (.) as the colony grows.
- Storage bins with filters; Refrigerators in a small pit, the Ration Box goes ([building-well.md](building-well.md)).

### 3. Self-powered oxygen and first cooling (cycles 50-150 [est])

- **Electrolyzer block ("SPOM")**: Electrolyzers in a sealed room, Gas Pumps and a Gas Filter (or pumps placed where
  each gas collects) send oxygen to the base and hydrogen to Hydrogen Generators that power the block. Colony A runs 17
  Electrolyzers into one central oxygen pipe and spreads it through Airflow Tiles; YT21 runs 8.
- **Plastic**: Glossy Drecko ranch (scales are plastic) or oil and a Polymer Press later.
- **Aquatuner and Steam Turbine cooling loop**: a Thermo Aquatuner cools a liquid loop; the Aquatuner sits in a sealed
  steam room under Steam Turbines, so its heat makes the steam that powers the turbines. Insulated pipes and tiles
  around it.
- Water: tap a Cool Steam Vent or a Water Geyser; Liquid Reservoirs.
- Carbon dioxide, when the pit no longer does: a Carbon Skimmer in it, or a pump to space.

### 4. Industry (cycles 100-300 [est])

- Steel and refined metal: Metal Refinery cooled by a steam-turbine loop.
- Oil: Oil Well with a liquid lock, Oil Refinery, Petroleum Generators; plastic from the Polymer Press.
- Insulated Tiles and Tempshift Plates where heat matters; Mechanized Airlocks; Atmo Suits with Atmo Suit Docks and
  Checkpoints for hostile biomes.
- Rooms for morale: private bedrooms, washrooms, mess or great hall, parks and nature reserves.
- Food at scale: Bristle Berry and similar farms, Sleet Wheat once a machine cools it (never on the cold of its biome alone); deep-freeze storage (food left in a hydrogen or carbon
  dioxide room below -18 °C keeps for ever: YT21 keeps 20.9 M kcal loose in a hydrogen room at -40 °C). Consumables (F)
  set once: raw foods forbidden for everyone.
- Conveyor Rails, Conveyor Loaders and Auto-Sweepers take over deliveries.

### 5. Geysers, volcanoes, space (cycles 150-600 [est])

- **Volcano tap**: the metal volcano is enclosed; a Liquid Vent sprays water that boils into steam, Steam Turbines
  above turn it into power, a Thermo Aquatuner keeps the loop cool, an Auto-Sweeper picks up the metal onto a Conveyor
  Rail with a Conveyor Shutoff. Colony A uses one such design on every volcano it tapped, built by copying.
- Hydrogen vents and natural gas geysers piped into generators; chlorine and salt water tapped.
- Rocketry (Spaced Out): Rocket Platforms, Hydrogen Engines later; outposts on other asteroids; Interplanetary
  Launchers to ship resources home.
- Research completes in this phase or the next.

### 6. Megabase (cycles 500+ [est])

- Hollow the asteroid into open halls: drywall backwalls, floors made of rows of ladders a few cells apart (air passes
  through ladders), rooms as boxes inside that grid. Colony A: 11,056 ladders and 6,410 drywall; YT21: 6,078 ladders,
  no transit tubes.
- 20-40 Duplicants; Bionic Duplicants on their own 72-block schedules; a "sleepers" schedule (22 hours of sleep) for
  Duplicants who make Dream Journals for the Somnium Synthesizer.
- Two styles: stay home and ship resources in (YT21, 92 % of buildings on the home asteroid), or build on every
  asteroid (colony A, all 9).
- Big projects are copied from what the player built in earlier colonies.

## Failures they guard against

| Failure | How it shows | The advanced player's guard |
|---|---|---|
| Carbon dioxide pooling where Duplicants work | "Suffocating", low oxygen in the Oxygen overlay (F1) at the bottom of rooms | A deep enough pit, floors that let gas through, enough oxygen above; a skimmer or a pump to space much later |
| Food running out | Calories in the Resources panel falling; "Starving" | Exploring for more; farms started while the known food still outlasts one growth; deep-freeze stock |
| Heat creep | Temperature overlay (F3) turning red; crops stop growing | Insulation around hot machines; Aquatuner and Steam Turbine loop; hot geysers tapped in sealed rooms |
| Power outages | "No Power" and "Insufficient Power" on buildings, Power overlay (F2) | Smart Batteries with automation on generators; transformers per circuit |
| Overpressure | Electrolyzer or vent stops, "Overpressure" | Pumps sized to output; gas reservoirs |
| Flooding, liquid in wrong places | "Flooding" notifications | Liquid locks, mesh tiles, Liquid Overflow Valves |
| Too many Duplicants too fast | Food and oxygen fall behind | A bed and oxygen ready for each, and the food trigger counted with one more eater |
| Stress | Stress breaks | Rooms, recreation in the schedule, decor |
| Germs | Disease, "Contaminated" | Wash basins on the way out of toilets, chlorine for water |

YT21 and colony A also show what advanced players tolerate: loose debris, standing warnings (critter starvation,
invalid construction), broken buildings far from the base.

## Sources

- Decompiled game U60-763796: `ElectrolyzerConfig`, `HydrogenGeneratorConfig`, `SteamTurbineConfig2`, `SteamTurbine`,
  `LiquidConditionerConfig`, `GasPumpConfig`, `LiquidPumpConfig`, `MineralDeoxidizerConfig`, `ManualGeneratorConfig`,
  `GeneratorConfig`, `HatchConfig`, `DreckoPlasticConfig`, `Rottable`, `TUNING/FOOD.cs`, `TUNING/DUPLICANTSTATS`,
  `SpeedControlScreen`, `STRINGS.BUILDINGS`, `STRINGS.CREATURES`
- https://ahembree.github.io/guidesnotincluded/ (community build index: SPOM, turbine-cooled refinery, oil well, vent taming)
- https://www.thegamer.com/oxygen-not-included-guide-tips/
- https://earlyguides.pages.dev/oxygen-not-included/walkthrough (low-reliability phase cycles)
- https://forums.kleientertainment.com/forums/topic/112121-midgame-progress-sequence/
- https://forums.kleientertainment.com/forums/topic/120719-what-to-do-to-go-through-middle-game/
- https://forums.kleientertainment.com/forums/topic/91962-surviving-longer-than-50-cycles/
- https://steamcommunity.com/app/457140/discussions/0/3044979493844480397
- https://redlib.ssps.io/r/Oxygennotincluded/comments/1i3esmv/weekly_question_thread/m7mhcf0/?context=3 (SPOM and turbine timings)
- The three colonies of [players.md](players.md)
