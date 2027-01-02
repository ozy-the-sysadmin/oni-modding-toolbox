# Deciding what to do next, on any map

Read this when: you play a colony and must choose the next project. The game is a series of problems, each with several
answers; the map decides which answer is cheap. There is no build order here on purpose: two seeds of the same asteroid
can want opposite answers.

## The loop

1. **Measure.** Run [../scripts/ColonySurvey.cs](../scripts/ColonySurvey.cs) (`test`), then look at a screenshot.
2. **Rank.** For every need below, work out the time left. The shortest *slack* comes first.
3. **List the answers** this map allows: at least two, from what is in stock, in the ground, or likely nearby.
4. **Choose** by the questions under "Choosing".
5. **Build it, run, measure again.** Did the number move the way you predicted? If not, find out why before the next
   project.
6. **Write it down** in the colony log, then start again. At least once a cycle early on, every few cycles later.

## Rank by slack, not by how loud the alarm is

**Slack = time until it hurts, minus time until the fix works.** The time to fix counts everything: research, digging,
carrying, building, growing. A problem ten cycles away whose fix takes twelve is already late; one that is two cycles
away with a five-minute fix can wait.

| Need | Time left | It hurts when | Usual time to fix |
|---|---|---|---|
| Breathing | a Duplicant holds its breath 110 s; the room's air lasts (oxygen in it) / (100 g/s per Duplicant) | breath at 0: death | minutes for a diffuser, cycles for electrolysis |
| Dangerous heat or cold, flooding at work sites | immediate | injury; move the Duplicants away first | minutes |
| Food | stock / (1,000 kcal per Duplicant per cycle), plus what they have eaten: up to 4 cycles each | under 1,000 kcal inside: starving; at 0: death | dig up and harvest wild food: under a cycle. Farm: three to build, then one full growth, 3-21 cycles ("Live off the map" below) |
| Toilets and beds | same day | mess, germs, stress | minutes |
| Water | usable water / use per cycle | oxygen, crops and research stop together | cycles: a pump, a sieve, a geyser |
| Power | fuel / burn rate | everything that depends on it stops | minutes to cycles |
| Heat | (limit - temperature now) / rise per cycle | crops stop *above their own limit*, long before anything dies | the longest of all: research, metal, a cold source |
| Carbon dioxide | (free height between its surface and the lowest floor in use) / rise per cycle | beds, tables and crops end up in it | half a cycle to dig the pit deeper; no machine needed for a long time |
| Labour | none spare when errands queue and nobody is idle | every other fix takes longer | a cycle: shorter walks, less hand work, one more Duplicant |
| Stress and morale | slow | breaks | cycles |
| One-time material | stock / use per cycle (algae, coal, dirt, slime) | its whole chain stops | find the renewable replacement before half is gone |

Three rules the table does not show:

- **Buy time first, then solve.** When two needs are short, give the less deadly one a cheap bridge (dig up wild food,
  place one more diffuser, hand-crank) and spend the work on the deadly one. Note when the bridge ends: that is the new
  deadline.
- **Follow the chain to its root.** Food stopped because crops are too hot, because the water is hot, because it comes
  from a hot geyser: cool the water, do not plant more. Fix the cause that removes most symptoms.
- **Order by dependency.** Before starting, list what the answer itself needs (power, a metal, a skill, a research). If
  a part is missing, that part is the next project, or the answer is the wrong one for now.

Three checks once a cycle, because nothing else brings them up before it is too late:

- **The oldest warning.** The run report says since which cycle each has been up. One that stays (a sieve whose output is
  blocked) is a failure on its way to somewhere else: explain it or fix it, never skip it.
- **The books.** Compare what each stock lost with what you expected it to lose. A difference is a user you forgot: research
  eats tons of dirt and water, food rots, a pipe leaks. Stopping one of those is cheaper than any new source.
- **Idle hands and unspent skill points.** Both are progress not taken: start the slowest fix on the list with them.

