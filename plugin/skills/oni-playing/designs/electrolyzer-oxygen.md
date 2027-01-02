# Oxygen from water

**Status:** rates read in the game; the two layouts are the common ones, seen running in real colonies. The pumped
room was built and run by an agent for 20 cycles (5 x 7 cells, two oxygen pumps, one hydrogen pump, generator on the roof).

**Answers:** oxygen for about 8 Duplicants per Electrolyzer (888 g/s from 1 kg/s of water) and 112 g/s of hydrogen.
**Choose it when** the water lasts: 600 kg a cycle per Electrolyzer running all the time. With a small pool and plenty of
algae or rust, those come first and this is the next step.

## First question: what happens when the two gases are not used in step?

They never are. Lab, one Electrolyzer, 100 to 300 s a case, what each pipe carried (kg):

| Case | Open room: hydrogen pipe / oxygen pipes | Liquid seal: hydrogen pipe / oxygen pipes |
|---|---|---|
| both used | 26 hydrogen **+ 116 oxygen** / 185 oxygen **+ 6 hydrogen** | 38 hydrogen / 276 oxygen |
| oxygen not used | 22 hydrogen **+ 127 oxygen** / - | 3 hydrogen / -, then it stops |
| hydrogen not used | - / 266 oxygen **+ 11 hydrogen** | - / 132 oxygen, then it stops |
| neither, then power cut | the gases lie mixed | nothing mixes |
| all back | 56 hydrogen **+ 84 oxygen** / 200 oxygen **+ 2 hydrogen** | 49 hydrogen / 259 oxygen |

(Open room 5 x 9, one pump on top, two at the bottom, no sensors: its plainest version. Sensors help while use is in step.)
The wrong gas damages the generator, and hydrogen in the base is fuel lost. Height alone is not a separation; a filter or a
sensor is the second line of defence.

## The liquid seal, cell by cell

```
#######   #  wall       H  hydrogen chamber, pump in its upper part
#OO#HH#   O  oxygen side, pumps anywhere in it
#OO#HH#   =  Airflow Tile, beside the UPPER row of the basin
#OO#HH#   w  water, 60 kg a cell      p  polluted water, 60 kg a cell
#OO=ww#   The Electrolyzer (2 x 2) stands in the basin, in w and p.
#OO#pp#   Oxygen leaves sideways through =, hydrogen upwards.
#######
```

- Both gases are made in one cell, the upper left one of the machine (`ElectrolyzerConfig`, offset 0,1). That cell is under
  liquid, where no gas can stay; measured, all the hydrogen went up and all the oxygen through the tile beside that cell. So
  the tile belongs on the machine's left. The mirror image is not tried.
- Airflow Tiles let gas through and hold liquid. Two liquids, each keeping its own row; all 240 kg were there at the end.
- **The machine no longer stops by itself.** It looks for over 1.8 kg within three cells, but not through liquid, so under liquid
  it finds nothing: in the lab it ran on to 19 kg of oxygen a cell, which pops eardrums. Give it an automation signal from an
  Atmo Sensor on each side (stop over 1.8 kg, start under 1.5). In the lab the script imitated those sensors; they were not built.
- One full side then stops the other: unused oxygen starves the generator, unused hydrogen ends the breathing. So give the
  hydrogen an [endless store](endless-storage.md) before its generator.

## Two shapes

| | Pumped room | Liquid-covered ("hydra") |
|---|---|---|
| Idea | an open room: hydrogen rises, oxygen sinks, pumps at the top and bottom | each Electrolyzer lies under a little liquid, so its gases leave by separate sides and never mix; oxygen flows out on its own |
| Space | about 8 x 7, near the base | tall and narrow, 1 Electrolyzer per floor |
| Needs | 2-3 gas pumps, sensors, perhaps a filter | two liquids placed exactly, gas-permeable tiles, 1 pump for the hydrogen |
| Power | each pump 240 W | much less: most oxygen needs no pump |
| Risk | mixed gas in pipes whenever use is out of step | placing the liquids wrong; hard to repair; no stop by itself |
| Take it when | only for a while, with a Gas Filter on the hydrogen | the normal choice once two liquids are at hand |

## Parts

| Part | Job | Fixed or free |
|---|---|---|
| Gas pressure at the Electrolyzer under 1.8 kg | it stops above | **fixed**: remove gas at least as fast as it is made |
| Separation of the two gases | hydrogen in the base wastes power and space | **fixed**; the means are free: height, filter, liquid |
| Hydrogen Generator | 100 g/s gives 800 W: one Electrolyzer feeds about one | free, but it usually pays for the whole block |
| Sensor on the hydrogen pump | pumps only when there is hydrogen | **fixed** idea |
| Cooling | oxygen leaves at 70 °C | depends on the map: none on a frozen asteroid, where the warm gas is a gift; cold geyser water or an aquatuner loop on a warm one; a cold biome only while its stock of cold lasts, reckoned first |
| Anti Entropy Thermo-Nullifier, when one has been found | 10 g/s of hydrogen, 9 % of the 112 g/s one Electrolyzer makes, takes away 80 kDTU/s without power; the generator keeps 100 g/s for its 800 W | its place is **fixed**: lead the hydrogen there and bring the oxygen or water past it in a loop. Calculated: enough for the oxygen of one Electrolyzer at full rate from 70 to 20 °C (45 kDTU/s), or for about 6 Sleet Wheats on 95 °C water, 19 on 30 °C water |
| Water | any clean source; over-hot water is fine here, and this is a good use for it | free: sieve or desalinate first when the map has no clean water |
| Walls | keep gas in and heat away from crops | free: insulate on warm maps |

## What went wrong the first time

- The room was full of carbon dioxide from the digging. It lies on the floor, the oxygen sensor never sees oxygen, the pumps
  stand still and the pressure stops the machine. Clear it before closing the room.
- One oxygen pump always on and one on the sensor, or both on sensors once it runs: an unwatched pump eats the border between
  the gases.
- A hydrogen pump takes some oxygen as soon as the border moves, and the wrong gas damages the generator. Put a Gas Filter
  (120 W) before it, its other output back into the room or to a vent. Moving the sensor did not cure it.
- A generator that stops because its battery is full lets hydrogen pile up and push the border down to the oxygen pumps.
- Cooling by nature: the oxygen pipe along the bottom of a cool pool took the heat out (60 t of water warm by about 1 °C in
  10 cycles). Watch the pool: crops watered from it have their own limit.

## Start and failure

- Start on the main grid or a wheel; the hydrogen takes over once its pipe is full.
- Water stops: oxygen stops. Keep a reservoir, and one older oxygen source ready.
- Power stops: no pump, pressure rises, all stops and cannot restart alone. Keep a battery or a wheel on the circuit.
