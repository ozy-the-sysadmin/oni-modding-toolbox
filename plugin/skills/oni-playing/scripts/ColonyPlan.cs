using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;

namespace OniTests
{
    /// <summary>
    /// A whole plan, written as text, turned into the orders a player would give: the Duplicants still do the work, with
    /// the colony's own materials and research. Argument: "check file" (reports what fails, leaves nothing behind) or
    /// "do file". Pause first. One command per line, '#' starts a comment; cells are x,y; a material is an element id, or
    /// nothing for the most plentiful that fits:
    ///   priority 1-9                                   for the orders that follow
    ///   dig x,y,w,h                                    natural ground in the rectangle
    ///   build Id x,y [material[+material]] [R90|R180|R270|FlipH|FlipV]
    ///   fill Id x,y,w,h [material]                     tiles or ladders
    ///   line Id x,y x,y [x,y ...] [material]           pipe, wire or rail along straight runs, joined
    ///   grid x,y ... end                               rows of characters, the last row at y; "key c dig" or "key c Id [material]" first
    ///   uproot x,y,w,h [PlantId]                       every wild plant there that can be reached
    ///   dig x,y,w,h Dirt                               only the cells of that element
    ///   harvest x,y,w,h                                every crop plant there, whenever it is ripe
    ///   uproot x,y | harvest x,y | deconstruct x,y | cancel x,y,w,h | sweep x,y,w,h | mop x,y,w,h
    ///   press x,y                                      the button of the thing there (examine a ruin, open a box); never takes an order back
    ///   bed Name x,y                                   gives the bed there to this Duplicant
    ///   raise x,y                                      gives what stands or is ordered there the current priority
    ///   slider x,y value                               the slider of the building there (a generator's refill level)
    ///   valve x,y grams                                grams a second a valve lets through
    ///   element x,y Id                                 what the filter or element sensor there looks for
    ///   threshold x,y value above|below                a sensor; temperature in °C, gas pressure in g, liquid in kg
    ///   battery x,y low high                           a smart battery: calls for power under low %, stops over high %
    ///   cut liquid|gas|wire|signal x,y [x,y ...]       takes out pipe, wire or automation wire there
    ///   wrangle x,y,w,h | redalert on|off
    ///   attack x,y,w,h [CritterId]                     hunt for meat: what it drops must be edible, or a recipe for it known
    ///   plant x,y SeedId                               in the farm tile or planter there
    ///   store x,y Tag[,Tag ...]|none                   what the storage there accepts; what it no longer takes falls out
    ///   recipe x,y RecipeText count                    count -1: for ever
    ///   research [now] TechId[,TechId ...]             with what it needs, added to the queue behind what runs (the lowest tier goes first); "now" replaces the queue
    ///   skill Name SkillId | job Name ChoreGroupId 0-5
    ///   schedule Name[,Name ...]|all 1-24[,n ...] Work|Hygene|Sleep|Recreation    those hours; named Duplicants get a schedule of their own
    ///   door x,y auto|open|locked
    ///   put x,y Tag                                    an egg in the incubator, a thing on the pedestal there
    /// Give a dig before the building that goes there: the game refuses a dig where a building is already ordered.
    /// </summary>
    public static class ColonyPlan
    {
        private static readonly List<GameObject> Made = new List<GameObject>();
        private static readonly List<string> Problems = new List<string>();
        private static readonly Dictionary<Tag, float> Needed = new Dictionary<Tag, float>();
        private static readonly Dictionary<KAnimGraphTileVisualizer, UtilityConnections> Joined = new Dictionary<KAnimGraphTileVisualizer, UtilityConnections>();
        private static readonly Dictionary<string, int> Counts = new Dictionary<string, int>();
        /// <summary>Cells an earlier line of the plan cancels: when checking, the old order still stands there.</summary>
        private static readonly HashSet<int> Cancelled = new HashSet<int>();
        /// <summary>Seeds the plan's uprooted plants will drop.</summary>
        private static readonly List<Tag> Uprooted = new List<Tag>();
        /// <summary>Cells the plan digs itself: a building ordered over them may take the order over.</summary>
        private static readonly HashSet<int> Dug = new HashSet<int>();
        /// <summary>Tiles and ladders the plan takes down: whoever walks over them loses the way.</summary>
        private static readonly HashSet<int> TakenDown = new HashSet<int>();
        private static Dictionary<Tag, float> _ground;
        private static bool _check;
        private static int _priority;
        private static int _line;

        /// <summary>What has cost a colony days each time it was passed over.</summary>
        private static readonly string[] Grave = { "opens the wall", "and BURY", "can they still get to", "is let out", "one cell high", "WILL WILT" };

        private const float CropMargin = 5f;

        /// <summary>
        /// Why no machine takes this heat (kDTU/s) out of the farm: one counts when it runs, reaches the farm (it stands in it, or
        /// a pipe from it passes through the farm or feeds the plot) and leaves its own heat neither in the farm nor in another cold place.
        /// Null when the cooling is enough.
        /// </summary>
        private static string Uncooled(PlantablePlot plot, HashSet<int> air, float here, float heat)
        {
            float taken = 0f;
            List<string> no = new List<string>();
            HashSet<int> farm = new HashSet<int>(air.SelectMany(c => new[] { c, c - Grid.WidthInCells, c + Grid.WidthInCells, c - 1, c + 1 })) { plot.GetComponent<Building>().GetUtilityInputCell() };
            foreach (BuildingComplete machine in Components.BuildingCompletes.Items.Where(b => b != null && b.GetMyWorldId() == ClusterManager.Instance.activeWorldId))
            {
                string id = machine.Def.PrefabID;
                if (id != "MassiveHeatSink" && id != "LiquidConditioner" && id != "AirConditioner")
                    continue;
                int at = Grid.PosToCell(machine.gameObject);
                string name = $"{Plain(machine.GetProperName())} at {Where(at)}";
                bool inside = air.Contains(at);
                if (!machine.GetComponent<Operational>().IsOperational)
                    no.Add(name + " does not run");
                else if (id == "MassiveHeatSink")
                {
                    // It cools the farm it stands in, or a pipe that passes it and the farm.
                    HashSet<int> around = new HashSet<int>(Enumerable.Range(-3, 7).SelectMany(dx => Enumerable.Range(-1, 6).Select(dy => Grid.OffsetCell(at, dx, dy))).Where(c => Grid.IsValidCell(c) && Grid.IsVisible(c)));
                    bool Loop(Func<int, UtilityNetwork> net) => around.Select(net).Where(n => n != null).Distinct().Any(n => farm.Any(c => Grid.IsValidCell(c) && net(c) == n));
                    if (inside || Loop(Game.Instance.liquidConduitSystem.GetNetworkForCell) || Loop(Game.Instance.gasConduitSystem.GetNetworkForCell))
                        taken -= machine.Def.ExhaustKilowattsWhenActive + machine.Def.SelfHeatKilowattsWhenActive;
                    else
                        no.Add(name + " stands outside the farm, and no pipe passes both");
                }
                else
                {
                    bool liquid = id == "LiquidConditioner";
                    int exit = machine.GetUtilityOutputCell();
                    UtilityNetwork Net(int c) => liquid ? Game.Instance.liquidConduitSystem.GetNetworkForCell(c) : Game.Instance.gasConduitSystem.GetNetworkForCell(c);
                    ConduitFlow.ConduitContents flow = (liquid ? Game.Instance.liquidConduitFlow : Game.Instance.gasConduitFlow).GetContents(exit);
                    UtilityNetwork net = Net(exit);
                    if (net == null || !farm.Any(c => Grid.IsValidCell(c) && Net(c) == net))
                        no.Add(name + " has no pipe through the farm");
                    else if (inside || Grid.Temperature[at] < 278.15f)
                        no.Add(name + " leaves its heat in the farm or in another cold place");
                    else if (flow.mass > 0f)
                        taken += 14f * flow.mass * ElementLoader.FindElementByHash(flow.element).specificHeatCapacity;
                    else
                        no.Add(name + " has an empty pipe");
                }
            }
            if (taken > 0f && taken >= heat)
                return null;
            return (taken > 0f ? $"the cooling there takes only {taken:0.#} kDTU/s" : "no machine cools this farm") + (no.Count > 0 ? " (" + string.Join("; ", no.Take(3)) + ")" : "");
        }

