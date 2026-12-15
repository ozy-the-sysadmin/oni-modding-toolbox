using System.Globalization;
using SkiaSharp;

namespace OniArt;

/// <summary>
/// Fits a returned pose panel to our render: from the found green box, a search of scale (+-5 %) and shift (+-12 px)
/// for the best agreement of the two silhouettes (character against green), leaving out the areas new parts are
/// drawn in.
/// </summary>
static class Registering
{
    public static Registration Fit(byte[] px, int W, int H, ContextPose p, bool[] ignore)
    {
        SKRectI r = p.Rect;
        SKRectI cell = Keying.FindCell(px, W, H, r, out string? note);
        double s0 = (cell.Width / (double)r.Width + cell.Height / (double)r.Height) / 2;
        double pcx = r.Left + r.Width / 2.0, pcy = r.Top + r.Height / 2.0, qcx = cell.Left + cell.Width / 2.0, qcy = cell.Top + cell.Height / 2.0;
        bool[] fg = new bool[W * H];
        for (int i = 0; i < W * H; i++) fg[i] = !Keying.IsKey(px[i * 4 + 2], px[i * 4 + 1], px[i * 4]);
        List<(int X, int Y, bool Character)> samples = [];
        for (int y = 0; y < r.Height; y += 2)
            for (int x = 0; x < r.Width; x += 2)
            {
                int i = y * r.Width + x;
                if (ignore[i]) continue;
                samples.Add((x, y, !Keying.IsKey(p.Rendered[i * 4 + 2], p.Rendered[i * 4 + 1], p.Rendered[i * 4])));
            }
        int n = samples.Count;
        int Score(double s, double dx, double dy)
        {
            int ok = 0;
            double tx = qcx + dx - s * pcx, ty = qcy + dy - s * pcy;
            foreach ((int sx, int sy, bool character) in samples)
            {
                int qx = (int)(s * (r.Left + sx + 0.5) + tx), qy = (int)(s * (r.Top + sy + 0.5) + ty);
                bool v = qx >= 0 && qy >= 0 && qx < W && qy < H && fg[qy * W + qx];
                if (v == character) ok++;
            }
            return ok;
        }
        double bs = s0, bdx = 0, bdy = 0;
        int best = -1;
        for (int si = -5; si <= 5; si++)
            for (int dx = -12; dx <= 12; dx += 2)
                for (int dy = -12; dy <= 12; dy += 2)
                {
                    int sc = Score(s0 * (1 + si * 0.01), dx, dy);
                    if (sc > best)
                    {
                        best = sc;
                        bs = s0 * (1 + si * 0.01);
                        bdx = dx;
                        bdy = dy;
                    }
                }
        double cs = bs, cdx = bdx, cdy = bdy;
        for (int si = -5; si <= 5; si++)
            for (int dx = -2; dx <= 2; dx++)
                for (int dy = -2; dy <= 2; dy++)
                {
                    double s = cs * (1 + si * 0.002);
                    int sc = Score(s, cdx + dx, cdy + dy);
                    if (sc > best)
                    {
                        best = sc;
                        bs = s;
                        bdx = cdx + dx;
                        bdy = cdy + dy;
                    }
                }
        double tx0 = qcx + bdx - bs * pcx, ty0 = qcy + bdy - bs * pcy;
        string text = string.Create(CultureInfo.InvariantCulture,
            $"scale {bs:0.000}, shift {bs * pcx + tx0 - pcx:0.#}, {bs * pcy + ty0 - pcy:0.#} px, silhouettes agree on {100.0 * best / Math.Max(1, n):0.0} %{(note is null ? "" : "; " + note)}");
        if (best < 0.97 * n) text += "; WARNING: poor fit, the character was redrawn or moved more than expected";
        return new(bs, tx0, ty0, text);
    }
}
