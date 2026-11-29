using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Text;
using UnityEngine;

namespace OniProbe
{
    /// <summary>Main-thread side of the harness: executes queued requests in Update.</summary>
    public sealed class Driver : MonoBehaviour
    {
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        private bool colonyReady;
        private float readySince = -1f;
        private int requests;

        public const string Help =
@"OniProbe commands (GET http://127.0.0.1:<port>/<command>?k=v, port 8770 foreground, 8771+ background; screen coordinates are full-resolution pixels, top-left origin)
 status                         state (main_menu|loading|colony), ready, paused, speed, cycle, world, dialogs, log counters
 help
 pause | unpause | speed?v=1..3
 dialogs | dialogs/close        list / close modal dialogs (and the crash screen)
 quit                           App.Quit() (a running colony is paused first)
 screenshot?path=&maxw=1600&x=&y=&w=&h=   PNG of the game view incl. UI (crop in full-res px, then downscale)
 camera[?x=&y=|cell=][&zoom=][&world=]   move camera (world units / cell), zoom = orthographic size; no args = report
 worlds | world?id=
 overlay?mode=None|Power|Logic|GasConduit|LiquidConduit|SolidConveyor|Oxygen|Temperature|Light|Decor|Rooms|...
 find?id=<PrefabID>[&n=10][&world=]      list objects of a prefab, nearest the camera first
 select?id=<PrefabID>[&index=0]|cell=N[&layer=Building]|none=1 [&focus=1&zoom=]   select (opens details/side screens)
 selected                       selected object + active side screens
 hover?x=&y=|cell=|wx=&wy=[&frames=8][&release=1]   move the virtual mouse there, return the hover card text (release=0 keeps it there, e.g. for a screenshot; then input/release)
 hovertext                      current hover card text
 click?x=&y=|cell=|wx=&wy=[&button=left|right|middle][&mods=shift,ctrl,alt][&release=1]  in-world click via virtual input
 key?k=<KeyCode>[&mods=shift,ctrl,alt][&frames=3]   press a key through virtual input (e.g. k=F1, k=Alpha1, k=Escape)
 input?seq=step;step;...        raw virtual input: move:X:Y cell:N world:X:Y down:K up:K tap:K click[:K] wait:frames waitms:ms release
 input/state | input/release    virtual input state / release all keys and the virtual mouse
 ui/find?text=|name=[&n=20]     visible UI texts / objects with screen rects and their clickable handler
 ui/click?text=|name=|path=|x=&y=[&button=right]   click a UI element via EventSystem events (no mouse needed)
 run?dll=&type=&method=Run&arg=&timeout=120   load a test DLL from bytes and run a static method (string or IEnumerator)
 get?p=Dotted.Path | set?p=&v= | call?p=Type.Instance.Method&a=1,2
 features                       features of the mod under test (featureRegistry in oniprobe.json): id, wanted, broken, conflict, active
 focusguard[?on=0|1]            background: the guard that hands the desktop focus back if the game takes it; grabs so far
 log?n=40[&filter=]          recent mod warnings / error / exception / assert lines seen in-process
 mark?text=                     write a marker line to Player.log";

        private void Update()
        {
            try
            {
                VirtualInput.Tick();
                Fps();
                CheckReady();
                if (Probe.Background)
                {
                    Probe.KeepFocusSleepOff();
                }
            }
            catch (Exception e)
            {
                Probe.Warn("tick: " + e.Message);
            }
            while (Server.TryDequeue(out Req r))
            {
                requests++;
                try
                {
                    string reply = Handle(r);
                    if (reply != null)
                    {
                        r.Reply(reply);
                    }
                }
                catch (Exception e)
                {
                    r.Reply("ERR " + e.GetType().Name + ": " + e.Message + "\n" + e.StackTrace);
                }
            }
        }

        private static string State()
        {
            if (App.IsExiting)
            {
                return "exiting";
            }
            if (Game.Instance != null)
            {
                return Game.Instance.IsLoading() || SpeedControlScreen.Instance == null || GameClock.Instance == null ? "loading" : "colony";
            }
            if (MainMenu.Instance != null && MainMenu.Instance.isActiveAndEnabled)
            {
                return "main_menu";
            }
            return "loading";
        }