If nothing has short slack, explore first: it makes every later answer cheaper. Then the slowest fix (heat, usually),
renewable replacements, comfort.

## The first fifty cycles: live off the map and uncover it

The map is full of food, ore and air that nobody has to make. Work spent on a farm before it is needed is work not spent on
finding the geyser, the ore or the cave of wild plants that would have made the farm smaller, or needless.

**Food.** What cannot be renewed is fine for a long time: buried forage plants, what lies in caves, boxes in ruins,
critters, and wild plants, which give a quarter of a planted one for ever and ask for nothing. Digging finds more. So a farm
is the fallback, and the moment for it can be calculated:

> known food (in reach, and seen in the ground) / (eaten per cycle - what wild plants and farms give) **against** the cycles the
> fastest crop needs whose seed you hold + 3 to dig, build and plant

The survey prints this as KNOWN FOOD. Longer than the farm takes by four cycles or more: no new farm, explore. Less than that:
keep exploring, with seeds and a place ready. Shorter: plant now, enough for everybody, not a token row. Look at two
things the number hides: whether the food is *in reach now* (fetch it before it is urgent) and
whether it keeps (fresh meat does not, forage roots do; eat the first, leave the second in the ground).

- A barren start (the number is under ten cycles on the first day) fires the trigger early. That is the same
  rule, not an exception. Without any seed, the search for one is the first exploration.
- Leave wild plants standing. Each one uprooted is food for ever exchanged for a seed. Good reasons: the trigger has fired and
  seeds are missing, or the plant stands where a needed room goes.

**Explore every cycle, from the second or third one on.** One or two diggers outward, always, with a goal from
the survey's [exploring]: the nearest closed caves it lists (a cave is uncovered whole for the price of a short tunnel), then
the sides still unseen, then the edge of a biome not entered yet. Rules that keep it cheap:

- Tunnels 2 high, a ladder where the way goes up; straight from cave to cave, not a mine.
- Before the last cell: what gas, liquid and heat are behind it (the list names them)? Hot, chlorine or a lake: go around or
  above, or come back with the means. A tunnel sloping down to the base brings the gas home.
- Air goes along. Where a way is longer than a breath, oxygen must follow (a wide opening, a plant that makes oxygen, later a
  pipe or suits). With little oxygen on the map, explore in short turns and towards what makes oxygen first.
- Read what was found at once: a geyser, an ore, plants, seeds, a ruin. Each can change the ranking; write it in the log.
- "NOBODY EXPLORES" in the fix list means three cycles without a point of the map. Answer it with an order.

**Take a Duplicant at nearly every offer.** More hands dig more, which finds more food. What must be there *now* is a bed, a turn at the
toilet and oxygen. Food need not be made yet, as long as the trigger above, counted with one more eater, has not fired. Reject
for those, for a bad trait in a job you need, or when people already stand idle.

**Carbon dioxide needs room, not a machine.** It is the heaviest gas about: with a way down through every floor (Airflow or
Mesh Tiles, [building-well.md](building-well.md)) it runs to the lowest place by itself, and enough oxygen above presses it there
into few cells. Dig that place early, below everything in use, and make it larger when the layer climbs. A Carbon
Skimmer, or pumping it to space, is for much later. A pit that fails does so for a known reason: too little oxygen above
(make more), a solid floor in between (open it), or a neighbouring hole that is lower.
The pit is sized for breath, not for fire. Count what burns as well: two Peat Burners and a smoker filled 500 cells in a few
cycles, and from then on the gas stood at the beds. Before the first burner runs, give it its own low place and a way out
(Carbon Skimmer with its water, or a pump and a pipe to space). Airflow Tiles over solid rock drain nothing: follow the way down to the pit.

## Choosing between answers

Ask, in this order:

1. **Can it be built now** with materials in reach, research done, skills held? If not, how many cycles until it can?
2. **Is it in time**, given the slack?
3. **How much does it give** against the need? Calculate it. An answer giving a tenth of the need is a bridge.
4. **How long does it last?** Once, until a stock ends, or for ever.
5. **What does it cost later**: heat, power, Duplicant work every cycle, a byproduct to get rid of?
6. **Does it use what this map has plenty of**, or what it is short of?