        /// <summary>What stops this crop in this plot, now or soon: the heat in its cell and what will change it, liquid, the gas it needs. Null when it fits.</summary>
        private static string Unfit(PlantablePlot plot, string seedId)
        {
            GameObject plant = Assets.TryGetPrefab(Assets.GetPrefab(seedId).GetComponent<PlantableSeed>()?.PlantID ?? Tag.Invalid);
            TemperatureVulnerable heat = plant?.GetComponent<TemperatureVulnerable>();
            if (plant == null || heat == null)
                return null;
            int cell = Grid.OffsetCell(Grid.PosToCell(plot.gameObject), plot.Direction == SingleEntityReceptacle.ReceptacleDirection.Bottom ? new CellOffset(0, -1) : new CellOffset(0, 1));
            if (!Grid.IsValidCell(cell) || Grid.Solid[cell])
                return null;
            List<string> why = new List<string>();
            float low = heat.TemperatureWarningLow, high = heat.TemperatureWarningHigh, here = Grid.Temperature[cell];
            bool Fits(float t) => t >= low + CropMargin && t <= high - CropMargin;
            string Say(float t) => $"{t - 273.15f:0} °C";
            string range = $"grows from {Say(low)} to {Say(high)}";
            if (Grid.Element[cell].IsLiquid)
                why.Add($"it stands in {Grid.Element[cell].name}");
            else if (Enumerable.Range(-3, 7).SelectMany(dx => Enumerable.Range(0, 3).Select(dy => Grid.OffsetCell(cell, dx, dy))).FirstOrDefault(c => Grid.IsValidCell(c) && Grid.IsVisible(c) && Grid.Element[c].IsLiquid && Grid.Mass[c] > 5f) is int pool && pool > 0)
                why.Add($"{Grid.Element[pool].name} beside it at {Where(pool)} can flood it");
            if (!Grid.Element[cell].IsLiquid && Grid.Element[cell].id != SimHashes.Vacuum && !Fits(here))
                why.Add($"{Say(here)} there now, {range}, {CropMargin:0} °C of margin needed");
            // What lies within ten cells without a wall between mixes with it sooner or later.
            HashSet<int> air = new HashSet<int> { cell };
            Queue<(int cell, int far)> next = new Queue<(int, int)>();
            next.Enqueue((cell, 0));
            while (next.Count > 0)
            {
                (int at, int far) = next.Dequeue();
                foreach (int n in new[] { at - 1, at + 1, at - Grid.WidthInCells, at + Grid.WidthInCells }.Where(n => far < 10 && Grid.IsValidCell(n) && Grid.IsVisible(n) && !Grid.Solid[n] && air.Add(n)))
                    next.Enqueue((n, far + 1));
            }
            int worst = air.Where(c => Grid.Mass[c] > 0.05f && !Fits(Grid.Temperature[c])).OrderByDescending(c => Mathf.Max(low - Grid.Temperature[c], Grid.Temperature[c] - high)).DefaultIfEmpty(-1).First();
            if (worst >= 0 && Fits(here))
                why.Add($"{Say(Grid.Temperature[worst])} in the open at {Where(worst)}, {range}: close it off or insulate");
            List<string> warm = Components.BuildingCompletes.Items.Where(b => b != null && air.Contains(Grid.PosToCell(b.gameObject)) && b.Def.ExhaustKilowattsWhenActive + b.Def.SelfHeatKilowattsWhenActive > 0.1f)
                .Select(b => $"{Plain(b.GetProperName())} ({b.Def.ExhaustKilowattsWhenActive + b.Def.SelfHeatKilowattsWhenActive:0.#} kDTU/s)").Distinct().ToList();
            if (warm.Count > 0 && here > high - 2f * CropMargin)
                why.Add("heated by " + string.Join(", ", warm.Take(4)));
            foreach (IrrigationMonitor.Def drinks in new[] { plant.GetDef<IrrigationMonitor.Def>() }.Where(d => d?.consumedElements != null))
                foreach (PlantElementAbsorber.ConsumeInfo drink in drinks.consumedElements)
                {
                    int pipe = plot.GetComponent<Building>().GetUtilityInputCell();
                    ConduitFlow.ConduitContents inside = plot.has_liquid_pipe_input && Grid.Objects[pipe, (int)ObjectLayer.LiquidConduit] != null ? Game.Instance.liquidConduitFlow.GetContents(pipe) : default;
                    List<int> pools = Enumerable.Range(0, Grid.CellCount).Where(c => Grid.IsVisible(c) && Grid.WorldIdx[c] == ClusterManager.Instance.activeWorldId && Grid.Element[c].IsLiquid && Grid.Element[c].HasTag(drink.tag) || Grid.IsVisible(c) && Grid.Element[c].tag == drink.tag && Grid.Element[c].IsLiquid).ToList();
                    float water = inside.mass > 0f ? inside.temperature : pools.Count > 0 ? pools.OrderBy(c => Grid.GetCellDistance(c, cell)).Take(20).Average(c => Grid.Temperature[c]) : here;
                    // The water waiting in the plot is not insulated: each plant on it heats (or cools) the space it stands in.
                    // What that does depends on how much there is to warm: the gas and the walls that conduct.
                    int plants = 1 + Components.PlantablePlots.GetItems(ClusterManager.Instance.activeWorldId).Count(p => p != null && p != plot && p.has_liquid_pipe_input && p.Occupant != null && air.Contains(Grid.CellAbove(Grid.PosToCell(p.gameObject))));
                    HashSet<int> walls = new HashSet<int>(air.SelectMany(c => new[] { c - 1, c + 1, c - Grid.WidthInCells, c + Grid.WidthInCells }).Where(c => Grid.IsValidCell(c) && Grid.IsVisible(c) && Grid.Solid[c] && Grid.Element[c].thermalConductivity > 0.1f && Grid.Insulation[c] > 200));
                    float holds = air.Concat(walls).Sum(c => Grid.Mass[c] * Grid.Element[c].specificHeatCapacity);
                    float brings = plants * drink.massConsumptionRate * 600f * ElementLoader.GetElement(SimHashes.Water.CreateTag()).specificHeatCapacity;
                    float later = here + (water - here) * (1f - Mathf.Exp(-10f * brings / Mathf.Max(1f, holds)));
                    if (seedId == "ColdWheatSeed")
                    {
                        if (Uncooled(plot, air, here, Mathf.Max(0f, water - here) * brings / 600f) is string uncooled)
                            why.Add($"{plants} planted on water at {Say(water)} bring {Mathf.Max(0f, water - here) * brings / 600f:0.#} kDTU/s; {uncooled}. Planted Sleet Wheat only with active cooling: the cold of the place is a stock that runs out");
                    }
                    else if (!Fits(water) && !Fits(later))
                        why.Add($"its water is at {Say(water)} ({(inside.mass > 0f ? "in the pipe" : "the nearest pool")}) and takes this space from {Say(here)} to about {Say(later)} in ten cycles with {plants} such plants, {range}: cool the water, or plant where there is more to warm");
                }
            if (plant.GetComponent<PressureVulnerable>() is PressureVulnerable gas && gas.safe_atmospheres != null && gas.safe_atmospheres.Count > 0 && Grid.Element[cell].IsGas && !gas.safe_atmospheres.Contains(Grid.Element[cell]))
                why.Add($"it needs {string.Join(" or ", gas.safe_atmospheres.Select(e => e.name))}, there is {Grid.Element[cell].name}");
            if (plant.GetDef<PollinationMonitor.Def>() != null && !Components.Brains.Items.Any(b => b != null && b.GetDef<PollinateMonitor.Def>() != null && Grid.IsVisible(Grid.PosToCell(b)) && Grid.GetCellDistance(Grid.PosToCell(b), cell) < 20))
                why.Add("it grows only when pollinated, and nothing that pollinates lives within 20 cells");
            return why.Count == 0 ? null : string.Join("; ", why);
        }

        public static IEnumerator Run(string arg, StringBuilder output)
        {
            string[] parts = (arg ?? "").Split(new[] { ' ' }, 2);
            if (parts.Length < 2 || (parts[0] != "check" && parts[0] != "do" && parts[0] != "anyway"))
            {
                output.Append("argument: check <file>, do <file>, or anyway <file>");
                yield break;
            }
            if (parts[0] == "do")
            {
                // Warnings read after the order is given are warnings ignored.
                StringBuilder first = new StringBuilder();
                yield return Run("check " + parts[1], first);
                List<string> grave = first.ToString().Split('\n').Where(l => l.StartsWith("PROBLEM") && Grave.Any(l.Contains)).ToList();
                if (grave.Count > 0)
                {
                    output.Append("NOTHING ORDERED. Change the plan, or give it with \"anyway\" and the reason in the log:\n").Append(string.Join("\n", grave)).Append('\n');
                    yield break;
                }
            }
            Made.Clear(); Problems.Clear(); Uprooted.Clear(); Needed.Clear(); Joined.Clear(); Counts.Clear(); Cancelled.Clear(); Dug.Clear(); TakenDown.Clear(); _ground = null;
            _check = parts[0] == "check";
            _priority = 5;
            bool paused = Kit.Paused;
            Kit.Pause();
            string[] lines = File.ReadAllLines(parts[1]);
            Dictionary<char, string> keys = new Dictionary<char, string>();
            for (_line = 0; _line < lines.Length; _line++)
            {
                string line = lines[_line].Split('#')[0].Trim();
                if (lines[_line].StartsWith("key ") || lines[_line].StartsWith("grid "))
                    line = lines[_line].TrimEnd();
                if (line.Length == 0)
                    continue;
                try
                {
                    string[] w = line.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                    if (w[0] == "key")
                        keys[line[4]] = line.Substring(6).Trim();
                    else if (w[0] == "grid")
                        Rows(lines, Point(w[1]), keys);
                    else
                        Command(w);
                }
                catch (Exception e) { Problem($"{e.GetType().Name}: {e.Message}"); }
                // A cancelled order leaves the map a frame later; a new one in its place would be lost.
                if (!_check && line.StartsWith("cancel "))
                    yield return Kit.Frames(3);
            }
            yield return Kit.Frames(2);
            foreach (KeyValuePair<Tag, float> need in Needed)
            {
                float have = ClusterManager.Instance.activeWorld.worldInventory.GetAmount(need.Key, false);
                if (have < need.Value)
                    Problems.Add($"material: {need.Key} needs {need.Value:0} kg, {have:0} kg loose or stored (digging may give more)");
            }
            CheckFloors();
            CheckDugFloors();
            CheckFallingRoofs();
            CheckUndugSites();
            CheckOpenedLiquids();
            CheckOpenedRooms();
            CheckWays();
            CheckHeatSources();
            CheckHardness();
            List<Building> all = Components.BuildingCompletes.Items.Select(b => (Building)b).Concat(UnityEngine.Object.FindObjectsByType<Constructable>(FindObjectsSortMode.None).Select(c => c.GetComponent<Building>()))
                .Where(b => b != null && b.GetMyWorldId() == ClusterManager.Instance.activeWorldId).Distinct().ToList();
            CheckPower(all);
            CheckPorts(all);
            CheckLines(all);
            CheckSeeds();
            output.Append(_check ? "CHECK, nothing ordered\n" : "ORDERED\n");
            output.Append(string.Join(", ", Counts.Select(c => $"{c.Value} {c.Key}"))).Append('\n');
            output.Append("materials: " + string.Join(", ", Needed.Select(n => $"{n.Key} {n.Value:0} kg"))).Append('\n');
            // The same complaint about many cells is one line.
            foreach (IGrouping<string, (string text, string cell)> problem in Problems.Distinct().Select(p => System.Text.RegularExpressions.Regex.Match(p, @"^(.*) (\d+,\d+)$")  is { Success: true } m ? (m.Groups[1].Value, m.Groups[2].Value) : (p, "")).GroupBy(p => p.Item1))
                output.Append($"PROBLEM {problem.Key} {string.Join(" ", problem.Take(5).Select(p => p.cell))}{(problem.Count() > 5 ? $" and {problem.Count() - 5} more" : "")}\n");
            if (_check)
            {
                foreach (KeyValuePair<KAnimGraphTileVisualizer, UtilityConnections> joined in Joined)
                    if (joined.Key != null && !Made.Contains(joined.Key.gameObject))
                        SetJoins(joined.Key, joined.Value);
                foreach (GameObject made in Made.Where(m => m != null))
                    made.Trigger((int)GameHashes.Cancel);
                for (int i = 0; i < 60 && Made.Any(m => m != null); i++)
                    yield return Kit.Frames(1);
                int left = Made.Count(m => m != null);
                if (left > 0)
                    output.Append($"PROBLEM {left} trial orders could not be taken back\n");
            }
            if (!paused)
                Kit.Unpause();
        }

