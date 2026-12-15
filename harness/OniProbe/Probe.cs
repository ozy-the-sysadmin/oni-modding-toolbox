using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Threading;
using HarmonyLib;
using KMod;
using UnityEngine;

namespace OniProbe
{
    /// <summary>
    /// Developer-only in-game test harness for one Oxygen Not Included mod at a time (never shipped). On load: the
    /// session settings written by oniprobe, an optional one-shot save auto-load (autoload.txt), the in-process
    /// input patches, a log watcher, the driver object and the loopback HTTP server (default port 8770). The mod under
    /// test is never named here: its log tag and feature registry come from the settings file.
    /// </summary>
    public sealed class Probe : UserMod2
    {
        public const string Tag = "[OniProbe] ";
        public static string OutDir = Path.Combine(Path.GetTempPath(), "OniProbe");
        public static string ContentPath = "";

        /// <summary>Log tag of the mod under test, without brackets ("" = none): its Player.log lines are counted.</summary>
        public static string ModLogTag = "";
        /// <summary>Full name of the mod's type with a static All list of features, for the features command ("" = none).</summary>
        public static string FeatureRegistry = "";
        /// <summary>Folder name under save_files holding the test saves.</summary>
        public static string TestSaves = "OniProbeTest";
        /// <summary>Background mode: <see cref="FocusGuard"/> on (focusGuard=0 turns it off) and allowed to minimise (minimise=0).</summary>
        private static bool focusGuard = true, mayMinimise = true;

        /// <summary>
        /// Background mode (a background oniprobe start): set when the game's user folder holds
        /// <see cref="BackgroundMarker"/>. oniprobe writes that file only into an isolated run home (Moono's
        /// --run-home redirects Documents there), never into the owner's profile, so a normal launch never sees it.
        /// </summary>
        public static bool Background;
        public const string BackgroundMarker = "oniprobe-background.cfg";
        /// <summary>Foreground settings file, in <see cref="OutDir"/> (%TEMP%\OniProbe), written by oniprobe start.</summary>
        public const string ForegroundSettings = "oniprobe.cfg";
        private static PropertyInfo focusSleep;
        private static bool focusSleepWarned;

        // Log watcher counters (written from any thread).
        public static int ModWarnings, ModLines, Errors, Exceptions, Asserts;
        private static readonly object ringLock = new object();
        private static readonly LinkedList<string> ring = new LinkedList<string>();

        public override void OnLoad(Harmony harmony)
        {
            try
            {
                ContentPath = mod.ContentPath;
                int port = 8770;
                string marker = Path.Combine(Util.RootFolder(), BackgroundMarker);
                if (File.Exists(marker))
                {
                    Background = true;
                    ReadSettings(marker, ref port);
                    System.IO.Directory.CreateDirectory(OutDir);
                }
                else
                {
                    string settings = Path.Combine(OutDir, ForegroundSettings);
                    if (File.Exists(settings))
                    {
                        ReadSettings(settings, ref port);
                    }
                }
                if (Background)
                {
                    // The game's own App.LateUpdate sleeps up to 33 ms a frame while unfocused; a background run is never
                    // focused. In memory only: GenericGameSettings is never saved here.
                    Application.runInBackground = true;
                    KeepFocusSleepOff();
                    // Only Windows has a desktop focus to keep: a Linux test game runs on its own virtual display.
                    if (Environment.OSVersion.Platform == PlatformID.Win32NT)
                    {
                        FocusGuard.Start(focusGuard, mayMinimise);
                        FocusGuard.PatchWindowCalls(harmony);
                    }
                }
                // Outside the mod folder: a changed file in a Dev mod's folder can make the game reset its enabled state.
                string autoload = Path.Combine(OutDir, "autoload.txt");
                if (File.Exists(autoload))
                {
                    string save = File.ReadAllText(autoload).Trim();
                    File.Delete(autoload);
                    if (save.Length > 0)
                    {
                        // MainMenu.OnSpawn loads this path and deletes the key (the game's own DLC-switch reload path).
                        KPlayerPrefs.SetString("AutoResumeSaveFile", save);
                        Debug.Log(Tag + "will auto-load " + save);
                    }
                }
                VirtualInput.Install(harmony);
                Runner.InstallResolver();
                GameObject go = new GameObject("OniProbeDriver");
                UnityEngine.Object.DontDestroyOnLoad(go);
                go.AddComponent<Driver>();
                Server.Start(port);
                Debug.Log(Tag + "loaded; serving on http://127.0.0.1:" + port + "/  input patches: " + VirtualInput.PatchReport +
                    (Background ? "  background mode, state in " + OutDir + ", " + FocusGuard.Report : ""));
            }
            catch (Exception e)
            {
                Warn("load failed: " + e);
            }
        }

        public static void Warn(string msg) => Debug.LogWarning(Tag + msg);

