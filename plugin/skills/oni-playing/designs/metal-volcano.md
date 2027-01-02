# Metal volcano tamer

**Status:** taken from builds that run in real colonies on two asteroids; not yet built and run by an agent.

**Answers:** refined metal for ever, 200-400 kg a cycle on average while the volcano is active, and power from its heat.
**Choose it when** metal is the shortage and the volcano is analysed. Not for early metal: it needs steel first.

## Before it can start

Steel (1,200 kg for the aquatuner, more for the machines inside), a refined metal, a gasket (plastic or rubber) for the
turbine, power to start, some water for the steam, conveyor and turbine research, suits if the area is hot.

## Layout (15 x 9 cells, the volcano on the floor of the room)

```
5 O . . . . . . T . . M M M M M      T turbine (5 wide)   O metal comes out   M metal tiles
4 . # # # # # # # # # # # # M M      # insulating walls
3 . # . . . . . . . S . . # # #      S auto-sweeper
2 . # . . . steam . . . . . . .
1 . # t A . volcano . s V L . D      A aquatuner  t, s temperature sensors  V shutoff  L loader  D door
0 . # # # # . . . . . # # # # #
```

The turbine stands on the roof and draws the steam through it. The aquatuner sits *in* the steam and cools a loop that
runs past the turbine and under the finished metal.

## Parts

| Part | Job | Fixed or free |
|---|---|---|
| Sealed room | keeps the steam and the heat in | **fixed**; the walls are free: Insulated Tiles of igneous rock or ceramic, Rubber Tiles, or a layer of natural abyssalite |
| Steam in the room | carries heat from the metal to the turbine | **fixed**: over 125 °C. The mass is free: more steam, smaller swings |
| Steam Turbine | turns heat into power | **fixed**, and it must stay under 100 °C: the loop passes it. Its metal and gasket are free |
| Aquatuner | cools the loop, puts that heat back in the steam | **fixed**, in steel: the eruption pushes the steam far over what other metals bear |
| Coolant | carries heat | free: polluted water has the widest range of the early ones. Keep it well above freezing |
| Auto-sweeper, loader, shutoff, rails inside the room | take the metal out | **fixed**, in steel: they sit in the heat |
| Sensor on the rail | lets metal leave only under about 130 °C | **fixed** idea; set it to what the destination bears |
| Sensor on the loop | runs the aquatuner only when needed | setpoint free: 10 to 20 °C seen |
| Metal tiles and radiant pipes | cool the metal on its way out | free: whichever refined metal is most plentiful; better conductivity, shorter path |
| Tempshift Plates | even out the eruption's peak | free: add them when steel parts come near their limit |
| Timer on the sweeper | saves power between eruptions | free |
| Liquid Vent | adds water when steam is short | free: a closed room keeps its steam |
| Reservoir on the loop | buffer, easy filling | free |

## What the map changed between two real builds

Same footprint, same steel parts, same 130 °C check. One used cobalt, igneous insulated tiles and a plastic gasket; the
other, on a watery asteroid, zinc, rubber tiles and a rubber gasket, and added Tempshift Plates and a sweeper timer. So:
keep the thermal logic, buy the materials locally.

## Start and failure

- Start: pump the gas out, add the water, close, run the aquatuner from the main grid until the loop is cold.
- Steam lost (a door, a melted part): heat has nowhere to go. Two doors or a liquid lock for access.
- Loop stopped: the turbine passes 100 °C, stops, and the room heats at every eruption. Alarm on the loop sensor.
- Output full: metal stays in the room; give it a place to go that is never full.