        /// <summary>The game takes an order for a building without a floor and then waits for ever; this says so at once.</summary>
        private static void CheckFloors()
        {
            foreach (Building site in Made.Where(m => m != null).Select(m => m.GetComponent<Building>()).Where(b => b != null && b.Def.BuildLocationRule == BuildLocationRule.OnFloor))
                foreach (CellOffset offset in site.Def.PlacementOffsets.Where(o => o.y == 0))
                {
                    int floor = Grid.CellBelow(Grid.OffsetCell(Grid.PosToCell(site), offset));
                    string what = Plain(site.Def.Name) + " at " + Where(Grid.PosToCell(site));
                    if (Grid.Objects[floor, (int)ObjectLayer.FoundationTile] != null)
                        continue;
                    if (!Grid.Solid[floor])
                    {
                        Problems.Add($"{what}: no floor at {Where(floor)}{(_check ? "" : ", not ordered")}");
                        if (!_check)
                            site.Trigger((int)GameHashes.Cancel);
                        break;
                    }
                    if (Grid.Objects[floor, (int)ObjectLayer.DigPlacer] != null)
                        Problems.Add($"{what}: its floor at {Where(floor)} is being dug");
                    else if (Grid.Element[floor].sublimateId != 0)
                        Problems.Add($"{what}: its floor at {Where(floor)} is {Plain(Grid.Element[floor].name)}, which evaporates");
                }
        }

        /// <summary>Anything built inside natural ground digs it out first: a wire through a floor takes the floor away.</summary>
        private static void CheckDugFloors()
        {
            foreach (Building site in Made.Where(m => m != null).Select(m => m.GetComponent<Building>()).Where(b => b != null && b.Def.ObjectLayer != ObjectLayer.FoundationTile))
                foreach (int cell in site.PlacementCells.Where(c => Grid.Solid[c] && Grid.Objects[c, (int)ObjectLayer.FoundationTile] == null))
                {
                    GameObject above = Grid.Objects[Grid.CellAbove(cell), (int)ObjectLayer.Building];
                    if (above != null && !Made.Contains(above) && above.GetComponent<Building>()?.Def.BuildLocationRule == BuildLocationRule.OnFloor)
                        Problems.Add($"{Plain(site.Def.Name)} at {Where(cell)} digs out the floor of {Plain(above.GetProperName())}: put a tile there first");
                }
        }

        /// <summary>Snow, sand and regolith fall once the cell below is dug, and take with them the floor of what stands on them.</summary>
        private static void CheckFallingRoofs()
        {
            foreach (int cell in Made.Where(m => m != null && m.GetComponent<Building>() == null).Select(m => Grid.PosToCell(m)).Where(c => Grid.Solid[c]))
            {
                int roof = Grid.CellAbove(cell);
                if (Grid.IsValidCell(roof) && Grid.IsVisible(roof) && Grid.Solid[roof] && Grid.Element[roof].IsUnstable && Grid.Objects[roof, (int)ObjectLayer.FoundationTile] == null
                    && Grid.Objects[roof, (int)ObjectLayer.DigPlacer] == null)
                {
                    int height = 1;
                    while (Grid.IsValidCell(roof + height * Grid.WidthInCells) && Grid.IsVisible(roof + height * Grid.WidthInCells) && Grid.Solid[roof + height * Grid.WidthInCells] && Grid.Element[roof + height * Grid.WidthInCells].IsUnstable)
                        height++;
                    HashSet<string> below = new HashSet<string>();
                    int fall = Grid.CellBelow(cell);
                    for (; Grid.IsValidCell(fall) && !Grid.Solid[fall]; fall = Grid.CellBelow(fall))
                        if (Grid.Objects[fall, (int)ObjectLayer.Building] is GameObject hit)
                            below.Add(Plain(hit.GetProperName()));
                    Problems.Add($"{height} cells of {Plain(Grid.Element[roof].name)} fall down to y {Grid.CellRow(Grid.CellAbove(fall))} once dug: {Where(cell)}"
                        + (below.Count == 0 ? "" : " and BURY " + string.Join(", ", below)));
                }
            }
        }

        /// <summary>A site in natural ground is dug out only once its material has arrived: when the way to the material leads through it, all wait.</summary>
        private static void CheckUndugSites()
        {
            foreach (Building site in Made.Where(m => m != null).Select(m => m.GetComponent<Building>()).Where(b => b != null && b.Def.ObjectLayer == ObjectLayer.Building))
                if (site.PlacementCells.FirstOrDefault(c => Grid.Solid[c] && !Grid.Foundation[c] && Grid.Objects[c, (int)ObjectLayer.DigPlacer] == null && !Dug.Contains(c)) is int cell && cell != 0)
                    Problems.Add($"{Plain(site.Def.Name)} in undug ground, order the dig in an earlier line: {Where(cell)}");
        }

        /// <summary>Liquid let go by a dig runs onto the digger and can close the only way out.</summary>
        private static void CheckOpenedLiquids()
        {
            // A pipe or a wire through rock digs that rock out as well; a tile closes the cell again.
            foreach (int cell in Made.Where(m => m != null && m.GetComponent<Building>()?.Def.ObjectLayer != ObjectLayer.FoundationTile)
                         .SelectMany(m => m.GetComponent<Building>() is Building site ? site.PlacementCells : new[] { Grid.PosToCell(m) }).Where(c => Grid.Solid[c] && !Grid.Foundation[c]).Distinct())
                foreach (int next in new[] { Grid.CellAbove(cell), Grid.CellLeft(cell), Grid.CellRight(cell) })
                    if (Grid.IsValidCell(next) && Grid.IsVisible(next) && Grid.Element[next].IsLiquid && Grid.Mass[next] > 100f)
                    {
                        Problems.Add($"{Plain(Grid.Element[next].name)} is let out (where does the digger stand, what does it breathe, how does it leave?) by the digs at {Where(cell)}");
                        break;
                    }
        }

        /// <summary>
        /// A machine in the room of a geyser or within eight cells of it, whose limit in the chosen material is under what the geyser
        /// gives: between eruptions all is cool there, so the reading on the spot says nothing.
        /// </summary>
        private static void CheckHeatSources()
        {
            foreach (GameObject made in Made.Where(m => m != null))
            {
                Building site = made.GetComponent<Building>();
                if (site == null || !site.Def.Overheatable)
                    continue;
                Element metal = made.GetComponent<Constructable>()?.SelectedElementsTags is IList<Tag> chosen && chosen.Count > 0 ? ElementLoader.GetElement(chosen[0]) : null;
                float limit = site.Def.OverheatTemperature + (metal?.attributeModifiers.Where(a => a.AttributeId == Db.Get().BuildingAttributes.OverheatTemperature.Id).Sum(a => a.Value) ?? 0f);
                int cell = Grid.PosToCell(made);
                foreach (Geyser geyser in Components.Geysers.GetItems(made.GetMyWorldId()).Where(g => Grid.IsVisible(Grid.PosToCell(g))))
                {
                    int mouth = Grid.CellAbove(Grid.PosToCell(geyser));
                    float gives = geyser.configuration.GetTemperature();
                    if (gives > limit && (Grid.GetCellDistance(mouth, cell) <= 8 || Game.Instance.roomProber.GetCavityForCell(mouth) is CavityInfo room && room == Game.Instance.roomProber.GetCavityForCell(cell)))
                        Problems.Add($"{Plain(site.Def.Name)} overheats at {limit - 273.15f:0} °C{(metal == null ? "" : " in " + Plain(metal.name))}, and {Plain(geyser.GetProperName())} {Where(mouth)} gives {gives - 273.15f:0} °C (cool between eruptions): better metal, cooling, or farther away: {Where(cell)}");
                }
            }
        }