Prefer the smallest answer that lasts past the next two problems. Prefer one the colony can grow (leave room, extra pipe
ends). Do not build the famous design because it is famous.

### Example: the farm is warming

Mealwood stops over 30 °C. It is 26 °C and rose 0.5 °C last cycle: eight cycles of slack. What it takes to remove heat:

| Answer | Heat removed | Needs | Lasts | Choose it when |
|---|---|---|---|---|
| Stop the source: move or insulate the hot machine, stop watering with hot water | whatever it was adding | Insulated Tiles or Pipes | for ever | always look here first |
| Another crop | none needed | its seed, its food and its range (below) | for ever | a crop that likes this heat grows nearby |
| Ice Tempshift Plates | about 118 MDTU for an 800 kg plate going from -20 to 25 °C, once; then it is 800 kg of water on the floor | ice | once | ice in reach and a few cycles to buy |
| Cool slush geyser | its water comes at -10 °C: about 146 kDTU per kg warmed to 25 °C, so 146-293 MDTU a cycle while active (it is dormant part of its life) | the geyser, a pump (240 W), insulated pipe, a use for the water | for ever | one is discovered within piping distance |
| Aquatuner loop | 10 kg/s of water cooled by 14 °C: 585 kDTU/s, 351 MDTU a cycle | 1,200 W, 1,200 kg of metal, and somewhere for that heat to go (steam and a turbine, or a body of water you can afford to heat) | for ever | power to spare, and a cold crop or nothing cold that lasts |
| Anti Entropy Thermo-Nullifier | 80 kDTU/s, 48 MDTU a cycle (16 into the gas around it, 64 through the building), down to -173 °C | one found on the map: it cannot be built or moved; 10 g/s of hydrogen, no power | for ever with hydrogen | one is seen and hydrogen can be led to it; what must be cooled comes to it in a loop. An early source without steel, no match for an aquatuner on large loads |
| Ice-E Fan | 32 kDTU/s while a Duplicant works it | ice and labour | while staffed | emergency, one room |

The aquatuner does not always mean steel. It overheats at 125 °C plus the bonus of its metal: none for copper, +50 for
gold amalgam or iron, +200 for steel. Turbines need steam over 125 °C: gold amalgam or iron works with the steam kept
well under 175 °C; steel removes the worry. Submerged in water it only heats the water, and any metal will do for as
long as the water stays far below the limit.

### Crops: choose by what the map has

Planted plants; a wild one gives a quarter and asks for nothing. Range = where it keeps growing.

| Crop | Range | Per plant per cycle | Takes per cycle | Plants per Duplicant, raw |
|---|---|---|---|---|
| Mealwood | 10 to 30 °C | 200 kcal | 10 kg dirt | 5 |
| Bristle Blossom | 5 to 30 °C | 267 kcal | 20 kg water, light | 4 |
| Dusk Cap | 5 to 35 °C, in carbon dioxide | 320 kcal | 4 kg slime, dark | 3-4 |
| Bog Bucket | 10 to 30 °C | 279 kcal | 40 kg polluted water, dark | 4 |
| Waterweed | 22 to 65 °C | 400 kcal | 20 kg salt water | 3 |
| Sleet Wheat (planted: only with active cooling) | -55 to 5 °C | 1 grain, more once baked | 5 kg dirt, 20 kg water | see the recipe |

| Oxyfern (oxygen, not food) | reads on its card | 31 g/s of oxygen | 0.6 g/s carbon dioxide, 19 kg water, 4 kg dirt | 3.2 for its breathing, which is also what its breath feeds |

For any other plant read its own card, or the survey's "grows between". The crop is chosen by the temperature that is there and stays there,
not by its yield: 5 °C of margin on both sides, counted with what will change it (the water it gets, the open way to the warm base,
machines and lamps, people passing). `ColonyPlan` compares all that when a seed is ordered, and the survey prints the margin of
each group and how fast it shrinks. Some plants ask for more than heat and water: Sweatcorn grows only when Mimikas (or other
pollinators) visit it.

