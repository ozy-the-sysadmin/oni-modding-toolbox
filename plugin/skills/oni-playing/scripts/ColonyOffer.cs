using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;

namespace OniTests
{
    /// <summary>The Printing Pod's offer. No argument: what it offers, numbered. "take N": that one; a Duplicant is refused when the crops growing and the beds do not cover one more,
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

        /// <summary>What one more Duplicant would lack, counted in what grows each cycle and not in the stock.</summary>
        private static string Short()
        {
            int world = ClusterManager.Instance.activeWorldId, n = Kit.Dupes().Count(d => d.GetMyWorldId() == world) + 1;
            float grown = Components.Crops.Items.Where(c => c != null && c.GetMyWorldId() == world && MinionGroupProber.Get().IsReachable(Grid.PosToCell(c)) && c.GetComponent<WiltCondition>()?.IsWilting() != true)
                .Sum(c => c.cropVal.products.Sum(p => EdiblesManager.TryGetFoodInfo(p.cropId, out EdiblesManager.FoodInfo food) ? food.CaloriesPerUnit / 1000f * p.quantity : 0f) * 600f / c.cropVal.cropDuration
                    * (c.GetComponent<ReceptacleMonitor>()?.Replanted == true ? 1f : TUNING.CROPS.WILD_GROWTH_RATE_MODIFIER));
            float eaten = n * 1000f * MinionIdentity.GetCalorieBurnMultiplier();
            int beds = Components.BuildingCompletes.Items.Count(b => b != null && b.GetMyWorldId() == world && b.GetComponent<KPrefabID>().HasTag(RoomConstraints.ConstraintTags.BedType));
            List<string> lacks = new List<string>();
            if (grown < eaten) lacks.Add($"{grown:0} kcal grow each cycle, {n} eat {eaten:0}");
            if (beds < n) lacks.Add($"{beds} beds for {n}");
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