        /// <summary>Ways: a Duplicant is two cells high, and a way somebody uses goes when the ground under it is dug.</summary>
        private static void CheckWays()
        {
            HashSet<int> dug = new HashSet<int>(Made.Where(m => m != null && m.GetComponent<Building>() == null).Select(m => Grid.PosToCell(m)));
            dug.UnionWith(Dug);
            dug.UnionWith(TakenDown);
            HashSet<int> floors = new HashSet<int>(Made.Where(m => m != null && m.GetComponent<Building>() != null).SelectMany(m => m.GetComponent<Building>().PlacementCells));
            bool Shut(int cell) => !Grid.IsValidCell(cell) || Grid.Solid[cell] && !dug.Contains(cell);
            List<int> low = dug.Where(c => Grid.Solid[c] && Shut(Grid.CellAbove(c)) && Shut(Grid.CellBelow(c)) && !Shut(Grid.CellLeft(c)) && !Shut(Grid.CellRight(c))).ToList();
            HashSet<int> rungs = new HashSet<int>(Made.Where(m => m != null && m.GetComponent<Building>()?.Def.BuildingComplete.GetComponent<Ladder>() != null).Select(m => Grid.PosToCell(m)));
            low.AddRange(rungs.Where(c => Shut(Grid.CellAbove(c)) && (rungs.Contains(Grid.CellLeft(c)) || rungs.Contains(Grid.CellRight(c)))));
            HashSet<int> floor = new HashSet<int>(Made.Where(m => m != null && m.GetComponent<Building>()?.Def.ObjectLayer == ObjectLayer.FoundationTile).Select(m => Grid.PosToCell(m)));
            low.AddRange(floor.Select(Grid.CellAbove).Where(c => !Shut(c) && !floor.Contains(c) && Shut(Grid.CellAbove(c)) && floor.Contains(Grid.CellDownLeft(c)) && floor.Contains(Grid.CellDownRight(c))));
            if (low.Count > 0)
                Problems.Add($"a way only one cell high, nobody fits through: {string.Join(" ", low.Take(6).Select(Where))}");
            List<int> shut = Made.Where(m => m != null && m.GetComponent<Building>() != null && m.GetComponent<Building>().Def.ObjectLayer == ObjectLayer.FoundationTile)
                .Select(m => Grid.PosToCell(m)).Where(c => !Grid.Solid[c] && (MinionGroupProber.Get().IsReachable(c) || MinionGroupProber.Get().IsReachable(Grid.CellBelow(c)))).ToList();
            if (shut.Count > 0)
                Problems.Add($"a tile stands in a way in use or takes its head room (who is shut in, what is cut off?): {string.Join(" ", shut.Take(6).Select(Where))}");
            List<int> lost = dug.Where(c => Grid.Solid[c] && !floors.Contains(c) && Grid.IsValidCell(Grid.CellAbove(c)) && !Grid.Solid[Grid.CellAbove(c)] && !dug.Contains(Grid.CellAbove(c))
                && !Grid.HasLadder[Grid.CellAbove(c)] && MinionGroupProber.Get().IsReachable(Grid.CellAbove(c))).ToList();
            if (lost.Count > 0)
            {
                List<string> beside = lost.SelectMany(c => Enumerable.Range(-4, 9).Select(x => Grid.OffsetCell(c, x, 1))).Where(c => Grid.IsValidCell(c) && Grid.Objects[c, (int)ObjectLayer.Building] != null)
                    .Select(c => Grid.Objects[c, (int)ObjectLayer.Building]).Distinct().Where(b => b.GetComponent<Building>() != null && b.GetComponent<Ladder>() == null && b.GetComponent<Workable>() != null).Select(b => $"{Plain(b.GetProperName())} {Where(Grid.PosToCell(b))}").ToList();
                Problems.Add($"the floor of a way in use goes: {string.Join(" ", lost.Take(6).Select(Where))}{(beside.Count > 0 ? "; can they still get to " + string.Join(", ", beside.Take(5)) + "?" : "")}");
            }
        }

        /// <summary>A pipe, a wire or a dig through the natural wall of a room takes that wall away: no room any more, and its gas mixes.</summary>
        private static void CheckOpenedRooms()
        {
            foreach (GameObject made in Made.Where(m => m != null))
            {
                Building site = made.GetComponent<Building>();
                if (site != null && site.Def.IsFoundation)
                    continue;
                foreach (int cell in (site == null ? new[] { Grid.PosToCell(made) } : site.PlacementCells).Where(c => Grid.Solid[c] && !Grid.Foundation[c]))
                {
                    List<CavityInfo> sides = new[] { Grid.CellAbove(cell), Grid.CellBelow(cell), Grid.CellLeft(cell), Grid.CellRight(cell) }
                        .Where(c => Grid.IsValidCell(c) && Grid.IsVisible(c) && !Grid.Solid[c]).Select(c => Game.Instance.roomProber.GetCavityForCell(c)).Where(c => c != null).Distinct().ToList();
                    Room room = sides.Select(c => c.room).FirstOrDefault(r => r != null && r.roomType != Db.Get().RoomTypes.Neutral);
                    if (sides.Count > 1 && room != null)
                        Problems.Add($"{(site == null ? "dig" : Plain(site.Def.Name))} at {Where(cell)} opens the wall of the {Plain(room.GetProperName())}: a tile has to close it again");
                }
            }
        }

        /// <summary>Ground too hard for everybody's skills, in digs and under buildings: such an order stays for ever.</summary>
        private static void CheckHardness()
        {
            foreach (IGrouping<Element, int> rock in Made.Where(m => m != null).SelectMany(m => m.GetComponent<Building>() is Building site ? site.PlacementCells : new[] { Grid.PosToCell(m) })
                         .Where(c => Grid.Solid[c] && !Grid.Foundation[c]).Distinct().GroupBy(c => Grid.Element[c]))
            {
                int hardness = rock.Key.hardness;
                string perk = hardness >= 251 ? Db.Get().SkillPerks.CanDigRadioactiveMaterials.Id : hardness >= 200 ? Db.Get().SkillPerks.CanDigSuperDuperHard.Id
                    : hardness >= 150 ? Db.Get().SkillPerks.CanDigNearlyImpenetrable.Id : hardness >= 50 ? Db.Get().SkillPerks.CanDigVeryFirm.Id : null;
                if (perk != null && !Kit.Dupes().Any(d => d.GetComponent<MinionResume>()?.HasPerk(perk) == true))
                    Problems.Add($"{rock.Count()} cells of {Plain(rock.Key.name)} ({string.Join(" ", rock.Take(4).Select(Where))}{(rock.Count() > 4 ? " ..." : "")}) cannot be dug: hardness {hardness} needs the skill {string.Join(" or ", Db.Get().Skills.GetSkillsWithPerk(perk).Select(s => s.Id))}, which nobody has");
            }
        }

        /// <summary>Every circuit the plan adds a consumer to: what it asks for with everything on, against its generators and its weakest wire.</summary>
        private static void CheckPower(List<Building> all)
        {
            Dictionary<int, int> bridges = new Dictionary<int, int>();
            foreach (Building bridge in all)
                if (bridge.GetComponent<WireUtilityNetworkLink>() is WireUtilityNetworkLink link)
                {
                    link.GetCells(out int one, out int two);
                    bridges[one] = two;
                    bridges[two] = one;
                }
            HashSet<int> looked = new HashSet<int>();
            foreach (Building consumer in Made.Where(m => m != null).Select(m => m.GetComponent<Building>()).Where(b => b != null && b.Def.RequiresPowerInput))
            {
                int start = consumer.GetPowerInputCell();
                if (looked.Contains(start))
                    continue;
                HashSet<int> net = new HashSet<int> { start };
                Queue<int> open = new Queue<int>(net);
                float wire = float.MaxValue;
                while (open.Count > 0)
                {
                    int cell = open.Dequeue();
                    List<int> next = new List<int>();
                    if (bridges.TryGetValue(cell, out int far))
                        next.Add(far);
                    if (Grid.Objects[cell, (int)ObjectLayer.Wire] is GameObject piece && piece != null && piece.GetComponent<KAnimGraphTileVisualizer>() is KAnimGraphTileVisualizer joins)
                    {
                        if (piece.GetComponent<Building>().Def.BuildingComplete.GetComponent<Wire>() is Wire kind)
                            wire = Mathf.Min(wire, Wire.GetMaxWattageAsFloat(kind.MaxWattageRating));
                        if ((joins.Connections & UtilityConnections.Left) != 0) next.Add(Grid.CellLeft(cell));
                        if ((joins.Connections & UtilityConnections.Right) != 0) next.Add(Grid.CellRight(cell));
                        if ((joins.Connections & UtilityConnections.Up) != 0) next.Add(Grid.CellAbove(cell));
                        if ((joins.Connections & UtilityConnections.Down) != 0) next.Add(Grid.CellBelow(cell));
                    }
                    foreach (int cell2 in next.Where(net.Add))
                        open.Enqueue(cell2);
                }
                looked.UnionWith(net);
                string what = $"{Plain(consumer.Def.Name)} at {Where(Grid.PosToCell(consumer))}";
                if (Grid.Objects[start, (int)ObjectLayer.Wire] == null)
                {
                    Problems.Add($"power: {what} has no wire at its plug {Where(start)}");
                    continue;
                }
                float asks = all.Where(b => b.Def.RequiresPowerInput && net.Contains(b.GetPowerInputCell())).Sum(b => b.Def.EnergyConsumptionWhenActive);
                List<Building> makers = all.Where(b => b.Def.RequiresPowerOutput && net.Contains(b.GetPowerOutputCell())).ToList();
                float gives = makers.Sum(b => b.Def.GeneratorWattageRating);
                int cranks = makers.Count(b => b.Def.PrefabID == "ManualGenerator");
                if (asks > gives)
                    Problems.Add($"power: on the circuit of {what} everything together asks for {asks:0} W, the generators give {gives:0} W{(cranks > 0 ? $" ({cranks} of them by hand, only while a Duplicant runs)" : "")}");
                if (asks > wire)
                    Problems.Add($"power: the circuit of {what} asks for {asks:0} W, its weakest wire carries {wire:0} W");
            }
        }

