using System;
using System.Collections.Generic;
using PeterHan.PLib.UI;
using TMPro;
using UnityEngine;

namespace OniKit.Ui
{
    /// <summary>
    /// Text styles derived once from PLib's copies of the game's fonts (heading font for titles and buttons, body font for
    /// the rest), text measuring through hidden probe labels, and plain-text helpers for game strings.
    /// </summary>
    internal static class UiText
    {
        private static readonly Dictionary<long, TextStyleSetting> styles = new Dictionary<long, TextStyleSetting>();
        private static readonly Dictionary<TextStyleSetting, Vector2> metrics = new Dictionary<TextStyleSetting, Vector2>();
        private static readonly Dictionary<TextStyleSetting, Dictionary<string, Vector2>> fallbackMetrics = new Dictionary<TextStyleSetting, Dictionary<string, Vector2>>();
        private static LocText widthProbe;
        private static LocText lineProbe;

        /// <summary>The game's heading font.</summary>
        public static TextStyleSetting Head(int size, Color colour, bool bold = false)
        {
            return Style(true, size, colour, bold);
        }

        /// <summary>The game's body font.</summary>
        public static TextStyleSetting Body(int size, Color colour, bool bold = false)
        {
            return Style(false, size, colour, bold);
        }

        private static TextStyleSetting Style(bool head, int size, Color colour, bool bold)
        {
            Color32 c = colour;
            long key = ((head ? 1L : 0L) << 50) | ((bold ? 1L : 0L) << 49) | ((long)size << 32) | ((long)c.r << 24) | ((long)c.g << 16) | ((long)c.b << 8) | c.a;
            if (!styles.TryGetValue(key, out TextStyleSetting style) || style == null)
            {
                TextStyleSetting root = head ? PUITuning.Fonts.UILightStyle : PUITuning.Fonts.TextLightStyle;
                style = root.DeriveStyle(size, colour, bold ? FontStyles.Bold : FontStyles.Normal);
                style.enableWordWrapping = false;
                styles[key] = style;
            }
            return style;
        }

        /// <summary>Width of a text in a style (one shared hidden label).</summary>
        public static float Width(string text, TextStyleSetting style)
        {
            if (widthProbe == null)
            {
                // Active but under no canvas: measured, never drawn.
                RectTransform rt = UiKit.Rect(null, "UiMeasure");
                UnityEngine.Object.DontDestroyOnLoad(rt.gameObject);
                widthProbe = UiKit.Text(rt, "Probe", "", style, TextAlignmentOptions.Left);
            }
            widthProbe.font = style.sdfFont;
            widthProbe.fontSize = style.fontSize;
            widthProbe.fontStyle = style.style;
            return Mathf.Ceil(widthProbe.GetPreferredValues(text ?? string.Empty).x) + 1f;
        }

        /// <summary>Width of a label's current text in its current style.</summary>
        public static float Width(LocText label)
        {
            return Mathf.Ceil(label.GetPreferredValues(label.text).x) + 1f;
        }

        /// <summary>Height a wrapping label needs at a width (forces a TMP layout pass; call on change only).</summary>
        public static float WrappedHeight(LocText label, float width)
        {
            Vector2 size = label.GetPreferredValues(label.text, width, 0f);
            return Mathf.Ceil(size.y) + 1f;
        }

        /// <summary>(ascent: top of the line box to the baseline, height of the line box) of one line in this style.</summary>
        public static Vector2 Metrics(TextStyleSetting style)
        {
            if (metrics.TryGetValue(style, out Vector2 m))
            {
                return m;
            }
            m = new Vector2(style.fontSize * 0.8f, style.fontSize * 1.25f);
            try
            {
                if (lineProbe == null)
                {
                    RectTransform rt = UiKit.Rect(null, "UiTextProbe");
                    UnityEngine.Object.DontDestroyOnLoad(rt.gameObject);
                    lineProbe = UiKit.Text(rt, "Probe", "", style, TextAlignmentOptions.TopLeft);
                    UiKit.Place(lineProbe.rectTransform, 0f, 0f, 2000f, 400f);
                }
                lineProbe.font = style.sdfFont;
                lineProbe.fontSize = style.fontSize;
                lineProbe.fontStyle = style.style;
                lineProbe.alignment = TextAlignmentOptions.TopLeft;
                lineProbe.SetText("Hg");
                lineProbe.ForceMeshUpdate(true, true);
                if (lineProbe.textInfo != null && lineProbe.textInfo.lineCount > 0)
                {
                    TMP_LineInfo line = lineProbe.textInfo.lineInfo[0];
                    // The probe's pivot is its top-left corner: local y 0 is the top of the rect.
                    m = new Vector2(-line.baseline, Mathf.Max(1f, -line.descender));
                }
            }
            catch (Exception e)
            {
                Log.WarnOnce("UiText.Metrics", e);
            }
            metrics[style] = m;
            return m;
        }

