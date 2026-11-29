using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace OniKit.Ui
{
    /// <summary>Button looks: pink = the single primary action of a view, blue-grey = neutral, red = reset or destructive,
    /// flat = a row or link with no box at rest, dashed = an empty slot to fill.</summary>
    internal enum UiButtonKind
    {
        Blue,
        Pink,
        Red,
        Flat,
        Dashed,
    }

    /// <summary>
    /// The one button: a rounded box in the game's button colours with hover, press, on, dim and disabled looks; its label in
    /// the game's heading font, an optional icon beside it, the two centred together. Click on the left button (with the
    /// game's click sound). No per-frame work.
    /// </summary>
    internal sealed class UiButton : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler, IPointerClickHandler
    {
        private const float DisabledAlpha = 0.4f;
        private const float DimAlpha = 0.55f;
        public Image Background;
        public Image IconImage;
        public LocText Label;
        public System.Action OnClick;
        public UiButtonKind Kind;
        public Color IconTint = Color.white;

        /// <summary>The background while <see cref="On"/>.</summary>
        public Color OnColour = UiPalette.Selected;

        /// <summary>The background of a flat button under the pointer (clear for a link that only lights its text).</summary>
        public Color FlatHover = UiPalette.FlatHover;
        private bool hover;
        private bool pressed;
        private bool on;
        private bool disabled;
        private bool dim;

        /// <summary>
        /// A button. <paramref name="inText"/>: a button that reads as part of the text around it (a value to pick, a link):
        /// the body font, icon and label from the left.
        /// </summary>
        public static UiButton Create(Transform parent, string name, string label, Sprite icon, float x, float y, float w, float h,
            System.Action onClick, string tooltip = null, UiButtonKind kind = UiButtonKind.Blue, int fontSize = 13, bool inText = false)
        {
            RectTransform rt = UiKit.Rect(parent, name);
            UiKit.Place(rt, x, y, w, h);
            Image back = UiKit.Image(rt, kind == UiButtonKind.Dashed ? Color.clear : UiPalette.Blue, UiGlyphs.Rounded, true);
            if (kind == UiButtonKind.Dashed)
            {
                UiKit.Image(UiKit.Fill(rt, "Dash"), UiPalette.Faint, UiGlyphs.Dashed);
            }
            UiButton button = rt.gameObject.AddComponent<UiButton>();
            button.Background = back;
            button.Kind = kind;
            button.OnClick = onClick;
            float iconSize = Mathf.Min(h - 8f, 16f);
            LocText text = null;
            float textW = 0f;
            if (!string.IsNullOrEmpty(label))
            {
                text = UiKit.Text(rt, "Label", label, LabelStyle(fontSize, inText, kind == UiButtonKind.Dashed ? UiPalette.Dim : UiPalette.Text),
                    TextAlignmentOptions.Center);
                // A label longer than its button (translations run longer) shrinks to 70 % before it is cut. The range comes
                // from fontSize, not from the label: under an inactive parent the style is not applied yet.
                text.fontSizeMax = fontSize;
                text.fontSizeMin = Mathf.Max(8f, Mathf.Floor(fontSize * 0.7f));
                text.enableAutoSizing = true;
                textW = UiText.Width(text);
                button.Label = text;
            }
            if (icon != null)
            {
                float room = w - 8f;
                float group = iconSize + (text != null ? 6f + textW : 0f);
                float ix = text == null ? (w - iconSize) / 2f : inText || group > room ? 6f : (w - group) / 2f;
                button.IconImage = UiKit.Icon(rt, "Icon", icon, Color.white, ix, (h - iconSize) / 2f, iconSize);
                if (text != null)
                {
                    float tx = ix + iconSize + 6f;
                    text.alignment = TextAlignmentOptions.Left;
                    UiKit.Place(text.rectTransform, tx, 0f, Mathf.Max(8f, w - tx - 4f), h);
                }
            }
            else if (text != null)
            {
                if (inText)
                {
                    text.alignment = TextAlignmentOptions.Left;
                    UiKit.Stretch(text.rectTransform, 6f, 0f, 4f, 0f);
                }
                else
                {
                    UiKit.Stretch(text.rectTransform, 4f, 0f, 4f, 0f);
                }
            }
            UiKit.Tip(rt.gameObject, tooltip);
            button.Refresh();
            return button;
        }

        /// <summary>The style of a button label: the game's heading font, or the body font for a button inside text.</summary>
        public static TextStyleSetting LabelStyle(int fontSize, bool inText = false, Color? colour = null)
        {
            Color c = colour ?? UiPalette.Text;
            return inText ? UiText.Body(fontSize, c) : UiText.Head(fontSize, c);
        }

        /// <summary>The width a text button needs for its label (padding included), at least <paramref name="min"/>.</summary>
        public static float WidthFor(string label, int fontSize, float min = 72f, bool icon = false)
        {
            return Mathf.Max(min, UiText.Width(label, LabelStyle(fontSize)) + 28f + (icon ? 22f : 0f));
        }

        public bool On
        {
            get => on;
            set
            {
                if (on != value)
                {
                    on = value;
                    Refresh();
                }
            }
        }

        public bool Disabled
        {
            get => disabled;
            set
            {
                if (disabled != value)
                {
                    disabled = value;
                    Refresh();
                }
            }
        }

        /// <summary>Unselected-but-present look (a layer button in a partial selection).</summary>
        public bool Dim
        {
            get => dim;
            set
            {
                if (dim != value)
                {
                    dim = value;
                    Refresh();
                }
            }
        }

        public void SetLabel(string text)
        {
            if (Label != null)
            {
                UiKit.SetText(Label, text);
            }
        }

        public void SetTooltip(string text) => UiKit.Tip(gameObject, text);

        public void Refresh()
        {
            if (Background == null)
            {
                return;
            }
            Color c;
            switch (Kind)
            {
                case UiButtonKind.Pink:
                    c = on ? OnColour : pressed ? UiPalette.PinkActive : hover ? UiPalette.PinkHover : UiPalette.Pink;
                    break;
                case UiButtonKind.Red:
                    c = pressed ? UiPalette.RedActive : hover ? UiPalette.RedHover : UiPalette.Red;
                    break;
                case UiButtonKind.Flat:
                    c = on ? OnColour : pressed && FlatHover.a > 0f ? UiPalette.BlueHover : hover ? FlatHover : Color.clear;
                    break;
                case UiButtonKind.Dashed:
                    c = hover ? UiPalette.InlineHover : Color.clear;
                    break;
                default:
                    c = on ? OnColour : pressed ? UiPalette.BlueActive : hover ? UiPalette.BlueHover : dim ? UiPalette.BlueDim : UiPalette.Blue;
                    break;
            }
            if (disabled)
            {
                c = Kind == UiButtonKind.Flat || Kind == UiButtonKind.Dashed ? Color.clear : UiPalette.Disabled;
            }
            Background.color = c;
            float alpha = disabled ? DisabledAlpha : dim && !on ? DimAlpha : 1f;
            if (IconImage != null)
            {
                IconImage.color = UiPalette.WithAlpha(IconTint, IconTint.a * alpha);
            }
            if (Label != null)
            {
                Label.alpha = alpha;
            }
        }

        public void OnPointerEnter(PointerEventData e)
        {
            hover = true;
            Refresh();
        }

        public void OnPointerExit(PointerEventData e)
        {
            hover = false;
            pressed = false;
            Refresh();
        }

        public void OnPointerDown(PointerEventData e)
        {
            if (e.button == PointerEventData.InputButton.Left)
            {
                pressed = true;
                Refresh();
            }
        }

        public void OnPointerUp(PointerEventData e)
        {
            pressed = false;
            Refresh();
        }

        public void OnPointerClick(PointerEventData e)
        {
            if (disabled || e.button != PointerEventData.InputButton.Left || OnClick == null)
            {
                return;
            }
            UiKit.Click();
            Press();
        }

        /// <summary>The same as a left click, without the sound (also the test entry).</summary>
        public void Press()
        {
            if (disabled || OnClick == null)
            {
                return;
            }
            try
            {
                OnClick();
            }
            catch (Exception ex)
            {
                Log.WarnOnce("Ui.Button." + name, ex);
            }
        }
    }

    /// <summary>An on/off switch: a pill with a knob. Changes only on click (and <see cref="Toggle"/>).</summary>
    internal sealed class UiSwitch : MonoBehaviour, IPointerClickHandler
    {
        private Image track;
        private RectTransform knob;
        public System.Action<bool> Changed;
        private bool on;
        private bool disabled;

        public bool On
        {
            get => on;
            set
            {
                on = value;
                Refresh();
            }
        }

        public bool Disabled
        {
            get => disabled;
            set
            {
                disabled = value;
                Refresh();
            }
        }

        public static UiSwitch Create(Transform parent, float x, float y, bool on = false, System.Action<bool> changed = null, string tooltip = null)
        {
            RectTransform rt = UiKit.Rect(parent, "Switch");
            UiKit.Place(rt, x, y, 28f, 15f);
            UiSwitch sw = rt.gameObject.AddComponent<UiSwitch>();
            sw.track = UiKit.Image(rt, UiPalette.Track, UiGlyphs.Pill, true);
            RectTransform knob = UiKit.Rect(rt, "Knob");
            UiKit.Place(knob, 2f, 2f, 11f, 11f);
            UiKit.Image(knob, UiPalette.Knob, UiGlyphs.Dot);
            sw.knob = knob;
            sw.on = on;
            sw.Changed = changed;
            UiKit.Tip(rt.gameObject, tooltip);
            sw.Refresh();
            return sw;
        }

        private void Refresh()
        {
            if (track != null)
            {
                track.color = on ? UiPalette.Pink : UiPalette.Track;
                track.canvasRenderer.SetAlpha(disabled ? 0.45f : 1f);
            }
            if (knob != null)
            {
                knob.anchoredPosition = new Vector2(on ? 15f : 2f, -2f);
            }
        }

        public void Toggle()
        {
            if (disabled)
            {
                return;
            }
            on = !on;
            Refresh();
            try
            {
                Changed?.Invoke(on);
            }
            catch (Exception ex)
            {
                Log.WarnOnce("Ui.Switch", ex);
            }
        }

        public void OnPointerClick(PointerEventData e)
        {
            if (e.button == PointerEventData.InputButton.Left && !disabled)
            {
                UiKit.Click();
                Toggle();
            }
        }
    }
}
