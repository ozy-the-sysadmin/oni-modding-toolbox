using System;
using PeterHan.PLib.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace OniKit.Ui
{
    /// <summary>Builders of uGUI objects in code with absolute top-left placement (x right, y down, in canvas units).</summary>
    internal static class UiKit
    {
        private static int uiLayer = -1;

        public static RectTransform Rect(Transform parent, string name)
        {
            GameObject go = new GameObject(name);
            if (uiLayer < 0)
            {
                uiLayer = LayerMask.NameToLayer("UI");
            }
            go.layer = uiLayer;
            RectTransform rt = go.AddComponent<RectTransform>();
            if (parent != null)
            {
                rt.SetParent(parent, false);
            }
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.localScale = Vector3.one;
            return rt;
        }

        /// <summary>Top-left placement inside the parent: x right, y down, in canvas units.</summary>
        public static void Place(RectTransform rt, float x, float y, float w, float h)
        {
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(x, -y);
            rt.sizeDelta = new Vector2(w, h);
        }

        /// <summary>Stretch over the parent with insets (left, top, right, bottom).</summary>
        public static void Stretch(RectTransform rt, float left = 0f, float top = 0f, float right = 0f, float bottom = 0f)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.pivot = new Vector2(0f, 1f);
            rt.offsetMin = new Vector2(left, bottom);
            rt.offsetMax = new Vector2(-right, -top);
        }

        public static RectTransform Fill(Transform parent, string name, float left = 0f, float top = 0f, float right = 0f, float bottom = 0f)
        {
            RectTransform rt = Rect(parent, name);
            Stretch(rt, left, top, right, bottom);
            return rt;
        }

        public static Image Image(RectTransform rt, Color colour, Sprite sprite = null, bool raycast = false)
        {
            rt.gameObject.AddComponent<CanvasRenderer>();
            Image image = rt.gameObject.AddComponent<Image>();
            image.sprite = sprite;
            image.color = colour;
            image.raycastTarget = raycast;
            if (sprite != null && sprite.border != Vector4.zero)
            {
                image.type = UnityEngine.UI.Image.Type.Sliced;
            }
            return image;
        }

        /// <summary>A rounded panel (the glyph painter's 9-slice).</summary>
        public static Image Panel(RectTransform rt, Color colour, bool raycast = false)
        {
            return Image(rt, colour, UiGlyphs.Rounded, raycast);
        }

        public static Image Icon(Transform parent, string name, Sprite sprite, Color tint, float x, float y, float size)
        {
            RectTransform rt = Rect(parent, name);
            Place(rt, x, y, size, size);
            Image image = Image(rt, tint, sprite);
            image.preserveAspect = true;
            return image;
        }

        /// <summary>
        /// A label (rich text off). Vertical centring is on the font's line box, never on the glyphs' own bounds: a
        /// Midline alignment is turned into its line-box twin, since with Midline a text with descenders ("Story traits")
        /// sits higher than one without, so neighbouring labels do not share a baseline.
        /// </summary>
        public static LocText Text(Transform parent, string name, string text, TextStyleSetting style,
            TextAlignmentOptions align = TextAlignmentOptions.Left, bool wrap = false)
        {
            RectTransform rt = Rect(parent, name);
            rt.gameObject.AddComponent<CanvasRenderer>();
            LocText label = PUIElements.AddLocText(rt.gameObject, style);
            label.alignment = LineAligned(align);
            label.raycastTarget = false;
            label.textWrappingMode = wrap ? TextWrappingModes.Normal : TextWrappingModes.NoWrap;
            label.overflowMode = wrap ? TextOverflowModes.Overflow : TextOverflowModes.Ellipsis;
            label.richText = false;
            label.SetText(text ?? string.Empty);
            return label;
        }

        private static TextAlignmentOptions LineAligned(TextAlignmentOptions align)
        {
            switch (align)
            {
                case TextAlignmentOptions.MidlineLeft: return TextAlignmentOptions.Left;
                case TextAlignmentOptions.Midline: return TextAlignmentOptions.Center;
                case TextAlignmentOptions.MidlineRight: return TextAlignmentOptions.Right;
                case TextAlignmentOptions.MidlineJustified: return TextAlignmentOptions.Justified;
                default: return align;
            }
        }

        public static void SetText(LocText label, string text)
        {
            text = text ?? string.Empty;
            if (label != null && label.text != text)
            {
                label.SetText(text);
            }
        }

        /// <summary>Sets the game's tooltip; an empty text clears an existing one.</summary>
        public static void Tip(GameObject go, string text)
        {
            if (go == null)
            {
                return;
            }
            ToolTip existing = go.GetComponent<ToolTip>();
            if (string.IsNullOrEmpty(text))
            {
                if (existing != null)
                {
                    existing.ClearMultiStringTooltip();
                }
                return;
            }
            if (existing != null)
            {
                existing.SetSimpleTooltip(text);
                return;
            }
            PUIElements.SetToolTip(go, text);
        }

        /// <summary>A thin horizontal or vertical rule.</summary>
        public static Image Rule(Transform parent, string name, float x, float y, float w, float h, Color colour)
        {
            RectTransform rt = Rect(parent, name);
            Place(rt, x, y, w, h);
            return Image(rt, colour);
        }

        public static void DestroyChildren(Transform parent)
        {
            for (int i = parent.childCount - 1; i >= 0; i--)
            {
                GameObject child = parent.GetChild(i).gameObject;
                child.SetActive(false);
                UnityEngine.Object.Destroy(child);
            }
        }

        public static void Destroy(Transform t)
        {
            if (t != null)
            {
                t.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(t.gameObject);
            }
        }

        /// <summary>Plays the game's UI click; silent if the sound is missing.</summary>
        public static void Click()
        {
            try
            {
                string sound = GlobalAssets.GetSound("HUD_Click");
                if (sound != null)
                {
                    KMonoBehaviour.PlaySound(sound);
                }
            }
            catch (Exception)
            {
                // Sound is decoration only.
            }
        }

        /// <summary>Focuses a text field, optionally with its whole text selected.</summary>
        public static void Focus(TMP_InputField field, bool selectAll)
        {
            if (field == null)
            {
                return;
            }
            try
            {
                field.Select();
                field.ActivateInputField();
                if (selectAll)
                {
                    field.selectionAnchorPosition = 0;
                    field.selectionFocusPosition = field.text.Length;
                }
            }
            catch (Exception e)
            {
                Log.WarnOnce("Ui.Focus", e);
            }
        }

        /// <summary>Screen point to a RectTransform's local point (overlay canvas: no camera).</summary>
        public static Vector2 Local(RectTransform rt, Vector2 screen)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle(rt, screen, null, out Vector2 local);
            return local;
        }

        public static bool Contains(RectTransform rt, Vector2 screen)
        {
            return rt != null && rt.gameObject.activeInHierarchy && RectTransformUtility.RectangleContainsScreenPoint(rt, screen, null);
        }
    }
}