        /// <summary>Two buildings with a pipe end in the same cell, which the game takes as an order and then never connects.</summary>
        private static void CheckPorts(List<Building> all)
        {
            IEnumerable<(ConduitType pipe, int cell)> Ends(Building b)
            {
                if (b.Def.InputConduitType != ConduitType.None) yield return (b.Def.InputConduitType, b.GetUtilityInputCell());
                if (b.Def.OutputConduitType != ConduitType.None) yield return (b.Def.OutputConduitType, b.GetUtilityOutputCell());
            }
            HashSet<Building> planned = new HashSet<Building>(Made.Where(m => m != null).Select(m => m.GetComponent<Building>()).Where(b => b != null));
            foreach (var shared in all.Concat(planned).Distinct().SelectMany(b => Ends(b).Select(end => (end, b))).GroupBy(e => e.end))
                if (shared.Select(e => Grid.PosToCell(e.b)).Distinct().Count() > 1 && shared.Any(e => planned.Contains(e.b)))
                    Problems.Add($"{string.Join(" and ", shared.Select(e => $"{Plain(e.b.Def.Name)} at {Where(Grid.PosToCell(e.b))}"))} both have a {shared.Key.pipe} pipe end at {Where(shared.Key.cell)}: leave a cell between them");
        }

        /// <summary>A new pipe that touches another joins it; an automation wire that passes a control input commands that machine too.</summary>
        private static void CheckLines(List<Building> all)
        {
            List<Building> here = all.Concat(Made.Where(m => m != null).Select(m => m.GetComponent<Building>()).Where(b => b != null)).Distinct().ToList();
            foreach ((ObjectLayer layer, ConduitType type) in new[] { (ObjectLayer.LiquidConduit, ConduitType.Liquid), (ObjectLayer.GasConduit, ConduitType.Gas) })
            {
                Dictionary<int, KAnimGraphTileVisualizer> pipes = new Dictionary<int, KAnimGraphTileVisualizer>();
                foreach (Building pipe in here.Where(b => b.Def.ObjectLayer == layer && b.GetComponent<KAnimGraphTileVisualizer>() != null))
                    pipes[Grid.PosToCell(pipe)] = pipe.GetComponent<KAnimGraphTileVisualizer>();
                ConduitFlow flow = Conduit.GetFlowManager(type);
                HashSet<int> seen = new HashSet<int>();
                foreach (int first in pipes.Where(p => Made.Contains(p.Value.gameObject) || Joined.ContainsKey(p.Value)).Select(p => p.Key).ToList())
                {
                    Dictionary<Tag, int> carries = new Dictionary<Tag, int>();
                    Queue<int> next = new Queue<int>(new[] { first });
                    HashSet<int> net = new HashSet<int>();
                    while (next.Count > 0)
                    {
                        int cell = next.Dequeue();
                        if (!pipes.TryGetValue(cell, out KAnimGraphTileVisualizer pipe) || !seen.Add(cell))
                            continue;
                        net.Add(cell);
                        if (flow.HasConduit(cell) && flow.GetContents(cell) is ConduitFlow.ConduitContents inside && inside.mass > 0.01f)
                            carries[ElementLoader.FindElementByHash(inside.element).tag] = cell;
                        foreach ((UtilityConnections side, int beside) in new[] { (UtilityConnections.Left, Grid.CellLeft(cell)), (UtilityConnections.Right, Grid.CellRight(cell)), (UtilityConnections.Up, Grid.CellAbove(cell)), (UtilityConnections.Down, Grid.CellBelow(cell)) })
                            if ((pipe.Connections & side) != 0)
                                next.Enqueue(beside);
                    }
                    foreach (Building user in here.Where(b => b.Def.InputConduitType == type && net.Contains(b.GetUtilityInputCell())))
                        if (user.GetComponent<ConduitConsumer>() is ConduitConsumer wants && wants.capacityTag != GameTags.Any && ElementLoader.GetElement(wants.capacityTag) != null)
                            carries[wants.capacityTag] = user.GetUtilityInputCell();
                    if (carries.Count > 1)
                        Problems.Add($"one pipe system for {string.Join(" and ", carries.Select(c => $"{Plain(c.Key.ProperName())} ({Where(c.Value)})"))}: they mix and break the machines; cross with a bridge: {Where(first)}");
                }
            }
            HashSet<int> wires = new HashSet<int>(Made.Where(m => m != null && m.GetComponent<Building>()?.Def.ObjectLayer == ObjectLayer.LogicWire).Select(m => Grid.PosToCell(m)));
            foreach (Building site in here.Where(b => b.GetComponent<LogicPorts>()?.inputPortInfo != null))
                foreach (LogicPorts.Port port in site.GetComponent<LogicPorts>().inputPortInfo)
                {
                    int cell = Grid.OffsetCell(Grid.PosToCell(site), site.GetComponent<Rotatable>()?.GetRotatedCellOffset(port.cellOffset) ?? port.cellOffset);
                    if (wires.Contains(cell))
                        Problems.Add($"the automation wire commands {Plain(site.Def.Name)} at {Where(Grid.PosToCell(site))}: without a green signal it stands still; meant? {Where(cell)}");
                }
        }

        /// <summary>A seed lying loose is planted elsewhere by Pips or forgotten: a place for it comes first.</summary>
        private static void CheckSeeds()
        {
            if (Uprooted.Count == 0)
                return;
            int plots = UnityEngine.Object.FindObjectsByType<PlantablePlot>(FindObjectsSortMode.None).Count(p => p.GetMyWorldId() == ClusterManager.Instance.activeWorldId && p.GetComponent<BuildingComplete>() != null
                && p.Occupant == null && p.GetActiveRequest == null && MinionGroupProber.Get().IsReachable(Grid.PosToCell(p)));
            if (plots < Uprooted.Count)
                Problems.Add($"{Uprooted.Count} plants to uproot ({string.Join(", ", Uprooted.GroupBy(t => t.Name).Select(g => $"{g.Count()} {g.Key}"))}) but only {plots} finished planters free: build those first, or Pips take the seeds");
        }

        private static string Plain(string text) => STRINGS.UI.StripLinkFormatting(text);

        private static void Problem(string text) => Problems.Add($"line {_line + 1}: {text}");

        private static void Count(string what) => Counts[what] = (Counts.TryGetValue(what, out int n) ? n : 0) + 1;

        private static Vector2I Point(string text)
        {
            int[] n = text.Split(',').Select(int.Parse).ToArray();
            return new Vector2I(n[0], n[1]);
        }

        private static bool IsPoint(string text) => text.Length > 2 && char.IsDigit(text[0]) && text.Contains(",");

        private static IEnumerable<int> Cells(string rect)
        {
            int[] n = rect.Split(',').Select(int.Parse).ToArray();
            if (n.Length == 2) n = new[] { n[0], n[1], 1, 1 };
            for (int y = n[1]; y < n[1] + n[3]; y++)
                for (int x = n[0]; x < n[0] + n[2]; x++)
                    yield return Grid.XYToCell(x, y);
        }

        private static int CellAt(string point)
        {
            Vector2I p = Point(point);
            return Grid.XYToCell(p.x, p.y);
        }

        private static string Where(int cell)
        {
            Grid.CellToXY(cell, out int x, out int y);
            return $"{x},{y}";
        }

        private static void Rows(string[] lines, Vector2I corner, Dictionary<char, string> keys)
        {
            List<(string text, int line)> rows = new List<(string, int)>();
            for (_line++; _line < lines.Length && lines[_line].Trim() != "end"; _line++)
                rows.Add((lines[_line], _line));
            int end = _line;
            for (int r = rows.Count - 1; r >= 0; r--)
                for (int i = 0; i < rows[r].text.Length; i++)
                {
                    char c = rows[r].text[i];
                    if (c == '.' || c == ' ')
                        continue;
                    _line = rows[r].line;
                    int cell = Grid.XYToCell(corner.x + i, corner.y + rows.Count - 1 - r);
                    if (!keys.TryGetValue(c, out string key))
                        Problem($"no key for '{c}'");
                    else if (key == "dig")
                        Dig(cell);
                    else
                    {
                        string[] k = key.Split(' ');
                        Place(k[0], cell, k.Skip(1).ToArray());
                    }
                }
            _line = end;
        }