        /// <summary>
        /// Reads a settings file of "key=value" lines: state=&lt;dir&gt;, port=&lt;n&gt;, logTag=, featureRegistry=, testSaves=.
        /// In background mode it is &lt;game user folder&gt;\oniprobe-background.cfg; the game user folder is
        /// Util.RootFolder() (Documents\Klei\OxygenNotIncluded), which Moono's --run-home moves into the run home.
        /// </summary>
        private static void ReadSettings(string file, ref int port)
        {
            foreach (string raw in File.ReadAllLines(file))
            {
                int eq = raw.IndexOf('=');
                if (eq <= 0)
                {
                    continue;
                }
                string key = raw.Substring(0, eq).Trim(), value = raw.Substring(eq + 1).Trim();
                if (key == "state" && value.Length > 0)
                {
                    OutDir = value;
                }
                else if (key == "port" && int.TryParse(value, out int p))
                {
                    port = p;
                }
                else if (key == "logTag")
                {
                    ModLogTag = value;
                }
                else if (key == "featureRegistry")
                {
                    FeatureRegistry = value;
                }
                else if (key == "testSaves" && value.Length > 0)
                {
                    TestSaves = value;
                }
                else if (key == "focusGuard")
                {
                    focusGuard = value != "0";
                }
                else if (key == "minimise")
                {
                    mayMinimise = value != "0";
                }
            }
        }

        /// <summary>Background mode: keeps GenericGameSettings.sleepWhenOutOfFocus off (cheap check, called every frame).</summary>
        public static void KeepFocusSleepOff()
        {
            try
            {
                Klei.GenericGameSettings settings = Klei.GenericGameSettings.instance;
                if (settings == null || !settings.sleepWhenOutOfFocus)
                {
                    return;
                }
                // Reflection, as McDrive does: the setter is private in the game (publicized only at compile time).
                if (focusSleep == null)
                {
                    focusSleep = typeof(Klei.GenericGameSettings).GetProperty("sleepWhenOutOfFocus",
                        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                }
                focusSleep.GetSetMethod(true).Invoke(settings, new object[] { false });
                Debug.Log(Tag + "sleepWhenOutOfFocus switched off in memory (background mode)");
            }
            catch (Exception e)
            {
                if (!focusSleepWarned)
                {
                    focusSleepWarned = true;
                    Warn("could not switch sleepWhenOutOfFocus off: " + e.Message);
                }
            }
        }

        // Klei's Debug.Log/LogWarning write to stdout (Player.log), not through Unity's log callbacks, so the counters
        // come from reading Player.log incrementally (main thread, on status/log requests).
        private static long logPos;
        private static string partial = "";

        public static void PollLog()
        {
            string path = Application.consoleLogPath;
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                return;
            }
            using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                if (fs.Length < logPos)
                {
                    logPos = 0;
                    partial = "";
                }
                if (fs.Length == logPos)
                {
                    return;
                }
                fs.Seek(logPos, SeekOrigin.Begin);
                string text;
                using (StreamReader sr = new StreamReader(fs))
                {
                    text = partial + sr.ReadToEnd();
                }
                logPos = new FileInfo(path).Length;
                int last = text.LastIndexOf('\n');
                partial = last < 0 ? text : text.Substring(last + 1);
                if (last < 0)
                {
                    return;
                }
                string modTag = ModLogTag.Length > 0 ? "[" + ModLogTag + "]" : null;
                foreach (string raw in text.Substring(0, last).Split('\n'))
                {
                    string line = raw.TrimEnd('\r');
                    bool keep = false;
                    if (modTag != null && line.Contains(modTag))
                    {
                        ModLines++;
                        if (line.Contains("[WARNING]"))
                        {
                            ModWarnings++;
                            keep = true;
                        }
                    }
                    if (line.Contains("[ERROR]"))
                    {
                        Errors++;
                        keep = true;
                    }
                    if (line.Contains("Exception") && !line.Contains("[INFO]"))
                    {
                        Exceptions++;
                        keep = true;
                    }
                    if (line.Contains("Assert"))
                    {
                        Asserts++;
                        keep = true;
                    }
                    if (line.Contains("[OniProbe]") && line.Contains("[WARNING]"))
                    {
                        keep = true;
                    }
                    if (keep)
                    {
                        ring.AddLast(line.Length > 600 ? line.Substring(0, 600) + "..." : line);
                        while (ring.Count > 300)
                        {
                            ring.RemoveFirst();
                        }
                    }
                }
            }
        }
        public static List<string> RecentLog(int n, string filter)
        {
            List<string> all;
            lock (ringLock)
            {
                all = new List<string>(ring);
            }
            if (!string.IsNullOrEmpty(filter))
            {
                all = all.FindAll(l => l.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0);
            }
            return all.Count > n ? all.GetRange(all.Count - n, n) : all;
        }
    }
}
