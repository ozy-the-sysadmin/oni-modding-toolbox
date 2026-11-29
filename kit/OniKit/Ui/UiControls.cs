using System;
using System.Collections.Generic;
using TMPro;
using OniKit.Ui;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace OniKit.Ui
{
    /// <summary>
    /// The one bare inline-icon style: a 14-unit icon in a 22-unit hit area, no box at rest; white on a
    /// faint tile on hover, pink while pressed, faint when disabled. Hidden until its row is hovered when <see cref="HoverOnly"/>.
    /// </summary>
    internal sealed class UiInline : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler, IPointerClickHandler
    {
        public Image Tile;
        public Image IconImage;
        public System.Action OnClick;
        public Color Rest = UiPalette.Dim;
        public Color HoverColour = Color.white;
        private bool hover;
        private bool pressed;
        private bool disabled;

        public bool Disabled
        {
            get => disabled;
            set
            {
                disabled = value;
                Refresh();
            }
        }

        public void Refresh()
        {
            if (Tile != null)
            {
                Tile.color = hover && !disabled ? UiPalette.InlineHover : Color.clear;
            }
            if (IconImage != null)
            {
                IconImage.color = disabled ? UiPalette.WithAlpha(Rest, 0.3f) : pressed ? UiPalette.PinkActive : hover ? HoverColour : Rest;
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
            pressed = e.button == PointerEventData.InputButton.Left;
            Refresh();
        }

        public void OnPointerUp(PointerEventData e)
        {
            pressed = false;
            Refresh();
        }

        public void OnPointerClick(PointerEventData e)
        {
            if (disabled || e.button != PointerEventData.InputButton.Left)
            {
                return;
            }
            try
            {
                UiKit.Click();
                OnClick?.Invoke();
            }
            catch (Exception ex)
            {
                Log.WarnOnce("Ui.Inline", ex);
            }
        }

        public void Press()
        {
            if (!disabled)
            {
                OnClick?.Invoke();
            }
        }

        public static UiInline Create(Transform parent, string name, Sprite icon, float x, float y, System.Action onClick, string tooltip, float size = 22f, float iconSize = 14f)
        {
            RectTransform rt = UiKit.Rect(parent, name);
            UiKit.Place(rt, x, y, size, size);
            UiInline inline = rt.gameObject.AddComponent<UiInline>();
            inline.Tile = UiKit.Image(rt, Color.clear, UiGlyphs.Rounded, true);
            inline.IconImage = UiKit.Icon(rt, "Icon", icon, UiPalette.Dim, (size - iconSize) / 2f, (size - iconSize) / 2f, iconSize);
            inline.OnClick = onClick;
            UiKit.Tip(rt.gameObject, tooltip);
            inline.Refresh();
            return inline;
        }

        /// <summary>The round "?" of a help popover: no tooltip (pointing at it shows the explanation itself).</summary>
        public static UiInline Help(Transform parent, float x, float y, System.Action onClick, System.Action<bool> hovered)
        {
            UiInline inline = Create(parent, "Help", UiGlyphs.Question, x, y, onClick, null, 20f, 15f);
            inline.gameObject.AddComponent<UiPointer>().Hovered = hovered;
            return inline;
        }
    }

    /// <summary>
    /// The one slider design: thin track, one fill, a round handle, ticks for few discrete steps, notches
    /// under the track for marked values (the asteroid's own). Pointer down anywhere jumps there and keeps dragging;
    /// snapping to the steps. Its size never changes; the owner shows the value in a fixed column.
    /// </summary>
    internal sealed class UiSlider : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler, IBeginDragHandler, IEndDragHandler,
        IPointerEnterHandler, IPointerExitHandler
    {
        private RectTransform rail;
        private RectTransform fill;
        private RectTransform knob;
        private Image knobImage;
        private int steps = 2;
        private int value;
        private bool dragging;
        private bool hover;
        private int startValue;

        /// <summary>Live while dragging and on clicks.</summary>
        public System.Action<int> Changed;

        /// <summary>When the pointer is released (or a click); with the value at press time.</summary>
        public System.Action<int, int> Committed;

        public int Value => value;

        public int Steps => steps;

        public static UiSlider Create(Transform parent, float x, float y, float w, int steps, int value, IList<int> notches = null, bool ticks = false, IList<int> marks = null)
        {
            RectTransform rt = UiKit.Rect(parent, "Slider");
            UiKit.Place(rt, x, y, w, 20f);
            UiKit.Image(rt, Color.clear, null, true);
            UiSlider s = rt.gameObject.AddComponent<UiSlider>();
            s.steps = Math.Max(2, steps);
            RectTransform rail = UiKit.Rect(rt, "Rail");
            UiKit.Place(rail, 7f, 8f, w - 14f, 4f);
            UiKit.Image(rail, UiPalette.Track, UiGlyphs.Pill);
            s.rail = rail;
            RectTransform fill = UiKit.Rect(rail, "Fill");
            UiKit.Place(fill, 0f, 0f, 0f, 4f);
            UiKit.Image(fill, UiPalette.Fill, UiGlyphs.Pill);
            s.fill = fill;
            float railW = w - 14f;
            if (ticks && s.steps <= 13)
            {
                for (int i = 1; i < s.steps - 1; i++)
                {
                    UiKit.Rule(rail, "Tick", railW * i / (s.steps - 1) - 0.5f, 0f, 1f, 4f, UiPalette.Shade);
                }
            }
            if (marks != null)
            {
                foreach (int m in marks)
                {
                    if (m >= 0 && m < s.steps)
                    {
                        UiKit.Rule(rail, "Mark", railW * m / (s.steps - 1) - 0.5f, -3f, 1f, 10f, UiPalette.Notch);
                    }
                }
            }
            if (notches != null)
            {
                foreach (int n in notches)
                {
                    if (n >= 0 && n < s.steps)
                    {
                        RectTransform notch = UiKit.Rect(rt, "Notch");
                        UiKit.Place(notch, 7f + railW * n / (s.steps - 1) - 2.5f, 15f, 5f, 4f);
                        UiKit.Image(notch, UiPalette.Notch, UiGlyphs.ChevronDown).preserveAspect = false;
                        notch.localRotation = Quaternion.Euler(0f, 0f, 180f);
                    }
                }
            }
            RectTransform knob = UiKit.Rect(rt, "Knob");
            UiKit.Place(knob, 0f, 3f, 14f, 14f);
            s.knobImage = UiKit.Image(knob, UiPalette.Knob, UiGlyphs.Dot);
            s.knob = knob;
            s.SetValue(value);
            return s;
        }

        public void SetValue(int v)
        {
            value = Mathf.Clamp(v, 0, steps - 1);
            float railW = rail.sizeDelta.x;
            float t = value / (float)(steps - 1);
            fill.sizeDelta = new Vector2(railW * t, 4f);
            knob.anchoredPosition = new Vector2(railW * t, -3f);
        }

        private void Refresh()
        {
            knobImage.color = dragging || hover ? Color.white : UiPalette.Knob;
            float k = dragging ? 1.15f : 1f;
            knob.localScale = new Vector3(k, k, 1f);
        }

        private int FromPointer(PointerEventData e)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle(rail, e.position, e.pressEventCamera ?? e.enterEventCamera, out Vector2 local);
            float t = Mathf.Clamp01((local.x - rail.rect.xMin) / Mathf.Max(1f, rail.rect.width));
            return Mathf.RoundToInt(t * (steps - 1));
        }

        private void Move(int v)
        {
            if (v != value)
            {
                SetValue(v);
                try
                {
                    Changed?.Invoke(value);
                }
                catch (Exception ex)
                {
                    Log.WarnOnce("Ui.Slider", ex);
                }
            }
        }

        /// <summary>Test entry: sets the value as a drag would and commits.</summary>
        public void Drag(int v)
        {
            int before = value;
            Move(Mathf.Clamp(v, 0, steps - 1));
            Committed?.Invoke(before, value);
        }

        public void OnPointerDown(PointerEventData e)
        {
            if (e.button != PointerEventData.InputButton.Left)
            {
                return;
            }
            startValue = value;
            dragging = true;
            Refresh();
            Move(FromPointer(e));
        }

        public void OnBeginDrag(PointerEventData e)
        {
        }

        public void OnDrag(PointerEventData e)
        {
            if (dragging)
            {
                Move(FromPointer(e));
            }
        }

        public void OnEndDrag(PointerEventData e)
        {
        }

        public void OnPointerUp(PointerEventData e)
        {
            if (!dragging)
            {
                return;
            }
            dragging = false;
            Refresh();
            try
            {
                Committed?.Invoke(startValue, value);
            }
            catch (Exception ex)
            {
                Log.WarnOnce("Ui.SliderCommit", ex);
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
            Refresh();
        }
    }

    /// <summary>A segmented choice: light neutral for the selected segment (pink stays the one primary action).</summary>
    internal sealed class UiSegments : MonoBehaviour
    {
        private readonly List<UiButton> buttons = new List<UiButton>();
        private readonly List<LocText> labels = new List<LocText>();
        private int selected = -1;
        public System.Action<int> Changed;

        public int Selected => selected;

        public float Width { get; private set; }

        /// <param name="maxWidth">When above 0, the padding (then the font, down to 8 px) shrinks so the whole control fits.</param>
        public static UiSegments Create(Transform parent, float x, float y, float h, string[] options, int selected, string[] tooltips = null, int fontSize = 12,
            float maxWidth = 0f)
        {
            RectTransform rt = UiKit.Rect(parent, "Segments");
            UiSegments seg = rt.gameObject.AddComponent<UiSegments>();
            float pad = 18f;
            if (maxWidth > 0f)
            {
                float gaps = options.Length - 1;
                while (true)
                {
                    float text = 0f;
                    foreach (string option in options)
                    {
                        text += UiText.Width(option, UiText.Body(fontSize, UiPalette.Text));
                    }
                    pad = Mathf.Min(18f, (maxWidth - gaps - text) / options.Length);
                    if (pad >= 6f || fontSize <= 8)
                    {
                        pad = Mathf.Max(pad, 2f);
                        break;
                    }
                    fontSize--;
                }
            }
            float cx = 0f;
            for (int i = 0; i < options.Length; i++)
            {
                RectTransform b = UiKit.Rect(rt, "Seg" + i);
                LocText label = UiKit.Text(b, "Label", options[i], UiText.Body(fontSize, UiPalette.Text), TextAlignmentOptions.Center);
                float w = UiText.Width(label) + pad;
                UiKit.Place(b, cx, 0f, w, h);
                UiKit.Stretch(label.rectTransform);
                Image back = UiKit.Image(b, UiPalette.SegOff, UiGlyphs.Rounded, true);
                b.SetAsFirstSibling();
                label.transform.SetAsLastSibling();
                UiButton button = b.gameObject.AddComponent<UiButton>();
                button.Background = back;
                button.Kind = UiButtonKind.Flat;
                int index = i;
                button.OnClick = () => seg.Click(index);
                if (tooltips != null && i < tooltips.Length)
                {
                    UiKit.Tip(b.gameObject, tooltips[i]);
                }
                seg.buttons.Add(button);
                seg.labels.Add(label);
                cx += w + 1f;
            }
            seg.Width = cx - 1f;
            UiKit.Place(rt, x, y, seg.Width, h);
            seg.Select(selected);
            return seg;
        }

        public void Select(int index)
        {
            selected = index;
            for (int i = 0; i < buttons.Count; i++)
            {
                bool on = i == index;
                buttons[i].Kind = UiButtonKind.Blue;
                buttons[i].enabled = true;
                buttons[i].Refresh();
                if (on)
                {
                    buttons[i].Background.color = UiPalette.SegOn;
                }
                labels[i].color = on ? UiPalette.SegOnText : UiPalette.Text;
                buttons[i].enabled = !on;
            }
        }

        public void SetDisabled(int index, bool disabled)
        {
            if (index >= 0 && index < buttons.Count)
            {
                buttons[index].Disabled = disabled;
                labels[index].alpha = disabled ? 0.4f : 1f;
            }
        }

        public void Click(int index)
        {
            if (index == selected || index < 0 || index >= buttons.Count || buttons[index].Disabled)
            {
                return;
            }
            Select(index);
            try
            {
                Changed?.Invoke(index);
            }
            catch (Exception ex)
            {
                Log.WarnOnce("Ui.Segments", ex);
            }
        }
    }
}
