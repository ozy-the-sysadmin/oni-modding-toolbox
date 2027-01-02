using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using UnityEngine;

namespace OniTests
{
    /// <summary>
    /// Lets the colony run, then pauses. Argument: game seconds (a cycle is 600). Stops early when a Duplicant is in
    /// danger, dies or joins, when the research queue empties or the Printing Pod has an offer, and says so.
    /// </summary>
    public static class ColonyRun
    {
        public static IEnumerator Run(string arg, StringBuilder output)
        {
            float end = GameClock.Instance.GetTime() + float.Parse(arg, CultureInfo.InvariantCulture);
            HashSet<string> before = new HashSet<string>(Events());
            bool warned = before.Any(e => e.StartsWith("danger"));
            SpeedControlScreen.Instance.SetSpeed(2);
            Kit.Unpause();
            List<string> now = new List<string>();
            while (GameClock.Instance.GetTime() < end)
            {
                yield return Kit.RealSeconds(0.5f);
                if (Kit.Paused)
                {
                    output.Append("the game paused itself\n");
                    Kit.Unpause();
                }
                now = Events().Where(e => !before.Contains(e)).ToList();
                if (now.Count > 0)
                    break;
            }
            Kit.Pause();
            foreach (string what in now)
                output.Append("STOPPED: " + what + "\n");
            output.Append($"cycle {GameClock.Instance.GetCycle() + 1}, {GameClock.Instance.GetCurrentCycleAsPercentage() * 100f:0} % gone{(warned ? "; the danger from before was not watched" : "")}\n");
        }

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
