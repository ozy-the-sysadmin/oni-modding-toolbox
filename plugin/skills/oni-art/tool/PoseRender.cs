using SkiaSharp;

namespace OniArt;

/// <summary>Rendering a pose from the game's sprites, and the pixel masks the context cut works with.</summary>
static class PoseRender
{
    /// <summary>
    /// A pose rendered into a w x h panel (anim origin at ox, oy; scale px per anim unit) as BGRA pixels. keep: which
    /// elements (null: all); sub: a replacement sprite (a cut part) or null; flat: a silhouette colour (for masks)
    /// instead of the art; back: the ground.
    /// </summary>
    public static byte[] Render(List<PosedElement> els, string dataDir, int w, int h, double ox, double oy, double scale,
        Func<PosedElement, bool>? keep, Func<PosedElement, Sprite?>? sub, SKColor? flat, SKColor back)
    {
        using SKBitmap b = Raster.Surface(w, h);
        using (SKCanvas g = new(b))
        {
            g.Clear(back);
            Affine view = Affine.ScaleThenMove(scale, ox, oy);
            using SKColorFilter? silhouette = flat is SKColor f ? Sprites.Silhouette(f) : null;
            for (int i = els.Count - 1; i >= 0; i--)
            {
                PosedElement e = els[i];
                if (keep is not null && !keep(e)) continue;
                Sprite? s = sub?.Invoke(e);
                if (s is null && e.Key is not null) s = Sprites.Get(dataDir, e.Key);
                if (s is null) continue;
                if (silhouette is not null) Sprites.Draw(g, s, e.M, view, silhouette);
                else
                {
                    using SKColorFilter? look = Look(e);
                    Sprites.Draw(g, s, e.M, view, look);
                }
            }
        }
        return Raster.Pixels(b);
    }

    /// <summary>The element's tint (multiplied into the colour, like KBatchedAnimController.SetSymbolTint) and alpha.</summary>
    static SKColorFilter? Look(PosedElement e)
    {
        if (e.A >= 1 && e.Tint is null) return null;
        double[] t = e.Tint ?? [1, 1, 1];
        return SKColorFilter.CreateColorMatrix([
            (float)t[0], 0, 0, 0, 0,
            0, (float)t[1], 0, 0, 0,
            0, 0, (float)t[2], 0, 0,
            0, 0, 0, (float)e.A, 0]);
    }

    /// <summary>The elements kept, drawn as a mask.</summary>
    public static bool[] MaskOf(List<PosedElement> els, string dataDir, int w, int h, double ox, double oy, double scale, Func<PosedElement, bool> keep) =>
        Mask(Render(els, dataDir, w, h, ox, oy, scale, keep, null, SKColors.White, SKColors.Transparent), w * h);

    public static bool[] Mask(byte[] px, int n)
    {
        bool[] m = new bool[n];
        for (int i = 0; i < n; i++) m[i] = px[i * 4 + 3] > 127;
        return m;
    }

    /// <summary>Square erosion (grow false) or dilation (grow true) by r pixels.</summary>
    public static bool[] Morph(bool[] m, int w, int h, int r, bool grow)
    {
        for (int pass = 0; pass < r; pass++)
        {
            bool[] o = new bool[m.Length];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    bool v = !grow;
                    for (int dy = -1; dy <= 1 && v != grow; dy++)
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            int nx = x + dx, ny = y + dy;
                            bool q = nx >= 0 && ny >= 0 && nx < w && ny < h && m[ny * w + nx];
                            if (q == grow)
                            {
                                v = grow;
                                break;
                            }
                        }
                    o[y * w + x] = v;
                }
            m = o;
        }
        return m;
    }

    /// <summary>A polygon (sheet px) filled into a w x h mask whose top-left is at (ox, oy).</summary>
    public static bool[] FillPolygon(int w, int h, IEnumerable<(double X, double Y)> polygon, int ox, int oy)
    {
        using SKBitmap b = Raster.Surface(w, h);
        using (SKCanvas g = new(b))
        using (SKPathBuilder builder = new())
        using (SKPaint white = new() { Color = SKColors.White, IsAntialias = false })
        {
            builder.AddPoly([.. polygon.Select(p => new SKPoint((float)(p.X - ox), (float)(p.Y - oy)))], true);
            using SKPath path = builder.Detach();
            g.Clear(SKColors.Transparent);
            g.DrawPath(path, white);
        }
        return Mask(Raster.Pixels(b), w * h);
    }
}