        private static void Command(string[] w)
        {
            switch (w[0])
            {
                case "priority": _priority = int.Parse(w[1]); return;
                case "dig": foreach (int cell in Cells(w[1]).Where(c => w.Length < 3 || Grid.IsVisible(c) && Grid.Solid[c] && Grid.Element[c].id.ToString() == w[2])) Dig(cell); return;
                case "build": Place(w[1], CellAt(w[2]), w.Skip(3).ToArray()); return;
                case "fill": foreach (int cell in Cells(w[2])) Place(w[1], cell, w.Skip(3).ToArray()); return;
                case "line": Line(w[1], w.Skip(2).Where(IsPoint).Select(Point).ToList(), w.Skip(2).Where(p => !IsPoint(p)).ToArray()); return;
                case "cancel":
                    foreach (int cell in Cells(w[1]))
                        for (int layer = 0; layer < (int)ObjectLayer.NumLayers; layer++)
                            if (Grid.Objects[cell, layer] is GameObject go && go != null && (go.GetComponent<Constructable>() != null || go.GetComponent<Diggable>() != null))
                            {
                                Cancelled.UnionWith(go.GetComponent<Building>() is Building old ? old.PlacementCells : new[] { cell });
                                Act("cancelled", () => go.Trigger((int)GameHashes.Cancel));
                            }
                    return;
                case "uproot":
                    if (w[1].Count(c => c == ',') == 3)
                    {
                        HashSet<int> patch = new HashSet<int>(Cells(w[1]));
                        foreach (Uprootable one in Components.Uprootables.Items.Where(u => u != null && patch.Contains(Grid.PosToCell(u.gameObject)) && Grid.IsVisible(Grid.PosToCell(u.gameObject))
                                     && (w.Length < 3 || u.PrefabID().Name == w[2]) && u.GetComponent<ReceptacleMonitor>()?.Replanted != true && MinionGroupProber.Get().IsReachable(u)).ToList())
                            Command(new[] { "uproot", Where(Grid.PosToCell(one.gameObject)) });
                        return;
                    }
                    Uprootable plant = At(CellAt(w[1]), ObjectLayer.Plants, ObjectLayer.Building)?.GetComponent<Uprootable>();
                    if (plant != null && !MinionGroupProber.Get().IsReachable(plant)) Problem($"nobody can reach {w[1]} now (a way is 2 cells high everywhere)");
                    if (plant == null) Problem("nothing to uproot at " + w[1]);
                    else if (plant.GetComponent<SeedProducer>() is SeedProducer seeds && Assets.TryGetPrefab(seeds.seedInfo.seedId)?.GetComponent<PlantableSeed>() != null) Uprooted.Add(seeds.seedInfo.seedId);
                    if (plant != null && plant.GetComponent<Crop>() is Crop wild && plant.GetComponent<ReceptacleMonitor>()?.Replanted != true && wild.cropVal.products.Any(p => EdiblesManager.TryGetFoodInfo(p.cropId, out EdiblesManager.FoodInfo fruit)))
                        Count("wild food plants to uproot (each feeds for nothing where it stands: have a reason)");
                    if (plant != null) Act("to uproot", () => { plant.MarkForUproot(); SetPriority(plant.gameObject); });
                    return;
                case "harvest":
                    if (w[1].Count(c => c == ',') == 3)
                    {
                        HashSet<int> field = new HashSet<int>(Cells(w[1]));
                        foreach (HarvestDesignatable ripe in UnityEngine.Object.FindObjectsByType<HarvestDesignatable>(FindObjectsSortMode.None).Where(h => field.Contains(Grid.PosToCell(h)) && Grid.IsVisible(Grid.PosToCell(h)) && !h.HarvestWhenReady))
                            Act("to harvest when ready", () => ripe.SetHarvestWhenReady(true));
                        return;
                    }
                    HarvestDesignatable crop = At(CellAt(w[1]), ObjectLayer.Plants, ObjectLayer.Building)?.GetComponent<HarvestDesignatable>();
                    if (crop == null) Problem("nothing to harvest at " + w[1]);
                    else Act("to harvest when ready", () => crop.SetHarvestWhenReady(true));
                    return;
                case "deconstruct":
                    Deconstructable built = At(CellAt(w[1]), ObjectLayer.Building, ObjectLayer.FoundationTile, ObjectLayer.LadderTile)?.GetComponent<Deconstructable>();
                    if (built == null)
                    {
                        // A bridge lies under everything else, and two can lie on top of each other.
                        List<Deconstructable> bridges = Components.BuildingCompletes.Items.Where(b => b != null && b.Def.PrefabID.Contains("Bridge") && Grid.PosToCell(b.gameObject) == CellAt(w[1])).Select(b => b.GetComponent<Deconstructable>()).ToList();
                        foreach (Deconstructable bridge in bridges) Act("to deconstruct", () => { bridge.QueueDeconstruction(true); SetPriority(bridge.gameObject); });
                        if (bridges.Count == 0) Problem("nothing to deconstruct at " + w[1]);
                    }
                    else if (built.GetComponent<Building>()?.Def.ObjectLayer is ObjectLayer.FoundationTile or ObjectLayer.LadderTile && built.GetComponent<Building>().PlacementCells.All(c => !Made.Any(m => m != null && Grid.PosToCell(m) == c)))
                        TakenDown.UnionWith(built.GetComponent<Building>().PlacementCells);
                    if (built != null) Act("to deconstruct", () => { built.QueueDeconstruction(true); SetPriority(built.gameObject); });
                    return;
                case "raise":
                    GameObject target = new[] { ObjectLayer.Building, ObjectLayer.Plants, ObjectLayer.DigPlacer, ObjectLayer.FoundationTile, ObjectLayer.LiquidConduit, ObjectLayer.GasConduit, ObjectLayer.Wire }.Select(l => Grid.Objects[CellAt(w[1]), (int)l]).FirstOrDefault(g => g != null);
                    if (target == null) Problem("nothing at " + w[1]);
                    else Act("priority changed", () => SetPriority(target));
                    return;
                case "slider":
                    ISliderControl slider = At(CellAt(w[1]), ObjectLayer.Building)?.GetComponent<ISliderControl>();
                    if (slider == null) Problem("nothing with a slider at " + w[1]);
                    else Act("slider", () => slider.SetSliderValue(Number(w[2]), 0));
                    return;
                case "valve":
                    Valve valve = At(CellAt(w[1]), ObjectLayer.Building)?.GetComponent<Valve>();
                    if (valve == null) Problem("no valve at " + w[1]);
                    else if (Number(w[2]) / 1000f > valve.MaxFlow) Problem($"the valve at {w[1]} lets at most {valve.MaxFlow * 1000f:0} g/s through");
                    else Act("valve set (a Duplicant turns it)", () => { valve.ChangeFlow(Number(w[2]) / 1000f); SetPriority(valve.gameObject); });
                    return;
                case "element":
                    Filterable sieve = At(CellAt(w[1]), ObjectLayer.Building, ObjectLayer.LogicGate)?.GetComponent<Filterable>();
                    if (sieve == null) Problem("no filter or element sensor at " + w[1]);
                    else if (ElementLoader.GetElement(w[2]) == null) Problem("no such element: " + w[2]);
                    else Act("element chosen", () => sieve.SelectedTag = w[2]);
                    return;
                case "threshold":
                    IThresholdSwitch sensor = At(CellAt(w[1]), ObjectLayer.Building, ObjectLayer.LogicGate)?.GetComponent<IThresholdSwitch>();
                    if (sensor == null) Problem("no sensor with a threshold at " + w[1]);
                    else if (w[3] != "above" && w[3] != "below") Problem("above or below, not " + w[3]);
                    else Act("sensor set", () => { sensor.Threshold = sensor.ProcessedInputValue(Number(w[2])); sensor.ActivateAboveThreshold = w[3] == "above"; });
                    return;
                case "battery":
                    BatterySmart battery = At(CellAt(w[1]), ObjectLayer.Building)?.GetComponent<BatterySmart>();
                    if (battery == null) Problem("no smart battery at " + w[1]);
                    else if (Number(w[2]) >= Number(w[3])) Problem("low must be under high");
                    // The game's names are the other way round: DeactivateValue is the level that calls for power.
                    else Act("battery set", () => { battery.ActivateValue = Number(w[3]); battery.DeactivateValue = Number(w[2]); });
                    return;
                case "cut":
                    ObjectLayer[] layers = w[1] == "liquid" ? new[] { ObjectLayer.LiquidConduit } : w[1] == "gas" ? new[] { ObjectLayer.GasConduit } : w[1] == "wire" ? new[] { ObjectLayer.Wire } : w[1] == "signal" ? new[] { ObjectLayer.LogicWire } : null;
                    if (layers == null) { Problem("cut what? liquid, gas, wire or signal"); return; }
                    foreach (string point in w.Skip(2))
                        if (At(CellAt(point), layers)?.GetComponent<Deconstructable>() is Deconstructable piece) Act("to take out", () => { piece.QueueDeconstruction(true); SetPriority(piece.gameObject); });
                        else Problem($"no {w[1]} at {point}");
                    return;
                case "wrangle":
                    HashSet<int> pen = new HashSet<int>(Cells(w[1]));
                    List<Capturable> animals = Components.Capturables.Items.Where(c => c != null && pen.Contains(Grid.PosToCell(c.gameObject)) && c.IsCapturable()).ToList();
                    if (animals.Count == 0) Problem("no critter to wrangle in " + w[1]);
                    foreach (Capturable animal in animals) Act("to wrangle", () => animal.MarkForCapture(true, new PrioritySetting(PriorityScreen.PriorityClass.basic, _priority), true));
                    return;
                case "attack":
                    HashSet<int> hunt = new HashSet<int>(Cells(w[1]));
                    List<FactionAlignment> prey = Components.FactionAlignments.Items.Where(f => f != null && f.canBePlayerTargeted && hunt.Contains(Grid.PosToCell(f.gameObject)) && Grid.IsVisible(Grid.PosToCell(f.gameObject)) && (w.Length < 3 || f.PrefabID().Name == w[2])).ToList();
                    if (prey.Count == 0) Problem("nothing to attack in " + w[1]);
                    foreach (FactionAlignment one in prey) Act("to attack", () => { one.SetPlayerTargeted(true); SetPriority(one.gameObject); });
                    return;
                case "redalert":
                    AlertStateManager.Instance alert = ClusterManager.Instance.activeWorld.AlertManager;
                    if (alert.IsRedAlertToggledOn() != (w[1] == "on")) Act("red alert " + w[1], () => alert.ToggleRedAlert(w[1] == "on"));
                    return;
                case "press":
                    GameObject thing = At(CellAt(w[1]), ObjectLayer.Building);
                    List<ISidescreenButtonControl> buttons = thing == null ? new List<ISidescreenButtonControl>() : thing.GetAllSMI<ISidescreenButtonControl>().Concat(thing.GetComponents<ISidescreenButtonControl>()).ToList();
                    ISidescreenButtonControl button = buttons.FirstOrDefault(b => b.SidescreenEnabled() && b.SidescreenButtonInteractable());
                    if (button == null) Problem("no button to press at " + w[1]);
                    else if (button.SidescreenButtonText.StartsWith("Cancel")) Problem($"already ordered at {w[1]}: the button now says {button.SidescreenButtonText}");
                    else Act("pressed: " + button.SidescreenButtonText, () => button.OnSidescreenButtonPressed());
                    return;
                case "bed":
                    MinionIdentity sleeper = Dupe(w[1]);
                    Assignable bed = At(CellAt(w[2]), ObjectLayer.Building)?.GetComponent<Assignable>();
                    if (bed == null || bed.slotID != Db.Get().AssignableSlots.Bed.Id) Problem("no bed at " + w[2]);
                    else if (sleeper != null) Act("bed given", () => bed.Assign(sleeper.assignableProxy.Get()));
                    return;
                case "sweep":
                    HashSet<int> area = new HashSet<int>(Cells(w[1]));
                    foreach (Pickupable item in Components.Pickupables.Items.Where(p => p != null && area.Contains(Grid.PosToCell(p)) && p.GetComponent<Clearable>() != null).ToList())
                        Act("to sweep", () => item.GetComponent<Clearable>().MarkForClear());
                    return;
                case "mop":
                    foreach (int cell in Cells(w[1]).Where(c => Grid.Element[c].IsLiquid && Grid.Objects[c, (int)ObjectLayer.MopPlacer] == null))
                    {
                        if (Grid.Mass[cell] > MopTool.maxMopAmt) { Problem("too much liquid to mop at " + Where(cell)); continue; }
                        Act("to mop", () =>
                        {
                            GameObject mop = Util.KInstantiate(Assets.GetPrefab(new Tag("MopPlacer")));
                            Grid.Objects[cell, (int)ObjectLayer.MopPlacer] = mop;
                            mop.transform.SetPosition(Grid.CellToPosCBC(cell, Grid.SceneLayer.Move));
                            mop.SetActive(true);
                            SetPriority(mop);
                        });
                    }
                    return;
                case "plant":
                    PlantablePlot plot = At(CellAt(w[1]), ObjectLayer.Building, ObjectLayer.FoundationTile)?.GetComponent<PlantablePlot>();
                    if (plot == null) Problem("no finished farm tile or planter at " + w[1]);
                    else if (plot.Occupant != null) Problem("already planted: " + w[1]);
                    else if (Assets.TryGetPrefab(w[2]) == null) Problem("no such seed: " + w[2]);
                    else if (ClusterManager.Instance.activeWorld.worldInventory.GetAmount(w[2], false) < 1f) Problem("no seed in stock: " + w[2]);
                    else
                    {
                        if (Unfit(plot, w[2]) is string unfit) Problem($"{w[2]} at {w[1]} WILL WILT: {unfit}");
                        Act("to plant", () =>
                        {
                            if (plot.GetActiveRequest != null) plot.CancelActiveRequest();
                            plot.CreateOrder(w[2], Tag.Invalid);
                            SetPriority(plot.gameObject);
                            if (plot.GetActiveRequest == null) Problem($"the plot at {w[1]} takes no {w[2]}: something is in the way above it");
                        });
                    }
                    return;
                case "store":
                    TreeFilterable filter = At(CellAt(w[1]), ObjectLayer.Building)?.GetComponent<TreeFilterable>();
                    if (filter == null) Problem("no storage at " + w[1]);
                    else Act("storage set", () => filter.UpdateFilters(w[2] == "none" ? new HashSet<Tag>() : new HashSet<Tag>(w[2].Split(',').Select(t => new Tag(t)))));
                    return;
                case "recipe": Recipe(w); return;
                case "research":
                    bool replace = w[1] == "now";
                    if (replace) w = w.Where((_, i) => i != 1).ToArray();
                    List<Tech> techs = w[1].Split(',').Select(t => Db.Get().Techs.TryGet(t)).ToList();
                    techs.RemoveAll(t => t != null && Research.Instance.Get(t)?.IsComplete() == true);
                    if (techs.Contains(null)) Problem("no such research in: " + w[1]);
                    else if (techs.Count == 0) Problem("already researched: " + w[1]);
                    else if (!replace && Research.Instance.GetActiveResearch() != null) Act("research queued", () =>
                    {
                        TechInstance running = Research.Instance.GetActiveResearch();
                        foreach (Tech tech in techs)
                            Research.Instance.AddTechToQueue(tech);
                        Research.Instance.SetActiveResearch(techs[0]);
                        // The game sorts by tier, which would put a nearly finished topic behind every cheap one.
                        Research.Instance.queuedTech.Remove(running);
                        Research.Instance.queuedTech.Insert(0, running);
                        Research.Instance.activeResearch = running;
                        Research.Instance.NotifyResearchCenters(GameHashes.ActiveResearchChanged, Research.Instance.queuedTech);
                    });
                    else Act("research", () =>
                    {
                        // SetActiveResearch alone ignores the tech when something is already queued.
                        Research.Instance.SetActiveResearch(techs[0], clearQueue: true);
                        foreach (Tech tech in techs.Skip(1))
                            Research.Instance.AddTechToQueue(tech);
                        Research.Instance.SetActiveResearch(techs[0]);
                    });
                    return;
                case "schedule": Hours(w); return;
                case "door":
                    Door door = At(CellAt(w[1]), ObjectLayer.Building, ObjectLayer.FoundationTile)?.GetComponent<Door>();
                    Door.ControlState state = w[2] == "open" ? Door.ControlState.Opened : w[2] == "locked" ? Door.ControlState.Locked : Door.ControlState.Auto;
                    if (door == null) Problem("no door at " + w[1]);
                    else if (door.RequestedState != state) Act("door (a Duplicant turns it)", () => { door.QueueStateChange(state); SetPriority(door.gameObject); });
                    return;
                case "put":
                    SingleEntityReceptacle holder = At(CellAt(w[1]), ObjectLayer.Building)?.GetComponent<SingleEntityReceptacle>();
                    if (holder == null) Problem("nothing that holds a thing at " + w[1]);
                    else if (holder.Occupant != null) Problem("already taken: " + w[1]);
                    else if (ClusterManager.Instance.activeWorld.worldInventory.GetAmount(w[2], false) < 1f) Problem("not in stock: " + w[2]);
                    else Act("to put there", () => { if (holder.GetActiveRequest != null) holder.CancelActiveRequest(); holder.CreateOrder(w[2], Tag.Invalid); });
                    return;
                case "skill":
                    MinionResume resume = Dupe(w[1])?.GetComponent<MinionResume>();
                    if (resume == null) return;
                    if (Db.Get().Skills.TryGet(w[2]) == null) Problem("no such skill: " + w[2]);
                    else if (!resume.CanMasterSkill(resume.GetSkillMasteryConditions(w[2]))) Problem($"{w[1]} cannot learn {w[2]} now: {string.Join(", ", resume.GetSkillMasteryConditions(w[2]))}{string.Concat(Db.Get().Skills.Get(w[2]).priorSkills.Where(s => !resume.HasMasteredSkill(s)).Select(s => $", first {s}"))}");
                    else Act("skill", () => resume.MasterSkill(w[2]));
                    return;
                case "job":
                    ChoreConsumer worker = Dupe(w[1])?.GetComponent<ChoreConsumer>();
                    ChoreGroup group = Db.Get().ChoreGroups.TryGet(w[2]);
                    if (group == null) Problem("no such job: " + w[2] + "; jobs: " + string.Join(" ", Db.Get().ChoreGroups.resources.Select(g => g.Id)));
                    else if (worker != null) Act("job", () => worker.SetPersonalPriority(group, int.Parse(w[3])));
                    return;
                default: Problem("unknown command " + w[0]); return;
            }
        }

