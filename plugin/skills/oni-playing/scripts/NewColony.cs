using System.Collections;
using System.Collections.Generic;
using System.Text;
using Klei.CustomSettings;
using UnityEngine;

namespace OniTests
{
    /// <summary>
    /// From the main menu, a new Survival colony through the game's own screens. Argument: "cluster seed", for example
    /// "expansion1::clusters/SandstoneStartCluster 12345". Takes the first three Duplicants offered. World generation takes
    /// a minute or two: give the test a long timeout.
    /// </summary>
    public static class NewColony
    {
        public static IEnumerator Run(string arg, StringBuilder output)
        {
            string[] w = arg.Split(' ');
            MainMenu.Instance.Button_NewGame.SignalClick(KKeyCode.Mouse0);
            yield return Up<ModeSelectScreen>(30f);
            Object.FindAnyObjectByType<ModeSelectScreen>().OnClickSurvival();
            ColonyDestinationSelectScreen destination = null;
            for (float end = Time.realtimeSinceStartup + 30f; destination == null && Time.realtimeSinceStartup < end;)
            {
                yield return Kit.Frames(5);
                ClusterCategorySelectionScreen category = Object.FindAnyObjectByType<ClusterCategorySelectionScreen>();
                if (category != null && category.isActiveAndEnabled)
                    category.OnClickOption(ProcGen.ClusterLayout.ClusterCategory.SpacedOutStyle);
                destination = Object.FindAnyObjectByType<ColonyDestinationSelectScreen>();
            }
            yield return Kit.Frames(20);
            CustomGameSettings settings = CustomGameSettings.Instance;
            settings.SetQualitySetting(CustomGameSettingConfigs.ClusterLayout, w[0]);
            settings.SetQualitySetting(CustomGameSettingConfigs.WorldgenSeed, w[1]);
            yield return Kit.Frames(10);
            output.Append("starting ").Append(settings.GetSettingsCoordinate()).Append('\n');
            destination.LaunchClicked();
            yield return Up<MinionSelectScreen>(400f);
            MinionSelectScreen select = Object.FindAnyObjectByType<MinionSelectScreen>();
            for (int i = 0; i < 600 && !select.proceedButton.isInteractable; i++)
                yield return Kit.Frames(5);
            foreach (CharacterContainer one in Object.FindObjectsByType<CharacterContainer>(FindObjectsSortMode.None))
                output.Append(one.Stats?.Name).Append('\n');
            select.proceedButton.SignalClick(KKeyCode.Mouse0);
            for (float end = Time.realtimeSinceStartup + 300f; Time.realtimeSinceStartup < end;)
            {
                yield return null;
                if (Game.Instance != null && !Game.Instance.IsLoading() && SpeedControlScreen.Instance != null && Components.LiveMinionIdentities.Count > 0)
                    break;
            }
            yield return Kit.RealSeconds(5f);
            OniProbe.Ui.CloseDialogs();
            Kit.Pause();
            output.Append($"colony up: {Components.LiveMinionIdentities.Count} Duplicants on {ClusterManager.Instance.activeWorld.GetProperName()}");
        }

        private static IEnumerator Up<T>(float seconds) where T : MonoBehaviour
        {
            for (float end = Time.realtimeSinceStartup + seconds; Time.realtimeSinceStartup < end;)
            {
                T screen = Object.FindAnyObjectByType<T>();
                if (screen != null && screen.isActiveAndEnabled)
                    break;
                yield return Kit.Frames(5);
            }
            yield return Kit.Frames(20);
        }
    }
}
