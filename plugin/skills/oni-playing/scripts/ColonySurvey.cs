using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Klei.AI;
using UnityEngine;

namespace OniTests
{
    /// <summary>
    /// The colony's margins in numbers, for an agent that plays: what runs out first, and what is there to solve it with.
    /// Reads only, and only what a player could know: nothing in the fog, no output of a geyser not analysed yet.
    /// Argument: a world id, or nothing for every world with Duplicants.
    /// </summary>
    public static class ColonySurvey
    {
        private const float Cycle = 600f;

        private static StringBuilder _out;

        public static string Run(string arg)
        {
            _out = new StringBuilder();
            TechInstance tech = Research.Instance.GetActiveResearch();
            Line($"cycle {GameClock.Instance.GetCycle() + 1}, {GameClock.Instance.GetCurrentCycleAsPercentage() * 100f:0} % of it gone; research: {(tech == null ? "none" : tech.tech.Name)}");
            foreach (WorldContainer world in ClusterManager.Instance.WorldContainers)
            {
                List<MinionIdentity> dupes = Kit.Dupes().Where(d => d.GetMyWorldId() == world.id).ToList();
                if (string.IsNullOrEmpty(arg) ? dupes.Count == 0 : arg != world.id.ToString())
                    continue;
                Line($"\n=== world {world.id} {world.GetProperName()}: {dupes.Count} Duplicants");
                Part("warnings", () => Warnings(world));
                Part("air", () => Air(world, dupes));
                Part("one more Duplicant", () => OneMore(world, dupes));
                Part("food", () => Food(world, dupes));
                Part("crops", () => Crops(world));
                Part("power", () => Power(world));
                Part("reserves", () => Reserves(world));
                Part("geysers", () => Geysers(world));
                Part("rooms", () => Rooms(world));
                Part("work", () => Work(world, dupes));
            }
            return _out.ToString();
        }

        private static void Line(string text) => _out.Append(STRINGS.UI.StripLinkFormatting(text)).Append('\n');

        /// <summary>One part failing (a game update) must not hide the others.</summary>
        private static void Part(string name, System.Action body)
        {
            Line($"[{name}]");
            try { body(); }
            catch (Exception e) { Line($"  could not be read: {e.GetType().Name} {e.Message}"); }
        }

        private static float C(float kelvin) => kelvin - 273.15f;

        private static string Mass(float kg) => kg >= 1000f ? $"{kg / 1000f:0.#} t" : $"{kg:0.#} kg";

        /// <summary>Change since one cycle ago; null while the colony's history is shorter (a load starts it again at 0). The game's own GetDelta answers wrongly then.</summary>
        private static float? Change(Tracker tracker)
        {
            float then = GameClock.Instance.GetTime() - Cycle;
            List<DataPoint> old = tracker.GetCompressedData().Where(p => p.periodEnd <= then).ToList();
            return old.Count == 0 || old[old.Count - 1].periodValue <= 0f ? (float?)null : tracker.GetCurrentValue() - old[old.Count - 1].periodValue;
        }

        private static string Trend(Tracker tracker, float divide, string unit) =>
            Change(tracker) is float change ? $"{change / divide:+0;-0;0} {unit} over the last cycle" : "no history yet";

        private static void Warnings(WorldContainer world)
        {
            if (!ColonyDiagnosticUtility.Instance.worldDiagnostics.TryGetValue(world.id, out List<ColonyDiagnostic> all))
                return;
            foreach (ColonyDiagnostic one in all.Where(d => d.LatestResult.opinion < ColonyDiagnostic.DiagnosticResult.Opinion.Normal
                                                            && d.LatestResult.opinion != ColonyDiagnostic.DiagnosticResult.Opinion.Unset)
                                                .OrderBy(d => d.LatestResult.opinion))
                Line($"  {one.LatestResult.opinion}: {one.name}: {one.LatestResult.Message}");
        }

