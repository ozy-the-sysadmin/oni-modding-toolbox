using System;
using PeterHan.PLib.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace OniKit.Ui
{
    /// <summary>
    /// Text fields: <see cref="Plain"/> builds a plain one-line field (PLib's, so it is the game's input field); an instance
    /// is a field edited in place (a name, a number, a level): Enter or a click away commits, Esc reverts, the owner is
    /// told once per edit.
    /// </summary>
    internal sealed class UiField
    {
        public TMP_InputField Input;
        public System.Action<string> Committed;
        public System.Action Cancelled;
        private bool active;

        /// <summary>The frame an edit last ended (Esc ends the edit and must not also close the window that frame).</summary>
        public static int LastEndFrame = -1;

        public bool Active => active;

        /// <summary>
        /// A one-line field: its text and placeholder centred on the line box with a side inset, filling the field whatever
        /// its placed size (PLib sizes them for its own layout pass, which never runs here).
        /// </summary>
        public static TMP_InputField Plain(RectTransform parent, string text, string placeholder, int maxLength, float x, float y, float w, float h,
            string tooltip = null, TextAlignmentOptions align = TextAlignmentOptions.Left)
        {
            PTextField built = new PTextField("Field")
            {
                Text = text ?? string.Empty,
                PlaceholderText = placeholder,
                MaxLength = maxLength,
                MinWidth = 40,
                TextAlignment = align,
                TextStyle = UiText.Body(13, UiPalette.Text),
                PlaceholderStyle = UiText.Body(13, UiPalette.Faint),
                BackColor = UiPalette.Well,
                ToolTip = tooltip ?? string.Empty,
            };
            GameObject go = built.Build();
            RectTransform rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            UiKit.Place(rt, x, y, w, h);
            if (go.TryGetComponent(out Image border))
            {
                border.color = UiPalette.FieldBorder;
            }
            TMP_InputField field = go.GetComponent<TMP_InputField>();
            field.caretColor = Color.white;
            field.customCaretColor = true;
            RectTransform area = field.textViewport;
            if (area != null)
            {
                area.anchorMin = Vector2.zero;
                area.anchorMax = Vector2.one;
                area.offsetMin = new Vector2(1f, 1f);
                area.offsetMax = new Vector2(-1f, -1f);
            }
            foreach (TMP_Text t in new[] { field.textComponent, field.placeholder as TMP_Text })
            {
                if (t == null)
                {
                    continue;
                }
                RectTransform trt = t.rectTransform;
                trt.anchorMin = Vector2.zero;
                trt.anchorMax = Vector2.one;
                trt.offsetMin = Vector2.zero;
                trt.offsetMax = Vector2.zero;
                t.alignment = align;
                t.margin = new Vector4(6f, 0f, 6f, 0f);
            }
            return field;
        }

        /// <summary>A field edited in place, hidden until <see cref="Begin"/>, in <paramref name="style"/> with a pink border.</summary>
        public static UiField Create(RectTransform parent, string text, TextStyleSetting style, float x, float y, float w, float h, bool numeric = false,
            int maxLength = 24, TextAlignmentOptions align = TextAlignmentOptions.Left)
        {
            var field = new UiField
            {
                Input = Plain(parent, text ?? string.Empty, string.Empty, maxLength, x, y, w, h, null, align),
            };
            TMP_InputField input = field.Input;
            if (input.textComponent != null)
            {
                input.textComponent.font = style.sdfFont;
                input.textComponent.fontSize = style.fontSize;
                input.textComponent.fontStyle = style.style;
                input.textComponent.color = style.textColor;
                input.textComponent.margin = new Vector4(4f, 0f, 4f, 0f);
            }
            if (input.TryGetComponent(out Image border))
            {
                border.color = UiPalette.PinkActive;
            }
            if (numeric)
            {
                input.contentType = TMP_InputField.ContentType.IntegerNumber;
                input.characterValidation = TMP_InputField.CharacterValidation.Integer;
            }
            input.restoreOriginalTextOnEscape = true;
            input.onSubmit.AddListener(v => field.Finish(true));
            input.onEndEdit.AddListener(v => field.Finish(!input.wasCanceled));
            input.gameObject.SetActive(false);
            return field;
        }

        public void Begin(string text)
        {
            active = true;
            Input.gameObject.SetActive(true);
            Input.text = text ?? string.Empty;
            UiKit.Focus(Input, true);
        }

        /// <summary>Ends the edit: <paramref name="keep"/> commits the text, else it reverts.</summary>
        public void Finish(bool keep)
        {
            if (!active)
            {
                return;
            }
            active = false;
            LastEndFrame = Time.frameCount;
            string text = Input.text;
            if (Input.isFocused)
            {
                Input.DeactivateInputField();
            }
            Input.gameObject.SetActive(false);
            try
            {
                if (keep)
                {
                    Committed?.Invoke(text);
                }
                else
                {
                    Cancelled?.Invoke();
                }
            }
            catch (Exception e)
            {
                Log.WarnOnce("Ui.Field", e);
            }
        }
    }
}
