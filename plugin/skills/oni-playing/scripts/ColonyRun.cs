using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;

namespace OniTests
{
    /// <summary>
    /// Lets the colony run, pauses, and reports what happened meanwhile: each Duplicant over the whole stretch, orders nobody can
    /// carry out, buildings that do not work and why, ground that moved by itself. Argument: "game seconds [speed]" (a cycle is
    /// 600; 150 is a good stretch; speed 10 unless given, 3 is a player's fastest). Stops early only for what cannot
    /// wait: low breath, starving, badly hurt, a death or arrival, no research, a Printing Pod offer. While somebody is short of breath
    /// it runs 20 seconds at a time, whatever was asked: look at that Duplicant, not at the next project.
    /// </summary>
    public static class ColonyRun
    {
        private sealed class Track
        {
            public readonly Dictionary<string, float> Did = new Dictionary<string, float>();
            public readonly Dictionary<Vector2I, float> BadAt = new Dictionary<Vector2I, float>();
            /// <summary>Seconds by kind of work, the way there included; farther than 30 cells from the Printing Pod marked "far".</summary>
            public readonly Dictionary<string, float> Labour = new Dictionary<string, float>();
            public float Calories, Stress, BadAir, LowestBreath = 100f, Floor;
        }

        /// <summary>Warnings that say nothing is wrong.</summary>
        private static readonly HashSet<string> s_normal = new HashSet<string> { "Unrefrigerated", "GeneratorOffline", "Unassigned", "PressureOk", "PendingWork", "NoResearchSelected", "NoApplicableResearchSelected", "WarpConduitPartnerDisabled" };

        private static readonly int[] s_orderLayers = { (int)ObjectLayer.DigPlacer, (int)ObjectLayer.Building, (int)ObjectLayer.FoundationTile, (int)ObjectLayer.ReplacementTile, (int)ObjectLayer.Wire, (int)ObjectLayer.LiquidConduit, (int)ObjectLayer.GasConduit };