        private static void Air(WorldContainer world, List<MinionIdentity> dupes)
        {
            if (TrackerTool.Instance.GetWorldTracker<BreathabilityTracker>(world.id).GetDataTimeLength() <= 0f)
                Line("  breathability not measured yet: let the game run a few seconds");
            else
                Line($"  breathability {TrackerTool.Instance.GetWorldTracker<BreathabilityTracker>(world.id).GetCurrentValue():0} %, {Trend(TrackerTool.Instance.GetWorldTracker<BreathabilityTracker>(world.id), 1f, "points")}");
            List<AmountInstance> breath = dupes.Select(d => Db.Get().Amounts.Breath.Lookup(d.gameObject)).Where(a => a != null).ToList();
            if (breath.Count > 0)
                Line($"  lowest breath {breath.Min(a => a.value / a.GetMax() * 100f):0} %");
            float need = dupes.Select(d => d.GetComponent<OxygenBreather>()).Where(b => b != null).Sum(b => b.ConsumptionRate);
            float made = 0f;
            s_couldMake = 0f;
            int full = 0;
            List<(string what, float rate)> sources = new List<(string, float)>();
            foreach (ElementConverter converter in UnityEngine.Object.FindObjectsByType<ElementConverter>(FindObjectsSortMode.None))
            {
                if (converter.GetMyWorldId() != world.id || converter.outputElements == null || !Grid.IsVisible(Grid.PosToCell(converter.gameObject)))
                    continue;
                float rate = converter.outputElements.Where(o => (o.elementHash == SimHashes.Oxygen || o.elementHash == SimHashes.ContaminatedOxygen) && !o.storeOutput).Sum(o => o.massGenerationRate);
                if (rate <= 0f)
                    continue;
                string state = "running";
                if (converter.GetComponent<WiltCondition>() is WiltCondition plant)
                {
                    bool wild = converter.GetComponent<ReceptacleMonitor>()?.Replanted != true;
                    rate *= wild ? WildGrowth : 1f;
                    state = (wild ? "wild, " : "planted, ") + (plant.IsWilting() ? "STOPPED: " + plant.WiltCausesString().Replace("\n", " ").Trim()
                        : converter.HasEnoughMassToStartConverting() ? "running" : "WAITS for what it eats");
                }
                else if (converter.GetComponent<Operational>() is Operational operational && !operational.IsActive)
                    state = "NOT running" + (converter.GetComponent<KSelectable>()?.GetStatusItemGroup() is StatusItemGroup group
                        ? ": " + string.Join(", ", Entries(group).Where(e => e.item != null && (e.item.notificationType == NotificationType.Bad || e.item.notificationType == NotificationType.BadMinor)).Select(e => e.GetName()).Distinct()) : "");
                if (state.Contains("Max Gas Pressure"))
                    full++;
                if (!state.Contains("STOPPED") && !state.Contains("No Power") && !state.Contains("No Liquid") && !state.Contains("Waiting For"))
                    s_couldMake += rate;
                if (state.EndsWith("running") && !state.StartsWith("NOT"))
                    made += rate;
                sources.Add(($"{converter.GetProperName()}: {rate * 1000f:0} g/s each, {state}", rate));
            }
            foreach (IGrouping<string, (string what, float rate)> same in sources.GroupBy(x => x.what))
                Line($"  {same.Count()} {same.Key}");
            Line($"  breathed {need * 1000f:0} g/s, made now {made * 1000f:0} g/s (plants: when they get enough gas)");
            ReportManager.DailyReport day = ReportManager.Instance.YesterdaysReport;
            if (day != null)
                Line($"  whole colony, all of yesterday: {day.GetEntry(ReportManager.ReportType.OxygenCreated).Positive / Cycle * 1000f:0} g/s made, {-day.GetEntry(ReportManager.ReportType.OxygenCreated).Negative / Cycle * 1000f:0} g/s breathed");
            if (full > 0 && TrackerTool.Instance.GetWorldTracker<BreathabilityTracker>(world.id).GetCurrentValue() < 80f)
                Line($"  {full} oxygen machines stand still because their own room is full while Duplicants lack air elsewhere: MOVE the oxygen (pump, pipe, vents), do not make more");
            foreach (IGrouping<Element, int> gas in Enumerable.Range(0, Grid.CellCount).Where(c => Grid.WorldIdx[c] == world.id && Grid.IsVisible(c) && Grid.Element[c].IsGas && MinionGroupProber.Get().IsReachable(c))
                         .GroupBy(c => Grid.Element[c]).OrderByDescending(g => g.Sum(c => Grid.Mass[c])).Take(5))
                Line($"  where Duplicants can go: {gas.Key.name} {Mass(gas.Sum(c => Grid.Mass[c]))} in {gas.Count()} cells, lowest at y {gas.Min(c => Grid.CellRow(c))}, highest at y {gas.Max(c => Grid.CellRow(c))}");
        }

