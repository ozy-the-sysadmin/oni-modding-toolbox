namespace OniArt;

/// <summary>
/// Axis-aligned resizing of a whole image: separable Catmull-Rom cubic on premultiplied colour, its kernel widened when
/// shrinking so every source pixel counts (as a prefiltered "high quality bicubic" resize does). Edges are clamped.
/// </summary>
static class Resample
{
    public static byte[] Resize(byte[] src, int w, int h, int ow, int oh)
    {
        float[] pre = new float[w * h * 4];
        for (int i = 0; i < w * h; i++)
        {
            float a = src[i * 4 + 3] / 255f;
            pre[i * 4] = src[i * 4] * a;
            pre[i * 4 + 1] = src[i * 4 + 1] * a;
            pre[i * 4 + 2] = src[i * 4 + 2] * a;
            pre[i * 4 + 3] = a;
        }
        float[] wide = Pass(pre, w, h, ow, horizontal: true);
        float[] done = Pass(wide, ow, h, oh, horizontal: false);
        byte[] o = new byte[ow * oh * 4];
        for (int i = 0; i < ow * oh; i++)
        {
            float a = Math.Clamp(done[i * 4 + 3], 0, 1);
            o[i * 4 + 3] = (byte)MathF.Round(a * 255);
            if (a <= 0) continue;
            for (int c = 0; c < 3; c++) o[i * 4 + c] = (byte)Math.Clamp(MathF.Round(done[i * 4 + c] / a), 0, 255);
        }
        return o;
    }

    // One direction: w x h in, (horizontal ? n x h : w x n) out.
    static float[] Pass(float[] src, int w, int h, int n, bool horizontal)
    {
        int length = horizontal ? w : h, lines = horizontal ? h : w;
        (int First, float[] Weights)[] taps = Taps(length, n);
        float[] o = new float[(horizontal ? n * h : w * n) * 4];
        for (int line = 0; line < lines; line++)
            for (int k = 0; k < n; k++)
            {
                (int first, float[] weights) = taps[k];
                float b = 0, g = 0, r = 0, a = 0;
                for (int t = 0; t < weights.Length; t++)
                {
                    int s = Math.Clamp(first + t, 0, length - 1);
                    int si = (horizontal ? line * w + s : s * w + line) * 4;
                    float wt = weights[t];
                    b += wt * src[si];
                    g += wt * src[si + 1];
                    r += wt * src[si + 2];
                    a += wt * src[si + 3];
                }
                int di = (horizontal ? line * n + k : k * w + line) * 4;
                o[di] = b;
                o[di + 1] = g;
                o[di + 2] = r;
                o[di + 3] = a;
            }
        return o;
    }

    static (int, float[])[] Taps(int length, int n)
    {
        double step = (double)length / n, widen = Math.Max(1, step), support = 2 * widen;
        (int, float[])[] taps = new (int, float[])[n];
        for (int k = 0; k < n; k++)
        {
            double centre = (k + 0.5) * step - 0.5;
            int first = (int)Math.Floor(centre - support) + 1, last = (int)Math.Ceiling(centre + support) - 1;
            float[] weights = new float[last - first + 1];
            double sum = 0;
            for (int i = first; i <= last; i++) sum += weights[i - first] = (float)CatmullRom((i - centre) / widen);
            for (int i = 0; i < weights.Length; i++) weights[i] = (float)(weights[i] / sum);
            taps[k] = (first, weights);
        }
        return taps;
    }

    static double CatmullRom(double x)
    {
        x = Math.Abs(x);
        return x < 1 ? 1.5 * x * x * x - 2.5 * x * x + 1 : x < 2 ? -0.5 * x * x * x + 2.5 * x * x - 4 * x + 2 : 0;
    }
}
