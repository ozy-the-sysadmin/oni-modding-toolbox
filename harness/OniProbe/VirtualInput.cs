using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Text;
using HarmonyLib;
using UnityEngine;

namespace OniProbe
{
    /// <summary>
    /// In-process input simulation. UnityEngine.Input's managed wrappers (GetKey/GetKeyDown/GetKeyUp, the mouse
    /// button queries, mousePosition) are patched with pass-through postfixes at mod load; while a virtual key is
    /// held or the virtual mouse is placed, the postfixes report it. Everything that reads Unity's legacy Input
    /// therefore sees it, including Klei's KInputController (which turns keys into Actions such as ShiftMouseLeft)
    /// and game code that calls Input.GetKey(KeyCode.LeftShift) directly. The game's cursor position goes through
    /// KInputManager.GetMousePos, which honours KInputManager.isMousePosLocked (Klei's own profiling script uses it).
    /// Key state is frame-stamped: a press is visible from the next frame on, so the order of Update calls does
    /// not matter. Main thread only.
    /// </summary>
    internal static class VirtualInput
    {
        private struct Press
        {
            public int Down;
            public int Up;
        }

        private static readonly Dictionary<int, Press> keys = new Dictionary<int, Press>();
        private static bool any;
        private static bool mouseFaked;
        private static Vector3 mousePos;
        private static bool focusForced;
        public static string PatchReport = "not installed";

        // ---------- patches ----------

        public static void Install(Harmony harmony)
        {
            StringBuilder sb = new StringBuilder();
            Type input = typeof(Input);
            TryPatch(harmony, sb, AccessTools.Method(input, "GetKey", new[] { typeof(KeyCode) }), nameof(KeyHeld_Postfix));
            TryPatch(harmony, sb, AccessTools.Method(input, "GetKeyDown", new[] { typeof(KeyCode) }), nameof(KeyDown_Postfix));
            TryPatch(harmony, sb, AccessTools.Method(input, "GetKeyUp", new[] { typeof(KeyCode) }), nameof(KeyUp_Postfix));
            TryPatch(harmony, sb, AccessTools.Method(input, "GetMouseButton", new[] { typeof(int) }), nameof(MouseHeld_Postfix));
            TryPatch(harmony, sb, AccessTools.Method(input, "GetMouseButtonDown", new[] { typeof(int) }), nameof(MouseDown_Postfix));
            TryPatch(harmony, sb, AccessTools.Method(input, "GetMouseButtonUp", new[] { typeof(int) }), nameof(MouseUp_Postfix));
            TryPatch(harmony, sb, AccessTools.PropertyGetter(input, "mousePosition"), nameof(MousePos_Postfix));
            PatchReport = sb.ToString().TrimEnd();
        }

        private static void TryPatch(Harmony harmony, StringBuilder sb, MethodBase target, string postfix)
        {
            string name = target == null ? postfix : target.Name;
            try
            {
                if (target == null)
                {
                    sb.Append(name).Append("=missing ");
                    return;
                }
                harmony.Patch(target, postfix: new HarmonyMethod(typeof(VirtualInput), postfix));
                sb.Append(name).Append("=ok ");
            }
            catch (Exception e)
            {
                // GetMouseButton* are extern on this Unity build and cannot be patched; Klei input reads mouse buttons
                // through GetKeyDown(KeyCode.Mouse0..), which is patched. UGUI pointer input is therefore not simulated.
                sb.Append(name).Append("=unpatchable(").Append(e.GetType().Name).Append(") ");
            }
        }

        private static void KeyHeld_Postfix(KeyCode __0, ref bool __result)
        {
            if (any && !__result)
            {
                __result = Held((int)__0);
            }
        }

        private static void KeyDown_Postfix(KeyCode __0, ref bool __result)
        {
            if (any && !__result)
            {
                __result = DownNow((int)__0);
            }
        }

        private static void KeyUp_Postfix(KeyCode __0, ref bool __result)
        {
            if (any && !__result)
            {
                __result = UpNow((int)__0);
            }
        }

        private static void MouseHeld_Postfix(int __0, ref bool __result)
        {
            if (any && !__result)
            {
                __result = Held((int)KeyCode.Mouse0 + __0);
            }
        }

