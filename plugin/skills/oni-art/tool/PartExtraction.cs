using SkiaSharp;

namespace OniArt;

/// <summary>
/// A cut layer resampled into its anchor element's space at density px per anim unit (3x3 supersampling), cropped to
/// the drawing: the format of a box cut (box in anim units around the pivot).
/// </summary>
static class PartExtraction
{
    public static Sprite? ToPart(CutLayer l, ContextPose p, double scale, double density)
    {
        int w = p.Width, h = p.Height;
        Affine sm = p.SheetMatrix(l.Anchor, scale), inv = sm.Inverse();
        double lx0 = double.MaxValue, ly0 = double.MaxValue, lx1 = double.MinValue, ly1 = double.MinValue;
        for (int i = 0; i < w * h; i++)
        {
            if (l.Rgba[i * 4 + 3] <= 0.02f) continue;
            double sx = p.Rect.Left + i % w, sy = p.Rect.Top + i / w;
            foreach ((double x, double y) in new[] { inv.Apply(sx, sy), inv.Apply(sx + 1, sy), inv.Apply(sx, sy + 1), inv.Apply(sx + 1, sy + 1) })
            {
                lx0 = Math.Min(lx0, x);
                ly0 = Math.Min(ly0, y);
                lx1 = Math.Max(lx1, x);
                ly1 = Math.Max(ly1, y);
            }
        }
        if (lx0 > lx1) return null;
        double x0 = Math.Floor(lx0 * density) / density, y0 = Math.Floor(ly0 * density) / density;
        int ow = (int)Math.Ceiling((lx1 - x0) * density), oh = (int)Math.Ceiling((ly1 - y0) * density);
        byte[] o = new byte[ow * oh * 4];
        for (int j = 0; j < oh; j++)
            for (int i = 0; i < ow; i++)
            {
                double r = 0, g = 0, b = 0, a = 0;
                for (int k = 0; k < 9; k++)
                {
                    double ux = x0 + (i + (k % 3 + 0.5) / 3) / density, uy = y0 + (j + (k / 3 + 0.5) / 3) / density;
                    (double qx, double qy) = sm.Apply(ux, uy);
                    double x = qx - p.Rect.Left - 0.5, y = qy - p.Rect.Top - 0.5;
                    int xi = (int)Math.Floor(x), yi = (int)Math.Floor(y);
                    double fx = x - xi, fy = y - yi;
                    for (int c = 0; c < 4; c++)
                    {
                        int xx = xi + (c & 1), yy = yi + (c >> 1);
                        if (xx < 0 || yy < 0 || xx >= w || yy >= h) continue;
                        double wg = ((c & 1) == 1 ? fx : 1 - fx) * ((c >> 1) == 1 ? fy : 1 - fy) / 9;
                        int s = (yy * w + xx) * 4;
                        r += wg * l.Rgba[s];
                        g += wg * l.Rgba[s + 1];
                        b += wg * l.Rgba[s + 2];
                        a += wg * l.Rgba[s + 3];
                    }
                }
                int d = (j * ow + i) * 4;
                if (a > 0.001)
                {
                    o[d + 2] = (byte)Math.Min(255, r / a);
                    o[d + 1] = (byte)Math.Min(255, g / a);
                    o[d] = (byte)Math.Min(255, b / a);
                }
                o[d + 3] = (byte)Math.Min(255, Math.Round(a * 255));
            }
        if (BoxCut.DrawnBox(o, ow, oh) is not SKRectI crop) return null;
        return new Sprite(Raster.ImageFromPixels(Raster.Crop(o, ow, crop), crop.Width, crop.Height),
            x0 + crop.Left / density, y0 + crop.Top / density, x0 + crop.Right / density, y0 + crop.Bottom / density);
    }
}
