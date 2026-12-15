using SkiaSharp;

namespace OniDuplicants;

/// <summary>Pixel masks and measures over BGRA buffers (the layout OniArt.Raster gives).</summary>
static class Masks
{
    public static bool[] Alpha(byte[] px, int n, int above)
    {
        bool[] m = new bool[n];
        for (int i = 0; i < n; i++) m[i] = px[i * 4 + 3] > above;
        return m;
    }

    /// <summary>Square dilation by r pixels each way, separable.</summary>
    public static bool[] Dilate(bool[] a, int w, int h, int r)
    {
        bool[] tmp = new bool[w * h];
        for (int y = 0; y < h; y++)
        {
            int last = -100000;
            for (int x = 0; x < w; x++)
            {
                if (a[y * w + x]) last = x;
                else if (x - last <= r) tmp[y * w + x] = true;
            }
            last = 100000;
            for (int x = w - 1; x >= 0; x--)
            {
                if (a[y * w + x])
                {
                    last = x;
                    tmp[y * w + x] = true;
                }
                else if (last - x <= r) tmp[y * w + x] = true;
            }
        }
        bool[] o = new bool[w * h];
        for (int x = 0; x < w; x++)
        {
            int last = -100000;
            for (int y = 0; y < h; y++)
            {
                if (tmp[y * w + x]) last = y;
                else if (y - last <= r) o[y * w + x] = true;
            }
            last = 100000;
            for (int y = h - 1; y >= 0; y--)
            {
                if (tmp[y * w + x])
                {
                    last = y;
                    o[y * w + x] = true;
                }
                else if (last - y <= r) o[y * w + x] = true;
            }
        }
        return o;
    }

    /// <summary>The bounds of the pixels whose alpha is above a threshold; empty when there are none.</summary>
    public static SKRectI Bounds(byte[] px, int w, int h, int above)
    {
        int x0 = w, y0 = h, x1 = -1, y1 = -1;
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                if (px[(y * w + x) * 4 + 3] > above)
                {
                    x0 = Math.Min(x0, x);
                    x1 = Math.Max(x1, x);
                    y0 = Math.Min(y0, y);
                    y1 = Math.Max(y1, y);
                }
        return x1 < 0 ? SKRectI.Empty : new SKRectI(x0, y0, x1 + 1, y1 + 1);
    }

    /// <summary>Perceived lightness the scripts this came from used: (3 R + 6 G + B) / 10.</summary>
    public static int Luma(byte[] px, int i) => (px[i + 2] * 3 + px[i + 1] * 6 + px[i]) / 10;
}