        private static void MouseDown_Postfix(int __0, ref bool __result)
        {
            if (any && !__result)
            {
                __result = DownNow((int)KeyCode.Mouse0 + __0);
            }
        }

        private static void MouseUp_Postfix(int __0, ref bool __result)
        {
            if (any && !__result)
            {
                __result = UpNow((int)KeyCode.Mouse0 + __0);
            }
        }

        private static void MousePos_Postfix(ref Vector3 __result)
        {
            if (mouseFaked)
            {
                __result = mousePos;
            }
        }

        private static bool Held(int k)
        {
            int f = Time.frameCount;
            return keys.TryGetValue(k, out Press p) && f >= p.Down && f < p.Up;
        }

        private static bool DownNow(int k) => keys.TryGetValue(k, out Press p) && Time.frameCount == p.Down;

        private static bool UpNow(int k) => keys.TryGetValue(k, out Press p) && Time.frameCount == p.Up;

        // ---------- state ----------

        public static bool MouseFaked => mouseFaked;
        public static Vector3 MousePos => mousePos;

        /// <summary>Called by the driver every frame: drops released keys, keeps focus forced while input is simulated.</summary>
        public static void Tick()
        {
            if (keys.Count > 0)
            {
                int f = Time.frameCount;
                List<int> gone = null;
                foreach (KeyValuePair<int, Press> kv in keys)
                {
                    if (kv.Value.Up < f - 1)
                    {
                        (gone ?? (gone = new List<int>())).Add(kv.Key);
                    }
                }
                if (gone != null)
                {
                    foreach (int k in gone)
                    {
                        keys.Remove(k);
                    }
                }
            }
            any = keys.Count > 0;
            bool needFocus = any || mouseFaked;
            if (needFocus && !Application.isFocused)
            {
                ForceFocus(true);
            }
            else if (!needFocus && focusForced)
            {
                ForceFocus(false);
            }
        }

        /// <summary>
        /// KInputManager drops all input while the window is unfocused, and UGUI's input module does too. While input is
        /// simulated in an unfocused game, both are told they have focus; afterwards the real state is put back.
        /// </summary>
        private static void ForceFocus(bool on)
        {
            try
            {
                if (on)
                {
                    if (!KInputManager.hasFocus)
                    {
                        KInputManager.hasFocus = true;
                    }
                    SetEventSystemFocus(true);
                    focusForced = true;
                }
                else
                {
                    focusForced = false;
                    KInputManager.hasFocus = Application.isFocused;
                    SetEventSystemFocus(Application.isFocused);
                }
            }
            catch (Exception e)
            {
                Probe.Warn("ForceFocus: " + e.Message);
            }
        }

        /// <summary>Runs f with the game told it has focus (KToggle/KButton ignore clicks while unfocused), then restores.</summary>
        public static T WithFocus<T>(Func<T> f)
        {
            bool k = KInputManager.hasFocus;
            KInputManager.hasFocus = true;
            try
            {
                return f();
            }
            finally
            {
                KInputManager.hasFocus = k || focusForced;
            }
        }

        private static FieldInfo esFocus;

        private static void SetEventSystemFocus(bool v)
        {
            UnityEngine.EventSystems.EventSystem es = UnityEngine.EventSystems.EventSystem.current;
            if (es == null)
            {
                return;
            }
            if (esFocus == null)
            {
                esFocus = AccessTools.Field(typeof(UnityEngine.EventSystems.EventSystem), "m_HasFocus");
            }
            esFocus?.SetValue(es, v);
        }

        public static void KeyDown(KeyCode k)
        {
            keys[(int)k] = new Press { Down = Time.frameCount + 1, Up = int.MaxValue };
            any = true;
        }

        public static void KeyUp(KeyCode k)
        {
            if (keys.TryGetValue((int)k, out Press p))
            {
                p.Up = Math.Max(p.Down + 1, Time.frameCount + 1);
                keys[(int)k] = p;
            }
        }

        /// <summary>Places the virtual mouse at a Unity screen point (origin bottom-left).</summary>
        public static void MoveTo(Vector3 unityScreen)
        {
            mousePos = new Vector3(unityScreen.x, unityScreen.y, 0f);
            mouseFaked = true;
            KInputManager.isMousePosLocked = true;
            KInputManager.lockedMousePos = mousePos;
        }

