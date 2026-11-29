using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using UnityEngine;
using UnityEngine.EventSystems;

namespace OniProbe
{
    /// <summary>World objects, selection, dialogs, side screens, hover card and UI elements.</summary>
    internal static class Ui
    {
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        // ---------- world objects ----------

        public static List<KPrefabID> Find(string id, int world)
        {
            Vector3 cam = CameraController.Instance != null ? CameraController.Instance.transform.position : Vector3.zero;
            List<KPrefabID> list = new List<KPrefabID>();
            foreach (KPrefabID p in UnityEngine.Object.FindObjectsByType<KPrefabID>(FindObjectsSortMode.None))
            {
                if (p == null || !p.gameObject.activeInHierarchy || !string.Equals(p.PrefabTag.Name, id, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }
                if (world >= 0 && p.gameObject.GetMyWorldId() != world)
                {
                    continue;
                }
                list.Add(p);
            }
            int active = ClusterManager.Instance != null ? ClusterManager.Instance.activeWorldId : -1;
            return list.OrderBy(p => p.gameObject.GetMyWorldId() == active ? 0 : 1)
                .ThenBy(p => ((Vector2)(p.transform.position - cam)).sqrMagnitude).ToList();
        }

        public static string DescribeObject(GameObject go)
        {
            if (go == null)
            {
                return "null";
            }
            int cell = Grid.PosToCell(go);
            Vector3 s = Coords.WorldToScreen(go.transform.position);
            KSelectable sel = go.GetComponent<KSelectable>();
            KPrefabID pid = go.GetComponent<KPrefabID>();
            return string.Format(Inv, "{0} \"{1}\" cell={2} world={3} pos={4:F1},{5:F1} screen={6}{7} instance={8}",
                pid != null ? pid.PrefabTag.Name : go.name, sel != null ? StripTags(sel.GetName()) : go.name, cell, go.GetMyWorldId(),
                go.transform.position.x, go.transform.position.y, Coords.Describe(s), Coords.OnScreen(s) ? "" : " (off-screen)",
                go.GetInstanceID());
        }

        public static GameObject AtCell(int cell, string layerName)
        {
            if (!Grid.IsValidCell(cell))
            {
                return null;
            }
            if (!string.IsNullOrEmpty(layerName))
            {
                ObjectLayer layer = (ObjectLayer)Enum.Parse(typeof(ObjectLayer), layerName, true);
                return Grid.Objects[cell, (int)layer];
            }
            foreach (ObjectLayer layer in new[] { ObjectLayer.Building, ObjectLayer.Minion, ObjectLayer.Pickupables, ObjectLayer.LogicGate,
                ObjectLayer.FoundationTile, ObjectLayer.Backwall, ObjectLayer.GasConduit, ObjectLayer.LiquidConduit, ObjectLayer.Wire,
                ObjectLayer.LogicWire, ObjectLayer.SolidConduit })
            {
                GameObject go = Grid.Objects[cell, (int)layer];
                if (go != null && go.GetComponent<KSelectable>() != null)
                {
                    return go;
                }
            }
            return null;
        }

        public static void Focus(GameObject go, float zoom)
        {
            int world = go.GetMyWorldId();
            if (world >= 0 && ClusterManager.Instance.activeWorldId != world)
            {
                ClusterManager.Instance.SetActiveWorld(world);
            }
            Vector3 p = go.transform.position;
            CameraController cc = CameraController.Instance;
            cc.SnapTo(new Vector3(p.x, p.y, cc.transform.position.z), zoom > 0 ? zoom : Camera.main.orthographicSize);
        }

        public static string Selected()
        {
            KSelectable s = SelectTool.Instance != null ? SelectTool.Instance.selected : null;
            return s == null ? "none" : DescribeObject(s.gameObject);
        }

        public static string SideScreens()
        {
            DetailsScreen ds = DetailsScreen.Instance;
            if (ds == null || !ds.gameObject.activeInHierarchy || ds.sideScreens == null)
            {
                return "";
            }
            StringBuilder sb = new StringBuilder();
            foreach (DetailsScreen.SideScreenRef r in ds.sideScreens)
            {
                if (r.screenInstance != null && r.screenInstance.gameObject.activeInHierarchy)
                {
                    string title = "";
                    try
                    {
                        title = StripTags(r.screenInstance.GetTitle());
                    }
                    catch
                    {
                    }
                    sb.Append(r.screenInstance.GetType().Name).Append(title.Length > 0 ? " \"" + title + "\"" : "").Append("; ");
                }
            }
            return sb.ToString().TrimEnd(' ', ';');
        }

        // ---------- dialogs ----------

        public static List<string> Dialogs()
        {
            List<string> list = new List<string>();
            foreach (KModalScreen s in UnityEngine.Object.FindObjectsByType<KModalScreen>(FindObjectsSortMode.None))
            {
                if (IsOpen(s))
                {
                    list.Add(s.GetType().Name + "(" + s.name + ")" + DialogText(s.gameObject));
                }
            }
            foreach (ReportErrorDialog d in UnityEngine.Object.FindObjectsByType<ReportErrorDialog>(FindObjectsSortMode.None))
            {
                if (d != null && d.isActiveAndEnabled)
                {
                    list.Add("ReportErrorDialog(crash screen)");
                }
            }
            return list;
        }

        /// <summary>Shown modal screens only: ResearchScreen and others stay active with alpha 0 when hidden.</summary>
        private static bool IsOpen(KScreen s)
        {
            if (s == null || !s.isActiveAndEnabled || !s.IsScreenActive())
            {
                return false;
            }
            CanvasGroup g = s.GetComponent<CanvasGroup>();
            return g == null || g.alpha > 0f;
        }

        private static string DialogText(GameObject go)
        {
            string t = string.Join(" / ", go.GetComponentsInChildren<TMPro.TMP_Text>(false).Select(x => StripTags(x.text)).Where(x => x.Length > 0).Take(4).ToArray());
            if (t.Length > 160)
            {
                t = t.Substring(0, 160) + "...";
            }
            return t.Length > 0 ? " \"" + t + "\"" : "";
        }

        public static string CloseDialogs()
        {
            StringBuilder sb = new StringBuilder();
            foreach (KModalScreen s in UnityEngine.Object.FindObjectsByType<KModalScreen>(FindObjectsSortMode.None))
            {
                if (IsOpen(s))
                {
                    sb.Append("closed ").Append(s.GetType().Name).Append('\n');
                    // Skills, Research, Codex... belong to ManagementMenu, which keeps them and shows them again:
                    // Deactivate() would destroy them and leave the menu holding a dead screen (NREs on the next toggle).
                    ManagementMenu mm = ManagementMenu.Instance;
                    if (mm != null && mm.activeScreen != null && mm.activeScreen.screen == s)
                    {
                        mm.CloseAll();
                        continue;
                    }
                    s.Deactivate();
                }
            }
            foreach (ReportErrorDialog d in UnityEngine.Object.FindObjectsByType<ReportErrorDialog>(FindObjectsSortMode.None))
            {
                Transform t = d.transform;
                while (t.parent != null && t.parent.GetComponent<KCrashReporter>() == null)
                {
                    t = t.parent;
                }
                // ReportErrorDialog.OnDestroy quits the game while terminateOnError is set.
                KCrashReporter.terminateOnError = false;
                UnityEngine.Object.Destroy(t.gameObject);
                sb.Append("removed crash screen ").Append(t.name).Append('\n');
            }
            return sb.Length == 0 ? "ok no dialogs open" : sb.ToString().TrimEnd();
        }

        // ---------- hover card ----------

        public static string HoverText()
        {
            HoverTextScreen h = HoverTextScreen.Instance;
            if (h == null || h.drawer == null)
            {
                return "(no hover screen)";
            }
            return StripTags(h.drawer.DescribeDrawnText() ?? "");
        }

        // ---------- UI elements ----------

        private sealed class UiHit
        {
            public GameObject Go;
            public string Text;
            public Rect Rect;
        }

        /// <summary>Active UI texts (and named objects) matching text/name, with their screen rects (top-left origin).</summary>
        private static List<UiHit> FindUi(string text, string name, int max)
        {
            List<UiHit> hits = new List<UiHit>();
            foreach (Canvas canvas in UnityEngine.Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None))
            {
                if (!canvas.isRootCanvas || !canvas.isActiveAndEnabled)
                {
                    continue;
                }
                if (!string.IsNullOrEmpty(text))
                {
                    foreach (TMPro.TMP_Text t in canvas.GetComponentsInChildren<TMPro.TMP_Text>(false))
                    {
                        string s = StripTags(t.text ?? "");
                        if (t.isActiveAndEnabled && s.IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            hits.Add(new UiHit { Go = t.gameObject, Text = s, Rect = ScreenRect(t.rectTransform, canvas) });
                        }
                    }
                }
                if (!string.IsNullOrEmpty(name))
                {
                    foreach (RectTransform rt in canvas.GetComponentsInChildren<RectTransform>(false))
                    {
                        if (rt.gameObject.name.IndexOf(name, StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            hits.Add(new UiHit { Go = rt.gameObject, Text = "", Rect = ScreenRect(rt, canvas) });
                        }
                    }
                }
                if (hits.Count >= max)
                {
                    break;
                }
            }
            return hits.Take(max).ToList();
        }

        private static Rect ScreenRect(RectTransform rt, Canvas canvas)
        {
            Vector3[] c = new Vector3[4];
            rt.GetWorldCorners(c);
            Camera cam = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            Vector2 a = RectTransformUtility.WorldToScreenPoint(cam, c[0]);
            Vector2 b = RectTransformUtility.WorldToScreenPoint(cam, c[2]);
            // top-left origin
            return new Rect(a.x, Screen.height - b.y, b.x - a.x, b.y - a.y);
        }

        public static string Path(Transform t)
        {
            List<string> parts = new List<string>();
            for (; t != null; t = t.parent)
            {
                parts.Add(t.name);
            }
            parts.Reverse();
            return string.Join("/", parts.ToArray());
        }

        private static GameObject Clickable(GameObject go)
        {
            GameObject h = ExecuteEvents.GetEventHandler<IPointerClickHandler>(go);
            if (h == null)
            {
                h = ExecuteEvents.GetEventHandler<IPointerDownHandler>(go);
            }
            return h;
        }

        public static string UiFind(string text, string name, int max)
        {
            List<UiHit> hits = FindUi(text, name, max);
            if (hits.Count == 0)
            {
                return "no match";
            }
            StringBuilder sb = new StringBuilder();
            foreach (UiHit h in hits)
            {
                GameObject c = Clickable(h.Go);
                sb.AppendFormat(Inv, "rect={0:F0},{1:F0},{2:F0}x{3:F0} centre={4:F0},{5:F0} text=\"{6}\" path={7}{8}\n",
                    h.Rect.x, h.Rect.y, h.Rect.width, h.Rect.height, h.Rect.center.x, h.Rect.center.y, Trunc(h.Text, 80), Path(h.Go.transform),
                    c != null ? " clickable=" + c.name + "(" + string.Join(",", c.GetComponents<MonoBehaviour>().Select(m => m.GetType().Name).Take(4).ToArray()) + ")" : "");
            }
            return sb.ToString().TrimEnd();
        }

        /// <summary>
        /// Clicks a UI element through the EventSystem (pointer enter/down/up/click on its handler), without the
        /// mouse. Target: text= (first visible text containing it), name= (object name), path= (full path from
        /// ui/find), or x=&amp;y= (topmost UI object under that screen point, top-left origin).
        /// </summary>
        public static string UiClick(Req r)
        {
            GameObject target = null;
            Vector2 pos = Vector2.zero;
            if (r.Has("x"))
            {
                pos = Coords.FromTopLeft(r.GetF("x", 0), r.GetF("y", 0));
                PointerEventData probe = new PointerEventData(UnityEngine.EventSystems.EventSystem.current) { position = pos };
                List<RaycastResult> results = new List<RaycastResult>();
                UnityEngine.EventSystems.EventSystem.current.RaycastAll(probe, results);
                if (results.Count == 0)
                {
                    return "ERR no UI object at " + r.Get("x") + "," + r.Get("y");
                }
                target = results[0].gameObject;
            }
            else
            {
                if (r.Has("path"))
                {
                    target = FindByPath(r.Get("path"));
                }
                else
                {
                    UiHit h = FindUi(r.Get("text"), r.Get("name"), 50).FirstOrDefault(x => Clickable(x.Go) != null);
                    target = h?.Go;
                }
                if (target == null)
                {
                    return "ERR no clickable UI element matched";
                }
                Canvas canvas = target.GetComponentInParent<Canvas>();
                Rect rect = ScreenRect((RectTransform)target.transform, canvas != null ? canvas.rootCanvas : null);
                pos = Coords.FromTopLeft(rect.center.x, rect.center.y);
            }
            GameObject handler = Clickable(target);
            if (handler == null)
            {
                return "ERR " + Path(target.transform) + " has no pointer click/down handler";
            }
            PointerEventData.InputButton button = r.Get("button", "left").StartsWith("r", StringComparison.OrdinalIgnoreCase)
                ? PointerEventData.InputButton.Right : PointerEventData.InputButton.Left;
            PointerEventData ped = new PointerEventData(UnityEngine.EventSystems.EventSystem.current)
            {
                button = button,
                position = pos,
                pressPosition = pos,
                clickCount = 1,
                clickTime = Time.unscaledTime,
                pointerPress = handler,
                rawPointerPress = target,
                pointerEnter = target,
            };
            ExecuteEvents.ExecuteHierarchy(target, ped, ExecuteEvents.pointerEnterHandler);
            ExecuteEvents.ExecuteHierarchy(target, ped, ExecuteEvents.pointerDownHandler);
            ExecuteEvents.ExecuteHierarchy(target, ped, ExecuteEvents.pointerUpHandler);
            ExecuteEvents.Execute(handler, ped, ExecuteEvents.pointerClickHandler);
            ExecuteEvents.ExecuteHierarchy(target, ped, ExecuteEvents.pointerExitHandler);
            return "ok clicked " + Path(handler.transform) + " at " + Coords.Describe(pos);
        }

        private static GameObject FindByPath(string path)
        {
            foreach (Canvas canvas in UnityEngine.Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None))
            {
                foreach (RectTransform rt in canvas.GetComponentsInChildren<RectTransform>(false))
                {
                    if (Path(rt) == path)
                    {
                        return rt.gameObject;
                    }
                }
            }
            return null;
        }

        public static string StripTags(string s)
        {
            if (string.IsNullOrEmpty(s))
            {
                return s ?? "";
            }
            StringBuilder sb = new StringBuilder(s.Length);
            bool tag = false;
            foreach (char ch in s)
            {
                if (ch == '<')
                {
                    tag = true;
                }
                else if (ch == '>' && tag)
                {
                    tag = false;
                }
                else if (!tag)
                {
                    sb.Append(ch);
                }
            }
            return sb.ToString();
        }

        private static string Trunc(string s, int n) => s.Length <= n ? s.Replace("\n", " ") : s.Substring(0, n).Replace("\n", " ") + "...";
    }
}
