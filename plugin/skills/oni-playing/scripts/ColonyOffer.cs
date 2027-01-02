using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;

namespace OniTests
{
    /// <summary>The Printing Pod's offer. No argument: what it offers, numbered. "take N": that one; a Duplicant is refused when beds, oxygen or the food the survey knows of do not cover one more,
    /// unless "take N anyway" (write down what will feed them). "reject": none.</summary>
    public static class ColonyOffer
    {
        public static IEnumerator Run(string arg, StringBuilder output)
        {
            if (!Immigration.Instance.ImmigrantsAvailable)
            {
                output.Append("nothing on offer");
                yield break;
            }
            ImmigrantScreen screen = ImmigrantScreen.instance;
            if (!screen.gameObject.activeInHierarchy || !screen.IsActive())
                ImmigrantScreen.InitializeImmigrantScreen(Components.Telepads.Items[0]);
            List<ITelepadDeliverableContainer> offers = null;
            for (int i = 0; i < 40; i++)
            {
                yield return Kit.RealSeconds(0.25f);
                offers = screen.containers;
                if (offers != null && offers.Count > 0 && offers.All(Ready))
                    break;
            }
            string[] w = (arg ?? "").Split(' ');
            if (w[0] == "reject")
            {
                screen.OnRejectionConfirmed();
                output.Append("rejected all");
            }
            else if (w[0] == "take")
            {
                ITelepadDeliverableContainer chosen = offers[int.Parse(w[1]) - 1];
                string short_ = chosen is CharacterContainer && !w.Contains("anyway") ? Short() : "";
                if (short_.Length > 0)
                {
                    output.Append("NOT taken: " + short_ + ". Take a package, reject, or say \"anyway\" and what will feed them");
                    screen.Show(false);
                    yield break;
                }
                output.Append("took " + Describe(chosen));
                if (chosen is CharacterContainer dupe) dupe.SelectDeliverable();
                else ((CarePackageContainer)chosen).SelectDeliverable();
                yield return Kit.Frames(2);
                screen.OnProceed();
            }
            else
            {
                for (int i = 0; i < offers.Count; i++)
                    output.Append($"{i + 1}. {Describe(offers[i])}\n");
                screen.Show(false);
            }
        }

        /// <summary>What one more Duplicant would lack: a bed, oxygen, or the time to plant before the food known of ends. The last two come from the survey.</summary>
        private static string Short()
        {
            WorldContainer world = ClusterManager.Instance.activeWorld;
            int n = Kit.Dupes().Count(d => d.GetMyWorldId() == world.id) + 1;
            int beds = Components.BuildingCompletes.Items.Count(b => b != null && b.GetMyWorldId() == world.id && b.GetComponent<KPrefabID>().HasTag(RoomConstraints.ConstraintTags.BedType));
            List<string> lacks = new List<string>();
            if (beds < n) lacks.Add($"{beds} beds for {n}");
            string file = Path.Combine(Application.temporaryCachePath, $"outlook-{world.id}-{string.Join("_", SaveGame.Instance.BaseName.Split(Path.GetInvalidFileNameChars()))}.txt");
            float[] v = File.Exists(file) ? File.ReadAllText(file).Split('\t').Select(x => float.Parse(x, CultureInfo.InvariantCulture)).ToArray() : new float[0];
            if (v.Length < 6 || Mathf.Abs(GameClock.Instance.GetTime() / 600f - v[0]) > 1f)
                lacks.Add("food and air unknown, run the survey first");
            else
            {
                float lacking = n * v[3] - v[2], cycles = lacking <= 0f ? 999f : v[1] / lacking;
                if (cycles <= v[4]) lacks.Add($"known food lasts {n} only {cycles:0.0} cycles, a farm feeds after {v[4]:0.0}");
                if (v[5] < n * 100f) lacks.Add($"{v[5]:0} g/s of oxygen (made, and the stock over five cycles), {n} breathe {n * 100}");
            }
            return string.Join("; ", lacks);
        }

        private static bool Ready(ITelepadDeliverableContainer c) =>
            c is CharacterContainer dupe ? dupe.Stats != null : c is CarePackageContainer pack && pack.Info != null;

        private static string Describe(ITelepadDeliverableContainer c)
        {
            if (c is CarePackageContainer pack)
                return $"{pack.Info.id} x{pack.Info.quantity}";
            MinionStartingStats s = ((CharacterContainer)c).Stats;
            return $"{s.Name} ({s.personality.model.Name}): likes {string.Join(" ", s.skillAptitudes.Where(a => a.Value > 0f).Select(a => a.Key.Id))}; "
                + $"{string.Join(" ", s.StartingLevels.Where(l => l.Value != 0).Select(l => l.Key + " " + l.Value))}; "
                + $"{string.Join("; ", s.Traits.Skip(1).Select(t => t.Name))}; under stress: {s.stressTrait?.Name}";
        }
    }
}
