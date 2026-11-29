using System;
using System.Collections.Generic;
using PeterHan.PLib.UI;
using UnityEngine;

namespace OniKit.Ui
{
    /// <summary>
    /// Small white line icons and 9-sliced shapes drawn by our own code once (anti-aliased distance coverage), for what the
    /// game has no sprite for; where it has one (close, check, question mark, padlock) the game's is used and the drawing
    /// is only its fallback. Tinted by the Image colour. No art is copied from anywhere. Kept for the session (a few KB).
    /// Features draw their own glyphs through <see cref="Make"/> under names of their own.
    /// </summary>
    internal static class UiGlyphs
    {
        private const int Size = 32;
        private static readonly Dictionary<string, Sprite> sprites = new Dictionary<string, Sprite>();

        /// <summary>Paints coverage into a square mask; coordinates in a 16-unit box, y down (as an SVG viewBox).</summary>
        internal sealed class Painter
        {
            private readonly float[] alpha;
            private readonly int size;

            public Painter(int size)
            {
                this.size = size;
                alpha = new float[size * size];
            }

            private float K => size / 16f;

            public void Line(float x0, float y0, float x1, float y1, float width)
            {
                float k = K;
                Vector2 a = new Vector2(x0 * k, y0 * k);
                Vector2 b = new Vector2(x1 * k, y1 * k);
                float half = width * k / 2f;
                for (int py = 0; py < size; py++)
                {
                    for (int px = 0; px < size; px++)
                    {
                        Cover(px, py, Mathf.Clamp01(half + 0.5f - Distance(new Vector2(px + 0.5f, py + 0.5f), a, b)));
                    }
                }
            }

            public void Poly(float width, params float[] xy)
            {
                for (int i = 0; i + 3 < xy.Length; i += 2)
                {
                    Line(xy[i], xy[i + 1], xy[i + 2], xy[i + 3], width);
                }
            }

            public void Arc(float cx, float cy, float r, float fromDeg, float toDeg, float width)
            {
                int steps = 24;
                float prevX = 0f;
                float prevY = 0f;
                for (int i = 0; i <= steps; i++)
                {
                    float a = Mathf.Deg2Rad * Mathf.Lerp(fromDeg, toDeg, i / (float)steps);
                    float x = cx + r * Mathf.Cos(a);
                    float y = cy + r * Mathf.Sin(a);
                    if (i > 0)
                    {
                        Line(prevX, prevY, x, y, width);
                    }
                    prevX = x;
                    prevY = y;
                }
            }

            public void Disc(float cx, float cy, float r)
            {
                float k = K;
                Vector2 c = new Vector2(cx * k, cy * k);
                float rr = r * k;
                for (int py = 0; py < size; py++)
                {
                    for (int px = 0; px < size; px++)
                    {
                        Cover(px, py, Mathf.Clamp01(rr + 0.5f - Vector2.Distance(new Vector2(px + 0.5f, py + 0.5f), c)));
                    }
                }
            }

            public void Ring(float cx, float cy, float r, float width)
            {
                float k = K;
                Vector2 c = new Vector2(cx * k, cy * k);
                float rr = r * k;
                float half = width * k / 2f;
                for (int py = 0; py < size; py++)
                {
                    for (int px = 0; px < size; px++)
                    {
                        float d = Mathf.Abs(Vector2.Distance(new Vector2(px + 0.5f, py + 0.5f), c) - rr);
                        Cover(px, py, Mathf.Clamp01(half + 0.5f - d));
                    }
                }
            }

            public void Box(float x0, float y0, float x1, float y1)
            {
                float k = K;
                for (int py = 0; py < size; py++)
                {
                    for (int px = 0; px < size; px++)
                    {
                        float x = px + 0.5f;
                        float y = py + 0.5f;
                        float cx = Mathf.Clamp01(Mathf.Min(x - x0 * k + 0.5f, x1 * k - x + 0.5f));
                        float cy = Mathf.Clamp01(Mathf.Min(y - y0 * k + 0.5f, y1 * k - y + 0.5f));
                        Cover(px, py, cx * cy);
                    }
                }
            }

