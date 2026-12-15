using System.Text.Json.Nodes;

namespace OniArt;

/// <summary>
/// A region cut ("keep": [x0, y0, x1, y1] in the anchor element's space): every non-green pixel in that box, except
/// unchanged pixels of other elements. With "seed": only what the new piece's own outline encloses around that point.
/// </summary>
static class RegionCut
{
    public static CutLayer Cut(byte[] px, int W, int H, ContextPose p, JsonObject cut, string data, double scale, int lo, int hi)
    {
        int w = p.Width, h = p.Height, n = w * h;
        PosedElement a = p.Find(Json.Obj(cut["anchor"]));
        double[] k = Json.Nums(cut["keep"]);
        Affine sm = p.SheetMatrix(a, scale), inv = sm.Inverse();
        // Where another symbol shows in our render: in front of the anchor, or behind it outside the anchor's sprite.
        // Other copies of the anchor's symbol (the far hand) are redrawn too, so they are not protected. With a seed
        // the outline already keeps neighbours out; symbols behind the anchor are then left unprotected, so that a part
        // drawn over them in the same colour (a glove over its cuff) keeps its pixels.
        int ai = p.Elements.IndexOf(a);
        bool[] anchorM = p.Mask(data, scale, e => e == a);
        bool[] frontM = p.Mask(data, scale, e => p.Elements.IndexOf(e) < ai && e.S != a.S);
        bool[] backM = p.Mask(data, scale, e => p.Elements.IndexOf(e) > ai && e.S != a.S);
        bool seeded = cut.ContainsKey("seed");
        float[] rgba = new float[n * 4];
        double[] col = new double[3];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                double sx = p.Rect.Left + x + 0.5, sy = p.Rect.Top + y + 0.5;
                (double lx, double ly) = inv.Apply(sx, sy);
                if (lx < k[0] || lx > k[2] || ly < k[1] || ly > k[3]) continue;
                p.Sample(px, W, H, sx, sy, col);
                byte r = (byte)col[0], g = (byte)col[1], b = (byte)col[2];
                byte al = Keying.Alpha(r, ref g, b, lo, hi);
                if (al == 0) continue;
                int i = y * w + x;
                bool other = frontM[i] || (!seeded && backM[i] && !anchorM[i]);
                // An unchanged pixel of another element (the cuff's end, a sleeve) is not part of the new drawing.
                if (other && NearRendered(p.Rendered, w, h, x, y, r, g, b) < 45) continue;
                float fa = al / 255f;
                rgba[i * 4] = r * fa;
                rgba[i * 4 + 1] = g * fa;
                rgba[i * 4 + 2] = b * fa;
                rgba[i * 4 + 3] = fa;
            }
        string? note = null;
        if (seeded && !SeedFill(rgba, w, h, p, sm, Json.Nums(cut["seed"]), scale))
            note = "the seed fell on background or a line, not inside a drawing: the new piece is not where the anchor is " +
                "(the model moved it; see the check) or the seed needs moving";
        Blobs.KeepMain(rgba, w, h);
        return new CutLayer { Id = "", Part = "", Anchor = a, Rgba = rgba, Note = note };
    }

    /// <summary>Smallest colour distance between (r, g, b) and our render around (x, y) (tolerates a pixel of misregistration).</summary>
    public static double NearRendered(byte[] o, int w, int h, int x, int y, double r, double g, double b)
    {
        double best = double.MaxValue;
        for (int dy = -1; dy <= 1; dy++)
            for (int dx = -1; dx <= 1; dx++)
            {
                int nx = x + dx, ny = y + dy;
                if (nx < 0 || ny < 0 || nx >= w || ny >= h) continue;
                int i = (ny * w + nx) * 4;
                double dr = r - o[i + 2], dg = g - o[i + 1], db = b - o[i];
                best = Math.Min(best, Math.Sqrt(dr * dr + dg * dg + db * db));
            }
        return best;
    }

    // Keeps only the drawing enclosed by its own outline around a seed point: the light pixels reachable from the seed
    // ([x, y, r] in the anchor's space) without crossing a dark line, plus the outline around them. Separates a hand
    // from the other hand drawn behind it in the same colours. False when the seed found no such pixel.
    static bool SeedFill(float[] rgba, int w, int h, ContextPose p, Affine sm, double[] seed, double scale)
    {
        int n = w * h;
        double Lum(int i) => rgba[i * 4 + 3] <= 0 ? 0 : (0.3 * rgba[i * 4] + 0.59 * rgba[i * 4 + 1] + 0.11 * rgba[i * 4 + 2]) / rgba[i * 4 + 3];
        bool Open(int i) => rgba[i * 4 + 3] > 0.5f && Lum(i) >= 80;
        bool[] inner = new bool[n];
        Stack<int> stack = new();
        (double cxs, double cys) = sm.Apply(seed[0], seed[1]);
        double cx = cxs - p.Rect.Left, cy = cys - p.Rect.Top, rad = seed[2] * scale;
        for (int y = Math.Max(0, (int)(cy - rad)); y <= Math.Min(h - 1, (int)(cy + rad)); y++)
            for (int x = Math.Max(0, (int)(cx - rad)); x <= Math.Min(w - 1, (int)(cx + rad)); x++)
            {
                int i = y * w + x;
                double dx = x + 0.5 - cx, dy = y + 0.5 - cy;
                if (dx * dx + dy * dy <= rad * rad && Open(i) && !inner[i])
                {
                    inner[i] = true;
                    stack.Push(i);
                }
            }
        bool found = stack.Count > 0;
        while (stack.Count > 0)
        {
            int q = stack.Pop(), qx = q % w, qy = q / w;
            for (int k = 0; k < 4; k++)
            {
                int nx = qx + (k == 0 ? 1 : k == 1 ? -1 : 0), ny = qy + (k == 2 ? 1 : k == 3 ? -1 : 0);
                if (nx < 0 || ny < 0 || nx >= w || ny >= h) continue;
                int ni = ny * w + nx;
                if (!inner[ni] && Open(ni))
                {
                    inner[ni] = true;
                    stack.Push(ni);
                }
            }
        }
        // The outline: dark or edge pixels within an outline's width of the inside.
        bool[] near = PoseRender.Morph(inner, w, h, (int)Math.Ceiling(3 * scale), true);
        for (int i = 0; i < n; i++)
            if (!inner[i] && !(near[i] && (Lum(i) < 150 || rgba[i * 4 + 3] < 0.9f)))
                rgba[i * 4] = rgba[i * 4 + 1] = rgba[i * 4 + 2] = rgba[i * 4 + 3] = 0;
        return found;
    }
}
