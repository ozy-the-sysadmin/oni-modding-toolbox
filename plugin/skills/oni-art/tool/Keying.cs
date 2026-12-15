using SkiaSharp;

namespace OniArt;

/// <summary>The flat green the image model paints around new art, and taking it out.</summary>
static class Keying
{
    public static readonly SKColor Key = new(0, 255, 0);

    /// <summary>
    /// Alpha from green dominance (G over max(R, B)): opaque at or below lo, clear at or above hi; the green spill is
    /// removed from g.
    /// </summary>
    public static byte Alpha(byte r, ref byte g, byte b, int lo, int hi)
    {
        int mx = Math.Max(r, b), dom = g - mx;
        byte a = (byte)(dom <= lo ? 255 : dom >= hi ? 0 : 255 * (hi - dom) / (hi - lo));
        if (g > mx) g = (byte)mx;
        return a;
    }

    /// <summary>Keys one BGRA pixel of a buffer in place.</summary>
    public static void KeyPixel(byte[] px, int i, int lo, int hi)
    {
        byte g = px[i + 1];
        byte a = Alpha(px[i + 2], ref g, px[i], lo, hi);
        px[i + 1] = g;
        px[i + 3] = a;
    }

    /// <summary>Clearly background green (a sheet's green box, the area around a posed character).</summary>
    public static bool IsKey(byte r, byte g, byte b) => g >= 140 && g - Math.Max(r, b) >= 90;

    public static bool IsKeyAt(byte[] px, int w, int x, int y)
    {
        int i = (y * w + x) * 4;
        return IsKey(px[i + 2], px[i + 1], px[i]);
    }

    /// <summary>The green keyed out of a picture and the picture laid on a flat colour (a target picture on a sheet).</summary>
    public static byte[] Flatten(byte[] px, SKColor back)
    {
        byte[] o = (byte[])px.Clone();
        for (int i = 0; i < o.Length; i += 4)
        {
            byte g = o[i + 1];
            int a = Alpha(o[i + 2], ref g, o[i], 25, 100);
            o[i] = (byte)((o[i] * a + back.Blue * (255 - a)) / 255);
            o[i + 1] = (byte)((g * a + back.Green * (255 - a)) / 255);
            o[i + 2] = (byte)((o[i + 2] * a + back.Red * (255 - a)) / 255);
            o[i + 3] = 255;
        }
        return o;
    }

    /// <summary>
    /// The green cell near the expected rectangle: the bounding box of the largest bright-green area in a window around
    /// it, so a sheet that came back shifted or slightly rescaled still cuts right. note says when it fell back to the
    /// expected place.
    /// </summary>
    public static SKRectI FindCell(byte[] px, int w, int h, SKRectI expect, out string? note)
    {
        int pad = Math.Max(24, Math.Min(expect.Width, expect.Height) / 4);
        SKRectI win = SKRectI.Intersect(new SKRectI(0, 0, w, h), SKRectI.Inflate(expect, pad, pad));
        int ww = win.Width, wh = win.Height;
        int[] comp = new int[ww * wh];
        int bestN = 0, id = 0;
        SKRectI bestBox = SKRectI.Empty;
        Stack<int> stack = new();
        for (int sy = 0; sy < wh; sy++)
            for (int sx = 0; sx < ww; sx++)
            {
                int si = sy * ww + sx;
                if (comp[si] != 0 || !IsKeyAt(px, w, win.Left + sx, win.Top + sy)) continue;
                id++;
                int n = 0, minX = sx, maxX = sx, minY = sy, maxY = sy;
                comp[si] = id;
                stack.Push(si);
                while (stack.Count > 0)
                {
                    int c = stack.Pop(), cx = c % ww, cy = c / ww;
                    n++;
                    minX = Math.Min(minX, cx);
                    maxX = Math.Max(maxX, cx);
                    minY = Math.Min(minY, cy);
                    maxY = Math.Max(maxY, cy);
                    for (int k = 0; k < 4; k++)
                    {
                        int nx = cx + (k == 0 ? 1 : k == 1 ? -1 : 0), ny = cy + (k == 2 ? 1 : k == 3 ? -1 : 0);
                        if (nx < 0 || ny < 0 || nx >= ww || ny >= wh) continue;
                        int ni = ny * ww + nx;
                        if (comp[ni] != 0 || !IsKeyAt(px, w, win.Left + nx, win.Top + ny)) continue;
                        comp[ni] = id;
                        stack.Push(ni);
                    }
                }
                if (n > bestN)
                {
                    bestN = n;
                    bestBox = new SKRectI(win.Left + minX, win.Top + minY, win.Left + maxX + 1, win.Top + maxY + 1);
                }
            }
        note = null;
        if (bestN == 0)
        {
            note = "no green found, cut at the expected place";
            return expect;
        }
        double dw = Math.Abs(bestBox.Width - expect.Width) / (double)expect.Width, dh = Math.Abs(bestBox.Height - expect.Height) / (double)expect.Height;
        if (dw > 0.2 || dh > 0.2)
        {
            note = $"green area {bestBox.Width}x{bestBox.Height} differs from the expected {expect.Width}x{expect.Height}, cut at the expected place";
            return expect;
        }
        return bestBox;
    }
}