            public void Triangle(float x0, float y0, float x1, float y1, float x2, float y2)
            {
                float k = K;
                Vector2 a = new Vector2(x0 * k, y0 * k);
                Vector2 b = new Vector2(x1 * k, y1 * k);
                Vector2 c = new Vector2(x2 * k, y2 * k);
                for (int py = 0; py < size; py++)
                {
                    for (int px = 0; px < size; px++)
                    {
                        Vector2 p = new Vector2(px + 0.5f, py + 0.5f);
                        bool inside = Side(p, a, b) >= 0 == Side(p, b, c) >= 0 && Side(p, b, c) >= 0 == Side(p, c, a) >= 0;
                        float edge = Mathf.Min(Distance(p, a, b), Mathf.Min(Distance(p, b, c), Distance(p, c, a)));
                        Cover(px, py, inside ? Mathf.Clamp01(0.5f + edge) : Mathf.Clamp01(0.5f - edge));
                    }
                }
            }

            /// <summary>A filled convex polygon (points in the 16-unit box), anti-aliased at its edges.</summary>
            public void Fill(float[] xy, float alphaScale = 1f)
            {
                float k = K;
                int n = xy.Length / 2;
                Vector2[] pts = new Vector2[n];
                for (int i = 0; i < n; i++)
                {
                    pts[i] = new Vector2(xy[2 * i] * k, xy[2 * i + 1] * k);
                }
                for (int py = 0; py < size; py++)
                {
                    for (int px = 0; px < size; px++)
                    {
                        Vector2 p = new Vector2(px + 0.5f, py + 0.5f);
                        bool inside = true;
                        float edge = float.MaxValue;
                        for (int i = 0; i < n; i++)
                        {
                            Vector2 a = pts[i];
                            Vector2 b = pts[(i + 1) % n];
                            if (Side(p, a, b) < 0f)
                            {
                                inside = false;
                            }
                            edge = Mathf.Min(edge, Distance(p, a, b));
                        }
                        float cover = inside ? Mathf.Clamp01(0.5f + edge) : Mathf.Clamp01(0.5f - edge);
                        Cover(px, py, cover * alphaScale);
                    }
                }
            }

            private static float Side(Vector2 p, Vector2 a, Vector2 b)
            {
                return (b.x - a.x) * (p.y - a.y) - (b.y - a.y) * (p.x - a.x);
            }

            private void Cover(int px, int py, float a)
            {
                int i = py * size + px;
                if (a > alpha[i])
                {
                    alpha[i] = a;
                }
            }

            private static float Distance(Vector2 p, Vector2 a, Vector2 b)
            {
                Vector2 ab = b - a;
                float t = ab.sqrMagnitude > 1e-6f ? Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude) : 0f;
                return Vector2.Distance(p, a + t * ab);
            }

