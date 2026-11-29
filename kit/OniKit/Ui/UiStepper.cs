using System;
using TMPro;
using UnityEngine;

namespace OniKit.Ui
{
    /// <summary>
    /// A − n + stepper: − and + step once on press and repeat while held (<see cref="UiRepeat"/>), a click on the number
    /// types it (Enter or a click away keeps it, Esc reverts). The number moves in place while a button is held; the
    /// owner hears once, when the press ends or the typed number is kept, so it may rebuild its view then.
    /// </summary>
    internal sealed class UiStepper : MonoBehaviour
    {
        private UiButton minus;
        private UiButton plus;
        private LocText label;
        private UiField field;
        private int value;
        private int committed;
        private int min;
        private int max;
        private System.Action<int> changed;

        public int Value => value;

        /// <summary>A − or + button: one step on press, repeating while held; <paramref name="step"/> returns false at a bound.</summary>
        public static UiButton Button(Transform parent, string name, Sprite glyph, Func<bool> step, float x = 0f, float y = 0f, float size = 24f,
            string tooltip = null)
        {
            UiButton b = UiButton.Create(parent, name, null, glyph, x, y, size, size, null, tooltip);
            UiRepeat repeat = b.gameObject.AddComponent<UiRepeat>();
            repeat.Step = step;
            repeat.CanStep = () => !b.Disabled;
            return b;
        }

        /// <summary>− n + at (x, y): two 18-unit buttons around a 26-unit number, 22 units high.</summary>
        public static UiStepper Create(Transform parent, float x, float y, int value, System.Action<int> changed, int min = 0, int max = 999,
            string lessTip = null, string moreTip = null)
        {
            RectTransform rt = UiKit.Rect(parent, "Stepper");
            UiKit.Place(rt, x, y, 62f, 22f);
            UiStepper s = rt.gameObject.AddComponent<UiStepper>();
            s.value = s.committed = Mathf.Clamp(value, min, max);
            s.min = min;
            s.max = max;
            s.changed = changed;
            s.minus = Button(rt, "Minus", UiGlyphs.Minus, () => s.Step(-1), 0f, 2f, 18f, lessTip);
            s.plus = Button(rt, "Plus", UiGlyphs.Plus, () => s.Step(1), 44f, 2f, 18f, moreTip);
            s.minus.GetComponent<UiRepeat>().Released = s.Commit;
            s.plus.GetComponent<UiRepeat>().Released = s.Commit;
            RectTransform box = UiKit.Rect(rt, "Value");
            UiKit.Place(box, 18f, 0f, 26f, 22f);
            UnityEngine.UI.Image back = UiKit.Panel(box, Color.clear, true);
            UiPointer pointer = box.gameObject.AddComponent<UiPointer>();
            pointer.Hovered = over => back.color = over ? UiPalette.InlineHover : Color.clear;
            pointer.Clicked = () => s.field.Begin(s.value.ToString());
            s.label = UiKit.Text(box, "Text", "", UiText.Body(13, UiPalette.Text, true), TextAlignmentOptions.Center);
            UiKit.Stretch(s.label.rectTransform);
            s.field = UiField.Create(rt, "", UiText.Body(13, UiPalette.Text, true), 14f, -2f, 34f, 26f, true, 4, TextAlignmentOptions.Center);
            s.field.Committed = text =>
            {
                if (int.TryParse(text, out int typed))
                {
                    s.value = Mathf.Clamp(typed, s.min, s.max);
                }
                s.Show();
                s.Commit();
            };
            s.field.Cancelled = s.Show;
            s.Show();
            return s;
        }

        private bool Step(int delta)
        {
            int next = value + delta;
            if (next < min || next > max)
            {
                return false;
            }
            value = next;
            Show();
            return true;
        }

        private void Show()
        {
            UiKit.SetText(label, value.ToString());
            minus.Disabled = value <= min;
            plus.Disabled = value >= max;
        }

        private void Commit()
        {
            if (value == committed)
            {
                return;
            }
            committed = value;
            changed?.Invoke(value);
        }

        /// <summary>Test entry: a short press on − (negative) or + (positive), then release.</summary>
        public bool Press(int delta)
        {
            bool moved = Step(Math.Sign(delta));
            Commit();
            return moved;
        }
    }
}