        public static IEnumerator Run(string arg, StringBuilder output)
        {
            string[] w = arg.Split(' ');
            float seconds = float.Parse(w[0], CultureInfo.InvariantCulture), speed = w.Length > 1 ? float.Parse(w[1], CultureInfo.InvariantCulture) : 10f;
            float start = GameClock.Instance.GetTime(), last = start;
            HashSet<string> before = new HashSet<string>(Events());
            List<string> dangers = before.Where(e => e.StartsWith("danger")).ToList();
            bool breathless = dangers.Any(d => d.EndsWith("breath"));
            if (breathless)
                seconds = Mathf.Min(seconds, 20f);
            Dictionary<MinionIdentity, Track> tracks = new Dictionary<MinionIdentity, Track>();
            WorldContainer world = ClusterManager.Instance.activeWorld;
            Dictionary<int, SimHashes> ground = Ground(world);
            float food = Food(world);
            List<Operational> machines = Machines(world);
            Dictionary<Operational, float> active = machines.ToDictionary(m => m, m => 0f);
            Dictionary<string, float> heads = new Dictionary<string, float>();
            SpeedControlScreen control = SpeedControlScreen.Instance;
            float usual = control.ultraSpeed, began = Time.realtimeSinceStartup;
            List<string> now = new List<string>();
            try
            {
                control.ultraSpeed = speed;
                control.SetSpeed(2);
                Kit.Unpause();
                float check = 0f;
                while (GameClock.Instance.GetTime() < start + seconds)
                {
                    yield return null;
                    if (Kit.Paused)
                    {
                        output.Append("the game paused itself\n");
                        Kit.Unpause();
                    }
                    float time = GameClock.Instance.GetTime();
                    if (time < check)
                        continue;
                    check = time + 1f;
                    Sample(tracks, heads, time - last);
                    foreach (Operational machine in machines)
                        if (machine != null && machine.IsActive)
                            active[machine] += time - last;
                    last = time;
                    now = Events().Where(e => !before.Contains(e)).ToList();
                    if (now.Count > 0)
                        break;
                }
            }
            finally
            {
                Kit.Pause();
                control.ultraSpeed = usual;
            }
            foreach (string what in now)
                output.Append("STOPPED: " + what + "\n");
            foreach (string danger in dangers)
                output.Append($"{(Events().Contains(danger) ? "STILL IN " : "over: ")}{danger}\n");
            float real = Time.realtimeSinceStartup - began;
            float ran = Mathf.Max(1f, GameClock.Instance.GetTime() - start);
            output.Append($"cycle {GameClock.Instance.GetCycle() + 1}, {GameClock.Instance.GetCurrentCycleAsPercentage() * 100f:0} % gone, after {ran:0} s in {real:0} real ones{(breathless ? ": stretches stay short while somebody has no air" : "")}\n");
            foreach (KeyValuePair<MinionIdentity, Track> one in tracks.Where(t => t.Key != null))
                output.Append(Line(one.Key, one.Value, ran)).Append('\n');
            List<Track> all = tracks.Where(t => t.Key != null).Select(t => t.Value).ToList();
            float Share(string what) => all.Count == 0 ? 0f : all.Sum(t => t.Did.TryGetValue(what, out float s) ? s : 0f) / (ran * all.Count) * 100f;
            output.Append($"Everybody: idle {Share(Plain(Db.Get().ChoreTypes.Idle.Name)):0} %, walking {Share("walking"):0} %, in bad air {all.Sum(t => t.BadAir) / (ran * Mathf.Max(1, all.Count)) * 100f:0} %\n");
            float bad = all.Sum(t => t.BadAir);
            if (bad > 0.1f * ran * all.Count)
                output.Append("Bad air is met around " + string.Join(", ", all.SelectMany(t => t.BadAt).GroupBy(b => b.Key).OrderByDescending(g => g.Sum(b => b.Value)).Take(4).Select(g => $"{g.Key.x},{g.Key.y} ({g.Sum(b => b.Value) / bad * 100f:0} % of it)")) + ": bring air there or take that gas away\n");
            Labour(world, all, heads, output);
            output.Append($"Food in stock: {Food(world):0} kcal ({Food(world) - food:+0;-0;0})\n");
            Section(output, "Out of reach", Stuck(world));
            Section(output, "Not working", Broken(world));
            Worked(active, ran, output);
            Section(output, "Ground that moved by itself", Moved(world, ground));
        }

        private static void Section(StringBuilder output, string title, List<string> lines)
        {
            if (lines.Count > 0)
                output.Append(title + ": " + string.Join("; ", lines.Take(12)) + (lines.Count > 12 ? $"; and {lines.Count - 12} more" : "") + "\n");
        }

        private static float Amount(MinionIdentity dupe, string id) => Db.Get().Amounts.Get(id).Lookup(dupe.gameObject)?.value ?? 0f;

        private static void Sample(Dictionary<MinionIdentity, Track> tracks, Dictionary<string, float> heads, float dt)
        {
            foreach (MinionIdentity dupe in Kit.Dupes())
            {
                if (!tracks.TryGetValue(dupe, out Track track))
                    tracks[dupe] = track = new Track { Calories = Amount(dupe, "Calories"), Stress = Amount(dupe, "Stress") };
                Chore chore = dupe.GetComponent<ChoreDriver>().GetCurrentChore();
                string doing = chore == null ? "nothing" : Plain(chore.choreType.Name);
                if (chore != null && dupe.GetComponent<Navigator>().IsMoving())
                    doing = chore.choreType.Id == "Idle" ? doing : "walking";
                track.Did[doing] = (track.Did.TryGetValue(doing, out float t) ? t : 0f) + dt;
                int cell = Grid.PosToCell(dupe);
                string air = Plain(Grid.Element[Grid.CellAbove(cell)].name);
                heads[air] = (heads.TryGetValue(air, out float h) ? h : 0f) + dt;
                string kind = chore == null || chore.choreType.Id == "Idle" ? "idle" : chore.choreType.groups.Length == 0 ? "own needs" : Plain(chore.choreType.groups[0].Name);
                if (kind != "idle" && kind != "own needs" && Components.Telepads.Items.Count > 0 && Grid.GetCellDistance(cell, Grid.PosToCell(Components.Telepads.Items[0])) > 30)
                    kind += " far";
                track.Labour[kind] = (track.Labour.TryGetValue(kind, out float l) ? l : 0f) + dt;
                if (!Grid.Element[Grid.CellAbove(cell)].HasTag(GameTags.Breathable))
                {
                    track.BadAir += dt;
                    Grid.CellToXY(cell, out int x, out int y);
                    Vector2I block = new Vector2I(x / 8 * 8 + 4, y / 8 * 8 + 4);
                    track.BadAt[block] = (track.BadAt.TryGetValue(block, out float b) ? b : 0f) + dt;
                }
                if (chore != null && chore.choreType.Id == "Sleep" && Grid.Objects[cell, (int)ObjectLayer.Building]?.GetComponent<Sleepable>() == null)
                    track.Floor += dt;
                if (Db.Get().Amounts.Breath.Lookup(dupe.gameObject) is Klei.AI.AmountInstance breath)
                    track.LowestBreath = Mathf.Min(track.LowestBreath, breath.value / breath.GetMax() * 100f);
            }
        }

