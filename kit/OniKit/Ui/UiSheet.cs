using System.Collections.Generic;
using UnityEngine;

namespace OniKit.Ui
{
    /// <summary>
    /// A modal sheet: the game's dimming veil over everything, a window with a pink title bar (no ✕: every sheet has
    /// Cancel or Back in its footer, and Esc), a body filled by the caller, a footer with buttons from the left (reset,
    /// destructive, Back) and from the right (Cancel, then the pink primary) and one line of message between them.
    /// The owner fills it: <see cref="Open"/> or <see cref="Begin"/>, fill <see cref="Body"/>, <see cref="Finish"/>, then
    /// <see cref="FooterButton"/>. <see cref="Escape"/> and <see cref="Outside"/> (a click on the veil) are the owner's.
    /// </summary>
    internal sealed class UiSheet : MonoBehaviour
    {
        public const float TitleH = 28f;
        public const float FootH = 46f;
        public const float Pad = 14f;
        private const float ButtonH = 30f;
        private const int ButtonFont = 13;
        private RectTransform space;
        private bool staged;
        private RectTransform window;
        private LocText title;
        private LocText subtitle;
        private LocText message;
        private float leftCursor;
        private float rightCursor;
        private float height;
        public System.Action Escape;
        public System.Action Outside;

        public RectTransform Body { get; private set; }

        public RectTransform Footer { get; private set; }

        public float Width { get; private set; }

        public float BodyWidth => Width - 2f * Pad;

        public string TitleText => title != null ? title.text : null;

        public bool IsOpen => gameObject.activeSelf;

        public string Message => message != null ? message.text : null;

        /// <summary>Footer buttons by label, for tests.</summary>
        public readonly Dictionary<string, UiButton> Buttons = new Dictionary<string, UiButton>();

        /// <param name="staged">The sheet lives in its own <see cref="UiStage"/>; else it is centred in <paramref name="parent"/>.</param>
        public static UiSheet Create(RectTransform parent, string name, bool staged)
        {
            RectTransform rt = UiKit.Fill(parent, name);
            UiKit.Image(rt, UiPalette.Veil, null, true);
            UiSheet sheet = rt.gameObject.AddComponent<UiSheet>();
            rt.gameObject.AddComponent<UiPointer>().Click = e =>
            {
                if (e.pointerPressRaycast.gameObject == rt.gameObject || e.pointerCurrentRaycast.gameObject == rt.gameObject)
                {
                    sheet.Outside?.Invoke();
                }
            };
            sheet.staged = staged;
            sheet.space = staged ? UiStage.Create(rt, "Stage") : rt;
            sheet.window = UiKit.Rect(sheet.space, "Window");
            UiKit.Panel(sheet.window, UiPalette.Border, true);
            RectTransform inner = UiKit.Fill(sheet.window, "Inner", 1f, 1f, 1f, 1f);
            UiKit.Panel(inner, UiPalette.Win, true);
            RectTransform bar = UiKit.Rect(inner, "Title");
            bar.anchorMin = new Vector2(0f, 1f);
            bar.anchorMax = new Vector2(1f, 1f);
            bar.pivot = new Vector2(0f, 1f);
            bar.offsetMin = new Vector2(0f, -TitleH);
            bar.offsetMax = Vector2.zero;
            UiKit.Image(bar, UiPalette.Pink);
            sheet.title = UiKit.Text(bar, "Text", "", UiText.Head(15, UiPalette.Text, true));
            sheet.subtitle = UiKit.Text(bar, "Sub", "", UiText.Body(12, UiPalette.Text));
            sheet.Body = UiKit.Rect(inner, "Body");
            // The footer's background is a sibling, so clearing the footer's buttons never removes it.
            RectTransform footBack = UiKit.Rect(inner, "FooterBack");
            footBack.anchorMin = Vector2.zero;
            footBack.anchorMax = new Vector2(1f, 0f);
            footBack.pivot = Vector2.zero;
            footBack.offsetMin = Vector2.zero;
            footBack.offsetMax = new Vector2(0f, FootH);
            UiKit.Image(footBack, UiPalette.Footer);
            RectTransform footRule = UiKit.Rect(footBack, "Rule");
            footRule.anchorMin = new Vector2(0f, 1f);
            footRule.anchorMax = Vector2.one;
            footRule.pivot = new Vector2(0f, 1f);
            footRule.offsetMin = new Vector2(0f, -1f);
            footRule.offsetMax = Vector2.zero;
            UiKit.Image(footRule, UiPalette.Border);
            sheet.Footer = UiKit.Rect(inner, "Footer");
            sheet.Footer.anchorMin = Vector2.zero;
            sheet.Footer.anchorMax = new Vector2(1f, 0f);
            sheet.Footer.pivot = Vector2.zero;
            sheet.Footer.offsetMin = Vector2.zero;
            sheet.Footer.offsetMax = new Vector2(0f, FootH);
            rt.gameObject.SetActive(false);
            return sheet;
        }

