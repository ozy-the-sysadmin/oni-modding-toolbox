using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Database;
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
            s_fixes.Clear();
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
                Part("exploring", () => Exploring(world));
                Part("rooms", () => Rooms(world));
                Part("room bonuses", () => Bonuses(world, dupes));
                Part("one thing short", () => AlmostRooms(world));
                Part("floors and repairs", () => Floors(world, dupes));
                Part("work", () => Work(world, dupes));
                Part("fix list, worst first", () =>
                {
                    foreach ((int severity, string text) in s_fixes.OrderBy(f => f.severity))
                        Line($"  {severity} {text}");
                    if (s_fixes.Count == 0)
                        Line("  nothing found");
                });
                s_fixes.Clear();
            }
            return _out.ToString();
        }

        /// <summary>What to repair, 1 = it harms now, 5 = it only wastes.</summary>
        private static readonly List<(int severity, string text)> s_fixes = new List<(int, string)>();

        private static void Fix(int severity, string text) => s_fixes.Add((severity, text));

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
            HashSet<int> lived = new HashSet<int>(Components.BuildingCompletes.Items.Where(b => b != null && b.GetMyWorldId() == world.id && MinionGroupProber.Get().IsReachable(Grid.PosToCell(b.gameObject))
                    && (b.GetComponent<KPrefabID>().HasAnyTags(s_roomTags) || b.GetComponent<ComplexFabricatorWorkable>() != null || b.GetComponent<ResearchCenter>() != null))
                .SelectMany(b => Enumerable.Range(-2, 5).SelectMany(dx => Enumerable.Range(0, 3).Select(dy => Grid.OffsetCell(Grid.PosToCell(b.gameObject), dx, dy)))).Where(c => Grid.IsValidCell(c) && Grid.Element[c].IsGas));
            if (lived.Count > 0)
                Line($"  where people sleep, eat, wash and work: carbon dioxide in {100f * lived.Count(c => Grid.Element[c].id == SimHashes.CarbonDioxide) / lived.Count:0} % of {lived.Count} cells; gas there weighs {lived.Average(c => Grid.Mass[c]):0.0} kg a cell");
            Unwanted(world, lived);
            s_air = s_couldMake + Enumerable.Range(0, Grid.CellCount).Where(c => Grid.WorldIdx[c] == world.id && Grid.Element[c].id == SimHashes.Oxygen && MinionGroupProber.Get().IsReachable(c)).Sum(c => Grid.Mass[c]) / (5f * Cycle);
            foreach (IGrouping<Element, int> gas in Enumerable.Range(0, Grid.CellCount).Where(c => Grid.WorldIdx[c] == world.id && Grid.IsVisible(c) && Grid.Element[c].IsGas && MinionGroupProber.Get().IsReachable(c))
                         .GroupBy(c => Grid.Element[c]).OrderByDescending(g => g.Sum(c => Grid.Mass[c])).Take(5))
                Line($"  where Duplicants can go: {gas.Key.name} {Mass(gas.Sum(c => Grid.Mass[c]))} in {gas.Count()} cells, lowest at y {gas.Min(c => Grid.CellRow(c))}, highest at y {gas.Max(c => Grid.CellRow(c))}");
        }

        /// <summary>Polluted oxygen with its germs against the Deodorizers there are, and hydrogen caught under the ceilings of living rooms.</summary>
        private static void Unwanted(WorldContainer world, HashSet<int> lived)
        {
            List<int> Of(SimHashes gas) => lived.Where(c => Grid.Element[c].id == gas).ToList();
            List<int> foul = Of(SimHashes.ContaminatedOxygen), light = Of(SimHashes.Hydrogen);
            if (foul.Count > 0)
            {
                float reach = Enumerable.Range(0, Grid.CellCount).Where(c => Grid.WorldIdx[c] == world.id && Grid.Element[c].id == SimHashes.ContaminatedOxygen && MinionGroupProber.Get().IsReachable(c)).Sum(c => Grid.Mass[c]);
                List<BuildingComplete> filters = Components.BuildingCompletes.Items.Where(b => b != null && b.GetMyWorldId() == world.id && b.PrefabID() == "AirFilter").ToList();
                int ready = filters.Count(b => b.GetComponent<Operational>().IsOperational && b.GetComponent<Storage>().MassStored() > 1f), need = Mathf.CeilToInt(reach / 60f);
                string germs = string.Join(", ", foul.Where(c => Grid.DiseaseIdx[c] != byte.MaxValue && Db.Get().Diseases[Grid.DiseaseIdx[c]].Id == SlimeGerms.ID && Grid.DiseaseCount[c] > 0).GroupBy(c => Grid.DiseaseIdx[c]).Select(g => $"{Db.Get().Diseases[g.Key].Name} up to {g.Max(c => Grid.DiseaseCount[c])} a cell"));
                float sand = world.worldInventory.GetAmount(GameTags.Filter, false);
                string line = $"POLLUTED OXYGEN where people live: {foul.Count} of {lived.Count} cells, {Mass(reach)} in reach, {(germs.Length == 0 ? "no Slimelung" : germs)}; Deodorizers {filters.Count}, {ready} ready, {need} would clear it in a cycle; filter material {Mass(sand)} (80 kg a cycle each)";
                Line("  " + line);
                if (foul.Count >= 0.05f * lived.Count || germs.Length > 0)
                    Fix(germs.Length > 0 ? 1 : 5, line + (germs.Length > 0 ? ": people fall ill, stop the source and clean it now" : ": a nuisance (coughs, food rots faster), when nothing presses"));
            }
            if (light.Count > 0)
                Fix(3, $"HYDROGEN under the ceilings of living rooms, {light.Count} cells, {Mass(light.Sum(c => Grid.Mass[c]))}: {Runs(light)}; let it rise through Airflow Tiles");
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
            if (seats < eaters)
                Fix(4, $"DINING: {seats} seats for {eaters} who eat");
            // At the head of whoever sits or works there; of whoever lies, at the bed itself.
            List<IGrouping<(string name, bool liquid), string>> foul = own.Where(b => Is(b, RoomConstraints.ConstraintTags.DiningTableType) || Is(b, RoomConstraints.ConstraintTags.BedType) || b.GetComponent<ComplexFabricatorWorkable>() != null || b.GetComponent<ResearchCenter>() != null || b.GetComponent<ManualGenerator>() != null)
                .Select(b => (b, cell: Is(b, RoomConstraints.ConstraintTags.BedType) ? Grid.PosToCell(b.gameObject) : Grid.CellAbove(Grid.PosToCell(b.gameObject))))
                .Where(p => !Grid.Element[p.cell].HasTag(GameTags.Breathable)).GroupBy(p => (Grid.Element[p.cell].name, Grid.Element[p.cell].IsLiquid), p => $"{p.b.GetProperName()} {Cell(Grid.PosToCell(p.b.gameObject))}").ToList();
            foreach (IGrouping<(string name, bool liquid), string> gas in foul)
                Fix(gas.Key.liquid ? 3 : 1, (gas.Key.liquid ? "STANDS IN " : "NO AIR where people sit, sleep or work, ") + gas.Key.name + ": " + string.Join(", ", gas.Take(8)));
        }

        /// <summary>A room is worth something only once everybody sleeps, washes and eats in it: who has each bonus now, and what stands outside.</summary>
        private static void Bonuses(WorldContainer world, List<MinionIdentity> dupes)
        {
            RoomTypeCategories kinds = Db.Get().RoomTypeCategories;
            List<KPrefabID> own = Components.BuildingCompletes.Items.Where(b => b != null && b.GetMyWorldId() == world.id && MinionGroupProber.Get().IsReachable(Grid.PosToCell(b.gameObject))).Select(b => b.GetComponent<KPrefabID>()).ToList();
            foreach ((string what, Tag tag, RoomTypeCategory kind) in new[] { ("sleep", RoomConstraints.ConstraintTags.BedType, kinds.Sleep), ("toilet", RoomConstraints.ConstraintTags.ToiletType, kinds.Bathroom), ("table", RoomConstraints.ConstraintTags.DiningTableType, kinds.Food) })
            {
                HashSet<string> effects = new HashSet<string>(Db.Get().RoomTypes.resources.Where(r => r.category == kind && r.effects != null).SelectMany(r => r.effects));
                List<string> without = dupes.Where(d => d.model != GameTags.Minions.Models.Bionic && !effects.Any(e => d.GetComponent<Effects>().HasEffect(e))).Select(d => d.GetProperName()).ToList();
                List<KPrefabID> all = own.Where(b => b.HasTag(tag)).ToList();
                List<KPrefabID> outside = all.Where(b => Game.Instance.roomProber.GetRoomOfGameObject(b.gameObject)?.roomType.category != kind).ToList();
                Line($"  {what}: " + (without.Count == 0 ? "everybody has the room's bonus" : $"no bonus now for {string.Join(", ", without)}")
                    + (outside.Count == 0 ? "" : $"; outside such a room {outside.Count} of {all.Count}"));
                if (outside.Count > 0)
                    Fix(4, $"OUTSIDE a {what} room: {outside.Count} of {all.Count}, at {string.Join(" ", outside.Take(8).Select(b => Cell(Grid.PosToCell(b.gameObject))))}; no bonus now for {(without.Count == 0 ? "nobody yet" : string.Join(", ", without))}");
            }
        }

        /// <summary>Closed rooms one condition away from a better kind, and where enough wild plants stand together for a Nature Reserve.</summary>
        private static void AlmostRooms(WorldContainer world)
        {
            RoomTypes types = Db.Get().RoomTypes;
            foreach (Room room in Game.Instance.roomProber.rooms.Where(r => r?.cavity != null && Grid.IsValidCell(Grid.XYToCell(r.cavity.minX, r.cavity.minY)) && Grid.WorldIdx[Grid.XYToCell(r.cavity.minX, r.cavity.minY)] == world.id))
            {
                CavityInfo cavity = room.cavity;
                if (!Enumerable.Range(cavity.minX, cavity.maxX - cavity.minX + 1).SelectMany(x => Enumerable.Range(cavity.minY, cavity.maxY - cavity.minY + 1).Select(y => Grid.XYToCell(x, y)))
                        .Any(c => MinionGroupProber.Get().IsReachable(c) && Game.Instance.roomProber.GetCavityForCell(c) == cavity))
                    continue;
                foreach (RoomType better in room.roomType == types.Neutral ? types.resources.Where(t => t != types.Neutral) : room.roomType.upgrade_paths ?? Enumerable.Empty<RoomType>())
                {
                    List<RoomConstraints.Constraint> missing = new[] { better.primary_constraint }.Concat(better.additional_constraints ?? new RoomConstraints.Constraint[0]).Where(c => c != null && !c.isSatisfied(room)).ToList();
                    // Any empty room lacks only its main building; for parks that is the sign, and the plants are what is rare.
                    if (missing.Count == 1 && (missing[0] != better.primary_constraint || better.category == Db.Get().RoomTypeCategories.Park || room.roomType != types.Neutral))
                        Line($"  {room.roomType.Name} x {cavity.minX}-{cavity.maxX}, y {cavity.minY}-{cavity.maxY}, {cavity.NumCells} cells: {better.Name} lacks only \"{missing[0].name}\"");
                }
            }
            List<Vector2I> wild = Components.Uprootables.Items.Where(u => u != null && u.GetMyWorldId() == world.id && Grid.IsVisible(Grid.PosToCell(u)) && !u.HasTag(GameTags.PlantBranch)
                    && (u.GetComponent<ReceptacleMonitor>() is ReceptacleMonitor monitor ? !monitor.Replanted : u.GetComponent<BasicForagePlantPlanted>() != null))
                .Select(u => Grid.CellToXY(Grid.PosToCell(u))).ToList();
            Vector2I home = Components.Telepads.Items.Where(t => t.GetMyWorldId() == world.id).Select(t => Grid.CellToXY(Grid.PosToCell(t))).DefaultIfEmpty(new Vector2I(-999, -999)).First();
            List<string> places = new List<string>();
            List<Vector2I> left = wild.Where(w => Math.Abs(w.x - home.x) + Math.Abs(w.y - home.y) <= 45).ToList();
            while (places.Count < 4)
            {
                // A stretch of 24 by 4 cells still fits the 120 of a room.
                List<Vector2I> best = left.Select(a => left.Where(b => b.x >= a.x && b.x < a.x + 24 && b.y >= a.y && b.y < a.y + 4).ToList()).OrderByDescending(g => g.Count).FirstOrDefault();
                if (best == null || best.Count < 4)
                    break;
                places.Add($"{best.Count} at x {best.Min(p => p.x)}-{best.Max(p => p.x)}, y {best.Min(p => p.y)}-{best.Max(p => p.y)}");
                left.RemoveAll(p => best.Contains(p));
            }
            if (places.Count > 0)
                Line("  wild plants together near the Printing Pod, leave them standing for a Nature Reserve (sign, 32-120 cells, on a way everybody takes): " + string.Join("; ", places));
        }

        /// <summary>Liquid where people walk or pumps breathe, wet Duplicants, damage, and the wrong gas or liquid on its way into a machine.</summary>
        private static void Floors(WorldContainer world, List<MinionIdentity> dupes)
        {
            List<BuildingComplete> own = Components.BuildingCompletes.Items.Where(b => b != null && b.GetMyWorldId() == world.id && Grid.IsVisible(Grid.PosToCell(b.gameObject))).ToList();
            bool Near(int cell, int reach) => Enumerable.Range(-reach, reach * 2 + 1).Any(dx => Enumerable.Range(0, 3).Any(dy => Grid.IsValidCell(Grid.OffsetCell(cell, dx, dy)) && Grid.Objects[Grid.OffsetCell(cell, dx, dy), (int)ObjectLayer.Building] != null));
            foreach (IGrouping<Element, int> pool in Enumerable.Range(0, Grid.CellCount).Where(c => Grid.WorldIdx[c] == world.id && Grid.IsVisible(c) && Grid.Element[c].IsLiquid && Grid.Mass[c] < 150f
                         && Grid.IsValidCell(Grid.CellBelow(c)) && Grid.Solid[Grid.CellBelow(c)] && !Grid.Element[Grid.CellAbove(c)].IsLiquid && MinionGroupProber.Get().IsReachable(c) && Near(c, 2))
                         .GroupBy(c => Grid.Element[c]).OrderByDescending(g => g.Key.id == SimHashes.DirtyWater).ThenByDescending(g => g.Count()))
                Fix(3, $"MOP: {pool.Key.name} on the floor beside buildings, {pool.Count()} cells, {Mass(pool.Sum(c => Grid.Mass[c]))}: " + Runs(pool) + (pool.Key.id == SimHashes.DirtyWater ? "; it gives off polluted oxygen, which spoils food and reaches pumps" : ""));
            List<string> wet = dupes.Where(d => d.GetComponent<Effects>().HasEffect("WetFeet") || d.GetComponent<Effects>().HasEffect("SoakingWet")).Select(d => d.GetProperName()).ToList();
            if (wet.Count > 0)
                Fix(3, $"wet now: {string.Join(", ", wet)}");
            // A pile gives off gas while its own cell holds less than the limit in its data; deep liquid stops it.
            foreach (IGrouping<string, (Pickupable pile, Sublimates gas)> kind in Components.Pickupables.Items.Where(p => p != null && p.GetMyWorldId() == world.id && Grid.IsVisible(Grid.PosToCell(p)) && MinionGroupProber.Get().IsReachable(Grid.PosToCell(p)))
                         .Select(p => (pile: p, gas: p.GetComponent<Sublimates>())).Where(p => p.gas != null && p.gas.info.sublimatedElement != SimHashes.Oxygen && !p.pile.HasTag(GameTags.Sealed) && Grid.Mass[Grid.PosToCell(p.pile)] < p.gas.info.maxDestinationMass).GroupBy(p => p.pile.GetProperName()).Where(g => g.Sum(p => p.pile.PrimaryElement.Mass) >= 20f))
                Fix(3, $"GIVES OFF {ElementLoader.FindElementByHash(kind.First().gas.info.sublimatedElement).name}: {kind.Key}, {Mass(kind.Sum(p => p.pile.PrimaryElement.Mass))} in {kind.Count()} open piles: " + string.Join(", ", kind.OrderByDescending(p => p.pile.PrimaryElement.Mass).Take(6).Select(p => $"{Mass(p.pile.PrimaryElement.Mass)} at {Cell(Grid.PosToCell(p.pile))}{(p.pile.storage != null ? " in " + p.pile.storage.GetProperName() : "")} ({Game.Instance.roomProber.GetCavityForCell(Grid.PosToCell(p.pile))?.room?.GetProperName() ?? "no room"})")));
            foreach (BuildingComplete b in own)
            {
                BuildingHP hp = b.GetComponent<BuildingHP>();
                if (hp != null && hp.HitPoints < hp.MaxHitPoints)
                    Fix(2, $"DAMAGED: {b.GetProperName()} {Cell(Grid.PosToCell(b.gameObject))}, {hp.HitPoints} of {hp.MaxHitPoints}");
                ConduitConsumer eats = b.GetComponent<ConduitConsumer>();
                if (eats == null || eats.capacityTag == GameTags.Any || (eats.conduitType != ConduitType.Gas && eats.conduitType != ConduitType.Liquid))
                    continue;
                ConduitFlow.ConduitContents inside = Conduit.GetFlowManager(eats.conduitType).GetContents(b.GetComponent<Building>().GetUtilityInputCell());
                if (inside.mass > 0f && !ElementLoader.FindElementByHash(inside.element).HasTag(eats.capacityTag) && ElementLoader.FindElementByHash(inside.element).tag != eats.capacityTag)
                    Fix(1, $"WRONG CONTENT before {b.GetProperName()} {Cell(Grid.PosToCell(b.gameObject))}: {ElementLoader.FindElementByHash(inside.element).name}, it damages the machine");
            }
        }

        /// <summary>Cells as stretches of a row: "140-144,79".</summary>
        private static string Runs(IEnumerable<int> cells)
        {
            List<string> runs = new List<string>();
            List<int> sorted = cells.OrderBy(c => c).ToList();
            for (int i = 0, first = 0; i < sorted.Count; i++)
                if (i + 1 == sorted.Count || sorted[i + 1] != sorted[i] + 1)
                {
                    runs.Add(i == first ? Cell(sorted[i]) : $"{sorted[first] % Grid.WidthInCells}-{Cell(sorted[i])}");
                    first = i + 1;
                }
            return string.Join(" ", runs.Take(16)) + (runs.Count > 16 ? " ..." : "");
        }

        private static string Cell(int cell) => $"{cell % Grid.WidthInCells},{cell / Grid.WidthInCells}";

        private static readonly Tag[] s_roomTags = { RoomConstraints.ConstraintTags.BedType, RoomConstraints.ConstraintTags.ToiletType, RoomConstraints.ConstraintTags.WashStation, RoomConstraints.ConstraintTags.DiningTableType, RoomConstraints.ConstraintTags.RecBuilding };

        private static IEnumerable<StatusItemGroup.Entry> Entries(StatusItemGroup group)
        {
            foreach (StatusItemGroup.Entry entry in group)
                yield return entry;
        }

        private static float s_couldMake;

        /// <summary>Oxygen a second: what can be made, and what lies in reach spent over five cycles.</summary>
        private static float s_air;

        /// <summary>Kilocalories of one unit: eaten raw, or as the best dish made of nothing else (grain is no food by itself).</summary>
        private static float KcalOf(string id)
        {
            if (EdiblesManager.TryGetFoodInfo(id, out EdiblesManager.FoodInfo raw) && raw.CaloriesPerUnit > 0f)
                return raw.CaloriesPerUnit / 1000f;
            return ComplexRecipeManager.Get().recipes.Where(r => r.ingredients.Length == 1 && r.ingredients[0].material == new Tag(id))
                .Select(r => r.results.Sum(x => EdiblesManager.TryGetFoodInfo(x.material.Name, out EdiblesManager.FoodInfo made) ? made.CaloriesPerUnit / 1000f * x.amount : 0f) / r.ingredients[0].amount).DefaultIfEmpty(0f).Max();
        }

        /// <summary>A Ration Box does not cool and competes with the refrigerators; the game rates the gas in the food's cell and in the one above.</summary>
        private static void FoodStores(WorldContainer world)
        {
            List<BuildingComplete> own = Components.BuildingCompletes.Items.Where(b => b != null && b.GetMyWorldId() == world.id && Grid.IsVisible(Grid.PosToCell(b.gameObject))).ToList();
            List<BuildingComplete> cold = own.Where(b => b.GetComponent<Refrigerator>() != null).ToList();
            List<BuildingComplete> working = cold.Where(b => b.GetComponent<Operational>().IsOperational && b.GetComponent<TreeFilterable>().AcceptedTags.Count > 0).ToList();
            float room = working.Sum(b => b.GetComponent<Storage>().RemainingCapacity());
            bool Sterile(int cell) => Rottable.AtmosphereModifier.TryGetValue((int)Grid.Element[cell].id, out Rottable.RotAtmosphereQuality quality) && quality == Rottable.RotAtmosphereQuality.Sterilizing;
            foreach (BuildingComplete box in own.Where(b => b.GetComponent<RationBox>() != null && working.Count > 0))
            {
                float held = box.GetComponent<Storage>().MassStored();
                if (box.GetComponent<TreeFilterable>().AcceptedTags.Count > 0 || held > 0f)
                    Fix(4, $"RATION BOX {Cell(Grid.PosToCell(box.gameObject))} {(box.GetComponent<TreeFilterable>().AcceptedTags.Count > 0 ? "takes" : "holds")} food beside {working.Count} working refrigerators: {held:0.#} kg in it, {room:0} kg free in them; " + (room >= held ? "take it down" : "more refrigerators first"));
            }
            List<BuildingComplete> air = cold.Where(b => !Sterile(Grid.PosToCell(b.gameObject)) || !Sterile(Grid.CellAbove(Grid.PosToCell(b.gameObject)))).ToList();
            if (cold.Count > 0)
                Line($"  refrigerators: {cold.Count}, {working.Count} working, {room:0} kg free, {cold.Count - air.Count} in sterile gas");
            if (air.Count > 0)
                Fix(5, $"REFRIGERATOR not in sterile gas, food keeps 2.5 times as long in carbon dioxide: {string.Join(" ", air.Take(6).Select(b => Cell(Grid.PosToCell(b.gameObject)) + " " + Grid.Element[Grid.PosToCell(b.gameObject)].name + " under " + Grid.Element[Grid.CellAbove(Grid.PosToCell(b.gameObject))].name))}");
        }

        private const float FarmMargin = 3f;

        /// <summary>
        /// How long the food the colony knows of lasts, against how long a farm takes: what lies in reach, what is seen in the ground, what wild
        /// plants give by themselves. While that is longer than a farm needs, work belongs elsewhere. Kept in a file for the Printing Pod's script.
        /// </summary>
        private static void Outlook(WorldContainer world, List<MinionIdentity> dupes)
        {
            bool Seen(KMonoBehaviour k) => k != null && k.GetMyWorldId() == world.id && Grid.IsVisible(Grid.PosToCell(k));
            bool Near(KMonoBehaviour k) => MinionGroupProber.Get().IsReachable(Grid.PosToCell(k));
            List<(string name, float kcal, bool near)> once = Components.Edibles.Items.Where(Seen).Select(e => (e.GetProperName(), e.Calories / 1000f, Near(e))).ToList();
            once.AddRange(Components.Uprootables.Items.Where(u => Seen(u) && u.GetComponent<Crop>() == null).Select(u => (plant: u, seed: u.GetComponent<SeedProducer>()))
                .Where(p => p.seed != null && KcalOf(p.seed.seedInfo.seedId) > 0f)
                .Select(p => (p.plant.GetProperName(), KcalOf(p.seed.seedInfo.seedId) * p.seed.seedInfo.newSeedsProduced, MinionGroupProber.Get().IsReachable(p.plant))));
            string List(IEnumerable<(string name, float kcal, bool near)> some) => string.Join(", ", some.GroupBy(p => p.name).OrderByDescending(g => g.Sum(p => p.kcal)).Take(6).Select(g => $"{g.Key} {g.Sum(p => p.kcal):0}"));
            List<Crop> crops = Components.Crops.Items.Where(c => Seen(c) && c.GetComponent<WiltCondition>()?.IsWilting() != true).ToList();
            float Grows(bool planted, bool near) => crops.Where(c => Planted(c) == planted && Near(c) == near).Sum(c => c.cropVal.products.Sum(p => KcalOf(p.cropId) * p.quantity) * Cycle / c.cropVal.cropDuration * (planted ? 1f : WildGrowth));
            float reach = once.Where(p => p.near).Sum(p => p.kcal), far = once.Where(p => !p.near).Sum(p => p.kcal), wild = Grows(false, true), wildFar = Grows(false, false), farm = Grows(true, true);
            List<(string name, float cycles)> seeds = Components.Pickupables.Items.Where(p => Seen(p) && Near(p)).Select(p => p.GetComponent<PlantableSeed>()).Where(p => p != null)
                .Select(p => Assets.TryGetPrefab(p.PlantID)?.GetComponent<Crop>()).Where(c => c != null && c.cropVal.products.Any(x => KcalOf(x.cropId) > 0f))
                .GroupBy(c => c.GetProperName()).Select(g => (g.Key, g.First().cropVal.cropDuration / Cycle)).OrderBy(p => p.Item2).ToList();
            float lead = (seeds.Count > 0 ? seeds[0].cycles : 12f) + FarmMargin;
            int eaters = dupes.Count(d => d.model != GameTags.Minions.Models.Bionic);
            float each = 1000f * MinionIdentity.GetCalorieBurnMultiplier(), lacking = eaters * each - wild - wildFar - farm;
            float cycles = lacking <= 0f ? 999f : (reach + far) / lacking, now = eaters * each <= wild + farm ? 999f : reach / (eaters * each - wild - farm);
            string Long(float c) => c >= 999f ? "for ever" : $"{c:0.0} cycles";
            Line($"  once: {reach:0} kcal in reach ({List(once.Where(p => p.near))}); {far:0} more seen, to be dug to ({List(once.Where(p => !p.near))})");
            Line($"  each cycle: wild plants {wild:0} kcal in reach, {wildFar:0} more seen; farms {farm:0}; eaten {eaters * each:0}");
            Line($"  KNOWN FOOD LASTS {Long(cycles)}{(lacking <= 0f ? " while farms and plants grow" : $" once all that is seen is fetched ({Long(now)} with what is in reach)")}; a farm feeds after {lead:0.0} ({(seeds.Count > 0 ? seeds[0].name + $" {seeds[0].cycles:0.0} to ripen" : "NO SEED of a food plant in reach, 12 assumed")}, {FarmMargin:0} to build): "
                + (cycles <= lead ? "PLANT NOW" : cycles <= lead + 4f ? "explore for more, and have seeds and a place for a farm ready" : "no new farm needed, explore"));
            if (cycles <= lead)
                Fix(1, $"PLANT NOW: known food lasts {Long(cycles)}, a farm feeds after {lead:0.0}");
            else if (now <= 2f)
                Fix(2, $"FETCH FOOD: {Long(now)} in reach, {far:0} kcal seen and not dug to");
            Dictionary<string, float> eaten = WorldResourceAmountTracker<RationTracker>.Get().amountsConsumedByID;
            if (eaten.Count > 0)
                Line("  eaten since the start: " + string.Join(", ", eaten.OrderByDescending(e => e.Value).Select(e => $"{Assets.TryGetPrefab(e.Key)?.GetProperName() ?? e.Key} {e.Value / 1000f:0}")));
            File.WriteAllText(Notes(world, "outlook"), string.Join("\t", new[] { GameClock.Instance.GetTime() / Cycle, reach + far, wild + wildFar + farm, each, lead, s_air * 1000f }.Select(v => v.ToString(CultureInfo.InvariantCulture))));
        }

        private static void OneMore(WorldContainer world, List<MinionIdentity> dupes)
        {
            int n = dupes.Count + 1;
            int beds = Components.BuildingCompletes.Items.Count(b => b != null && b.GetMyWorldId() == world.id && b.GetComponent<KPrefabID>().HasTag(RoomConstraints.ConstraintTags.BedType));
            string Judge(bool ok) => ok ? "covers" : "DOES NOT COVER";
            Line($"  oxygen {s_air * 1000f:0} g/s {Judge(s_air >= n * 0.1f)} {n} ({n * 100}): {s_couldMake * 1000f:0} can be made, the rest is the stock spent over five cycles; beds {beds} {Judge(beds >= n)} {n}; food: see KNOWN FOOD");
        }

        /// <summary>What a player sees on the map: how much is uncovered, what it showed, and the closed caves nearest to where Duplicants can go.</summary>
        private static void Exploring(WorldContainer world)
        {
            foreach (BuildingComplete cold in Components.BuildingCompletes.Items.Where(b => b != null && b.GetMyWorldId() == world.id && b.Def.PrefabID == "MassiveHeatSink" && Grid.IsVisible(Grid.PosToCell(b.gameObject)) && !b.GetComponent<Operational>().IsOperational))
                Fix(5, $"UNUSED: {cold.GetProperName()} at {Cell(Grid.PosToCell(cold.gameObject))} takes away 80 kDTU/s without power for 10 g/s of hydrogen (an Electrolyzer makes 112); it cannot be moved: weigh leading hydrogen there and bringing what must be cooled to it in a loop");
            int width = Grid.WidthInCells;
            List<int> cells = Enumerable.Range(0, Grid.CellCount).Where(c => Grid.WorldIdx[c] == world.id).ToList();
            List<int> seen = cells.Where(c => Grid.IsVisible(c)).ToList();
            float share = 100f * seen.Count / Math.Max(1, cells.Count), now = GameClock.Instance.GetTime() / Cycle;
            string file = Notes(world, "seen");
            List<(float when, float share)> past = !File.Exists(file) ? new List<(float, float)>() : File.ReadAllLines(file).Select(l => l.Split('\t')).Where(l => l.Length == 2)
                .Select(l => (float.Parse(l[0], CultureInfo.InvariantCulture), float.Parse(l[1], CultureInfo.InvariantCulture))).Where(l => l.Item1 < now).ToList();
            // The last time the map was at least one point smaller than now: since then nobody uncovered anything worth the name.
            float since = past.Where(p => p.share <= share - 1f).Select(p => p.when).DefaultIfEmpty(past.Count > 0 ? past.Min(p => p.when) : now).Max();
            File.WriteAllLines(file, past.Concat(new[] { (now, share) }).Select(p => string.Format(CultureInfo.InvariantCulture, "{0}\t{1}", p.Item1, p.Item2)));
            Line($"  {share:0.0} % of the map seen, one point more took {now - since:0.0} cycles");
            if (now - since >= 3f && share < 90f)
                Fix(2, $"NOBODY EXPLORES: less than one point of the map uncovered in {now - since:0.0} cycles ({share:0} % seen)");
            if (Components.Telepads.Items.FirstOrDefault(t => t.GetMyWorldId() == world.id) is Telepad pod)
            {
                Grid.CellToXY(Grid.PosToCell(pod), out int px, out int py);
                Line("  unseen, from the Printing Pod: " + string.Join(", ", cells.GroupBy(c => Math.Abs(c % width - px) > Math.Abs(c / width - py) ? (c % width < px ? "left" : "right") : c / width < py ? "down" : "up")
                    .Select(g => $"{g.Key} {100f * g.Count(c => !Grid.IsVisible(c)) / g.Count():0} %")));
            }
            List<string> found = seen.GroupBy(c => World.Instance.zoneRenderData.GetSubWorldZoneType(c)).Where(g => g.Count() >= 30).Select(g => "biome " + g.Key).ToList();
            found.AddRange(Components.Geysers.GetItems(world.id).Where(g => Grid.IsVisible(Grid.PosToCell(g))).Select(g => $"{g.GetProperName()} {Cell(Grid.PosToCell(g))}"));
            string first = Notes(world, "found");
            Dictionary<string, string> when = File.Exists(first) ? File.ReadAllLines(first).Select(l => l.Split('\t')).Where(l => l.Length == 2).ToDictionary(l => l[0], l => l[1]) : new Dictionary<string, string>();
            foreach (string what in found.Where(f => !when.ContainsKey(f)))
                when[what] = (GameClock.Instance.GetCycle() + 1).ToString();
            File.WriteAllLines(first, when.Select(w => w.Key + "\t" + w.Value));
            Line("  found (cycle): " + string.Join(", ", found.Select(f => $"{f} ({when[f]})")));
            List<string> boxes = UnityEngine.Object.FindObjectsByType<SetLocker>(FindObjectsSortMode.None).Where(l => l.GetMyWorldId() == world.id && Grid.IsVisible(Grid.PosToCell(l)) && !l.used).Select(l => $"{l.GetProperName()} {Cell(Grid.PosToCell(l))}").ToList();
            if (boxes.Count > 0)
                Line("  unopened boxes: " + string.Join(", ", boxes.Take(10)));

            // Steps from the nearest place a Duplicant can stand, over cells that are seen.
            Dictionary<int, int> steps = new Dictionary<int, int>();
            Queue<int> next = new Queue<int>();
            foreach (int cell in seen.Where(c => MinionGroupProber.Get().IsReachable(c)))
            {
                steps[cell] = 0;
                next.Enqueue(cell);
            }
            IEnumerable<int> Beside(int c) => new[] { c - 1, c + 1, c - width, c + width }.Where(n => Grid.IsValidCell(n) && Grid.WorldIdx[n] == world.id && Grid.IsVisible(n));
            while (next.Count > 0)
            {
                int cell = next.Dequeue();
                foreach (int n in Beside(cell).Where(n => !steps.ContainsKey(n)))
                {
                    steps[n] = steps[cell] + 1;
                    next.Enqueue(n);
                }
            }
            HashSet<int> done = new HashSet<int>();
            List<(int away, string text)> caves = new List<(int, string)>();
            foreach (int start in seen.Where(c => !Grid.Solid[c]))
            {
                if (!done.Add(start))
                    continue;
                List<int> cave = new List<int> { start };
                for (int i = 0; i < cave.Count; i++)
                    cave.AddRange(Beside(cave[i]).Where(n => !Grid.Solid[n] && done.Add(n)));
                if (cave.Count < 12 || cave.Any(c => steps.TryGetValue(c, out int s) && s == 0) || cave.Count(c => World.Instance.zoneRenderData.GetSubWorldZoneType(c) == ProcGen.SubWorld.ZoneType.Space) > cave.Count / 2)
                    continue;
                HashSet<int> inside = new HashSet<int>(cave);
                int near = cave.Where(steps.ContainsKey).OrderBy(c => steps[c]).DefaultIfEmpty(-1).First();
                if (near < 0)
                    continue;
                float wild = Components.Crops.Items.Where(c => c != null && inside.Contains(Grid.PosToCell(c))).Sum(c => c.cropVal.products.Sum(p => KcalOf(p.cropId) * p.quantity) * Cycle / c.cropVal.cropDuration * WildGrowth);
                string holds = string.Join(", ", cave.GroupBy(c => Grid.Element[c]).OrderByDescending(g => g.Count()).Take(2).Select(g => $"{g.Key.name} {C(g.Average(c => Grid.Temperature[c])):0} °C"));
                bool open = cave.Any(c => new[] { c - 1, c + 1, c - width, c + width }.Any(n => Grid.IsValidCell(n) && Grid.WorldIdx[n] == world.id && !Grid.IsVisible(n)));
                caves.Add((steps[near], $"{Cell(near)}: {steps[near]} cells away, {cave.Count} cells{(open ? " and goes on unseen" : "")}, {holds}{(wild > 0f ? $", wild plants {wild:0} kcal a cycle" : "")}"));
            }
            Line($"  closed caves seen: {caves.Count}");
            foreach ((int _, string text) in caves.OrderBy(c => c.away).Take(8))
                Line("    " + text);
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
            foreach (IGrouping<string, (Edible food, Rottable.Instance rot)> kind in Components.Edibles.Items.Where(e => e != null && e.GetMyWorldId() == world.id && MinionGroupProber.Get().IsReachable(Grid.PosToCell(e)))
                         .Select(e => (food: e, rot: e.GetSMI<Rottable.Instance>())).Where(p => p.rot != null && p.rot.RotConstitutionPercentage < 0.5f).GroupBy(p => p.food.GetProperName()))
            {
                (Edible food, Rottable.Instance rot) = kind.OrderBy(p => p.rot.RotConstitutionPercentage).First();
                Fix(3, $"SPOILING: {kind.Key}, {kind.Sum(p => p.food.Calories) / 1000f:0} kcal under half fresh, the worst {rot.RotConstitutionPercentage * 100f:0} % at {Cell(Grid.PosToCell(food.gameObject))} ({Rottable.RefrigerationLevel(rot)}, air {Rottable.AtmosphereQuality(rot)})");
            }
            FoodStores(world);
            Outlook(world, dupes);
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
                float each = plants[0].cropVal.products.Sum(p => KcalOf(p.cropId) * p.quantity)
                             * Cycle / plants[0].cropVal.cropDuration * (Planted(plants[0]) ? 1f : WildGrowth);
                if (each > 0f)
                {
                    total += each * (plants.Count - stopped.Count);
                    line += $", {each:0} kcal a cycle each";
                }
                List<TemperatureVulnerable> heat = plants.Select(p => p.GetComponent<TemperatureVulnerable>()).Where(t => t != null).ToList();
                if (heat.Count > 0)
                    line += $"; {C(heat.Min(t => t.InternalTemperature)):0.#} to {C(heat.Max(t => t.InternalTemperature)):0.#} °C, grows between {C(heat[0].TemperatureWarningLow):0.#} and {C(heat[0].TemperatureWarningHigh):0.#}";
                Line(line + (heat.Count > 0 ? Margin(world, kind.Key, heat, Planted(plants[0])) : ""));
                foreach (IGrouping<string, string> why in stopped.GroupBy(w => w.WiltCausesString().Replace("\n", " ").Trim(), w => Cell(Grid.PosToCell(w.gameObject))).Take(3))
                    {
                        Line($"    stopped by: {why.Key}, {why.Count()} at {string.Join(" ", why.Take(8))}");
                        if (Planted(plants[0]))
                            Fix(3, $"NOT GROWING: {why.Count()} of {plants.Count} {plants[0].GetProperName()}, {why.Key}: {string.Join(" ", why.Take(8))}");
                    }
            }
            Line($"  growing plants give about {total:0} kcal a cycle when harvested");
            List<PlantablePlot> plots = Components.BuildingCompletes.Items.Where(b => b != null && b.GetMyWorldId() == world.id).Select(b => b.GetComponent<PlantablePlot>()).Where(p => p != null).ToList();
            string At(IEnumerable<PlantablePlot> some) => string.Join(" ", some.Take(10).Select(p => Cell(Grid.PosToCell(p.gameObject))));
            List<PlantablePlot> bare = plots.Where(p => p.Occupant == null).ToList();
            if (bare.Any(p => !p.requestedEntityTag.IsValid))
                Fix(4, $"EMPTY, nothing asked for: {At(bare.Where(p => !p.requestedEntityTag.IsValid))}");
            if (bare.Any(p => p.requestedEntityTag.IsValid))
                Fix(5, $"waiting for a seed: {At(bare.Where(p => p.requestedEntityTag.IsValid))}");
            List<int> lumps = plots.Select(p => Grid.PosToCell(p.gameObject)).SelectMany(c => Enumerable.Range(1, 3).Select(up => Grid.OffsetCell(c, 0, up)).TakeWhile(c2 => Grid.IsValidCell(c2) && !Grid.Foundation[c2])).Where(c => Grid.Solid[c] && (!Grid.Solid[c - 1] || !Grid.Solid[c + 1])).Distinct().ToList();
            if (lumps.Count > 0)
                Fix(4, $"UNDUG ground within three cells above a plot, no light and no room to grow: {string.Join(" ", lumps.Take(12).Select(Cell))}");
            Dictionary<int, string> crop = plots.Where(p => p.Occupant != null).GroupBy(p => Grid.PosToCell(p.gameObject)).ToDictionary(g => g.Key, g => g.First().Occupant.GetProperName());
            List<string> mixed = crop.Where(p => crop.TryGetValue(p.Key + 1, out string next) && next != p.Value).Select(p => Cell(p.Key)).ToList();
            if (mixed.Count > 0)
                Fix(5, $"two crops side by side in one row, two sets of needs: {string.Join(" ", mixed.Take(8))}");
        }

        /// <summary>How far the worst plant of a group is from its limit, and how fast that shrinks; kept in a file between surveys, to say it before they wilt.</summary>
        private static string Margin(WorldContainer world, string kind, List<TemperatureVulnerable> heat, bool planted)
        {
            float now = GameClock.Instance.GetTime() / Cycle, hot = heat.Min(t => t.TemperatureWarningHigh - t.InternalTemperature), cold = heat.Min(t => t.InternalTemperature - t.TemperatureWarningLow);
            string file = Notes(world, "margins");
            List<string[]> past = File.Exists(file) ? File.ReadAllLines(file).Select(l => l.Split('\t')).Where(l => l.Length == 4 && float.Parse(l[0], CultureInfo.InvariantCulture) < now).ToList() : new List<string[]>();
            File.WriteAllLines(file, past.Concat(new[] { new[] { now.ToString(CultureInfo.InvariantCulture), kind, hot.ToString(CultureInfo.InvariantCulture), cold.ToString(CultureInfo.InvariantCulture) } }).Select(l => string.Join("\t", l)));
            bool up = hot < cold;
            float margin = Mathf.Min(hot, cold);
            string[] then = past.LastOrDefault(l => l[1] == kind && float.Parse(l[0], CultureInfo.InvariantCulture) is float w && w <= now - 0.8f && w > now - 6f);
            float pace = then == null ? 0f : (float.Parse(then[up ? 2 : 3], CultureInfo.InvariantCulture) - margin) / (now - float.Parse(then[0], CultureInfo.InvariantCulture));
            float left = pace > 0.05f ? margin / pace : 999f;
            if (planted && margin > 0f && (margin < 5f || left < 8f))
                Fix(left < 8f ? 2 : 4, $"{kind}: {margin:0.#} °C from too {(up ? "warm" : "cold")}" + (left < 999f ? $", {pace:0.#} less each cycle, wilting in {left:0.0} cycles" : ", steady"));
            return $"; margin {margin:0.#} °C to too {(up ? "warm" : "cold")}{(then == null ? "" : $", {-pace:+0.0;-0.0;0} a cycle")}";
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
            // Fuel burnt into full batteries is lost; a smart battery's signal stops the generator.
            LogicCircuitNetwork Wire(Component c, HashedString port) => c.GetComponent<LogicPorts>() is LogicPorts ports ? Game.Instance.logicCircuitManager.GetNetworkForCell(ports.GetPortCell(port)) : null;
            List<BatterySmart> smart = Components.Batteries.Items.OfType<BatterySmart>().Where(b => b.GetMyWorldId() == world.id).ToList();
            bool known = Db.Get().TechItems.IsTechItemComplete("BatterySmart");
            foreach (EnergyGenerator generator in Components.Generators.Items.OfType<EnergyGenerator>().Where(g => g.GetMyWorldId() == world.id && g.GetComponent<LogicPorts>() != null && Wire(g, LogicOperationalController.PORT_ID) == null))
            {
                BatterySmart near = smart.FirstOrDefault(b => b.CircuitID == generator.CircuitID);
                Fix(4, $"BURNS ON when batteries are full: {generator.GetProperName()} {Cell(Grid.PosToCell(generator.gameObject))} has no automation wire; " + (near != null ? $"the Smart Battery at {Cell(Grid.PosToCell(near.gameObject))} is on its circuit: link them"
                    : known ? "no Smart Battery on its circuit: build one" : "Smart Battery is not researched yet"));
            }
            foreach (BatterySmart battery in smart.Where(b => Wire(b, BatterySmart.PORT_ID) == null))
                Fix(4, $"Smart Battery {Cell(Grid.PosToCell(battery.gameObject))} controls nothing: its output has no automation wire");
        }

        private static void Reserves(WorldContainer world)
        {
            Dictionary<Element, float> mass = new Dictionary<Element, float>();
            Dictionary<Element, float> heat = new Dictionary<Element, float>();
            for (int y = (int)world.minimumBounds.y; y <= (int)world.maximumBounds.y; y++)
                for (int x = (int)world.minimumBounds.x; x <= (int)world.maximumBounds.x; x++)
                {
                    int cell = Grid.XYToCell(x, y);
                    if (!Grid.IsValidCell(cell) || Grid.WorldIdx[cell] != world.id)
                        continue;
                    if (!Grid.IsVisible(cell))
                        continue;
                    Element element = Grid.Element[cell];
                    if (element.IsGas || element.IsVacuum || Grid.Foundation[cell])
                        continue;
                    mass[element] = mass.TryGetValue(element, out float m) ? m + Grid.Mass[cell] : Grid.Mass[cell];
                    heat[element] = (heat.TryGetValue(element, out float h) ? h : 0f) + Grid.Mass[cell] * Grid.Temperature[cell];
                }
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

        /// <summary>A small file about this colony, kept between surveys and runs.</summary>
        private static string Notes(WorldContainer world, string what) =>
            Path.Combine(Application.temporaryCachePath, $"{what}-{world.id}-{string.Join("_", SaveGame.Instance.BaseName.Split(Path.GetInvalidFileNameChars()))}.txt");

        /// <summary>Against the stock about a cycle ago, kept in a file between surveys: a stock that still looks large but halves each cycle is the one overlooked.</summary>
        private static void RunningOut(WorldContainer world)
        {
            string file = Notes(world, "stocks");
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
                foreach (BuildingComplete machine in Components.BuildingCompletes.Items.Where(b => b != null && b.creationTime > 0f && b.GetMyWorldId() == world.id && b.Def.Overheatable && b.GetComponent<Overheatable>() != null))
                {
                    int cell = Grid.PosToCell(machine.gameObject);
                    float limit = machine.GetComponent<Overheatable>().OverheatTemperature;
                    if (limit < geyser.configuration.GetTemperature() && (Grid.GetCellDistance(mouth, cell) <= 8 || Game.Instance.roomProber.GetCavityForCell(mouth) is CavityInfo room && room == Game.Instance.roomProber.GetCavityForCell(cell)))
                        Fix(2, $"WILL OVERHEAT: {machine.GetProperName()} at {cell % Grid.WidthInCells},{cell / Grid.WidthInCells} bears {C(limit):0} °C, {C(limit) - C(geyser.configuration.GetTemperature()):0} against what comes out; now {C(machine.GetComponent<PrimaryElement>().Temperature):0} °C");
                }
            }
        }

        private static void Work(WorldContainer world, List<MinionIdentity> dupes)
        {
            Line("  morale above what each expects (overjoyed reactions are possible from 8, likelier up to 20): " + string.Join(", ", dupes.Select(d => (d, over: Db.Get().Attributes.QualityOfLife.Lookup(d).GetTotalValue() - Db.Get().Attributes.QualityOfLifeExpectation.Lookup(d).GetTotalValue()))
                .OrderBy(p => p.over).Select(p => $"{p.d.GetProperName()} {p.over:+0;-0;0}")));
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