        /// <summary>A small file about this colony, kept between runs.</summary>
        private static string Notes(WorldContainer world, string what) =>
            Path.Combine(Application.temporaryCachePath, $"{what}-{world.id}-{string.Join("_", SaveGame.Instance.BaseName.Split(Path.GetInvalidFileNameChars()))}.txt");

        /// <summary>Where the colony's hours go, this stretch and over five cycles; the file keeps cycle, kind and seconds of each stretch.</summary>
        private static void Labour(WorldContainer world, List<Track> all, Dictionary<string, float> heads, StringBuilder output)
        {
            string file = Notes(world, "labour");
            float now = GameClock.Instance.GetTime() / 600f;
            List<(float when, string kind, float seconds)> notes = !File.Exists(file) ? new List<(float, string, float)>() : File.ReadAllLines(file).Select(l => l.Split('\t')).Where(l => l.Length == 3)
                .Select(l => (float.Parse(l[0], CultureInfo.InvariantCulture), l[1], float.Parse(l[2], CultureInfo.InvariantCulture))).Where(l => l.Item1 < now).ToList();
            List<(float when, string kind, float seconds)> add = all.SelectMany(t => t.Labour).GroupBy(l => l.Key).Select(g => (now, g.Key, g.Sum(l => l.Value)))
                .Concat(heads.Select(h => (now, "head in " + h.Key, h.Value))).ToList();
            string Shares(IEnumerable<(float when, string kind, float seconds)> some, bool air)
            {
                List<(string kind, float seconds)> sums = some.Where(s => s.kind.StartsWith("head in ") == air).GroupBy(s => s.kind).Select(g => (g.Key.Replace("head in ", ""), g.Sum(s => s.seconds))).OrderByDescending(s => s.Item2).ToList();
                float total = Mathf.Max(1f, sums.Sum(s => s.seconds));
                return string.Join(", ", sums.Where(s => s.seconds >= 0.01f * total).Take(9).Select(s => $"{s.kind} {100f * s.seconds / total:0} %"));
            }
            output.Append($"Hours: {Shares(add, false)}; heads in {Shares(add, true)}\nHours, last five cycles: {Shares(notes.Concat(add).Where(n => n.when > now - 5f), false)}\n");
            File.AppendAllLines(file, add.Select(a => string.Format(CultureInfo.InvariantCulture, "{0:0.00}\t{1}\t{2:0}", a.when, a.kind, a.seconds)));
        }

        /// <summary>What can stand still without a warning of the game: everything that makes, moves, cleans or powers.</summary>
        private static List<Operational> Machines(WorldContainer world) =>
            Components.BuildingCompletes.Items.Where(b => b != null && b.GetMyWorldId() == world.id && Grid.IsVisible(Grid.PosToCell(b.gameObject))
                    && (b.GetComponent<Generator>() != null || b.GetComponent<Pump>() != null || b.GetComponent<ElementConverter>() != null))
                .Select(b => b.GetComponent<Operational>()).Where(o => o != null).ToList();