Planted Sleet Wheat never without active cooling: a machine that takes the heat out or moves it to where it does no harm (an aquatuner with a
steam turbine, an Anti Entropy Thermo-Nullifier), for the water before it reaches the farm or for the farm itself. The cold of its
biome is not cooling: of ten planted in a cave at 4 to 7 °C beside a warm base, half wilted from the heat. Wild Sleet Wheat in its own
biome needs no water: leave it standing and harvest it. `ColonyPlan` refuses the seed when no running machine covers the heat.

Why: the water heats the place. An insulated pipe keeps the heat in the water on the way, but the 5 kg waiting in the hydroponic tile
are not insulated and warm the tile, the air and the plant. Each plant brings its water per cycle x 4.18 x the difference to the room.
Measured over one cycle, four Sleet Wheats on 30 °C water in a closed room of 4 x 3 cells at 0 °C: 17 °C with walls of Abyssalite, too
warm well before half a cycle; 2.3 °C and still rising with walls of cold Igneous Rock; no change with water at 0 °C. Calculated: on
95 °C geyser water one plant brings about 7,900 kDTU a cycle (13 kDTU/s), and ten warm 100 tiles of rock of 1 t each by about 0.8 °C
every cycle.

So a cold biome is a stock of cold that runs out, like coal. Lead no hot water or hot pipes through it without reckoning what that
uses up, and cool geyser water before it goes to any farm. For the other crops `ColonyPlan` weighs the water of all plants there
against the gas and the conducting walls over ten cycles.

Food that bridges a gap: what lies about and never rots (Muckroot, Hexalent: leave it in the ground until needed); Mush
Bars (75 kg dirt and 75 kg water for 800 kcal) where both are plentiful; Liceloaf, 1,700 kcal from two Meal Lice worth 1,200.

Once a farm is needed, seeds often limit it, not ground. Caves and buried seeds first; uprooting a wild plant gives its seed,
and a planted one yields four times as much, for work every cycle. Have the planter and its order ready first: Pips take
loose seeds and plant them where they like.

## Needs and their usual answers

Starting points for step 3, not a ranking. The survey tells which inputs exist.

| Need | Look for | Possible answers |
|---|---|---|
| Oxygen | algae, rust and salt, water, oxylite, wild oxygen plants | Oxygen Diffuser (550 g/s algae gives 500 g/s), Rust Deoxidizer (750 g/s rust and 250 g/s salt give 570 g/s, and some chlorine), Electrolyzer (1 kg/s water gives 888 g/s, at 70 °C), Algae Terrarium (40 g/s, no power), a big bottle of polluted water between Deodorizers ([bottled-water-oxygen.md](../designs/bottled-water-oxygen.md): 178 g/s from 5 t, 10 W, 158 kg of sand a cycle) |
| Water | pools, geysers, polluted water, salt water, ice | pump a pool, sieve polluted water (needs sand or regolith), desalinate, melt ice, tame a vent |
| Power | coal, Hatches, gas vents, hydrogen from electrolysis, wood, tides, sun | wheel, coal, hydrogen, natural gas, turbines over something hot |
| Food | buried forage, wild plants, ruins, critters, seeds | dig up, harvest, explore for more; farm, ranch, fish once the trigger fires |
| Heat | cold geysers, ice, a cold biome (a stock that runs out) | see the example |
| Carbon dioxide | a low place, floors that let gas through | a pit under the base and oxygen above it; plants or critters that eat it; late: Carbon Skimmer, space |
| Metal | ore, metal volcanoes, smooth-fleshed critters | Rock Crusher (half is lost), Metal Refinery (coolant takes the heat), volcano |

### Four habits that decide whether a base stays good

After the emergencies (air, food, heat), before anything new. Details and numbers: [building-well.md](building-well.md).

