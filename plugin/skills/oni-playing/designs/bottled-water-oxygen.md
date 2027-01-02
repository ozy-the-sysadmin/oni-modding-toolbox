# Oxygen from a bottle of polluted water

**Status:** parts measured in a lab, 600 s at a time, in closed rooms of 10 x 4 cells. Not yet run in a colony.

**Answers:** oxygen for about 1.8 Duplicants per 5 t of bottled water, at 10 W. **Choose it when** there is a lake of polluted
water and much sand or regolith, and little power or algae. With lasting clean water and power, an Electrolyzer gives five times as much.

## How it works

Polluted water lying as a bottle gives off polluted oxygen in proportion to its mass. Deodorizers beside it turn that into
oxygen and clay. A player makes one big bottle by filling a Liquid Reservoir and deconstructing it.

## Measured

| What | Result |
|---|---|
| Reservoir with 5000 kg deconstructed | one bottle of 5000 kg where it stood, nothing on the floor |
| Gas from 5 t | 198 g/s over 600 s (119 kg a cycle) |
| 2 Deodorizers, one cell to each side | at work 77 % of the time, no polluted oxygen in the room at any reading |
| 3 or 4 of them | the same output, at work 53 and 40 %: no gain |
| The 5 t as two bottles of 2.5 t, 3 Deodorizers | the same total |
| Sand | 158 kg a cycle |
| No Deodorizer | the room fills, and after 300 s the bottle almost stops |
| Food poisoning germs in the water, no Deodorizer | the bottle keeps them; 0 to 63,000 were in the room's gas at a reading, from 900,000. With Deodorizers: not tested |

The Deodorizers were switched on by hand in the lab, so their 5 W each is the game's figure, not a measured one.

## Calculated from the game's data

- Output is 0.00004 of the mass per second, whatever the number of bottles. It stops while the bottle's cell holds 1.8 kg of gas.
- Two Deodorizers give 178 g/s of oxygen from 5 t. One Duplicant needs 2.8 t of bottle.
- The bottle shrinks with what it gives: half is left after 29 cycles. Fill a new one in time.
- 1 kg of water becomes 0.9 kg of oxygen; 1 kg of polluted oxygen takes 1.33 kg of sand and leaves 1.43 kg of clay.

## Parts

| Part | Fixed or free | Limit |
|---|---|---|
| Bottle | fixed: on the floor, in gas | not under liquid, and not in a cell over 1.8 kg |
| 2 Deodorizers per 5 t | fixed: right beside it | power and sand always there; a wire, and a sand order people can reach |
| Opening to the base | fixed | the oxygen must leave, or the pressure stops the bottle |
| Reservoir, pump, pipe | free, used once per filling | 5 t through a 10 kg/s pump takes 500 s; 400 kg of metal ore come back |

## Moving and splitting

"Move To" carries a bottle away in loads as large as a Duplicant can carry (read in the code, not tried). So a bottle is split by
moving part of it and stopping the order. Simpler: build the reservoir where the bottle shall lie.

## How it fails

- No sand or no power: the same gas comes out uncleaned, and nothing switches the bottle off. Watch the sand in stock.
- Placed in a closed room it stops by pressure, which is also the way to rest it: shut the door.