        private void CheckReady()
        {
            bool colony = State() == "colony";
            if (colony && !colonyReady)
            {
                colonyReady = true;
                readySince = Time.realtimeSinceStartup;
                // Unattended runs: keep running and rendering when unfocused, never autosave. Speed and pause are left
                // as the player would see them.
                Application.runInBackground = true;
                try
                {
                    Klei.GenericGameSettings.instance.sleepWhenOutOfFocus = false;
                    Klei.GenericGameSettings.instance.disableAutosave = true;
                }
                catch (Exception e)
                {
                    Probe.Warn("settings: " + e.Message);
                }
                Debug.Log(Probe.Tag + "colony ready (runInBackground on, autosave off)");
            }
            else if (!colony && colonyReady)
            {
                colonyReady = false;
            }
        }

        /// <summary>Runs a harness coroutine with every step guarded: an exception becomes an ERR reply, never a Unity error.</summary>
        private void Safe(Req r, IEnumerator routine, Func<string> onDone)
        {
            StartCoroutine(SafePump(r, routine, onDone));
        }

        private static IEnumerator SafePump(Req r, IEnumerator routine, Func<string> onDone)
        {
            Stack<IEnumerator> stack = new Stack<IEnumerator>();
            stack.Push(routine);
            while (stack.Count > 0)
            {
                bool more;
                try
                {
                    more = stack.Peek().MoveNext();
                }
                catch (Exception e)
                {
                    r.Reply("ERR " + e.GetType().Name + ": " + e.Message);
                    yield break;
                }
                if (!more)
                {
                    stack.Pop();
                    continue;
                }
                object y = stack.Peek().Current;
                if (y is IEnumerator nested && !(y is CustomYieldInstruction))
                {
                    stack.Push(nested);
                    continue;
                }
                yield return y;
            }
            string reply;
            try
            {
                reply = onDone != null ? onDone() : "ok";
            }
            catch (Exception e)
            {
                reply = "ERR " + e.GetType().Name + ": " + e.Message;
            }
            r.Reply(reply);
        }

        private static IEnumerator QuitAfterFrames(int frames)
        {
            for (int i = 0; i < frames; i++)
            {
                yield return null;
            }
            App.Quit();
        }