1. **Finished means finished.** Dug out to the corners, dry, filled with the right gas, closed as the room it should be,
   linked (power, pipes, automation) and seen to switch, and looked at in a picture. Then the next project.
2. **Judge a system by its bad moments**: the hot eruption, one of two products unused, the power cut, the full battery. A
   calm reading proves nothing.
3. **Everything that piles up has a place before it is made**: hydrogen, geyser gas, carbon dioxide, polluted water, and what
   gives off gas (Bleach Stone, Slime, Polluted Dirt).
4. **Count who benefits**, not what exists: how many sleep, wash and eat in a proper room, breathe at their place, and how
   fresh the worst food is.

The survey's [fix list] counts these, worst first: run it every two or three cycles and answer each line, done or a reason.

## What is likely to appear

A player plans with what is not seen yet, as a probability and never as a fact:

- The asteroid's own description (the New Game screen, the world's traits) names its biomes and features.
- A biome's edge in view means its materials behind it: frost means ice and cold, slime means algae and polluted water,
  the bottom means heat and, on many maps, oil.
- Unseen geysers exist on nearly every asteroid, buried; digging towards unexplored biomes finds them. A buried object
  that cannot be dug is often one.
- When a plan needs something not found yet, send the explorers that way *now*, and keep a second answer that does
  not need it.
- **A machine at a heat source is judged by the source, not by the thermometer.** Geyser, vent, volcano, or the output of a
  hot machine: before placing a pump or anything else there, compare what the source gives (a geyser shows it when
  clicked, analysed or not) with what the machine bears *in the material chosen*. Most machines bear 75 °C; gold amalgam, iron
  and tungsten add 50, steel 200. So a natural gas geyser at 150 °C is too hot for a gold amalgam pump (125) and fine
  for a steel one (275). A cool reading during a pause or a dormant phase proves nothing. Without the better metal: cool the
  gas or the pump, or put the pump farther away in a larger closed store, where the gas has room to lose its heat. Then
  follow the gas on: plain pipe warms every room it crosses, and the machine at its end gets it hot too. The survey and
  `ColonyPlan` name machines near a geyser with the margin missing.
- Analyse a geyser before building around it: without that, its output and dormancy are unknown. A reservoir must carry
  the colony through its dormancy.

## Fitting a known design to this place

To invent one for this map: [designing.md](designing.md). Known ones live in [../designs](../designs/README.md). A design is a set of conditions, not a picture. Before placing one:

1. **What must stay true?** Each design lists it (gas kept in, steam over 125 °C, pump below the vent...).
2. **Swap the materials** for what is in stock, checking the limit that matters: melting point, overheat bonus,
   conductivity (insulators low, heat exchangers high).
3. **Scale** to the need: count Duplicants, or kg per second, not "as in the picture".
4. **Fit the ground**: mirror it, move the access side, use natural rock as a wall, keep clear of the next expansion.
5. **Connect**: where power, water and output enter; whether those networks can carry the extra.
6. **Plan the start and the failure**: what it needs to start up, what happens when power or water stops.

## The colony log

Keep a small file outside the game (the scratch folder), rewritten, not appended for ever:

```
Cycle 14, 4 Duplicants
Facts: cool slush geyser at 88,140 (not analysed); about 9 t algae left; no ice seen
Slack: algae 27 cycles | food 3 (bridge: wild plants until 17) | farm heat 8
Doing: 20 Mealwood at 60,150, because food is shortest; expected +4,000 kcal a cycle from cycle 17
Next: analyse the geyser; it may answer both water and heat
Learned: water from the left pool is 38 °C, do not water crops with it
```

The "expected" part is what makes the next survey useful.

## Mistakes an agent makes

- Treating every warning as equal. Many stay lit for hundreds of cycles without harm.
- Starting five projects: Duplicants spread out and nothing finishes. One critical, one long-term.
- Fixing with more of the same (more crops, more generators) when something upstream limits it.
- Believing a building works because it is built: check it runs, and that the number moved.
- Forgetting labour: each hand-fed machine costs work every cycle. When nobody is idle and errands pile up, the scarce
  resource is Duplicants' time: shorten walks, automate, or drop a project.
