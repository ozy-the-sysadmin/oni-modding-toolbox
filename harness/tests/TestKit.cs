// Shared helpers for in-game tests. Compiled into every test DLL by oniprobe.ps1 test.
// Tests run on the Unity main thread inside the game (via OniProbe's run command) with full access to the game, the mod
// under test and OniProbe (all three are publicized for the test build, so private/internal members are reachable).
// Kit is partial: a mod adds its own helpers (its feature lookup, its config path) in a file listed under testKit in
// its oniprobe.json.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using UnityEngine;

namespace OniTests
{
    /// <summary>
    /// Assert-and-record report. Every check appends one line ("PASS name" / "FAIL name: detail"); Summary() appends
    /// the final "RESULT PASS n/n" or "RESULT FAIL k/n failed" line that oniprobe.ps1 test looks for.
    /// </summary>
    public sealed class Report
    {
        private readonly StringBuilder output;
        private int passed, failed;

        public Report(string name, StringBuilder output)
        {
            this.output = output;
            output.Append("TEST ").Append(name).Append('\n');
        }

        public int Failed => failed;

        public bool Check(bool ok, string what, string detail = null)
        {
            if (ok)
            {
                passed++;
                output.Append("PASS ").Append(what);
            }
            else
            {
                failed++;
                output.Append("FAIL ").Append(what);
            }
            if (!string.IsNullOrEmpty(detail))
            {
                output.Append(" -- ").Append(detail);
            }
            output.Append('\n');
            return ok;
        }

        public bool Equal<T>(T expected, T actual, string what) =>
            Check(EqualityComparer<T>.Default.Equals(expected, actual), what, "got " + Show(actual) + ", want " + Show(expected));

        public bool AtLeast(float min, float actual, string what) =>
            Check(actual >= min, what, "got " + Show(actual) + ", want at least " + Show(min));

        public bool AtMost(float max, float actual, string what) =>
            Check(actual <= max, what, "got " + Show(actual) + ", want at most " + Show(max));

        public bool Near(float want, float actual, float tolerance, string what) =>
            Check(Math.Abs(actual - want) <= tolerance, what, "got " + Show(actual) + ", want " + Show(want) + " +/- " + Show(tolerance));

        private static string Show(object value) => value == null ? "null" : Convert.ToString(value, CultureInfo.InvariantCulture);

        public void Info(string line) => output.Append("  ").Append(line).Append('\n');

        /// <summary>Records a failure that stops the test (use as `if (!r.Require(...)) yield break;`).</summary>
        public bool Require(bool ok, string what, string detail = null) => Check(ok, what, detail);

        public string Summary()
        {
            string s = failed == 0
                ? "RESULT PASS " + passed + "/" + passed
                : "RESULT FAIL " + failed + "/" + (passed + failed) + " failed";
            output.Append(s).Append('\n');
            return s;
        }
    }

    public static partial class Kit
    {
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        // ---------- paths (never hard-code the owner's profile: a background run's profile is its run home) ----------

        /// <summary>
        /// save_files\&lt;testSaves&gt;\ (oniprobe.json) of the profile the game is using, with a trailing separator. When
        /// that folder does not exist, the folder under save_files of the save loaded.
        /// </summary>
        public static string SaveDir
        {
            get
            {
                string dir = System.IO.Path.GetFullPath(System.IO.Path.Combine(SaveLoader.GetSavePrefix(), OniProbe.Probe.TestSaves));
                if (!System.IO.Directory.Exists(dir))
                {
                    string active = SaveLoader.GetActiveSaveFilePath();
                    string activeDir = string.IsNullOrEmpty(active) ? null : System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(active));
                    if (activeDir != null && System.IO.Path.GetDirectoryName(activeDir) == System.IO.Path.GetFullPath(SaveLoader.GetSavePrefix()).TrimEnd('\\', '/'))
                    {
                        dir = activeDir;
                    }
                }
                return dir + System.IO.Path.DirectorySeparatorChar;
            }
        }