        private string Handle(Req r)
        {
            SpeedControlScreen sc = SpeedControlScreen.Instance;
            switch (r.Path)
            {
                case "":
                case "help":
                    return Help;
                case "status":
                    return Status();
                case "pause":
                    NeedColony();
                    if (!sc.IsPaused)
                    {
                        sc.Pause(false);
                    }
                    return "ok paused=" + sc.IsPaused;
                case "unpause":
                    NeedColony();
                    for (int i = 0; i < 16 && sc.IsPaused; i++)
                    {
                        sc.Unpause(false);
                    }
                    return "ok paused=" + sc.IsPaused;
                case "speed":
                    NeedColony();
                    if (r.Has("v"))
                    {
                        sc.SetSpeed(Mathf.Clamp(r.GetI("v", 1) - 1, 0, 2));
                    }
                    return "ok speed=" + (sc.GetSpeed() + 1) + " paused=" + sc.IsPaused;
                case "dialogs":
                    {
                        List<string> d = Ui.Dialogs();
                        return d.Count == 0 ? "none" : string.Join("\n", d.ToArray());
                    }
                case "dialogs/close":
                    return Ui.CloseDialogs();
                case "quit":
                    Debug.Log(Probe.Tag + "quit requested");
                    if (State() == "colony" && sc != null && !sc.IsPaused)
                    {
                        // Paused first, as the game's pause menu is: leaving a running colony stalled for seconds under Moono.
                        sc.Pause(false);
                        StartCoroutine(QuitAfterFrames(3));
                        return "ok quitting (paused first)";
                    }
                    App.Quit();
                    return "ok quitting";
                case "mark":
                    Debug.Log(Probe.Tag + "MARK " + r.Get("text", ""));
                    return "ok";
                case "screenshot":
                    StartCoroutine(Shots.Take(r));
                    return null;
                case "camera":
                    return Camera_(r);
                case "worlds":
                    return Worlds();
                case "world":
                    NeedColony();
                    ClusterManager.Instance.SetActiveWorld(r.GetI("id", 0));
                    return "ok active_world=" + ClusterManager.Instance.activeWorldId;
                case "overlay":
                    {
                        NeedColony();
                        string mode = r.Get("mode", "None");
                        HashedString id = mode.Equals("None", StringComparison.OrdinalIgnoreCase) ? OverlayModes.None.ID : new HashedString(mode);
                        if (!OverlayScreen.Instance.modeInfos.ContainsKey(id))
                        {
                            return "ERR unknown overlay '" + mode + "'";
                        }
                        if (OverlayScreen.Instance.GetMode() != id)
                        {
                            OverlayScreen.Instance.ToggleOverlay(id, false);
                        }
                        return "ok overlay=" + OverlayName(OverlayScreen.Instance.GetMode());
                    }
                case "find":
                    {
                        NeedColony();
                        List<KPrefabID> found = Ui.Find(r.Get("id", ""), r.GetI("world", -1));
                        int n = r.GetI("n", 10);
                        StringBuilder sb = new StringBuilder();
                        sb.Append(found.Count).Append(" found\n");
                        for (int i = 0; i < found.Count && i < n; i++)
                        {
                            sb.Append('[').Append(i).Append("] ").Append(Ui.DescribeObject(found[i].gameObject)).Append('\n');
                        }
                        return sb.ToString().TrimEnd();
                    }
                case "select":
                    return Select(r);
                case "selected":
                    return "selected: " + Ui.Selected() + "\nside_screens: " + Ui.SideScreens();
                case "hovertext":
                    return Ui.HoverText();
                case "hover":
                    {
                        NeedColony();
                        Vector3 p = OnScreenTarget(r);
                        int frames = r.GetI("frames", 8);
                        bool release = r.GetB("release", true);
                        StringBuilder log = new StringBuilder();
                        Safe(r, VirtualInput.RunSequence(new[] { Move(p), "wait:" + frames }, log), () =>
                        {
                            string text = Ui.HoverText();
                            if (release)
                            {
                                VirtualInput.ReleaseMouse();
                            }
                            return "hover at " + Coords.Describe(p) + " cell=" + Coords.CellAt(p) + "\n" + text;
                        });
                        return null;
                    }
                case "click":
                    {
                        NeedColony();
                        Vector3 p = OnScreenTarget(r);
                        string button = r.Get("button", "left");
                        string key = button.StartsWith("r", StringComparison.OrdinalIgnoreCase) ? "Mouse1" :
                            button.StartsWith("m", StringComparison.OrdinalIgnoreCase) ? "Mouse2" : "Mouse0";
                        List<string> steps = new List<string> { Move(p), "wait:2" };
                        string[] mods = Mods(r);
                        foreach (string m in mods)
                        {
                            steps.Add("down:" + m);
                        }
                        steps.Add("click:" + key);
                        foreach (string m in mods)
                        {
                            steps.Add("up:" + m);
                        }
                        if (r.GetB("release", true))
                        {
                            steps.Add("release");
                        }
                        StringBuilder log = new StringBuilder();
                        Safe(r, VirtualInput.RunSequence(steps.ToArray(), log), () =>
                            "ok " + log.ToString().Trim() + "\ncell=" + Coords.CellAt(p) + " selected: " + Ui.Selected());
                        return null;
                    }
                case "key":
                    {
                        string k = r.Get("k");
                        if (string.IsNullOrEmpty(k))
                        {
                            return "ERR key needs k=<KeyCode name>";
                        }
                        VirtualInput.ParseKey(k);
                        List<string> steps = new List<string>();
                        string[] mods = Mods(r);
                        foreach (string m in mods)
                        {
                            steps.Add("down:" + m);
                        }
                        steps.Add("down:" + k);
                        steps.Add("wait:" + Math.Max(1, r.GetI("frames", 3)));
                        steps.Add("up:" + k);
                        foreach (string m in mods)
                        {
                            steps.Add("up:" + m);
                        }
                        StringBuilder log = new StringBuilder();
                        Safe(r, VirtualInput.RunSequence(steps.ToArray(), log), () => "ok " + log.ToString().Trim());
                        return null;
                    }
                case "input":
                    {
                        StringBuilder log = new StringBuilder();
                        string seq = r.Get("seq", "");
                        Safe(r, VirtualInput.RunSequence(seq.Split(';'), log), () => "ok " + log.ToString().Trim());
                        return null;
                    }
                case "input/state":
                    return VirtualInput.Describe();
                case "input/release":
                    VirtualInput.ReleaseAll();
                    return "ok released";
                case "ui/find":
                    return Ui.UiFind(r.Get("text"), r.Get("name"), r.GetI("n", 20));
                case "ui/click":
                    return VirtualInput.WithFocus(() => Ui.UiClick(r));
                case "run":
                    StartCoroutine(Runner.Run(r, this));
                    return null;
                case "get":
                    return Reflect.Get(r.Get("p"));
                case "set":
                    return Reflect.Set(r.Get("p"), r.Get("v"));
                case "call":
                    return Reflect.Call(r.Get("p"), r.Get("a", ""));
                case "focusguard":
                    return Probe.Background ? FocusGuard.Command(r.Get("on", "")) : "ERR background mode only";
                case "features":
                    return Features();
                case "log":
                    {
                        Probe.PollLog();
                        List<string> lines = Probe.RecentLog(r.GetI("n", 40), r.Get("filter"));
                        return lines.Count == 0 ? "(nothing)" : string.Join("\n", lines.ToArray());
                    }
                default:
                    return "ERR unknown command '" + r.Path + "' (try help)";
            }
        }