- Waiting for orders nobody can carry out. An order still open after half a cycle is a question: can it be reached (a first
  step is 2 cells at most), is the material in reach, does anyone have the skill?
- Ordering a dig in rock nobody can cut. Hardness 50 needs the first digging skill, 150 (abyssalite) the second, 200
  (obsidian, diamond) the third, 251 the fourth.
- Breaking the floor. What is built inside natural ground digs it out, a wire too; snow and sand fall when dug from below;
  oxylite evaporates, ice melts next to heat. Put tiles under machines, beds and paths first.
- Reading idle Duplicants as "nothing to do": with work waiting, something broke. Look at the machines.
- Sleeping or eating places where carbon dioxide settles: the lowest open floor.
- Full stores and hungry Duplicants: they eat in their break only, and a slow trip to the toilet can take all of it. Watch the one
  with the least, above all the cook.
- Spending a fuel as a building material: wood, coal.
- Exploring only where the digging is easy. When all soft ground is open, the next ring is hard: take or train a hard digger
  before that day, or everybody waits beside orders that nobody can reach.
- Farming out of fear. Two colonies lived on farms from the tenth cycle on, hauled for them every day, and at cycle 50
  had seen a quarter and a third of the map, with forty and fifty closed caves not opened and geysers nobody had walked to.
- Mistaking a stock for a flow (a stock is fine to live on while its end is calculated and the next answer is in time). A farm that ate the gas or water that was lying there looked fine for five cycles, then
  starved. Ask what arrives per cycle, and check again once the stock is gone.
- Letting gas choose. Carbon dioxide runs to the lowest hole it can reach: a shaft beside a pit empties the pit. Close the
  shaft's floor, or make the pit the lowest place.
- Letting water go from where one stands. Before the last cell is dug: where is the digger, what does it breathe, how does
  it leave? And how high will the water stand? A few kilograms of another liquid keep a whole row for themselves: mop first.
- Writing down a fix and never ordering it. What the log says under "next" twice is overdue.
- Leaving rooms open. Bedroom, dining room and toilets count only when closed by walls and doors, 12 to 64 cells: cheap
  morale from the third cycle on. A pitcher pump's hole joins the room to the pool below it.
- Building a machine nobody has the skill for. `MapRecord def` names the skill.
- Putting a loud sleeper in the common bedroom: the neighbours' stress looks like a morale problem.
- Running on past a warning about breath. It means seconds: call that Duplicant back, or give them air, before anything else.
  Before sending anyone out of the air, count the cells without oxygen on the way *back* (gas moves meanwhile), and pipe air
  along or dig in short turns.
- Judging the air by the oxygen in stock. A colony with 600 kg of it had its Duplicants in bad air half the day: the gas lay in
  caves where nobody works, and the one machine stood still because its own room was full. Three numbers decide: made
  against breathed per second, the share of the day in bad air, and whether the oxygen can get from the machine to the people.
- Letting a waste gas settle in the base. It takes the place of oxygen: carbon dioxide gets its pit in the first cycles, chlorine from
  rust a pit or a pump on the day its source is built, not when eyes sting.
- Digging through bleach stone and leaving the pieces. Hundreds of kilograms of chlorine came out of them and lay at head height on
  the carbon dioxide. Go round it, or sweep it the same day into a bin that stands in liquid. Once the gas is there, a pump in
  the layer where people's heads are, piped out to space, cleared it: good air rose from 40 to over 70 % of the time in eight cycles.
- Trusting ice or snow as a wall or a dam. Ask what each falling or melting block holds back, and what an open lake does when
  nobody pumps it.
- Taking an unchanged number as calm. A tank, a queue or a "waiting" that stands still for a cycle usually means something
  stopped. Research stood still for eight cycles because the floor under the station had been dug away; cooking stopped because
  the lake had sunk below the pump. `ColonyRun` now says RESEARCH STANDS STILL; for the rest read what ran 0 % of the time.