        /// <summary>Rooms count only when closed by walls and doors, within a size; the game shows neither the reason nor the size unasked.</summary>
        private static void Rooms(WorldContainer world)
        {
            foreach (IGrouping<CavityInfo, BuildingComplete> cavity in Components.BuildingCompletes.Items
                         .Where(b => b != null && b.GetMyWorldId() == world.id && MinionGroupProber.Get().IsReachable(Grid.PosToCell(b.gameObject)) && b.Def.ObjectLayer == ObjectLayer.Building)
                         .GroupBy(b => Game.Instance.roomProber.GetCavityForCell(Grid.PosToCell(b.gameObject))).Where(g => g.Key != null))
            {
                string inside = string.Join(", ", cavity.Where(b => b.GetComponent<KPrefabID>().HasAnyTags(s_roomTags)).GroupBy(b => b.GetProperName()).Select(g => $"{g.Count()} {g.Key}"));
                if (inside.Length > 0)
                    Line($"  {(cavity.Key.room == null ? "no room" : cavity.Key.room.GetProperName())}, {cavity.Key.NumCells} cells, x {cavity.Key.minX}-{cavity.Key.maxX}, y {cavity.Key.minY}-{cavity.Key.maxY}: {inside}");
            }
            List<BuildingComplete> own = Components.BuildingCompletes.Items.Where(b => b != null && b.GetMyWorldId() == world.id && MinionGroupProber.Get().IsReachable(Grid.PosToCell(b.gameObject))).ToList();
            bool Is(BuildingComplete b, Tag tag) => b.GetComponent<KPrefabID>().HasTag(tag);
            List<BuildingComplete> tables = own.Where(b => Is(b, RoomConstraints.ConstraintTags.DiningTableType)).ToList();
            int eaters = Components.LiveMinionIdentities.Items.Count(d => d.GetMyWorldId() == world.id && d.model != GameTags.Minions.Models.Bionic);
            int seats = tables.Sum(t => Math.Max(1, t.GetComponents<Assignable>().Length));
            Database.RoomTypes types = Db.Get().RoomTypes;
            List<BuildingComplete> loose = tables.Where(t => !(Game.Instance.roomProber.GetRoomOfGameObject(t.gameObject)?.roomType is RoomType type && (type == types.MessHall || type == types.GreatHall || type == types.BanquetHall))).ToList();
            if (seats < eaters || loose.Count > 0)
                Line($"  DINING: {tables.Count} tables for {eaters} who eat" + (loose.Count == 0 ? "" : $"; {loose.Count} in no dining room, no bonus there: " + string.Join(" ", loose.Take(8).Select(t => Cell(Grid.PosToCell(t.gameObject))))));
            // At the head of whoever sits or works there; of whoever lies, at the bed itself.
            List<IGrouping<string, string>> foul = own.Where(b => Is(b, RoomConstraints.ConstraintTags.DiningTableType) || Is(b, RoomConstraints.ConstraintTags.BedType) || b.GetComponent<ComplexFabricatorWorkable>() != null || b.GetComponent<ResearchCenter>() != null || b.GetComponent<ManualGenerator>() != null)
                .Select(b => (b, cell: Is(b, RoomConstraints.ConstraintTags.BedType) ? Grid.PosToCell(b.gameObject) : Grid.CellAbove(Grid.PosToCell(b.gameObject))))
                .Where(p => !Grid.Element[p.cell].HasTag(GameTags.Breathable)).GroupBy(p => Grid.Element[p.cell].name, p => $"{p.b.GetProperName()} {Cell(Grid.PosToCell(p.b.gameObject))}").ToList();
            foreach (IGrouping<string, string> gas in foul)
                Line($"  NO AIR where people sit, sleep or work, {gas.Key}: " + string.Join(", ", gas.Take(8)));
        }