        /// <summary>
        /// <see cref="Metrics"/> for this text: a glyph the style's font lacks ("−" U+2212, "›", "·") comes from a fallback font
        /// whose ascender is taller, which moves a top-aligned first line down (measured 2.4 px at 1440p): such texts are
        /// probed with those glyphs, once per style and set of glyphs.
        /// </summary>
        public static Vector2 MetricsFor(TextStyleSetting style, string text)
        {
            Vector2 m = Metrics(style);
            TMP_FontAsset font = style.sdfFont;
            if (string.IsNullOrEmpty(text) || font == null)
            {
                return m;
            }
            string extra = null;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c > 127 && (extra == null || extra.IndexOf(c) < 0) && !font.HasCharacter(c))
                {
                    extra = extra == null ? c.ToString() : extra + c;
                }
            }
            if (extra == null)
            {
                return m;
            }
            if (!fallbackMetrics.TryGetValue(style, out Dictionary<string, Vector2> byGlyphs))
            {
                byGlyphs = new Dictionary<string, Vector2>();
                fallbackMetrics[style] = byGlyphs;
            }
            if (byGlyphs.TryGetValue(extra, out Vector2 f))
            {
                return f;
            }
            f = m;
            try
            {
                Metrics(style);   // makes sure the probe exists and carries this style
                lineProbe.font = font;
                lineProbe.fontSize = style.fontSize;
                lineProbe.fontStyle = style.style;
                lineProbe.SetText("Hg" + extra);
                lineProbe.ForceMeshUpdate(true, true);
                if (lineProbe.textInfo != null && lineProbe.textInfo.lineCount > 0)
                {
                    TMP_LineInfo line = lineProbe.textInfo.lineInfo[0];
                    f = new Vector2(-line.baseline, Mathf.Max(1f, -line.descender));
                }
            }
            catch (Exception e)
            {
                Log.WarnOnce("UiText.MetricsFor", e);
            }
            byGlyphs[extra] = f;
            return f;
        }

        /// <summary>
        /// The first sentence: up to the first ". ", "! " or "? " outside parentheses (not the one of "e.g. "), line
        /// breaks turned into spaces.
        /// </summary>
        public static string FirstSentence(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return string.Empty;
            }
            text = text.Replace('\n', ' ').Trim();
            int depth = 0;
            for (int i = 0; i < text.Length - 1; i++)
            {
                char c = text[i];
                if (c == '(')
                {
                    depth++;
                }
                else if (c == ')' && depth > 0)
                {
                    depth--;
                }
                else if (depth == 0 && (c == '.' || c == '!' || c == '?') && text[i + 1] == ' ' && !(i >= 2 && text[i - 1] == 'g' && text[i - 2] == '.'))
                {
                    return text.Substring(0, i + 1);
                }
            }
            return text;
        }

        /// <summary>Removes TMP/game markup from a game string (we draw text with rich text off).</summary>
        public static string Plain(string text)
        {
            if (string.IsNullOrEmpty(text) || text.IndexOf('<') < 0)
            {
                return text ?? string.Empty;
            }
            System.Text.StringBuilder sb = new System.Text.StringBuilder(text.Length);
            bool tag = false;
            foreach (char c in text)
            {
                if (c == '<')
                {
                    tag = true;
                }
                else if (c == '>')
                {
                    tag = false;
                }
                else if (!tag)
                {
                    sb.Append(c);
                }
            }
            return sb.ToString();
        }
    }
}
