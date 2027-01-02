using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;

namespace OniTests
{
    /// <summary>The Printing Pod's offer. No argument: what it offers, numbered. "take N": that one. "reject": none.</summary>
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