        private static string Cell(int cell) => $"{cell % Grid.WidthInCells},{cell / Grid.WidthInCells}";

        private static readonly Tag[] s_roomTags = { RoomConstraints.ConstraintTags.BedType, RoomConstraints.ConstraintTags.ToiletType, RoomConstraints.ConstraintTags.WashStation, RoomConstraints.ConstraintTags.DiningTableType, RoomConstraints.ConstraintTags.RecBuilding };

        private static IEnumerable<StatusItemGroup.Entry> Entries(StatusItemGroup group)
        {
            foreach (StatusItemGroup.Entry entry in group)
                yield return entry;
        }

        private static float s_couldMake;

        /// <summary>A newcomer is paid out of what is made every cycle, not out of the stock.</summary>
        private static void OneMore(WorldContainer world, List<MinionIdentity> dupes)
        {
            float kcal = Components.Crops.Items.Where(c => c != null && c.GetMyWorldId() == world.id && MinionGroupProber.Get().IsReachable(Grid.PosToCell(c)) && c.GetComponent<WiltCondition>()?.IsWilting() != true)
                .Sum(c => c.cropVal.products.Sum(p => EdiblesManager.TryGetFoodInfo(p.cropId, out EdiblesManager.FoodInfo food) ? food.CaloriesPerUnit / 1000f * p.quantity : 0f) * Cycle / c.cropVal.cropDuration * (Planted(c) ? 1f : WildGrowth));
            int n = dupes.Count + 1;
            float eat = n * 1000f * MinionIdentity.GetCalorieBurnMultiplier(), breathe = n * 100f;
            bool Here(KMonoBehaviour k) => k != null && k.GetMyWorldId() == world.id;
            int beds = Components.BuildingCompletes.Items.Count(b => Here(b) && b.GetComponent<KPrefabID>().HasTag(RoomConstraints.ConstraintTags.BedType));
            string Judge(bool ok) => ok ? "covers" : "DOES NOT COVER";
            Line($"  food growing within reach {kcal:0} kcal a cycle raw {Judge(kcal >= eat)} {n} ({eat:0}); oxygen that can be made {s_couldMake * 1000f:0} g/s {Judge(s_couldMake * 1000f >= breathe)} {n} ({breathe:0}); beds {beds} {Judge(beds >= n)} {n}");
        }