        /// <summary>Hours 1-24 of a schedule. Those named leave the common schedule for one that only they have, a copy of it at first.</summary>
        private static void Hours(string[] w)
        {
            ScheduleGroup group = Db.Get().ScheduleGroups.resources.FirstOrDefault(g => g.Id.Equals(w[3], StringComparison.OrdinalIgnoreCase));
            if (group == null) { Problem("no such hour: " + w[3] + "; known: " + string.Join(" ", Db.Get().ScheduleGroups.resources.Select(g => g.Id))); return; }
            List<int> hours = w[2].Split(',').SelectMany(p => p.Contains("-") ? Enumerable.Range(int.Parse(p.Split('-')[0]), int.Parse(p.Split('-')[1]) - int.Parse(p.Split('-')[0]) + 1) : new[] { int.Parse(p) }).ToList();
            if (hours.Any(h => h < 1 || h > 24)) { Problem("hours go from 1 to 24"); return; }
            List<Schedulable> who = (w[1] == "all" ? Kit.Dupes() : w[1].Split(',').Select(Dupe).Where(d => d != null).ToList()).Select(d => d.GetComponent<Schedulable>()).ToList();
            Act("schedule", () =>
            {
                ScheduleManager manager = ScheduleManager.Instance;
                foreach (IGrouping<Schedule, Schedulable> same in who.GroupBy(manager.GetSchedule).ToList())
                {
                    Schedule schedule = same.Key;
                    if (w[1] != "all" && schedule.GetAssigned().Count(r => r.Get() != null) > same.Count())
                    {
                        schedule = manager.DuplicateSchedule(same.Key);
                        schedule.name = w[1];
                        foreach (Schedulable one in same) { same.Key.Unassign(one); schedule.Assign(one); }
                    }
                    foreach (int hour in hours) schedule.SetBlockGroup(hour - 1, group);
                }
            });
        }

