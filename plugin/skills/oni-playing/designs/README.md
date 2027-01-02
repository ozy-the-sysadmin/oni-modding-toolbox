# Designs

Known builds, described by what each part does, so that they can be refitted. The same build on two asteroids should
come out different: the map decides the materials, the space, the inputs, and whether the build is the right answer at
all. Decide that first with [../reference/deciding.md](../reference/deciding.md). These are examples to learn from: when none
fits, or something simpler would do, invent one ([../reference/designing.md](../reference/designing.md)).

| Design | Answers | Suits a map with |
|---|---|---|
| [metal-volcano.md](metal-volcano.md) | refined metal for ever, some power | a metal volcano, steel, room around it |
| [cold-oxygen-garden.md](cold-oxygen-garden.md) | oxygen without power or water; clears carbon dioxide | cold, ice, wood, Alveo Vera |
| [endless-storage.md](endless-storage.md) | a surplus that must not stop anything: hydrogen, geyser gas | a little liquid, a vent, a closed cell |
| [bottled-water-oxygen.md](bottled-water-oxygen.md) | oxygen with hardly any power | much polluted water and sand |
| [electrolyzer-oxygen.md](electrolyzer-oxygen.md) | oxygen for ever, and hydrogen | lasting water |

## Refitting one

1. `test scripts/MapRecord.cs "area x,y,w,h ground temp gas"` prints the site cell by cell: rock, liquids, buildings, temperatures. Compare with the
   design's footprint and mark what is in the way.
2. Go down the parts table. **Fixed** parts keep their function and place relative to each other. For each **free** part take
   the best material in the survey's reserves that passes its limit.
3. Site too small? Cut the free parts first, then split the design (the turbine room can be taller, pumps can move along
   a pipe), then look for another site. Never cut a fixed part.
4. A fixed part cannot be made on this map yet? The design is not available: get the part first or choose another
   answer.
5. Write the changes and their reason in the colony log before building.

## Adding one

Needed: what it answers and its output in numbers; what it needs before it can start; footprint; a parts table (job, fixed
or free, limit); how it starts; how it fails; what other maps changed. Say whether an agent has built it and run it in
the game. Draw the layout in text, without the exact pipes: those depend on where things enter.