        /// <summary>The share of the time each machine really worked: "ready" is no proof.</summary>
        private static void Worked(Dictionary<Operational, float> active, float ran, StringBuilder output)
        {
            if (ran < 200f || active.Count == 0)
                return;
            List<(Operational machine, float share)> all = active.Where(a => a.Key != null).Select(a => (a.Key, 100f * a.Value / ran)).ToList();
            output.Append("At work, % of the time: " + string.Join("; ", all.GroupBy(a => Plain(a.machine.GetProperName())).Select(g => g.Key + " " + string.Join(" ", g.Select(a => $"{a.share:0}")))) + "\n");
            List<string> still = new List<string>();
            foreach ((Operational machine, float share) in all.Where(a => a.share < 20f))
            {
                string why = null;
                if (machine.GetComponent<Pump>() is Pump pump)
                {
                    int at = pump.consumer.GetSampleCell(), reach = pump.consumer.consumptionRadius;
                    bool liquid = pump.dispenser.conduitType == ConduitType.Liquid;
                    why = $"{Enumerable.Range(1 - reach, 2 * reach - 1).SelectMany(x => Enumerable.Range(1 - reach, 2 * reach - 1).Select(y => Grid.OffsetCell(at, x, y))).Where(c => Grid.IsValidCell(c) && (liquid ? Grid.Element[c].IsLiquid : Grid.Element[c].IsGas)).Sum(c => Grid.Mass[c]):0.#} kg within its reach";
                }
                else if (machine.GetComponent<Generator>() == null && machine.IsOperational)
                    why = "says it is ready";
                if (why != null)
                    still.Add($"{Plain(machine.GetProperName())} {Where(machine)} {share:0} %, {why}");
            }
            foreach (IGrouping<ushort, (Operational machine, float share)> circuit in all.Where(a => a.machine.GetComponent<Generator>() != null).GroupBy(a => a.machine.GetComponent<Generator>().CircuitID))
            {
                List<(Operational machine, float share)> hands = circuit.Where(a => a.machine.GetComponent<ManualGenerator>() != null && a.share >= 20f).ToList();
                List<(Operational machine, float share)> fuel = circuit.Where(a => a.machine.GetComponent<EnergyGenerator>() is EnergyGenerator g && a.share < 50f && g.formula.inputs.All(i => g.GetComponent<Storage>().GetMassAvailable(i.tag) > 1f)).ToList();
                if (hands.Count > 0 && fuel.Count > 0)
                    still.Add($"PEDALLING {string.Join(" ", hands.Select(h => $"{h.share:0} %"))} of the time at {Where(hands[0].machine)} while {fuel.Count} fuelled generators ran {string.Join(" ", fuel.Select(g => $"{g.share:0}"))} %: let the wheel start at a lower battery level than they do");
            }
            List<(Operational machine, float share)> desks = all.Where(a => a.machine.GetComponent<ResearchCenter>() != null).ToList();
            // One dead desk is enough to stop the queue: each makes its own kind of point.
            desks = desks.All(d => d.share < 1f) ? desks : desks.Where(d => d.share < 1f && !d.machine.IsOperational).ToList();
            if (desks.Count > 0 && Research.Instance.GetActiveResearch() != null)
                still.Insert(0, $"RESEARCH STANDS STILL with {Plain(Research.Instance.GetActiveResearch().tech.Name)} chosen: " + string.Join("; ", desks.Select(d => $"{Plain(d.machine.GetProperName())} {Where(d.machine)} " +
                    (d.machine.IsOperational ? "is ready: material, skill, or nobody free" : "misses " + string.Join(", ", d.machine.Flags.Where(f => !f.Value).Select(f => f.Key.Name))))));
            Section(output, "HARDLY WORKS", still);
        }