        /// <summary>An order that is not placed on the map: counted when checking, given when doing.</summary>
        private static void Act(string what, System.Action order)
        {
            Count(what);
            if (!_check)
                order();
        }

        private static float Number(string text) => float.Parse(text, System.Globalization.CultureInfo.InvariantCulture);

        private static MinionIdentity Dupe(string name)
        {
            MinionIdentity dupe = Kit.Dupes().FirstOrDefault(d => d.GetProperName().Equals(name, StringComparison.OrdinalIgnoreCase));
            if (dupe == null)
                Problem("no Duplicant called " + name);
            return dupe;
        }

        private static void Recipe(string[] w)
        {
            ComplexFabricator maker = At(CellAt(w[1]), ObjectLayer.Building)?.GetComponent<ComplexFabricator>();
            if (maker == null) { Problem("nothing that makes recipes at " + w[1]); return; }
            List<ComplexRecipe> found = maker.GetRecipes().Where(r => r.id.IndexOf(w[2], StringComparison.OrdinalIgnoreCase) >= 0).ToList();
            if (found.Count != 1)
                Problem($"{found.Count} recipes match {w[2]}; here: " + string.Join(" ", maker.GetRecipes().Select(r => r.id)));
            else
                Act("recipe", () => maker.SetRecipeQueueCount(found[0], int.Parse(w[3])));
        }

        private static GameObject At(int cell, params ObjectLayer[] layers) =>
            layers.Select(l => Grid.Objects[cell, (int)l]).FirstOrDefault(g => g != null && g.GetComponent<Constructable>() == null);

        private static void SetPriority(GameObject go)
        {
            Prioritizable prioritizable = go.GetComponent<Prioritizable>();
            if (prioritizable != null)
                prioritizable.SetMasterPriority(new PrioritySetting(PriorityScreen.PriorityClass.basic, _priority));
        }

        private static void Keep(GameObject go, string what)
        {
            SetPriority(go);
            Made.Add(go);
            Count(what);
        }

        private static void Dig(int cell)
        {
            if (!Grid.IsValidCell(cell) || !Grid.IsVisible(cell)) { Problem("not seen yet: " + Where(cell)); return; }
            if (!Grid.Solid[cell]) { Count("cells to dig already open"); return; }
            if (Grid.Foundation[cell]) { Problem($"a built tile, deconstruct it: {Where(cell)}"); return; }
            if (Grid.Objects[cell, (int)ObjectLayer.DigPlacer] != null)
                return;
            if (Grid.Element[cell].hardness == byte.MaxValue) { Problem("cannot be dug: " + Where(cell)); return; }
            Dug.Add(cell);
            GameObject dig = DigTool.PlaceDig(cell);
            if (dig != null)
                Keep(dig, "digs");
            else
                Count("cells to dig where a building is ordered: it digs them itself once its material is there");
        }

        private static BuildingDef Def(string id)
        {
            BuildingDef def = Assets.GetBuildingDef(id);
            if (def == null) Problem("no such building: " + id);
            else if (def.Deprecated) Problem($"{id} is an old building that no longer works: look for its successor");
            else if (Db.Get().TechItems.TryGet(id) is TechItem item && !item.IsComplete()) Problem($"{id} needs research {Db.Get().Techs.TryGetTechForTechItem(id).Id}");
            else return def;
            return null;
        }

        /// <summary>The materials named, or for each ingredient the most plentiful one that fits.</summary>
        private static List<Tag> Materials(BuildingDef def, string named)
        {
            List<Tag> chosen = new List<Tag>();
            string[] names = named == null ? Array.Empty<string>() : named.Split('+');
            for (int i = 0; i < def.MaterialCategory.Length; i++)
            {
                List<Tag> fits = def.MaterialCategory[i].Split('&').SelectMany(c => MaterialSelector.GetValidMaterials(c)).Distinct().ToList();
                if (i < names.Length)
                {
                    if (!fits.Contains(names[i])) { Problem($"{def.PrefabID} cannot be made of {names[i]}"); return null; }
                    chosen.Add(names[i]);
                }
                else
                {
                    WorldInventory stock = ClusterManager.Instance.activeWorld.worldInventory;
                    float Left(Tag t) => stock.GetAmount(t, false) - (Needed.TryGetValue(t, out float n) ? n : 0f);
                    Tag most = fits.OrderByDescending(Left).FirstOrDefault();
                    chosen.Add(Left(most) > 0f ? most : fits.OrderByDescending(t => InGround.TryGetValue(t, out float g) ? g : 0f).ThenByDescending(OreOf).First());
                }
            }
            return chosen;
        }

        /// <summary>How much ore is in stock that smelts into this metal: what the next crusher run can give.</summary>
        private static float OreOf(Tag metal) => ElementLoader.elements.Where(e => e.HasTag(GameTags.Ore) && e.highTempTransition?.lowTempTransition?.tag == metal)
            .Sum(e => ClusterManager.Instance.activeWorld.worldInventory.GetAmount(e.tag, false));

        /// <summary>What has been seen in natural ground, in kg: the choice when nothing that fits is in stock.</summary>
        private static Dictionary<Tag, float> InGround
        {
            get
            {
                if (_ground != null)
                    return _ground;
                _ground = new Dictionary<Tag, float>();
                int world = ClusterManager.Instance.activeWorldId;
                for (int cell = 0; cell < Grid.CellCount; cell++)
                    if (Grid.WorldIdx[cell] == world && Grid.IsVisible(cell) && Grid.Solid[cell] && !Grid.Foundation[cell])
                        _ground[Grid.Element[cell].tag] = (_ground.TryGetValue(Grid.Element[cell].tag, out float m) ? m : 0f) + Grid.Mass[cell];
                return _ground;
            }
        }

        private static GameObject Place(string id, int cell, string[] options)
        {
            BuildingDef def = Def(id);
            if (def == null)
                return null;
            string turn = options.FirstOrDefault(o => Enum.TryParse(o, out Orientation _));
            Orientation orientation = turn == null ? Orientation.Neutral : (Orientation)Enum.Parse(typeof(Orientation), turn);
            List<Tag> materials = Materials(def, options.FirstOrDefault(o => o != turn));
            if (materials == null)
                return null;
            int[] covered = def.PlacementOffsets.Select(o => Grid.OffsetCell(cell, Rotatable.GetRotatedCellOffset(o, orientation))).ToArray();
            if (covered.Any(c => !Grid.IsValidCell(c) || !Grid.IsVisible(c))) { Problem($"{id} at {Where(cell)}: not seen yet"); return null; }
            GameObject there = Grid.Objects[cell, (int)def.ObjectLayer];
            if (there != null && there.GetComponent<Building>()?.Def == def)
                return there;
            Vector3 at = Grid.CellToPosCBC(cell, Grid.SceneLayer.Building);
            GameObject site = def.TryPlace(null, at, orientation, materials, 0);
            if (site == null && def.ReplacementLayer != ObjectLayer.NumLayers)
            {
                site = def.TryReplaceTile(null, at, orientation, materials, 0);
                if (site != null)
                    Grid.Objects[cell, (int)def.ReplacementLayer] = site;
            }
            if (site == null)
            {
                if (_check && covered.Any(Cancelled.Contains)) { Count(id + " where an order is cancelled first"); return null; }
                def.IsValidPlaceLocation(null, cell, orientation, out string why);
                Problem($"{id} at {Where(cell)}: {(string.IsNullOrEmpty(why) ? "does not fit" : STRINGS.UI.StripLinkFormatting(why))}");
                return null;
            }
            for (int i = 0; i < materials.Count; i++)
                Needed[materials[i]] = (Needed.TryGetValue(materials[i], out float n) ? n : 0f) + def.Mass[i];
            Keep(site, id);
            return site;
        }

        private static void Line(string id, List<Vector2I> corners, string[] options)
        {
            List<Vector2I> path = new List<Vector2I> { corners[0] };
            for (int i = 1; i < corners.Count; i++)
            {
                if (corners[i].x != corners[i - 1].x && corners[i].y != corners[i - 1].y) { Problem("a line runs straight: give its corners"); return; }
                while (path[path.Count - 1] != corners[i])
                {
                    Vector2I last = path[path.Count - 1];
                    path.Add(new Vector2I(last.x + Math.Sign(corners[i].x - last.x), last.y + Math.Sign(corners[i].y - last.y)));
                }
            }
            List<KAnimGraphTileVisualizer> pieces = path.Select(p => Place(id, Grid.XYToCell(p.x, p.y), options)).Select(g => g == null ? null : g.GetComponent<KAnimGraphTileVisualizer>()).ToList();
            for (int i = 1; i < path.Count; i++)
            {
                if (pieces[i] == null || pieces[i - 1] == null)
                    continue;
                Vector2I step = path[i] - path[i - 1];
                UtilityConnections forward = step.x > 0 ? UtilityConnections.Right : step.x < 0 ? UtilityConnections.Left : step.y > 0 ? UtilityConnections.Up : UtilityConnections.Down;
                UtilityConnections back = step.x > 0 ? UtilityConnections.Left : step.x < 0 ? UtilityConnections.Right : step.y > 0 ? UtilityConnections.Down : UtilityConnections.Up;
                Join(pieces[i - 1], forward);
                Join(pieces[i], back);
            }
        }

        private static void Join(KAnimGraphTileVisualizer piece, UtilityConnections side)
        {
            if (!Joined.ContainsKey(piece))
                Joined[piece] = piece.Connections;
            SetJoins(piece, piece.Connections | side);
        }

        private static void SetJoins(KAnimGraphTileVisualizer piece, UtilityConnections joins)
        {
            if (!Made.Contains(piece.gameObject))
                piece.UpdateConnections(joins);
            piece.Connections = joins;
        }
    }
}