            public Sprite ToSprite(string name, Vector4 border)
            {
                Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
                {
                    name = "UiGlyph_" + name,
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp,
                    hideFlags = HideFlags.HideAndDontSave,
                };
                Color32[] pixels = new Color32[size * size];
                for (int y = 0; y < size; y++)
                {
                    for (int x = 0; x < size; x++)
                    {
                        // Painted y down; textures are y up.
                        byte a = (byte)Mathf.RoundToInt(alpha[y * size + x] * 255f);
                        pixels[(size - 1 - y) * size + x] = new Color32(255, 255, 255, a);
                    }
                }
                tex.SetPixels32(pixels);
                tex.Apply(false, true);
                Sprite sprite = Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f, 0u, SpriteMeshType.FullRect, border);
                sprite.name = tex.name;
                sprite.hideFlags = HideFlags.HideAndDontSave;
                return sprite;
            }
        }

        /// <summary>The glyph called <paramref name="name"/>, painted on first use; a failed paint falls back to PLib's white box.</summary>
        public static Sprite Make(string name, Action<Painter> paint, int size = Size, Vector4 border = default)
        {
            if (sprites.TryGetValue(name, out Sprite cached) && cached != null)
            {
                return cached;
            }
            Sprite sprite;
            try
            {
                Painter p = new Painter(size);
                paint(p);
                sprite = p.ToSprite(name, border);
            }
            catch (Exception e)
            {
                Log.WarnOnce("Ui.Glyph." + name, e);
                sprite = PUITuning.Images.BoxBorderWhite;
            }
            sprites[name] = sprite;
            return sprite;
        }

        /// <summary>Rounded rectangle (radius 4 px at 1:1), 9-sliced.</summary>
        public static Sprite Rounded => Make("Rounded", p =>
        {
            p.Box(2f, 0f, 14f, 16f);
            p.Box(0f, 2f, 16f, 14f);
            p.Disc(2f, 2f, 2f);
            p.Disc(14f, 2f, 2f);
            p.Disc(2f, 14f, 2f);
            p.Disc(14f, 14f, 2f);
        }, 16, new Vector4(5f, 5f, 5f, 5f));

        /// <summary>Rounded outline (1.5 px), 9-sliced: hover and selection boxes.</summary>
        public static Sprite Outline => Make("Outline", p =>
        {
            p.Poly(1.6f, 2.5f, 0.8f, 13.5f, 0.8f);
            p.Poly(1.6f, 2.5f, 15.2f, 13.5f, 15.2f);
            p.Poly(1.6f, 0.8f, 2.5f, 0.8f, 13.5f);
            p.Poly(1.6f, 15.2f, 2.5f, 15.2f, 13.5f);
            p.Ring(2.5f, 2.5f, 1.7f, 1.6f);
            p.Ring(13.5f, 2.5f, 1.7f, 1.6f);
            p.Ring(2.5f, 13.5f, 1.7f, 1.6f);
            p.Ring(13.5f, 13.5f, 1.7f, 1.6f);
        }, 16, new Vector4(5f, 5f, 5f, 5f));

        /// <summary>A pill (switch track, chips), 9-sliced.</summary>
        public static Sprite Pill => Make("Pill", p =>
        {
            p.Disc(8f, 8f, 8f);
        }, 32, new Vector4(15f, 15f, 15f, 15f));

        /// <summary>A dashed outline (the dashed button), 9-sliced.</summary>
        public static Sprite Dashed => Make("Dashed", p =>
        {
            for (int i = 0; i < 4; i++)
            {
                float a = 1f + i * 4f;
                p.Line(a, 0.6f, a + 2f, 0.6f, 1f);
                p.Line(a, 15.4f, a + 2f, 15.4f, 1f);
                p.Line(0.6f, a, 0.6f, a + 2f, 1f);
                p.Line(15.4f, a, 15.4f, a + 2f, 1f);
            }
        }, 16, new Vector4(4f, 4f, 4f, 4f));

        public static Sprite Dot => Make("Dot", p => p.Disc(8f, 8f, 7.5f));

        public static Sprite Ring => Make("Ring", p => p.Ring(8f, 8f, 6f, 1.6f));

        public static Sprite Square => Make("Square", p => p.Box(0f, 0f, 16f, 16f));

        /// <summary>A square outline over the whole box (2 px at 1:1): a hollow colour swatch.</summary>
        public static Sprite Frame => Make("Frame", p =>
        {
            p.Box(0f, 0f, 16f, 2f);
            p.Box(0f, 14f, 16f, 16f);
            p.Box(0f, 2f, 2f, 14f);
            p.Box(14f, 2f, 16f, 14f);
        });

        public static Sprite Box => Make("Box", p =>
        {
            p.Poly(1.4f, 2f, 2f, 14f, 2f, 14f, 14f, 2f, 14f, 2f, 2f);
        });

        public static Sprite Plus => Make("Plus", p =>
        {
            p.Line(8f, 3f, 8f, 13f, 1.8f);
            p.Line(3f, 8f, 13f, 8f, 1.8f);
        });

        public static Sprite Minus => Make("Minus", p => p.Line(3f, 8f, 13f, 8f, 1.8f));

        public static Sprite More => Make("More", p =>
        {
            p.Disc(3f, 8f, 1.4f);
            p.Disc(8f, 8f, 1.4f);
            p.Disc(13f, 8f, 1.4f);
        });

        public static Sprite Search => Make("Search", p =>
        {
            p.Ring(6.5f, 6.5f, 4.5f, 1.6f);
            p.Line(10f, 10f, 14f, 14f, 1.8f);
        });

        public static Sprite External => Make("External", p =>
        {
            p.Poly(1.5f, 9.5f, 2.5f, 13.5f, 2.5f, 13.5f, 6.5f);
            p.Line(13.5f, 2.5f, 7.5f, 8.5f, 1.5f);
            p.Poly(1.4f, 11.5f, 9.5f, 11.5f, 13.5f, 2.5f, 13.5f, 2.5f, 4.5f, 6.5f, 4.5f);
        });

        /// <summary>Filled triangles, as the game's own expand arrows.</summary>
        public static Sprite ChevronRight => Make("ChevronRight", p => p.Triangle(5f, 3f, 12f, 8f, 5f, 13f));

        public static Sprite ChevronDown => Make("ChevronDown", p => p.Triangle(3f, 5f, 13f, 5f, 8f, 12f));

        public static Sprite ChevronLeft => Make("ChevronLeft", p => p.Triangle(11f, 3f, 4f, 8f, 11f, 13f));

        /// <summary>The game's close cross.</summary>
        public static Sprite Close => UiArt.Named("cancel", Make("Close", p =>
        {
            p.Line(4f, 4f, 12f, 12f, 1.8f);
            p.Line(12f, 4f, 4f, 12f, 1.8f);
        }));

        /// <summary>The game's check mark.</summary>
        public static Sprite Check => UiArt.Named("overview_jobs_icon_checkmark", Make("Check", p => p.Poly(2f, 3.2f, 8.5f, 6.6f, 11.8f, 12.8f, 4.2f)));

        /// <summary>The game's circled question mark (the codex's tips).</summary>
        public static Sprite Question => UiArt.Named("codexTipsAndInfo", Make("Question", p =>
        {
            p.Ring(8f, 8f, 7f, 1.1f);
            p.Arc(8f, 6.3f, 2.4f, 180f, 405f, 1.4f);
            p.Line(9.7f, 8f, 8f, 9.6f, 1.4f);
            p.Disc(8f, 12f, 0.9f);
        }));

        /// <summary>The game's padlock.</summary>
        public static Sprite Lock => UiArt.Named("lock", Make("Lock", p =>
        {
            p.Fill(LockBodyPoints);
            p.Arc(8f, 7.5f, 3.2f, 180f, 360f, 1.5f);
        }));

        private static readonly float[] LockBodyPoints = { 3.5f, 7.5f, 12.5f, 7.5f, 12.5f, 14f, 3.5f, 14f };

        public static Sprite Undo => Make("Undo", p =>
        {
            p.Arc(9f, 9f, 4.5f, -90f, 160f, 1.6f);
            p.Poly(1.6f, 5.5f, 1.5f, 3f, 4.5f, 6.5f, 6.6f);
        });

        public static Sprite Redo => Make("Redo", p =>
        {
            p.Arc(7f, 9f, 4.5f, 20f, 270f, 1.6f);
            p.Poly(1.6f, 10.5f, 1.5f, 13f, 4.5f, 9.5f, 6.6f);
        });

        /// <summary>Two circling arrows around a free centre (new seed, reroll).</summary>
        public static Sprite Roll => Make("Roll", PaintArrows);

        /// <summary>Arrows and a solid dot: new asteroids (new set, seed and asteroids).</summary>
        public static Sprite RollSet => Make("RollSet", p =>
        {
            PaintArrows(p);
            p.Disc(8f, 8f, 2f);
        });

        /// <summary>Arrows and a ring: one asteroid (row reroll).</summary>
        public static Sprite RollOne => Make("RollOne", p =>
        {
            PaintArrows(p);
            p.Ring(8f, 8f, 2f, 1.3f);
        });

        private static void PaintArrows(Painter p)
        {
            p.Arc(8f, 8f, 5.6f, 200f, 330f, 1.6f);
            p.Arc(8f, 8f, 5.6f, 20f, 150f, 1.6f);
            // Heads at the clockwise ends.
            p.Poly(1.6f, 11.6f, 1.6f, 12.9f, 5.2f, 9.3f, 5.6f);
            p.Poly(1.6f, 4.4f, 14.4f, 3.1f, 10.8f, 6.7f, 10.4f);
        }
    }
}
