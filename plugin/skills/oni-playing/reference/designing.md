# Inventing a build from the game's rules

Read this when: the answer you chose needs a build, and this map's space, materials or inputs do not match a known one,
or a simpler one might do. You can read the game's code and try things in a throwaway game: use both. The
builds in [../designs](../designs/README.md) are worked examples of the result, not a menu.

## Method

1. **State the job in numbers**: "keep 20 plants under 28 °C; heat comes in at 40 kDTU/s", "500 g/s of oxygen".
   Include the space, the materials in reach and the power to spare.
2. **Read the rules that matter** in the decompiled game: the building's `*Config` (rates, heat, overheating, materials,
   ports), its behaviour class (when does it stop? does it change a rate when planted, skilled or hot?), the elements' files (heat capacity, conductivity, melting and
   boiling points). Write down each number with its class. Memory is for ideas, not for numbers.
3. **Balance it on paper**: mass in = mass out; heat in = heat out; power made against power used; per second, then per
   cycle. What has no way out is where the build will fail.
4. **Sketch two or three different ideas**, including one that uses what this map has too much of, and one with the
   fewest parts. Useful ways to look:
   - *Waste as input*: hot oxygen warms a frozen base; polluted water cools before it is cleaned; carbon dioxide keeps
     food.
   - *Let physics do the work*: light gases rise, heavy ones sink, liquids stack by density and block gas; each
     saves a pump.
   - *Move the problem*: put the hot machine where heat is welcome.
   - *Use a limit as a control*: a vent that stops at its pressure, a plant that only grows in its range.
   A machine with two products is judged by its unbalanced cases: A backs up, B backs up, either runs out, the power fails.
   Each must stop safely or send the surplus to a store, and never send the wrong thing on.
   Many machines check the mass of certain cells only: read which, it tells how they block and how to free them.
5. **Pick the one that fails most gently**, then draw it cell by cell on the site (`MapRecord.cs`).
6. **Try it in a lab first** (below). Change one thing at a time until the numbers hold.
7. **Build it in the colony** with normal build orders and labour, then compare with the lab.
8. **Keep it**: a new file in `designs/` with the job of each part, the measured numbers and what it was made for.

## The lab

A second colony in a harness instance, thrown away afterwards (`oni-testing` skill, `TestLab`): carve a room, place the
build finished, with the same materials and starting temperatures as the real site. There, spawning and instant building
are fine; in the colony being played they are cheating.

- Measure what the job asked for, at the start and every cycle: temperatures, pressure, output, power.
- Run until it is steady, not until it works once: several cycles, and a full eruption and pause for a geyser.
- Then break it on purpose: cut the power, stop the input, fill the output. Does it restart by itself?
- Predicted and measured differ by more than about a fifth: a rule was missed. Find it in the code before going on.

Skip the lab only for small builds whose failure costs nothing.

## Fair play

Knowing the rules is fair; knowing this map's secrets is not. Never read hidden cells, unseen geysers or the
output of a geyser not analysed. An exploit of a bug is not a design: use what the game means to allow, unless the player
says otherwise, and say so when unsure.