        private static void NeedColony()
        {
            if (State() != "colony")
            {
                throw new InvalidOperationException("no colony loaded (state=" + State() + ")");
            }
        }

        private static string[] Mods(Req r)
        {
            string m = r.Get("mods", "");
            List<string> list = new List<string>();
            foreach (string s in m.Split(',', '+', ' '))
            {
                if (s.Trim().Length > 0)
                {
                    list.Add(VirtualInput.ParseKey(s.Trim()).ToString());
                }
            }
            return list.ToArray();
        }

        /// <summary>Screen point (Unity coordinates) from x=&amp;y= (top-left px), cell=, or wx=&amp;wy= (world units).</summary>
        private static Vector3 Target(Req r)
        {
            if (r.Has("cell"))
            {
                return Coords.CellToScreen(r.GetI("cell", 0));
            }
            if (r.Has("wx"))
            {
                return Coords.WorldToScreen(new Vector3(r.GetF("wx", 0), r.GetF("wy", 0), 0));
            }
            if (r.Has("x"))
            {
                return Coords.FromTopLeft(r.GetF("x", 0), r.GetF("y", 0));
            }
            throw new ArgumentException("need x=&y= (screen px, top-left), cell=, or wx=&wy=");
        }

        private static Vector3 OnScreenTarget(Req r)
        {
            Vector3 p = Target(r);
            if (!Coords.OnScreen(p))
            {
                throw new ArgumentException("target is off-screen (" + Coords.Describe(p) + "); move the camera first, e.g. camera?cell=");
            }
            return p;
        }

        private static string Move(Vector3 unity)
        {
            Vector2 t = Coords.ToTopLeft(unity);
            return "move:" + t.x.ToString("F1", Inv) + ":" + t.y.ToString("F1", Inv);
        }

        private int fpsFrame;
        private float fpsTime, fpsValue;

        private float Fps()
        {
            float now = Time.realtimeSinceStartup;
            if (now - fpsTime > 0.5f)
            {
                fpsValue = fpsTime > 0 ? (Time.frameCount - fpsFrame) / (now - fpsTime) : 0f;
                fpsFrame = Time.frameCount;
                fpsTime = now;
            }
            return fpsValue;
        }