        /// <summary>Folder for test state files (lab origins, object ids): OniProbe's own folder, the instance's in background mode.</summary>
        public static string StateDir => OniProbe.Probe.OutDir;

        /// <summary>The Player.log this game writes (Unity's consoleLogPath; inside the run home in background mode).</summary>
        public static string PlayerLog => Application.consoleLogPath;

        // ---------- finding things ----------

        /// <summary>Live objects with this prefab id (e.g. "LogicSwitch", "Hatch", "Minion"), active world first, nearest the camera first.</summary>
        public static List<GameObject> Find(string prefabId, int world = -1) =>
            OniProbe.Ui.Find(prefabId, world).Select(p => p.gameObject).ToList();

        public static GameObject FindOne(string prefabId) => Find(prefabId).FirstOrDefault();

        public static List<MinionIdentity> Dupes() => Components.LiveMinionIdentities.Items.Where(m => m != null).ToList();

        public static int ActiveWorld => ClusterManager.Instance.activeWorldId;

        public static int Cell(GameObject go) => Grid.PosToCell(go);

        public static string Describe(GameObject go) => OniProbe.Ui.DescribeObject(go);

        // ---------- time ----------

        public static IEnumerator Frames(int n)
        {
            int until = Time.frameCount + n;
            while (Time.frameCount < until)
            {
                yield return null;
            }
        }

        public static IEnumerator RealSeconds(float s)
        {
            float until = Time.realtimeSinceStartup + s;
            while (Time.realtimeSinceStartup < until)
            {
                yield return null;
            }
        }

        /// <summary>Waits for s seconds of game time (the game must be unpaused), at most maxReal real seconds.</summary>
        public static IEnumerator GameSeconds(float s, float maxReal = 60f)
        {
            float until = GameClock.Instance.GetTime() + s;
            float deadline = Time.realtimeSinceStartup + maxReal;
            while (GameClock.Instance.GetTime() < until && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
            }
        }

        /// <summary>Waits until cond() is true or maxReal seconds pass; result[0] tells which.</summary>
        public static IEnumerator Until(Func<bool> cond, float maxReal, bool[] result)
        {
            float deadline = Time.realtimeSinceStartup + maxReal;
            while (!cond())
            {
                if (Time.realtimeSinceStartup > deadline)
                {
                    result[0] = false;
                    yield break;
                }
                yield return null;
            }
            result[0] = true;
        }

        public static bool Paused => SpeedControlScreen.Instance.IsPaused;

        public static void Pause() { if (!Paused) SpeedControlScreen.Instance.Pause(false); }

        public static void Unpause() { for (int i = 0; i < 16 && Paused; i++) SpeedControlScreen.Instance.Unpause(false); }

        // ---------- camera, selection, side screens ----------

        /// <summary>Centres the camera on go (switching world if needed); zoom = orthographic size (0 = keep).</summary>
        public static void Focus(GameObject go, float zoom = 0f) => OniProbe.Ui.Focus(go, zoom);

        public static void Select(GameObject go) => SelectTool.Instance.Select(go == null ? null : go.GetComponent<KSelectable>(), true);

        public static void Deselect() => SelectTool.Instance.Select(null, true);

        public static GameObject Selected => SelectTool.Instance.selected == null ? null : SelectTool.Instance.selected.gameObject;

        /// <summary>Side screens currently shown in the details panel.</summary>
        public static List<SideScreenContent> SideScreens()
        {
            List<SideScreenContent> list = new List<SideScreenContent>();
            DetailsScreen ds = DetailsScreen.Instance;
            if (ds == null || ds.sideScreens == null)
            {
                return list;
            }
            foreach (DetailsScreen.SideScreenRef r in ds.sideScreens)
            {
                if (r.screenInstance != null && r.screenInstance.gameObject.activeInHierarchy)
                {
                    list.Add(r.screenInstance);
                }
            }
            return list;
        }