        private static string Line(MinionIdentity dupe, Track track, float ran)
        {
            Grid.CellToXY(Grid.PosToCell(dupe), out int x, out int y);
            string did = string.Join(", ", track.Did.Where(d => d.Value >= 0.05f * ran).OrderByDescending(d => d.Value).Take(4).Select(d => $"{d.Key} {d.Value / ran * 100f:0} %"));
            float calories = Amount(dupe, "Calories") / 1000f, stress = Amount(dupe, "Stress");
            List<string> bad = new List<string>();
            List<string> cut = CannotReach(dupe);
            if (cut.Count > 0) bad.Add("CANNOT REACH " + string.Join(", ", cut));
            if (track.Floor > 30f) bad.Add($"slept on the floor {track.Floor:0} s");
            if (track.BadAir > 0.1f * ran) bad.Add($"in bad air {track.BadAir / ran * 100f:0} %");
            if (track.LowestBreath < 75f) bad.Add($"breath down to {track.LowestBreath:0} %");
            string[] stressors = Db.Get().Amounts.Stress.Lookup(dupe.gameObject) is Klei.AI.AmountInstance amount
                ? Enumerable.Range(0, amount.deltaAttribute.Modifiers.Count).Select(i => amount.deltaAttribute.Modifiers[i]).Where(m => !m.IsMultiplier && m.Value > 0f).Select(m => Plain(m.GetDescription())).Distinct().ToArray() : new string[0];
            if (stressors.Length > 0) bad.Add("stressed by " + string.Join(", ", stressors));
            if (calories < 1500f && calories > 0f) bad.Add("HUNGRY");
            MinionResume resume = dupe.GetComponent<MinionResume>();
            if (resume != null && resume.AvailableSkillpoints > 0) bad.Add(resume.AvailableSkillpoints + " skill points to spend");
            return $"{dupe.GetProperName(),-9} at {x},{y} | {did} | {(dupe.model == GameTags.Minions.Models.Bionic ? $"power {Amount(dupe, "BionicInternalBattery") / 1000f:0} kJ" : $"inside {calories:0} kcal ({calories - track.Calories / 1000f:+0;-0;0})")} | stress {stress:0} ({stress - track.Stress:+0;-0;0}) | "
                + (bad.Count == 0 ? "ok" : string.Join("; ", bad));
        }

        private static List<string> CannotReach(MinionIdentity dupe)
        {
            List<string> cut = new List<string>();
            Navigator navigator = dupe.GetComponent<Navigator>();
            int world = dupe.GetMyWorldId();
            bool Reach(Component to) => navigator.GetNavigationCost(Grid.PosToCell(to.gameObject)) >= 0;
            Assignable bed = dupe.GetSoleOwner()?.GetAssignable(Db.Get().AssignableSlots.Bed);
            if (bed == null) cut.Add("a bed (none assigned)");
            else if (!Reach(bed)) cut.Add("their bed");
            if (dupe.model == GameTags.Minions.Models.Bionic)
                return cut;
            if (!Components.Edibles.Items.Any(e => e != null && e.GetMyWorldId() == world && (e.GetComponent<Pickupable>().storage != null
                    ? Reach(e.GetComponent<Pickupable>().storage) : Reach(e)))) cut.Add("food");
            if (!Components.Toilets.Items.OfType<KMonoBehaviour>().Any(t => t.GetMyWorldId() == world && Reach(t))) cut.Add("a toilet");
            return cut;
        }

        private static List<string> Stuck(WorldContainer world)
        {
            List<Workable> orders = new List<Workable>();
            orders.AddRange(Components.Diggables.Items);
            orders.AddRange(UnityEngine.Object.FindObjectsByType<Constructable>(FindObjectsSortMode.None));
            orders.AddRange(UnityEngine.Object.FindObjectsByType<Harvestable>(FindObjectsSortMode.None).Where(h => h.HasChore()));
            orders.AddRange(Components.Uprootables.Items.Where(u => u.IsMarkedForUproot));
            return orders.Where(o => o != null && o.GetMyWorldId() == world.id && !MinionGroupProber.Get().IsReachable(o))
                .GroupBy(o => o is Diggable ? "digs" : o is Constructable ? "buildings" : "plants")
                .Select(g => $"{g.Count()} {g.Key} ({string.Join(" ", g.Take(4).Select(Where))}{(g.Count() > 4 ? " ..." : "")})").ToList();
        }