        private string Status()
        {
            Probe.PollLog();
            StringBuilder sb = new StringBuilder();
            string state = State();
            sb.Append("state=").Append(state).Append(" ready=").Append(colonyReady && state == "colony");
            if (colonyReady)
            {
                sb.Append(" ready_for_s=").Append((Time.realtimeSinceStartup - readySince).ToString("F0", Inv));
            }
            sb.Append(" frame=").Append(Time.frameCount).Append(" fps=").Append(Fps().ToString("F0", Inv))
              .Append(" focused=").Append(Application.isFocused).Append(" runInBackground=").Append(Application.runInBackground)
              .Append(" screen=").Append(Screen.width).Append('x').Append(Screen.height)
              .Append(" background=").Append(Probe.Background);
            if (Probe.Background)
            {
                sb.Append(' ').Append(FocusGuard.Report);
            }
            sb.Append('\n');
            if (state == "colony")
            {
                SpeedControlScreen sc = SpeedControlScreen.Instance;
                sb.Append("paused=").Append(sc.IsPaused).Append(" speed=").Append(sc.GetSpeed() + 1)
                  .Append(" cycle=").Append(GameClock.Instance.GetCycle() + 1)
                  .Append(" game_time=").Append(GameClock.Instance.GetTime().ToString("F1", Inv))
                  .Append(" active_world=").Append(ClusterManager.Instance.activeWorldId);
                WorldContainer w = ClusterManager.Instance.activeWorld;
                if (w != null)
                {
                    sb.Append(" (").Append(w.worldName).Append(')');
                }
                sb.Append(" overlay=").Append(OverlayName(OverlayScreen.Instance.GetMode())).Append('\n');
                Vector3 c = CameraController.Instance.transform.position;
                sb.AppendFormat(Inv, "camera={0:F1},{1:F1} zoom={2:F1} cell_at_centre={3} autosave_disabled={4} sleepWhenOutOfFocus={5}\n", c.x, c.y,
                    Camera.main.orthographicSize, Grid.PosToCell(new Vector3(c.x, c.y, 0)), Klei.GenericGameSettings.instance.disableAutosave,
                    Klei.GenericGameSettings.instance.sleepWhenOutOfFocus);
                sb.Append("selected: ").Append(Ui.Selected()).Append('\n');
            }
            List<string> d = Ui.Dialogs();
            sb.Append("dialogs: ").Append(d.Count == 0 ? "none" : string.Join(" | ", d.ToArray())).Append('\n');
            sb.Append("log: mod_lines=").Append(Probe.ModLines).Append(" mod_warnings=").Append(Probe.ModWarnings)
              .Append(" errors=").Append(Probe.Errors).Append(" exceptions=").Append(Probe.Exceptions).Append(" asserts=").Append(Probe.Asserts)
              .Append(" (Player.log since game start)\n");
            sb.Append("input: ").Append(VirtualInput.Describe().Replace("\n", " | ")).Append('\n');
            sb.Append("requests=").Append(requests);
            return sb.ToString();
        }

        private static string OverlayName(HashedString id)
        {
            if (id == OverlayModes.None.ID)
            {
                return "None";
            }
            foreach (KeyValuePair<HashedString, OverlayScreen.ModeInfo> kv in OverlayScreen.Instance.modeInfos)
            {
                if (kv.Key == id && kv.Value.mode != null)
                {
                    return kv.Value.mode.GetType().Name;
                }
            }
            return id.ToString();
        }