        private static void Food(WorldContainer world, List<MinionIdentity> dupes)
        {
            List<AmountInstance> calories = dupes.Select(d => Db.Get().Amounts.Calories.Lookup(d.gameObject)).Where(a => a != null).ToList();
            float stock = TrackerTool.Instance.GetWorldTracker<KCalTracker>(world.id).GetCurrentValue() / 1000f;
            float need = calories.Count * 1000f * MinionIdentity.GetCalorieBurnMultiplier();
            if (TrackerTool.Instance.GetWorldTracker<KCalTracker>(world.id).GetDataTimeLength() <= 0f)
                Line($"  stock not measured yet: let the game run a few seconds; need {need:0} kcal a cycle");
            else
                Line($"  {stock:0} kcal, {(need > 0f ? stock / need : 0f):0.0} cycles at {need:0} kcal a cycle; {Trend(TrackerTool.Instance.GetWorldTracker<KCalTracker>(world.id), 1000f, "kcal")}");
            float all = Components.Edibles.Items.Where(e => e != null && e.GetMyWorldId() == world.id && MinionGroupProber.Get().IsReachable(Grid.PosToCell(e))).Sum(e => e.Calories) / 1000f;
            if (all > stock + 100f)
                Line($"  with what lies loose in reach: {all:0} kcal");
            ReportManager.DailyReport day = ReportManager.Instance.YesterdaysReport;
            if (day != null)
                Line($"  yesterday: {day.GetEntry(ReportManager.ReportType.CaloriesCreated).Positive / 1000f:0} kcal harvested or cooked, {-day.GetEntry(ReportManager.ReportType.CaloriesCreated).Negative / 1000f:0} eaten or cooked with");
            if (calories.Count > 0)
                Line($"  hungriest Duplicant has {calories.Min(a => a.value) / 1000f:0} kcal left inside");
        }

        private static void Crops(WorldContainer world)
        {
            float total = 0f;
            foreach (IGrouping<string, Crop> kind in Components.Crops.Items
                         .Where(c => c != null && c.GetMyWorldId() == world.id && Grid.IsVisible(Grid.PosToCell(c)))
                         .GroupBy(c => $"{c.GetProperName()}, {(Planted(c) ? "planted" : "wild")}"))
            {
                List<Crop> plants = kind.ToList();
                List<WiltCondition> stopped = plants.Select(p => p.GetComponent<WiltCondition>()).Where(w => w != null && w.IsWilting()).ToList();
                string line = $"  {kind.Key}: {plants.Count}, {stopped.Count} not growing";
                float each = plants[0].cropVal.products.Sum(p => EdiblesManager.TryGetFoodInfo(p.cropId, out EdiblesManager.FoodInfo food) ? food.CaloriesPerUnit / 1000f * p.quantity : 0f)
                             * Cycle / plants[0].cropVal.cropDuration * (Planted(plants[0]) ? 1f : WildGrowth);
                if (each > 0f)
                {
                    total += each * (plants.Count - stopped.Count);
                    line += $", {each:0} kcal a cycle each";
                }
                List<TemperatureVulnerable> heat = plants.Select(p => p.GetComponent<TemperatureVulnerable>()).Where(t => t != null).ToList();
                if (heat.Count > 0)
                    line += $"; {C(heat.Min(t => t.InternalTemperature)):0.#} to {C(heat.Max(t => t.InternalTemperature)):0.#} °C, grows between {C(heat[0].TemperatureWarningLow):0.#} and {C(heat[0].TemperatureWarningHigh):0.#}";
                Line(line);
                foreach (string why in stopped.Select(w => w.WiltCausesString().Replace("\n", " ").Trim()).Distinct().Take(3))
                    Line($"    stopped by: {why}");
            }
            Line($"  growing plants give about {total:0} kcal a cycle when harvested");
        }

        private const float WildGrowth = TUNING.CROPS.WILD_GROWTH_RATE_MODIFIER;

        private static bool Planted(Crop crop)
        {
            ReceptacleMonitor monitor = crop.GetComponent<ReceptacleMonitor>();
            return monitor != null && monitor.Replanted;
        }

        private static void Power(WorldContainer world)
        {
            CircuitManager manager = Game.Instance.circuitManager;
            HashSet<ushort> ids = new HashSet<ushort>();
            foreach (Generator generator in Components.Generators.Items.Where(g => g.GetMyWorldId() == world.id))
                ids.Add(generator.CircuitID);
            foreach (Battery battery in Components.Batteries.Items.Where(b => b.GetMyWorldId() == world.id))
                ids.Add(battery.CircuitID);
            ids.Remove(CircuitManager.INVALID_ID);
            if (ids.Count == 0)
                Line("  no circuit");
            foreach (ushort id in ids.OrderByDescending(i => manager.GetWattsUsedByCircuit(i)).Take(12))
                Line($"  circuit {id}: uses {Math.Max(0f, manager.GetWattsUsedByCircuit(id)):0} W now, {manager.GetWattsNeededWhenActive(id):0} W with everything on; generators {manager.GetPotentialWattsGeneratedByCircuit(id):0} W; "
                     + $"stored {manager.GetJoulesAvailableOnCircuit(id) / 1000f:0} kJ; wire safe to {manager.GetMaxSafeWattageForCircuit(id):0} W");
        }