        public static T SideScreen<T>() where T : SideScreenContent => SideScreens().OfType<T>().FirstOrDefault();

        /// <summary>Selects go, waits a few frames, returns the active side screens' type names.</summary>
        public static IEnumerator OpenSideScreen(GameObject go, List<string> names)
        {
            Focus(go);
            Select(go);
            yield return Frames(5);
            names.AddRange(SideScreens().Select(s => s.GetType().Name));
        }

        /// <summary>All visible texts (TMP) under a UI object, tags stripped.</summary>
        public static List<string> Texts(GameObject root) =>
            root.GetComponentsInChildren<TMPro.TMP_Text>(false).Select(t => OniProbe.Ui.StripTags(t.text)).Where(s => s.Length > 0).ToList();

        // ---------- status items, descriptors, hover card ----------

        /// <summary>Names of the status items shown on the object (as in its info panel).</summary>
        public static List<string> StatusItems(GameObject go)
        {
            List<string> list = new List<string>();
            KSelectable sel = go.GetComponent<KSelectable>();
            StatusItemGroup g = sel == null ? null : sel.GetStatusItemGroup();
            if (g == null)
            {
                return list;
            }
            foreach (StatusItemGroup.Entry e in g)
            {
                list.Add(e.item.Id + ": " + OniProbe.Ui.StripTags(e.GetName()));
            }
            return list;
        }

        /// <summary>Descriptor texts (requirements/effects lines) of the object, as the game builds them for its panels.</summary>
        public static List<string> Descriptors(GameObject go) =>
            GameUtil.GetAllDescriptors(go).Select(d => OniProbe.Ui.StripTags(d.text)).ToList();

        /// <summary>Current hover card text (as drawn). Move the virtual mouse first (HoverAt).</summary>
        public static string HoverText() => OniProbe.Ui.HoverText();

        /// <summary>Moves the virtual mouse over a world position and waits for the hover card to redraw.</summary>
        public static IEnumerator HoverAt(Vector3 world, int frames = 8)
        {
            OniProbe.VirtualInput.MoveTo(OniProbe.Coords.WorldToScreen(world));
            yield return Frames(frames);
        }

        // ---------- input ----------

        /// <summary>Screen point (Unity coordinates, bottom-left origin) of a world position.</summary>
        public static Vector3 ScreenOf(Vector3 world) => OniProbe.Coords.WorldToScreen(world);

        /// <summary>
        /// Clicks at a world position through the harness's virtual input (the game's real input pipeline sees a
        /// mouse move, optional held modifiers, a button press and release). mods: "LeftShift", "LeftControl", ...
        /// </summary>
        public static IEnumerator ClickWorld(Vector3 world, string button = "Mouse0", params string[] mods)
        {
            Vector2 p = OniProbe.Coords.ToTopLeft(OniProbe.Coords.WorldToScreen(world));
            List<string> steps = new List<string> { "move:" + p.x.ToString("F1", Inv) + ":" + p.y.ToString("F1", Inv), "wait:2" };
            steps.AddRange(mods.Select(m => "down:" + m));
            steps.Add("click:" + button);
            steps.AddRange(mods.Select(m => "up:" + m));
            steps.Add("release");
            yield return OniProbe.VirtualInput.RunSequence(steps.ToArray(), new StringBuilder());
        }

        /// <summary>Presses a key (UnityEngine.KeyCode name) with optional modifiers through virtual input.</summary>
        public static IEnumerator PressKey(string key, params string[] mods)
        {
            List<string> steps = new List<string>();
            steps.AddRange(mods.Select(m => "down:" + m));
            steps.Add("tap:" + key);
            steps.AddRange(mods.Select(m => "up:" + m));
            yield return OniProbe.VirtualInput.RunSequence(steps.ToArray(), new StringBuilder());
        }

        // ---------- spawning ----------