        public void Refit()
        {
            if (staged)
            {
                UiStage.Fit(space);
            }
            Place();
        }

        public void Open(string titleText, float width, string subtitleText = null)
        {
            gameObject.SetActive(true);
            transform.SetAsLastSibling();
            Begin(titleText, width, subtitleText);
        }

        /// <summary>Starts a new content: title (and a plain subtitle after it), width, empty body and footer.</summary>
        public void Begin(string titleText, float width, string subtitleText = null)
        {
            Width = width;
            UiKit.SetText(title, (titleText ?? "").ToUpperInvariant());
            float tw = UiText.Width(title);
            UiKit.Place(title.rectTransform, 12f, 0f, Mathf.Min(tw, width - 24f), TitleH);
            UiKit.SetText(subtitle, subtitleText ?? string.Empty);
            UiKit.Place(subtitle.rectTransform, 12f + tw + 8f, 0f, Mathf.Max(0f, width - 12f - tw - 8f - 12f), TitleH);
            UiKit.DestroyChildren(Body);
            UiKit.DestroyChildren(Footer);
            Buttons.Clear();
            message = null;
            leftCursor = Pad;
            rightCursor = Pad;
        }

        public void Close()
        {
            UiKit.DestroyChildren(Body);
            UiKit.DestroyChildren(Footer);
            Buttons.Clear();
            Escape = null;
            Outside = null;
            gameObject.SetActive(false);
        }

        /// <summary>Sizes and centres the window around a body of this height.</summary>
        public void Finish(float bodyHeight)
        {
            height = TitleH + Pad + bodyHeight + 10f + FootH;
            UiKit.Place(Body, Pad, TitleH + Pad, Width - 2f * Pad - 2f, bodyHeight);
            Place();
        }

        private void Place()
        {
            if (height <= 0f)
            {
                return;
            }
            Rect r = space.rect;
            UiKit.Place(window, (r.width - Width) / 2f, Mathf.Max(8f, (r.height - height) / 2f), Width, height);
        }

        /// <summary>A footer button sized to its label; left ones go from the left, the others from the right, in call order.</summary>
        public UiButton FooterButton(string label, UiButtonKind kind, System.Action onClick, bool left, string tooltip = null, Sprite icon = null)
        {
            float w = UiButton.WidthFor(label, ButtonFont, 72f, icon != null);
            float x = left ? leftCursor : Width - 2f - rightCursor - w;
            UiButton button = UiButton.Create(Footer, label, label, icon, x, (FootH - ButtonH) / 2f, w, ButtonH, onClick, tooltip, kind, ButtonFont);
            if (left)
            {
                leftCursor += w + 8f;
            }
            else
            {
                rightCursor += w + 8f;
            }
            Buttons[label] = button;
            return button;
        }

        /// <summary>One plain line between the footer's buttons (reserved space: never moves anything).</summary>
        public void SetMessage(string text)
        {
            if (message == null)
            {
                message = UiKit.Text(Footer, "Message", "", UiText.Body(12, UiPalette.Soft));
                UiKit.Place(message.rectTransform, leftCursor, 0f, Mathf.Max(40f, Width - leftCursor - rightCursor - 8f), FootH);
            }
            UiKit.SetText(message, text ?? string.Empty);
            UiKit.Tip(message.gameObject, text);
        }
    }
}