        private static void Reserves(WorldContainer world)
        {
            Dictionary<Element, float> mass = new Dictionary<Element, float>();
            Dictionary<Element, float> heat = new Dictionary<Element, float>();
            int seen = 0, cells = 0;
            for (int y = (int)world.minimumBounds.y; y <= (int)world.maximumBounds.y; y++)
                for (int x = (int)world.minimumBounds.x; x <= (int)world.maximumBounds.x; x++)
                {
                    int cell = Grid.XYToCell(x, y);
                    if (!Grid.IsValidCell(cell) || Grid.WorldIdx[cell] != world.id)
                        continue;
                    cells++;
                    if (!Grid.IsVisible(cell))
                        continue;
                    seen++;
                    Element element = Grid.Element[cell];
                    if (element.IsGas || element.IsVacuum || Grid.Foundation[cell])
                        continue;
                    mass[element] = mass.TryGetValue(element, out float m) ? m + Grid.Mass[cell] : Grid.Mass[cell];
                    heat[element] = (heat.TryGetValue(element, out float h) ? h : 0f) + Grid.Mass[cell] * Grid.Temperature[cell];
                }
            Line($"  {100f * seen / Math.Max(1, cells):0} % of the map seen");
            Line("  liquids: " + string.Join(", ", mass.Where(p => p.Key.IsLiquid && p.Value >= 100f).OrderByDescending(p => p.Value)
                .Select(p => $"{p.Key.name} {Mass(p.Value)} at {C(heat[p.Key] / p.Value):0} °C")));
            Line("  still in the ground (a dug tile gives half): " + string.Join(", ", mass.Where(p => p.Key.IsSolid && p.Value >= 1000f).OrderByDescending(p => p.Value)
                .Select(p => $"{p.Key.name} {Mass(p.Value)} at {C(heat[p.Key] / p.Value):0} °C")));
            Line("  loose or stored, reachable: " + string.Join(", ", world.worldInventory.GetAccessibleAmounts().Where(p => p.Value >= 1f && ElementLoader.GetElement(p.Key) != null)
                .OrderByDescending(p => p.Value).Select(p => $"{ElementLoader.GetElement(p.Key).name} {Mass(p.Value)}")));
            RunningOut(world);
            Line("  seeds, food and items: " + string.Join(", ", Components.Pickupables.Items.Where(p => p != null && p.GetMyWorldId() == world.id && ElementLoader.GetElement(p.PrefabID()) == null
                                                                    && p.GetComponent<Brain>() == null && p.GetComponent<MinionIdentity>() == null && Grid.IsVisible(Grid.PosToCell(p)))
                .GroupBy(p => p.PrefabID().Name).Select(g =>
                {
                    float all = g.Sum(p => p.TotalAmount), near = g.Where(p => MinionGroupProber.Get().IsReachable(Grid.PosToCell(p))).Sum(p => p.TotalAmount);
                    return $"{g.Key} {near:0.#}" + (all - near > 0.05f ? $" (and {all - near:0.#} out of reach)" : "");
                })));
            List<string> wild = Components.Uprootables.Items.Where(u => u != null && u.GetMyWorldId() == world.id && Grid.IsVisible(Grid.PosToCell(u)) && u.GetComponent<Crop>() == null)
                .GroupBy(u => u.GetProperName()).Select(g => $"{g.Key} {g.Count()}").ToList();
            Line("  other plants seen: " + string.Join(", ", wild));
            Line("  critters seen: " + string.Join(", ", Components.Brains.Items.OfType<CreatureBrain>()
                .Where(b => b.GetMyWorldId() == world.id && Grid.IsVisible(Grid.PosToCell(b))).GroupBy(b => b.GetProperName()).Select(g => $"{g.Key} {g.Count()}")));
        }