        /// <summary>
        /// Builds a finished building of def id at cell through BuildingDef.Build (the game's own code path for
        /// instant builds), using the def's first default material. Returns null and fills fail if the cell is invalid.
        /// </summary>
        public static GameObject SpawnBuilding(string defId, int cell, out string fail)
        {
            BuildingDef def = Assets.GetBuildingDef(defId);
            fail = null;
            if (def == null)
            {
                fail = "no BuildingDef " + defId;
                return null;
            }
            if (!def.IsValidPlaceLocation(null, cell, Orientation.Neutral, out fail))
            {
                return null;
            }
            Tag[] mats = def.DefaultElements().ToArray();
            return def.Build(cell, Orientation.Neutral, null, mats, 293.15f, playsound: false, timeBuilt: GameClock.Instance.GetTime());
        }

        /// <summary>First cell around `near` (spiral search within radius) where defId can be placed and is visible.</summary>
        public static int FindPlaceableCell(string defId, int near, int radius = 20)
        {
            BuildingDef def = Assets.GetBuildingDef(defId);
            if (def == null || !Grid.IsValidCell(near))
            {
                return Grid.InvalidCell;
            }
            Vector2I c = Grid.CellToXY(near);
            for (int r = 0; r <= radius; r++)
            {
                for (int dy = -r; dy <= r; dy++)
                {
                    for (int dx = -r; dx <= r; dx++)
                    {
                        if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != r)
                        {
                            continue;
                        }
                        int cell = Grid.XYToCell(c.x + dx, c.y + dy);
                        if (Grid.IsValidCell(cell) && Grid.IsVisible(cell) && Grid.WorldIdx[cell] == Grid.WorldIdx[near] &&
                            def.IsValidPlaceLocation(null, cell, Orientation.Neutral, out _) &&
                            // Place alone accepts cells whose foundation the finished building then reports missing.
                            def.IsValidBuildLocation(null, cell, Orientation.Neutral, false, out _))
                        {
                            return cell;
                        }
                    }
                }
            }
            return Grid.InvalidCell;
        }

        /// <summary>
        /// Builds a pipe/wire/rail along cells (adjacent, in order) the way a player drags it, through the game's
        /// utility build tool and virtual mouse input, with instant build on so the segments are finished and joined
        /// like a real drag (instantiating segments with SpawnBuilding leaves them unconnected). The cells must be on screen.
        /// </summary>
        public static IEnumerator DragUtility(string defId, IList<int> cells)
        {
            BuildingDef def = Assets.GetBuildingDef(defId);
            bool instant = DebugHandler.InstantBuildMode;
            DebugHandler.InstantBuildMode = true;
            UtilityBuildTool.Instance.Activate(def, def.DefaultElements().ToArray());
            yield return Frames(2);
            var steps = new List<string>();
            Vector2 p0 = OniProbe.Coords.ToTopLeft(OniProbe.Coords.CellToScreen(cells[0]));
            steps.Add("move:" + p0.x.ToString("F1", Inv) + ":" + p0.y.ToString("F1", Inv));
            steps.Add("wait:3");
            steps.Add("down:Mouse0");
            steps.Add("wait:3");
            for (int i = 1; i < cells.Count; i++)
            {
                Vector2 p = OniProbe.Coords.ToTopLeft(OniProbe.Coords.CellToScreen(cells[i]));
                steps.Add("move:" + p.x.ToString("F1", Inv) + ":" + p.y.ToString("F1", Inv));
                steps.Add("wait:3");
            }
            steps.Add("up:Mouse0");
            steps.Add("wait:3");
            steps.Add("release");
            yield return OniProbe.VirtualInput.RunSequence(steps.ToArray(), new StringBuilder());
            SelectTool.Instance.Activate();
            DebugHandler.InstantBuildMode = instant;
            yield return Frames(3);
        }

        /// <summary>Cell at the centre of the camera view.</summary>
        public static int CameraCell()
        {
            Vector3 p = CameraController.Instance.transform.position;
            return Grid.PosToCell(new Vector3(p.x, p.y, 0f));
        }
    }
}
