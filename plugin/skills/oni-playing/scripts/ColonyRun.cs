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
                    Sample(tracks, time - last);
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
            output.Append($"Food in stock: {Food(world):0} kcal ({Food(world) - food:+0;-0;0})\n");
            Section(output, "Out of reach", Stuck(world));
            Section(output, "Not working", Broken(world));
            Section(output, "Ground that moved by itself", Moved(world, ground));
        }

        private static void Section(StringBuilder output, string title, List<string> lines)
        {
            if (lines.Count > 0)
                output.Append(title + ": " + string.Join("; ", lines.Take(12)) + (lines.Count > 12 ? $"; and {lines.Count - 12} more" : "") + "\n");
        }

        private static float Amount(MinionIdentity dupe, string id) => Db.Get().Amounts.Get(id).Lookup(dupe.gameObject)?.value ?? 0f;

        private static void Sample(Dictionary<MinionIdentity, Track> tracks, float dt)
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
            string file = Path.Combine(Application.temporaryCachePath, $"warnings-{world.id}-{string.Join("_", SaveGame.Instance.BaseName.Split(Path.GetInvalidFileNameChars()))}.txt");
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
                if (dupe.GetSMI<CalorieMonitor.Instance>()?.IsStarving() == true)
                    yield return "danger: " + dupe.GetProperName() + " is starving";
            }
        }
    }
}
