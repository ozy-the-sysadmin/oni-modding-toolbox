using System;
using UnityEngine;

namespace OniKit.Ui
{
    /// <summary>
    /// A window's reference space: a rect of 1260 × 700 units (1120 × 700 on screens narrower than 1.7:1, such as 16:10 and
    /// the Steam Deck) centred on its layer and scaled to fit the screen with a small margin. Every layer of a window
    /// (the window, its sheets, menus and popovers) has one, so they share one coordinate system: x right, y down from
    /// the stage's top-left.
    /// </summary>
    internal static class UiStage
    {
        public const float Height = 700f;
        private const float WideWidth = 1260f;
        private const float NarrowWidth = 1120f;
        private const float Margin = 20f;

        public static float WidthFor(RectTransform layer)
        {
            Rect r = layer.rect;
            return r.height > 0f && r.width / r.height < 1.7f ? NarrowWidth : WideWidth;
        }

        /// <summary>The stage's current width (it changes with the screen's shape on <see cref="Fit"/>).</summary>
        public static float Width(RectTransform stage) => stage.sizeDelta.x;

        public static RectTransform Create(RectTransform layer, string name)
        {
            RectTransform rt = UiKit.Rect(layer, name);
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = Vector2.zero;
            Fit(rt);
            return rt;
        }

        /// <summary>Sizes and scales the stage for its layer's current size (on creation and when the screen or UI scale changes).</summary>
        public static void Fit(RectTransform stage)
        {
            if (!(stage.parent is RectTransform layer))
            {
                return;
            }
            float width = WidthFor(layer);
            stage.sizeDelta = new Vector2(width, Height);
            Rect r = layer.rect;
            float k = Mathf.Clamp(Mathf.Min(r.width / (width + Margin), r.height / (Height + Margin)), 0.3f, 4f);
            stage.localScale = new Vector3(k, k, 1f);
        }

        /// <summary>Screen point to stage coordinates (x right, y down from the top-left); any RectTransform works as the stage.</summary>
        public static Vector2 FromScreen(RectTransform stage, Vector2 screen, Camera cam)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle(stage, screen, cam, out Vector2 local);
            return new Vector2(local.x - stage.rect.xMin, stage.rect.yMax - local.y);
        }

        /// <summary>A RectTransform's rect in stage coordinates.</summary>
        public static Rect RectOf(RectTransform stage, RectTransform rt)
        {
            Vector3[] corners = new Vector3[4];
            rt.GetWorldCorners(corners);
            Vector3 a = stage.InverseTransformPoint(corners[1]);
            Vector3 b = stage.InverseTransformPoint(corners[3]);
            return Rect.MinMaxRect(a.x - stage.rect.xMin, stage.rect.yMax - a.y, b.x - stage.rect.xMin, stage.rect.yMax - b.y);
        }

        /// <summary>The game's UI scale setting (1 = 100 %), as KCanvasScaler holds it.</summary>
        public static float UserScale(Transform anywhere)
        {
            try
            {
                Canvas canvas = anywhere != null ? anywhere.GetComponentInParent<Canvas>() : null;
                KCanvasScaler scaler = canvas != null ? canvas.rootCanvas.GetComponent<KCanvasScaler>() : null;
                if (scaler != null)
                {
                    return Mathf.Clamp(scaler.GetUserScale(), 0.5f, 3f);
                }
                if (KPlayerPrefs.HasKey(KCanvasScaler.UIScalePrefKey))
                {
                    return Mathf.Clamp(KPlayerPrefs.GetFloat(KCanvasScaler.UIScalePrefKey) / 100f, 0.5f, 3f);
                }
            }
            catch (Exception e)
            {
                Log.WarnOnce("Ui.UserScale", e);
            }
            return 1f;
        }

        /// <summary>A full-screen layer last on the root canvas of <paramref name="near"/> (or the game's overlay canvas).</summary>
        public static RectTransform Layer(Component near, string name)
        {
            Canvas canvas = near != null ? near.GetComponentInParent<Canvas>() : null;
            Transform parent = canvas != null ? canvas.rootCanvas.transform : null;
            if (parent == null && GameScreenManager.Instance != null)
            {
                parent = GameScreenManager.Instance.ssOverlayCanvas.transform;
            }
            if (parent == null)
            {
                return null;
            }
            RectTransform root = UiKit.Fill(parent, name);
            root.SetAsLastSibling();
            return root;
        }
    }
}
