using System.Text.Json.Nodes;

namespace OniArt;

/// <summary>
/// A difference cut ("within": a symbol, "remove": the symbols the new drawing replaces, "outputs": [{id, anchor}]): the
/// pixels inside that symbol which differ from our render without the removed symbols, transparent where they match it
/// (line art over skin: a face), each blob given to the nearest output's anchor.
/// </summary>
static class DiffCut
{
    public static List<CutLayer> Cut(byte[] px, int W, int H, ContextPose p, JsonObject cut, string data, double scale)
    {
        int w = p.Width, h = p.Height, n = w * h;
        string within = cut.Str("within", "")!;
        HashSet<string> remove = [.. cut.List("remove").Select(o => Json.AsString(o!))];
        int wi = p.Elements.FindIndex(e => e.S == within);
        if (wi < 0) throw new ArtException("symbol " + within + " not in the pose");
        bool[] inside = PoseRender.Morph(p.Mask(data, scale, e => e.S == within), w, h, (int)cut.Num("erode", 3), false);
        bool[] front = PoseRender.Morph(p.Mask(data, scale, e => p.Elements.IndexOf(e) < wi && !remove.Contains(e.S)), w, h, 2, true);
        byte[] bare = p.Render(data, scale, e => !remove.Contains(e.S), null);
        double dlo = cut.Num("diffLow", 22), dhi = cut.Num("diffHigh", 70);

        // Colour drift of the returned image over the area (median per channel): the model may shift the skin a little.
        List<double>[] dif = [[], [], []];
        double[] col = new double[3];
        double[]?[] returned = new double[n][];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int i = y * w + x;
                if (!inside[i] || front[i]) continue;
                p.Sample(px, W, H, p.Rect.Left + x + 0.5, p.Rect.Top + y + 0.5, col);
                returned[i] = (double[])col.Clone();
                dif[0].Add(col[0] - bare[i * 4 + 2]);
                dif[1].Add(col[1] - bare[i * 4 + 1]);
                dif[2].Add(col[2] - bare[i * 4]);
            }
        double[] drift = [.. dif.Select(d =>
        {
            d.Sort();
            return d.Count == 0 ? 0 : d[d.Count / 2];
        })];
        float[] all = new float[n * 4];
        for (int i = 0; i < n; i++)
        {
            if (returned[i] is not double[] ret) continue;
            double r = ret[0] - drift[0], g = ret[1] - drift[1], b = ret[2] - drift[2];
            double d = RegionCut.NearRendered(bare, w, h, i % w, i / w, r, g, b);
            double al = Math.Clamp((d - dlo) / (dhi - dlo), 0, 1);
            if (al <= 0) continue;
            // Unmix from the skin underneath: c = al * f + (1 - al) * skin.
            double br = bare[i * 4 + 2], bg = bare[i * 4 + 1], bb = bare[i * 4];
            double fr = Math.Clamp((r - (1 - al) * br) / al, 0, 255), fg = Math.Clamp((g - (1 - al) * bg) / al, 0, 255), fb = Math.Clamp((b - (1 - al) * bb) / al, 0, 255);
            all[i * 4] = (float)(fr * al);
            all[i * 4 + 1] = (float)(fg * al);
            all[i * 4 + 2] = (float)(fb * al);
            all[i * 4 + 3] = (float)al;
        }
        int[] lab = Blobs.Label(all, w, h, (int)cut.Num("minArea", 8), out List<int> sizes);
        // Each blob goes to the output whose anchor (the centre of what its game sprite draws) is nearest. With two
        // outputs (eyes and mouth) only the height in the first anchor's own space counts (its y axis: the face's vertical,
        // tilted with the head), and the blobs are split at the empty gap between the anchors nearest their middle: an
        // eye far to the side, or drawn lower than the game's, stays with the other eye.
        List<CutLayer> outs = [];
        List<(double X, double Y)> centres = [];
        foreach (JsonNode? oo in cut.List("outputs"))
        {
            JsonObject o = Json.Obj(oo);
            PosedElement a = p.Find(Json.Obj(o["anchor"]));
            Sprite? s = a.Key is not null ? Sprites.Get(data, a.Key) : null;
            Affine sm = p.SheetMatrix(a, scale);
            (double X, double Y) local = s is not null ? DrawnCentre(s) : (0, 0);
            (double cx, double cy) = sm.Apply(local.X, local.Y);
            centres.Add((cx - p.Rect.Left, cy - p.Rect.Top));
            string id = o.Str("id", "")!;
            outs.Add(new CutLayer { Id = id, Part = o.Str("part", id)!, Anchor = a, Rgba = new float[n * 4] });
        }
        double[] bx = new double[sizes.Count], by = new double[sizes.Count];
        int[] cnt = new int[sizes.Count];
        for (int i = 0; i < n; i++)
            if (lab[i] != 0)
            {
                bx[lab[i]] += i % w;
                by[lab[i]] += i / w;
                cnt[lab[i]]++;
            }
        for (int b = 1; b < sizes.Count; b++)
        {
            sizes[b] = cnt[b];
            if (cnt[b] > 0)
            {
                bx[b] /= cnt[b];
                by[b] /= cnt[b];
            }
        }
        int[] owner = new int[sizes.Count];
        if (centres.Count == 2)
        {
            Affine m0 = p.SheetMatrix(outs[0].Anchor, scale);
            double ul = Math.Sqrt(m0.M01 * m0.M01 + m0.M11 * m0.M11), ux = m0.M01 / ul, uy = m0.M11 / ul;
            double len = (centres[1].X - centres[0].X) * ux + (centres[1].Y - centres[0].Y) * uy;
            // Each blob's extent along the line (0 at the first anchor), then the gaps between them.
            double[] t0 = [.. Enumerable.Repeat(double.MaxValue, sizes.Count)], t1 = [.. Enumerable.Repeat(double.MinValue, sizes.Count)];
            for (int i = 0; i < n; i++)
                if (lab[i] != 0)
                {
                    double t = (i % w - centres[0].X) * ux + (i / w - centres[0].Y) * uy;
                    t0[lab[i]] = Math.Min(t0[lab[i]], t);
                    t1[lab[i]] = Math.Max(t1[lab[i]], t);
                }
            List<int> order = [.. Enumerable.Range(1, sizes.Count - 1).Where(b => t0[b] <= t1[b]).OrderBy(b => t0[b])];
            double split = len / 2, bestGap = double.MaxValue, reach = double.MinValue;
            foreach (int b in order)
            {
                if (reach > double.MinValue && t0[b] > reach)
                {
                    double mid = (reach + t0[b]) / 2;
                    if (mid > 0 && mid < len && Math.Abs(mid - len / 2) < bestGap)
                    {
                        bestGap = Math.Abs(mid - len / 2);
                        split = mid;
                    }
                }
                reach = Math.Max(reach, t1[b]);
            }
            foreach (int b in order)
            {
                double t = (bx[b] - centres[0].X) * ux + (by[b] - centres[0].Y) * uy;
                owner[b] = (t < split) == (len > 0) ? 0 : 1;
            }
        }
        else
            for (int b = 1; b < sizes.Count; b++)
            {
                if (sizes[b] == 0) continue;
                double bestD = double.MaxValue;
                for (int o = 0; o < centres.Count; o++)
                {
                    double dd = (bx[b] - centres[o].X) * (bx[b] - centres[o].X) + (by[b] - centres[o].Y) * (by[b] - centres[o].Y);
                    if (dd < bestD)
                    {
                        bestD = dd;
                        owner[b] = o;
                    }
                }
            }
        for (int i = 0; i < n; i++)
            if (lab[i] != 0) Array.Copy(all, i * 4, outs[owner[lab[i]]].Rgba, i * 4, 4);
        return outs;
    }

    /// <summary>The alpha-weighted centre of a sprite's drawing, in its own space (its box is often mostly empty).</summary>
    static (double X, double Y) DrawnCentre(Sprite s)
    {
        byte[] px = Raster.Pixels(s.Image);
        int w = s.Image.Width, h = s.Image.Height;
        double sx = 0, sy = 0, sa = 0;
        for (int i = 0; i < w * h; i++)
        {
            double a = px[i * 4 + 3];
            sx += a * (i % w + 0.5);
            sy += a * (i / w + 0.5);
            sa += a;
        }
        if (sa == 0) return ((s.X0 + s.X1) / 2, (s.Y0 + s.Y1) / 2);
        return (s.X0 + sx / sa * (s.X1 - s.X0) / w, s.Y0 + sy / sa * (s.Y1 - s.Y0) / h);
    }
}