- Withdrawing the orders but not the storage: a bin that accepts a material keeps sending people for it.
- Joining a new pipe to a loop past the bridge that keeps it one-way. The stronger pump fills the loop, and the building in it
  can no longer empty itself; it shows days later, somewhere else. A loop gets its overflow when it is built.
- Changing a pipe, wire or wall without looking at what it cuts: a pipe through a natural wall opens the room or drains
  the pool. Look at [rooms] again after any piping.
- Growing the harvest and not the kitchen: after a jump, look at the store, the refrigerator and the cook.
- Digging above a stable or a path and leaving what fell. Burrowing critters move into it; ladders under it still look whole.
- Taking in a Duplicant without asking what air, toilets and beds allow; or refusing one only because no farm feeds them yet.
- Living with a warning once read. Most of the harm in the test games had been announced: a small lake above the ladder, mud over the
  toilets, a wall of a room. Answer each line of `check` before `do`: changed, or a written reason.
- Taking down the old one first. A toilet, a generator or a pump goes only when its replacement has run once.
- Digging a place out and forgetting who walks there: the floor goes, and the pump behind it is out of reach for days.
- Making a way one cell high. A Duplicant needs two everywhere, above a new tile or a sideways ladder too.
- Planting before the watering is settled. A tile without a pipe waits for somebody to carry, every cycle; without the job
  nothing grows.
- Counting crops that need hands and forgetting the wild ones: a wild field gives a quarter each and asks for nothing but
  a way to it. Seeds such as Sleet Wheat's are food themselves.
- Sending many to a place over 4 kg of gas a cell: their eardrums pop, and it is stress for a cycle. Or through water,
  each time.
- Taking a small bladder ("Relieve Self" outside the break) for a lack of toilets: give that Duplicant other hours.
- Ending a water loop in a vent, or joining it to the main. The one throws its reserve away, the other gives it to whoever drinks
  first, and sink or skimmer stand dry while they read "ready". A closed loop is filled once and then cut off. Otherwise one
  line: pump, through a bridge into the cleaned water, toilets, then the farm, which drinks what is left.
- Plumbing by eye: pipes that touch join, clean and dirty too; a bridge has a direction (upwards is `R270`).
- Believing "ready". In two colonies both skimmers were at work 0 to 5 % of the time, a pump 14 % because hardly any liquid was in its reach (half
  the farm behind it dry), and somebody pedalled 60 % of the day beside coal generators that ran 7 %. `ColonyRun` lists the share of
  time at work and HARDLY WORKS after a run of 200 s or more: each line is a wrong place, a wrong setting, or a machine to take down.
- Leaving settings as they come out of the box: a Smart Battery calls for power at 0 %, so the lights go out first (40 and 90 is
  better), and every finished building stands at priority 5 whatever its order had.
- Cooking all that grows. 70,000 kcal of bars rotted in a colony that ate 10,000 a cycle. Cook for two or three days and
  turn the rest into food that keeps.
- Researching because the desk is free. The Research Station eats 50 kg of dirt a point, more than forty Mealwoods in a day.
- Draining or pumping a lake without looking at the pump again: the level sinks past it weeks later.
- Giving meals one hour. Toilet, washing and a shower come first; two Duplicants in a group to each toilet, and three
  free hours before sleep.
- Exchanging a farm tile under a plant: the plant goes with the tile. Grow it out first, or build the new row beside it.
- Planning with a geyser, a metal or a research it does not have yet, without saying so.

## Sources

Decompiled game U60-763796: `DUPLICANTSTATS`, `CalorieMonitor`, `SuffocationMonitor`, the plants' `*Config` and
`TUNING.CROPS`, `LiquidConditionerConfig`, `IceCooledFanConfig`, `ThermalBlockConfig`, `GeyserGenericConfig`,
`LegacyModMain` (overheat bonuses), the game's element files (heat capacities). Heat figures are calculated from them.