        /// <summary>Against the stock about a cycle ago, kept in a file between surveys: a stock that still looks large but halves each cycle is the one overlooked.</summary>
        private static void RunningOut(WorldContainer world)
        {
            string file = Path.Combine(Application.temporaryCachePath, $"stocks-{world.id}-{string.Join("_", SaveGame.Instance.BaseName.Split(Path.GetInvalidFileNameChars()))}.txt");
            float now = GameClock.Instance.GetTime() / Cycle;
            List<(float when, string what, float kg)> past = !File.Exists(file) ? new List<(float, string, float)>() : File.ReadAllLines(file).Select(l => l.Split('\t')).Where(l => l.Length == 3)
                .Select(l => (float.Parse(l[0], CultureInfo.InvariantCulture), l[1], float.Parse(l[2], CultureInfo.InvariantCulture))).Where(l => l.Item1 < now && l.Item1 > now - 4f).ToList();
            Dictionary<string, float> stock = world.worldInventory.GetAccessibleAmounts().Where(p => ElementLoader.GetElement(p.Key) != null).ToDictionary(p => p.Key.Name, p => p.Value);
            List<float> old = past.Select(p => p.when).Where(w => w <= now - 0.8f).ToList();
            if (old.Count > 0)
            {
                float then = old.Max();
                List<string> ends = past.Where(p => p.when == then && p.kg >= 200f).Select(p => (p.what, have: stock.TryGetValue(p.what, out float kg) ? kg : 0f, loss: (p.kg - (stock.TryGetValue(p.what, out float k) ? k : 0f)) / (now - then)))
                    .Where(p => p.loss > 0f && p.have / p.loss < 8f).OrderBy(p => p.have / p.loss).Select(p => $"{ElementLoader.GetElement(p.what).name} {Mass(p.have)}, {Mass(p.loss)} less each cycle: {p.have / p.loss:0.0} cycles").ToList();
                if (ends.Count > 0)
                    Line("  RUNNING OUT: " + string.Join("; ", ends));
            }
            File.WriteAllLines(file, past.Concat(stock.Select(s => (now, s.Key, s.Value))).Select(p => string.Format(CultureInfo.InvariantCulture, "{0}\t{1}\t{2}", p.Item1, p.Item2, p.Item3)));
        }

        private static void Geysers(WorldContainer world)
        {
            foreach (Geyser geyser in Components.Geysers.GetItems(world.id).Where(g => Grid.IsVisible(Grid.PosToCell(g))))
            {
                bool known = geyser.GetComponent<Studyable>() is Studyable study && study.Studied;
                Grid.CellToXY(Grid.PosToCell(geyser), out int x, out int y);
                Line($"  {geyser.GetProperName()} at {x},{y}: {ElementLoader.FindElementByHash(geyser.configuration.GetElement()).name} at {C(geyser.configuration.GetTemperature()):0} °C, "
                     + (known ? $"{geyser.configuration.GetAverageEmission() * 1000f:0} g/s on average over its life" : "not analysed"));
                // Between eruptions all is cool there: only what it gives counts against what a machine bears.
                int mouth = Grid.CellAbove(Grid.PosToCell(geyser));
                foreach (BuildingComplete machine in Components.BuildingCompletes.Items.Where(b => b != null && b.GetMyWorldId() == world.id && b.Def.Overheatable && b.GetComponent<Overheatable>() != null))
                {
                    int cell = Grid.PosToCell(machine.gameObject);
                    float limit = machine.GetComponent<Overheatable>().OverheatTemperature;
                    if (limit < geyser.configuration.GetTemperature() && (Grid.GetCellDistance(mouth, cell) <= 8 || Game.Instance.roomProber.GetCavityForCell(mouth) is CavityInfo room && room == Game.Instance.roomProber.GetCavityForCell(cell)))
                        Line($"    WILL OVERHEAT: {machine.GetProperName()} at {cell % Grid.WidthInCells},{cell / Grid.WidthInCells} bears {C(limit):0} °C, {C(limit) - C(geyser.configuration.GetTemperature()):0} against what comes out; now {C(machine.GetComponent<PrimaryElement>().Temperature):0} °C");
                }
            }
        }