        /// <summary>Buildings with a warning of the game on them, grouped by what it says; toilets that are nearly full; missing skills.</summary>
        private static List<string> Broken(WorldContainer world)
        {
            List<(string what, string where)> found = new List<(string, string)>();
            foreach (BuildingComplete building in Components.BuildingCompletes.Items.Where(b => b != null && b.GetMyWorldId() == world.id && MinionGroupProber.Get().IsReachable(Grid.PosToCell(b.gameObject))))
            {
                string name = Plain(building.GetProperName()), where = Where(building);
                if (building.GetComponent<KSelectable>() is KSelectable selectable && selectable.GetStatusItemGroup() is StatusItemGroup group)
                    foreach (StatusItemGroup.Entry entry in group)
                        if (entry.item != null && !s_normal.Contains(entry.item.Id) && (entry.item.Id == "ColonyLacksRequiredSkillPerk" || entry.item.notificationType == NotificationType.Bad || entry.item.notificationType == NotificationType.BadMinor))
                            found.Add(($"{name}: {Plain(entry.GetName()).Split('\n')[0]}", where));
                if (building.GetComponent<Toilet>() is Toilet toilet && toilet.maxFlushes - toilet.FlushesUsed is int left && left > 0 && left <= 4)
                    found.Add(($"{name}: only {left} visits left", where));
            }
            // What the colony built and can no longer get to: a dig took its floor away, or a door or a wall closed the way.
            foreach (BuildingComplete building in Components.BuildingCompletes.Items.Where(b => b != null && b.creationTime > 0f && b.GetMyWorldId() == world.id))
                if (building.GetComponents<Workable>().FirstOrDefault(w => w is LiquidPumpingStation || w is ComplexFabricatorWorkable || w is ManualGenerator || w is ResearchCenter || w is Storage || w is Sleepable || w is ToiletWorkableUse || w is Compost) is Workable work
                    && !(work is LiquidPumpingStation ? MinionGroupProber.Get().IsReachable(Grid.CellAbove(Grid.PosToCell(work))) : MinionGroupProber.Get().IsReachable(work)))
                    found.Add(($"{Plain(building.GetProperName())}: NOBODY CAN GET THERE", Where(building)));
            foreach (ReceptacleMonitor crop in UnityEngine.Object.FindObjectsByType<ReceptacleMonitor>(FindObjectsSortMode.None).Where(c => c.Replanted && c.GetMyWorldId() == world.id))
                if (crop.GetComponent<WiltCondition>() is WiltCondition wilt && wilt.IsWilting())
                    found.Add(($"{Plain(crop.GetProperName())}: does not grow, {Plain(wilt.WiltCausesString()).Replace("\n", " ").Trim(' ', '•')}", Where(crop)));
            Dictionary<string, int> since = Since(found.Select(f => f.what).Distinct().ToList(), world);
            int today = GameClock.Instance.GetCycle() + 1;
            return found.Distinct().GroupBy(f => f.what).OrderBy(g => since[g.Key]).Select(g => $"{g.Key}{(since[g.Key] < today ? $" (SINCE CYCLE {since[g.Key]})" : "")} at {string.Join(" ", g.Take(4).Select(f => f.where))}{(g.Count() > 4 ? $" and {g.Count() - 4} more" : "")}").ToList();
        }

        /// <summary>The cycle each warning was first reported in, kept in a file between runs: a warning that stays is the one that gets overlooked.</summary>
        private static Dictionary<string, int> Since(List<string> warnings, WorldContainer world)
        {
            string file = Notes(world, "warnings");
            int today = GameClock.Instance.GetCycle() + 1;
            Dictionary<string, int> old = File.Exists(file) ? File.ReadAllLines(file).Select(l => l.Split(new[] { '\t' }, 2)).Where(l => l.Length == 2).ToDictionary(l => l[1], l => int.Parse(l[0])) : new Dictionary<string, int>();
            Dictionary<string, int> since = warnings.ToDictionary(w => w, w => old.TryGetValue(w, out int cycle) ? Mathf.Min(cycle, today) : today);
            File.WriteAllLines(file, since.Select(s => $"{s.Value}\t{s.Key}"));
            return since;
        }