        public static void ReleaseMouse()
        {
            if (mouseFaked)
            {
                mouseFaked = false;
                KInputManager.isMousePosLocked = false;
            }
        }

        public static void ReleaseAll()
        {
            foreach (int k in new List<int>(keys.Keys))
            {
                KeyUp((KeyCode)k);
            }
            ReleaseMouse();
        }

        public static string Describe()
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("patches: ").Append(PatchReport).Append('\n');
            sb.Append("mouse_faked=").Append(mouseFaked);
            if (mouseFaked)
            {
                sb.Append(" at=").Append(Coords.Describe(mousePos));
            }
            sb.Append(" held=");
            int f = Time.frameCount;
            foreach (KeyValuePair<int, Press> kv in keys)
            {
                if (f < kv.Value.Up)
                {
                    sb.Append((KeyCode)kv.Key).Append(' ');
                }
            }
            sb.Append(" focus_forced=").Append(focusForced).Append(" app_focused=").Append(Application.isFocused)
              .Append(" kinput_focused=").Append(KInputManager.isFocused);
            return sb.ToString();
        }

        // ---------- sequences ----------

        /// <summary>
        /// Runs a step script, one step per element: "move:X:Y" (screen px, top-left origin), "cell:N", "world:X:Y",
        /// "down:Key", "up:Key", "tap:Key", "click[:Mouse0]", "wait:frames", "waitms:ms", "release" (virtual mouse off).
        /// Key names are UnityEngine.KeyCode names (LeftShift, Mouse0, A, Alpha1, F1, Escape, Return, ...).
        /// </summary>
        public static IEnumerator RunSequence(string[] steps, StringBuilder log)
        {
            foreach (string raw in steps)
            {
                string step = raw.Trim();
                if (step.Length == 0)
                {
                    continue;
                }
                string[] a = step.Split(':');
                string op = a[0].ToLowerInvariant();
                switch (op)
                {
                    case "move":
                        MoveTo(Coords.FromTopLeft(F(a, 1), F(a, 2)));
                        break;
                    case "cell":
                        MoveTo(Coords.CellToScreen(int.Parse(a[1], CultureInfo.InvariantCulture)));
                        break;
                    case "world":
                        MoveTo(Coords.WorldToScreen(new Vector3(F(a, 1), F(a, 2), 0f)));
                        break;
                    case "down":
                        KeyDown(ParseKey(a[1]));
                        break;
                    case "up":
                        KeyUp(ParseKey(a[1]));
                        break;
                    case "tap":
                    case "click":
                        {
                            KeyCode k = a.Length > 1 ? ParseKey(a[1]) : KeyCode.Mouse0;
                            KeyDown(k);
                            yield return Frames(3);
                            KeyUp(k);
                            break;
                        }
                    case "wait":
                        yield return Frames(a.Length > 1 ? int.Parse(a[1], CultureInfo.InvariantCulture) : 1);
                        continue;
                    case "waitms":
                        {
                            float until = Time.realtimeSinceStartup + F(a, 1) / 1000f;
                            while (Time.realtimeSinceStartup < until)
                            {
                                yield return null;
                            }
                            continue;
                        }
                    case "release":
                        ReleaseMouse();
                        break;
                    default:
                        throw new ArgumentException("unknown input step '" + step + "'");
                }
                log.Append(step).Append(' ');
                // Give every step two frames so pollers in any Update order see it.
                yield return Frames(2);
            }
        }

        private static IEnumerator Frames(int n)
        {
            int until = Time.frameCount + n;
            while (Time.frameCount < until)
            {
                yield return null;
            }
        }

        private static float F(string[] a, int i) => float.Parse(a[i], CultureInfo.InvariantCulture);

        public static KeyCode ParseKey(string s)
        {
            switch (s.ToLowerInvariant())
            {
                case "shift": return KeyCode.LeftShift;
                case "ctrl": return KeyCode.LeftControl;
                case "alt": return KeyCode.LeftAlt;
                case "left": case "lmb": return KeyCode.Mouse0;
                case "right": case "rmb": return KeyCode.Mouse1;
                case "middle": return KeyCode.Mouse2;
            }
            return (KeyCode)Enum.Parse(typeof(KeyCode), s, true);
        }
    }
}