        private static void Work(WorldContainer world, List<MinionIdentity> dupes)
        {
            string Waiting<T>(string what, IEnumerable<T> items) where T : Workable
            {
                List<Workable> here = items.Where(i => i != null && i.GetMyWorldId() == world.id).ToList<Workable>();
                List<Workable> far = here.Where(i => !MinionGroupProber.Get().IsReachable(i)).ToList();
                return $"{what} waiting {here.Count}" + (far.Count == 0 ? "" : $" ({far.Count} OUT OF REACH: " + string.Join(" ", far.Take(6).Select(i =>
                {
                    Grid.CellToXY(Grid.PosToCell(i), out int x, out int y);
                    return $"{x},{y}";
                })) + (far.Count > 6 ? " ..." : "") + ")");
            }
            Line("  " + string.Join("; ", Waiting("digs", Components.Diggables.Items),
                Waiting("buildings", UnityEngine.Object.FindObjectsByType<Constructable>(FindObjectsSortMode.None)),
                Waiting("harvests", UnityEngine.Object.FindObjectsByType<Harvestable>(FindObjectsSortMode.None).Where(h => h.HasChore())),
                Waiting("uproots", Components.Uprootables.Items.Where(u => u.IsMarkedForUproot))));
            foreach (MinionIdentity dupe in dupes)
            {
                if (dupe.GetComponent<MinionIdentity>().GetSoleOwner()?.GetAssignable(Db.Get().AssignableSlots.Bed) is Assignable bed
                    && dupe.GetComponent<Navigator>().GetNavigationCost(Grid.PosToCell(bed)) < 0)
                    Line($"  {dupe.GetProperName()} CANNOT REACH THEIR BED: cut off from the base");
                ChoreDriver driver = dupe.GetComponent<ChoreDriver>();
                Chore chore = driver == null ? null : driver.GetCurrentChore();
                AmountInstance stress = Db.Get().Amounts.Stress.Lookup(dupe.gameObject);
                MinionResume resume = dupe.GetComponent<MinionResume>();
                Grid.CellToXY(Grid.PosToCell(dupe), out int x, out int y);
                Line($"  {dupe.GetProperName()} at {x},{y}: {(chore == null ? "nothing" : chore.choreType.Name)}; stress {(stress == null ? 0f : stress.value):0} %; morale {Db.Get().Attributes.QualityOfLife.Lookup(dupe)?.GetTotalValue() ?? 0f:0} of {Db.Get().Attributes.QualityOfLifeExpectation.Lookup(dupe)?.GetTotalValue() ?? 0f:0} needed"
                     + (resume != null && resume.AvailableSkillpoints > 0 ? $"; {resume.AvailableSkillpoints} skill points to spend" : "")
                     + (resume == null ? "" : "; likes " + string.Join(" ", resume.AptitudeBySkillGroup.Where(a => a.Value > 0f).Select(a => Db.Get().SkillGroups.Get(a.Key).Id)))
                     + "; best at " + string.Join(" ", dupe.GetAttributes().AttributeTable.Where(a => a.Attribute.ShowInUI == Klei.AI.Attribute.Display.Skill).OrderByDescending(a => a.GetTotalValue()).Take(3).Select(a => $"{a.Attribute.Id} {a.GetTotalValue():0}")));
            }
        }
    }
}