        /// <summary>Solid cells seen, without those already ordered to be dug or built in: what changes among them, nobody asked for.</summary>
        private static Dictionary<int, SimHashes> Ground(WorldContainer world)
        {
            Dictionary<int, SimHashes> ground = new Dictionary<int, SimHashes>();
            for (int cell = 0; cell < Grid.CellCount; cell++)
                if (Grid.WorldIdx[cell] == world.id && Grid.IsVisible(cell) && !s_orderLayers.Any(l => Grid.Objects[cell, l] is GameObject there && there != null && (l == (int)ObjectLayer.DigPlacer || there.GetComponent<Constructable>() != null)))
                    ground[cell] = Grid.Solid[cell] && !Grid.Foundation[cell] ? Grid.Element[cell].id : SimHashes.Vacuum;
            return ground;
        }

        private static List<string> Moved(WorldContainer world, Dictionary<int, SimHashes> before)
        {
            List<(string what, int cell)> moved = new List<(string, int)>();
            foreach (KeyValuePair<int, SimHashes> was in before)
            {
                bool solid = Grid.Solid[was.Key] && !Grid.Foundation[was.Key];
                if (was.Value != SimHashes.Vacuum && !Grid.Solid[was.Key])
                    moved.Add((Plain(ElementLoader.FindElementByHash(was.Value).name) + " gone", was.Key));
                else if (was.Value == SimHashes.Vacuum && solid)
                    moved.Add((Plain(Grid.Element[was.Key].name) + " landed or froze", was.Key));
            }
            return moved.GroupBy(m => m.what).Select(g =>
            {
                List<string> under = g.Select(m => Grid.Objects[Grid.CellAbove(m.cell), (int)ObjectLayer.Building]).Where(b => b != null && g.Key.EndsWith("gone")).Select(b => Plain(b.GetProperName())).Distinct().ToList();
                return $"{g.Key}: {g.Count()} cells at {string.Join(" ", g.Take(4).Select(m => At(m.cell)))}{(g.Count() > 4 ? " ..." : "")}" + (under.Count == 0 ? "" : ", UNDER " + string.Join(", ", under));
            }).ToList();
        }

        private static string Plain(string text) => STRINGS.UI.StripLinkFormatting(text ?? "");

        private static string Where(Component what) => At(Grid.PosToCell(what.gameObject));

        private static string At(int cell)
        {
            Grid.CellToXY(cell, out int x, out int y);
            return $"{x},{y}";
        }

        private static float Food(WorldContainer world) =>
            Components.Edibles.Items.Where(e => e != null && e.GetMyWorldId() == world.id && MinionGroupProber.Get().IsReachable(Grid.PosToCell(e))).Sum(e => e.Calories) / 1000f;

        private static IEnumerable<string> Events()
        {
            List<MinionIdentity> dupes = Kit.Dupes();
            yield return "Duplicants now: " + string.Join(", ", dupes.Select(d => d.GetProperName()).OrderBy(n => n));
            if (Research.Instance.GetActiveResearch() == null)
                yield return "no research chosen";
            if (Immigration.Instance.ImmigrantsAvailable)
                yield return "the Printing Pod has an offer";
            foreach (MinionIdentity dupe in dupes)
            {
                if (Db.Get().Amounts.Breath.Lookup(dupe.gameObject) is Klei.AI.AmountInstance breath && breath.value < 0.4f * breath.GetMax())
                    yield return "danger: " + dupe.GetProperName() + " is running out of breath";
                if (dupe.GetComponent<Health>() is Health health && health.hitPoints < 0.5f * health.maxHitPoints)
                    yield return "danger: " + dupe.GetProperName() + " is badly hurt";
                if (dupe.GetSMI<CalorieMonitor.Instance>()?.IsStarving() == true && Amount(dupe, "Calories") < 700000f)
                    yield return "danger: " + dupe.GetProperName() + " is starving";
            }
        }
    }
}
