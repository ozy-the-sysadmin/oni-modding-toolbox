# A store that never fills

**Status:** measured in a lab for 600 s, 1 kg/s into each chamber. Not yet run for a long time in a colony.

**Answers:** what to do with a surplus that comes in bursts or that nobody uses now: hydrogen while the generator rests, a
geyser's gas between eruptions, carbon dioxide, an oxygen reserve.
**Choose it when** ordinary reservoirs would take too much space or metal. It makes nothing, it only lets nothing stop.

## Why it works

A vent looks at one thing only: the total mass in *its own cell*, of whatever element (`Vent.IsValidOutputCell`): 2 kg stops a
Gas Vent, 20 kg a High Pressure Gas Vent, 1000 kg a Liquid Vent. Put a little of a *different liquid* in that cell: new gas
is pushed on to the neighbour, the cell stays under the limit, and the vent never closes, however dense the gas beside it is.

## Shape

One cell dug into the floor, solid on the left, right and below; the vent and the liquid are in it. The chamber is above, one
cell is enough. The pump stands in the chamber. One gas per chamber.

| In the vent's cell | After 600 s at 1 kg/s | Verdict |
|---|---|---|
| nothing | 7 kg, stopped at 2 kg a cell | the normal limit |
| water 0.02, 0.1, 1 or 1.9 kg | 601 kg, still open; the liquid had not moved | works |
| water 1 kg, chamber of ONE cell | 600 kg in that one cell | works |
| water 5 kg | stopped at once | over the vent's 2 kg |
| carbon dioxide on 1 kg of water | 601 kg, open | works |
| 150 °C natural gas on 1 kg of water | 601 kg, open, water at 42 °C and rising | it will boil one day |
| 150 °C natural gas on 1 kg of crude oil | 601 kg, open | take this for hot gas |
| Liquid Vent, nothing | 1010 kg, stopped | the normal limit |
| Liquid Vent, water on 50 kg of polluted water | 6 t in two cells, open | works: the heavier liquid stays below |

## Conditions

- Liquid: 0.1 to 1.5 kg for a Gas Vent. It must neither boil nor freeze at the gas's temperature, and must not be what the
  vent brings.
- The pump takes the gas's temperature: compare its overheating point with a geyser's gas.
- Something must empty it in the end. A store that only fills hides a balance that does not close.

## Danger

Hundreds of kilograms a cell. Dig one wall cell away and all of it enters the base at once. Wall it with built tiles, two
thick where people dig, write its place in the log, never dig into it, never put a door on it.