        private static string Camera_(Req r)
        {
            NeedColony();
            CameraController cc = CameraController.Instance;
            if (r.Has("world"))
            {
                ClusterManager.Instance.SetActiveWorld(r.GetI("world", 0));
            }
            float zoom = r.GetF("zoom", Camera.main.orthographicSize);
            if (r.Has("cell"))
            {
                Vector3 p = Grid.CellToPosCCC(r.GetI("cell", 0), Grid.SceneLayer.Move);
                cc.SnapTo(new Vector3(p.x, p.y, cc.transform.position.z), zoom);
            }
            else if (r.Has("x"))
            {
                cc.SnapTo(new Vector3(r.GetF("x", 0), r.GetF("y", 0), cc.transform.position.z), zoom);
            }
            else if (r.Has("zoom"))
            {
                cc.SnapTo(cc.transform.position, zoom);
            }
            Vector3 c = cc.transform.position;
            return string.Format(Inv, "x={0:F1} y={1:F1} zoom={2:F1} cell={3} world={4}", c.x, c.y, Camera.main.orthographicSize,
                Grid.PosToCell(new Vector3(c.x, c.y, 0)), ClusterManager.Instance.activeWorldId);
        }

        private static string Worlds()
        {
            NeedColony();
            StringBuilder sb = new StringBuilder();
            foreach (WorldContainer w in ClusterManager.Instance.WorldContainers)
            {
                sb.AppendFormat(Inv, "{0} {1}{2} offset={3},{4} size={5}x{6} discovered={7}{8}\n", w.id, w.worldName,
                    w.IsModuleInterior ? " [rocket interior]" : "", w.WorldOffset.x, w.WorldOffset.y, w.WorldSize.x, w.WorldSize.y,
                    w.IsDiscovered, w.id == ClusterManager.Instance.activeWorldId ? "  <== active" : "");
            }
            return sb.ToString().TrimEnd();
        }

        private static string Select(Req r)
        {
            NeedColony();
            if (r.GetB("none", false))
            {
                SelectTool.Instance.Select(null, true);
                return "ok selection cleared";
            }
            GameObject go;
            if (r.Has("cell"))
            {
                go = Ui.AtCell(r.GetI("cell", 0), r.Get("layer"));
                if (go == null)
                {
                    return "ERR nothing selectable at cell " + r.Get("cell");
                }
            }
            else if (r.Has("id"))
            {
                List<KPrefabID> found = Ui.Find(r.Get("id"), r.GetI("world", -1));
                int index = r.GetI("index", 0);
                if (found.Count <= index)
                {
                    return "ERR " + found.Count + " objects with prefab id '" + r.Get("id") + "'";
                }
                go = found[index].gameObject;
            }
            else
            {
                return "ERR select needs id=, cell= or none=1";
            }
            KSelectable sel = go.GetComponent<KSelectable>();
            if (sel == null)
            {
                return "ERR " + go.name + " has no KSelectable";
            }
            if (r.GetB("focus", true))
            {
                Ui.Focus(go, r.GetF("zoom", 0));
            }
            SelectTool.Instance.Select(sel, true);
            return "ok selected " + Ui.DescribeObject(go);
        }

        private static string Features()
        {
            string regName = Probe.FeatureRegistry;
            if (string.IsNullOrEmpty(regName))
            {
                return "ERR no featureRegistry configured";
            }
            Type reg = HarmonyLib.AccessTools.TypeByName(regName);
            if (reg == null)
            {
                return "ERR " + regName + " not loaded";
            }
            const BindingFlags StaticAny = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
            PropertyInfo allProp = reg.GetProperty("All", StaticAny);
            FieldInfo allField = allProp == null ? reg.GetField("All", StaticAny) : null;
            if (allProp == null && allField == null)
            {
                return "ERR " + regName + " has no static All";
            }
            IEnumerable all = (IEnumerable)(allProp != null ? allProp.GetValue(null, null) : allField.GetValue(null));
            StringBuilder sb = new StringBuilder();
            int n = 0, active = 0;
            foreach (object f in all)
            {
                Type t = f.GetType();
                object Prop(string name) => t.GetProperty(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)?.GetValue(f, null);
                bool a = (bool)Prop("Active");
                n++;
                if (a)
                {
                    active++;
                }
                sb.AppendFormat("{0,-22} active={1} wanted={2} broken={3} conflict={4}\n", Prop("Id"), a, Prop("Wanted"), Prop("Broken"), Prop("ConflictWith") ?? "-");
            }
            return n + " features, " + active + " active\n" + sb.ToString().TrimEnd();
        }
    }
}
