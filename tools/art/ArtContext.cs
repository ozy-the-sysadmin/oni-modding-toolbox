// Context jobs: the image model edits new parts ON the assembled character (hands on its arms, a face on its head),
// so they come out as one drawing; then each new part is cut back out into its symbol's own space.
//   art.ps1 context      the posed character rendered from the game's parts (poses from preview.html #pose), on green,
//                        with target pictures: <name>.png and <name>.context.json
//   art.ps1 cut-context  registers the returned image to our render and cuts each part (format of "art.ps1 cut")
// Compiled with ArtTools.cs (C# 5). Process: the oni-modding skill, reference/art-with-gemini.md.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Text;

public static partial class ArtTools
{
    // A posed element (front to back, as preview.html #pose writes them). N: occurrence of the symbol in the frame.
    sealed class El
    {
        public string S, Key, Part;
        public int N;
        public double[] M, Tint;
        public double A;
    }

    static List<El> Elements(object[] list)
    {
        List<El> r = new List<El>();
        Dictionary<string, int> seen = new Dictionary<string, int>();
        foreach (object o in list)
        {
            Dictionary<string, object> d = Obj(o);
            string s = Str(d, "s", "");
            int n;
            seen.TryGetValue(s, out n);
            seen[s] = n + 1;
            object t;
            r.Add(new El
            {
                S = s, N = n, Key = Str(d, "key", null), Part = Str(d, "part", null), M = Nums(d["m"]), A = Num(d, "a", 1),
                Tint = d.TryGetValue("tint", out t) && t != null ? Nums(t) : null
            });
        }
        return r;
    }

    // ---- affine helpers (anim order m00 m01 m02 m10 m11 m12) ---------------------------------------------------------

    static double[] Mul6(double[] a, double[] b)
    {
        return new[] { a[0] * b[0] + a[1] * b[3], a[0] * b[1] + a[1] * b[4], a[0] * b[2] + a[1] * b[5] + a[2],
                       a[3] * b[0] + a[4] * b[3], a[3] * b[1] + a[4] * b[4], a[3] * b[2] + a[4] * b[5] + a[5] };
    }

    static double[] Inv6(double[] m)
    {
        double det = m[0] * m[4] - m[1] * m[3], a = m[4] / det, b = -m[1] / det, c = -m[3] / det, d = m[0] / det;
        return new[] { a, b, -(a * m[2] + b * m[5]), c, d, -(c * m[2] + d * m[5]) };
    }

    static PointF Ap(double[] m, double x, double y) { return new PointF((float)(m[0] * x + m[1] * y + m[2]), (float)(m[3] * x + m[4] * y + m[5])); }

    static Matrix Mx(double[] m) { return new Matrix((float)m[0], (float)m[3], (float)m[1], (float)m[4], (float)m[2], (float)m[5]); }

    // ---- rendering ---------------------------------------------------------------------------------------------------

    static ImageAttributes ElementAttr(El e)
    {
        if (e.A >= 1 && e.Tint == null) return null;
        double[] t = e.Tint ?? new double[] { 1, 1, 1 };
        ColorMatrix cm = new ColorMatrix();
        cm.Matrix00 = (float)t[0]; cm.Matrix11 = (float)t[1]; cm.Matrix22 = (float)t[2]; cm.Matrix33 = (float)e.A;
        ImageAttributes a = new ImageAttributes();
        a.SetColorMatrix(cm);
        return a;
    }

    // Renders a pose into a w x h panel (anim origin at ox, oy; scale px per anim unit). keep: which elements (null = all);
    // sub: a replacement sprite (a cut part) or null; flat: a silhouette colour (masks) instead of the art; back: ground.
    static byte[] RenderPose(List<El> els, string dataDir, int w, int h, double ox, double oy, double scale,
        Func<El, bool> keep, Func<El, Sprite> sub, Color? flat, Color back)
    {
        using (Bitmap b = new Bitmap(w, h, PixelFormat.Format32bppArgb))
        {
            using (Graphics g = Hq(b))
            {
                g.Clear(back);
                Matrix view = new Matrix();
                view.Translate((float)ox, (float)oy);
                view.Scale((float)scale, (float)scale);
                ImageAttributes sil = flat.HasValue ? Silhouette(flat.Value) : null;
                for (int i = els.Count - 1; i >= 0; i--)
                {
                    El e = els[i];
                    if (keep != null && !keep(e)) continue;
                    Sprite s = sub != null ? sub(e) : null;
                    if (s == null && e.Key != null) s = GetSprite(dataDir, e.Key);
                    if (s == null) continue;
                    DrawSprite(g, s, Mx(e.M), view, sil ?? ElementAttr(e));
                }
            }
            return Pixels(b);
        }
    }

    static bool[] Mask(byte[] px, int n)
    {
        bool[] m = new bool[n];
        for (int i = 0; i < n; i++) m[i] = px[i * 4 + 3] > 127;
        return m;
    }

    // Square erosion (grow = false) or dilation (true) by r pixels.
    static bool[] Morph(bool[] m, int w, int h, int r, bool grow)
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
                            if (q == grow) { v = grow; break; }
                        }
                    o[y * w + x] = v;
                }
            m = o;
        }
        return m;
    }

    // ---- context sheet -----------------------------------------------------------------------------------------------

    // Renders the posed character (poses: {"poses": [[{panel, frame, elements}], ...]} from preview.html #pose, one entry
    // per job pose) on flat green at an integer scale, beside the job's target pictures. Writes <name>.png and
    // <name>.context.json (the panels, their poses and the job's cuts, for CutContext).
    public static string Context(string jobPath, string posesPath, string outDir)
    {
        Dictionary<string, object> job = LoadJson(jobPath);
        string baseDir = Path.GetDirectoryName(Path.GetFullPath(jobPath));
        string dataRel = Str(job, "data", "game"), data = Path.Combine(baseDir, dataRel);
        double scale = Num(job, "scale", 2);
        double[] pad = job.ContainsKey("pad") ? Nums(job["pad"]) : new double[] { 30, 20, 60, 30 };
        object[] jobPoses = List(job, "poses"), dumped = (object[])LoadJson(posesPath)["poses"];
        List<List<El>> poses = dumped.Select(p => Elements((object[])Obj(p)["elements"])).ToList();

        // One panel size for every pose: the union of their drawn pixels, plus pad (room for the new parts).
        double bx0 = double.MaxValue, by0 = double.MaxValue, bx1 = double.MinValue, by1 = double.MinValue;
        foreach (List<El> els in poses)
            foreach (El e in els)
            {
                Sprite s = e.Key != null ? GetSprite(data, e.Key) : null;
                if (s == null) continue;
                foreach (PointF p in new[] { Ap(e.M, s.X0, s.Y0), Ap(e.M, s.X1, s.Y0), Ap(e.M, s.X0, s.Y1), Ap(e.M, s.X1, s.Y1) })
                { bx0 = Math.Min(bx0, p.X); by0 = Math.Min(by0, p.Y); bx1 = Math.Max(bx1, p.X); by1 = Math.Max(by1, p.Y); }
            }
        int bw = (int)Math.Ceiling((bx1 - bx0) * scale) + 2, bh = (int)Math.Ceiling((by1 - by0) * scale) + 2;
        int minX = bw, minY = bh, maxX = -1, maxY = -1;
        foreach (List<El> els in poses)
        {
            bool[] m = Mask(RenderPose(els, data, bw, bh, -bx0 * scale + 1, -by0 * scale + 1, scale, null, null, Color.White, Color.Transparent), bw * bh);
            for (int i = 0; i < m.Length; i++)
                if (m[i]) { minX = Math.Min(minX, i % bw); maxX = Math.Max(maxX, i % bw); minY = Math.Min(minY, i / bw); maxY = Math.Max(maxY, i / bw); }
        }
        int pw = maxX - minX + 1 + (int)Math.Round((pad[0] + pad[2]) * scale), ph = maxY - minY + 1 + (int)Math.Round((pad[1] + pad[3]) * scale);
        int ox = (int)Math.Round(pad[0] * scale) - minX + (int)Math.Round(-bx0 * scale + 1), oy = (int)Math.Round(pad[1] * scale) - minY + (int)Math.Round(-by0 * scale + 1);

        int margin = 16, gap = 18, labelH = 22, top = margin + 34;
        Font titleFont = new Font("Arial", 18, FontStyle.Bold), labFont = new Font("Arial", 12, FontStyle.Bold);
        List<Rectangle> rects = new List<Rectangle>();
        int x = margin;
        for (int i = 0; i < poses.Count; i++) { rects.Add(new Rectangle(x, top + labelH, pw, ph)); x += pw + gap; }
        List<object[]> ctx = new List<object[]>();
        foreach (object co in List(job, "context"))
        {
            Dictionary<string, object> c = Obj(co);
            Bitmap img = LoadBitmap(Path.Combine(baseDir, Str(c, "image", "")));
            string bg = Str(c, "background", null);
            if (bg != null) img = Flatten(img, ColorTranslator.FromHtml(bg));
            int h = (int)Math.Round(ph * Num(c, "height", 1)), w = (int)Math.Round(img.Width * (double)h / img.Height);
            ctx.Add(new object[] { img, Str(c, "label", ""), new Rectangle(x, top + labelH, w, h) });
            x += w + gap;
        }
        int W = x - gap + margin, H = top + labelH + ph + margin;
        double best = Ratios.OrderBy(r => Math.Abs(Math.Log(r * H / W))).First();
        if (best * H > W) W = (int)Math.Ceiling(best * H); else H = (int)Math.Ceiling(W / best);

        Bitmap sheet = new Bitmap(W, H, PixelFormat.Format32bppArgb);
        List<object> posesOut = new List<object>();
        using (Graphics g = Hq(sheet))
        {
            g.Clear(Color.White);
            g.DrawString(Str(job, "title", ""), titleFont, Brushes.Black, margin, margin);
            for (int i = 0; i < poses.Count; i++)
            {
                Rectangle r = rects[i];
                byte[] px = RenderPose(poses[i], data, pw, ph, ox, oy, scale, null, null, null, Key);
                using (Bitmap pb = FromPixels(px, pw, ph)) g.DrawImageUnscaled(pb, r.X, r.Y);
                Dictionary<string, object> jp = i < jobPoses.Length ? Obj(jobPoses[i]) : new Dictionary<string, object>();
                string label = Str(jp, "label", "Pose " + (i + 1));
                g.DrawString(label, labFont, Brushes.Black, r.X, r.Y - labelH + 2);
                posesOut.Add(new Dictionary<string, object>
                {
                    { "label", label }, { "rect", new[] { r.X, r.Y, r.Width, r.Height } }, { "origin", new[] { ox, oy } },
                    { "elements", Obj(dumped[i])["elements"] }
                });
            }
            foreach (object[] c in ctx)
            {
                Rectangle r = (Rectangle)c[2];
                g.DrawString((string)c[1], labFont, Brushes.Black, r.X, r.Y - labelH + 2);
                g.DrawImage((Bitmap)c[0], r);
            }
        }
        Directory.CreateDirectory(outDir);
        string name = Str(job, "name", "context");
        sheet.Save(Path.Combine(outDir, name + ".png"), ImageFormat.Png);
        Dictionary<string, object> outJson = new Dictionary<string, object>
        {
            { "name", name }, { "template", name + ".png" }, { "width", W }, { "height", H }, { "scale", scale },
            { "density", Num(job, "density", 1) }, { "data", Path.GetFullPath(data) }, { "poses", posesOut },
            { "cuts", List(job, "cuts") }
        };
        File.WriteAllText(Path.Combine(outDir, name + ".context.json"), ToJson(outJson));
        string warn = W > Num(job, "maxWidth", 1600) || H > Num(job, "maxWidth", 1600) ? " (bigger than maxWidth: lower scale or pad)" : "";
        return string.Format(Inv, "{0}.png {1}x{2}, {3} poses of {4}x{5} px at {6} px per anim unit{7}", name, W, H, poses.Count, pw, ph, scale, warn);
    }

    static Bitmap Flatten(Bitmap src, Color back)
    {
        byte[] px = Pixels(src);
        for (int i = 0; i < px.Length; i += 4)
        {
            byte b = px[i], g = px[i + 1], r = px[i + 2], a;
            KeyPixel(ref r, ref g, ref b, out a, 25, 100);
            px[i] = (byte)((b * a + back.B * (255 - a)) / 255);
            px[i + 1] = (byte)((g * a + back.G * (255 - a)) / 255);
            px[i + 2] = (byte)((r * a + back.R * (255 - a)) / 255);
            px[i + 3] = 255;
        }
        return FromPixels(px, src.Width, src.Height);
    }

    // ---- cut in context ----------------------------------------------------------------------------------------------

    // Where a pose panel came back: returned px = S * sheet px + (Tx, Ty).
    sealed class Reg { public double S, Tx, Ty; public string Note; }

    sealed class Pose
    {
        public List<El> Els;
        public Rectangle Rect;
        public double Ox, Oy;
        public byte[] Orig;
        public Reg Reg;
    }

    // Sheet-px matrix of an element: panel origin + scale * element matrix.
    static double[] SheetM(Pose p, El e, double scale)
    {
        return Mul6(new[] { scale, 0, p.Rect.X + p.Ox, 0, scale, p.Rect.Y + p.Oy }, e.M);
    }

    // Fits the returned panel to our render: start from the found green box, then search scale and shift for the best
    // agreement of the two silhouettes (character / green), leaving out the areas where new parts are drawn.
    static Reg Register(byte[] px, int W, int H, Pose p, bool[] ignore)
    {
        Rectangle r = p.Rect;
        string note;
        Rectangle cell = FindCell(px, W, H, r, out note);
        double s0 = (cell.Width / (double)r.Width + cell.Height / (double)r.Height) / 2;
        double pcx = r.X + r.Width / 2.0, pcy = r.Y + r.Height / 2.0, qcx = cell.X + cell.Width / 2.0, qcy = cell.Y + cell.Height / 2.0;
        bool[] fg = new bool[W * H];
        for (int i = 0; i < W * H; i++) fg[i] = !IsKey(px[i * 4 + 2], px[i * 4 + 1], px[i * 4]);
        List<int> sx = new List<int>(), sy = new List<int>();
        List<bool> sv = new List<bool>();
        for (int y = 0; y < r.Height; y += 2)
            for (int x = 0; x < r.Width; x += 2)
            {
                int i = y * r.Width + x;
                if (ignore[i]) continue;
                sx.Add(x); sy.Add(y); sv.Add(!IsKey(p.Orig[i * 4 + 2], p.Orig[i * 4 + 1], p.Orig[i * 4]));
            }
        int n = sx.Count;
        Func<double, double, double, int> score = (s, dx, dy) =>
        {
            int ok = 0;
            double tx = qcx + dx - s * pcx, ty = qcy + dy - s * pcy;
            for (int k = 0; k < n; k++)
            {
                int qx = (int)(s * (r.X + sx[k] + 0.5) + tx), qy = (int)(s * (r.Y + sy[k] + 0.5) + ty);
                bool v = qx >= 0 && qy >= 0 && qx < W && qy < H && fg[qy * W + qx];
                if (v == sv[k]) ok++;
            }
            return ok;
        };
        double bs = s0, bdx = 0, bdy = 0;
        int bestScore = -1;
        for (int si = -5; si <= 5; si++)
            for (int dx = -12; dx <= 12; dx += 2)
                for (int dy = -12; dy <= 12; dy += 2)
                {
                    int sc = score(s0 * (1 + si * 0.01), dx, dy);
                    if (sc > bestScore) { bestScore = sc; bs = s0 * (1 + si * 0.01); bdx = dx; bdy = dy; }
                }
        double cs = bs, cdx = bdx, cdy = bdy;
        for (int si = -5; si <= 5; si++)
            for (int dx = -2; dx <= 2; dx++)
                for (int dy = -2; dy <= 2; dy++)
                {
                    double s = cs * (1 + si * 0.002);
                    int sc = score(s, cdx + dx, cdy + dy);
                    if (sc > bestScore) { bestScore = sc; bs = s; bdx = cdx + dx; bdy = cdy + dy; }
                }
        Reg reg = new Reg { S = bs, Tx = qcx + bdx - bs * pcx, Ty = qcy + bdy - bs * pcy };
        reg.Note = string.Format(Inv, "scale {0:0.000}, shift {1:0.#}, {2:0.#} px, silhouettes agree on {3:0.0} %{4}",
            bs, reg.S * pcx + reg.Tx - pcx, reg.S * pcy + reg.Ty - pcy, 100.0 * bestScore / Math.Max(1, n), note == null ? "" : "; " + note);
        if (bestScore < 0.97 * n) reg.Note += "; WARNING: poor fit, the character was redrawn or moved more than expected";
        return reg;
    }

    // Bilinear sample of the returned image (BGRA) at a sheet-space point through the registration.
    static void Sample(byte[] px, int W, int H, Reg reg, double sx, double sy, double[] c)
    {
        double x = reg.S * sx + reg.Tx - 0.5, y = reg.S * sy + reg.Ty - 0.5;
        int x0 = (int)Math.Floor(x), y0 = (int)Math.Floor(y);
        double fx = x - x0, fy = y - y0;
        c[0] = c[1] = c[2] = 0;
        for (int k = 0; k < 4; k++)
        {
            int xx = Math.Max(0, Math.Min(W - 1, x0 + (k & 1))), yy = Math.Max(0, Math.Min(H - 1, y0 + (k >> 1)));
            double wgt = ((k & 1) == 1 ? fx : 1 - fx) * ((k >> 1) == 1 ? fy : 1 - fy);
            int i = (yy * W + xx) * 4;
            c[0] += wgt * px[i + 2]; c[1] += wgt * px[i + 1]; c[2] += wgt * px[i];
        }
    }

    static El Find(List<El> els, Dictionary<string, object> anchor)
    {
        string s = Str(anchor, "s", null), part = Str(anchor, "part", null);
        int n = (int)Num(anchor, "n", 0);
        El e = els.FirstOrDefault(q => (s == null || q.S == s) && (part == null || q.Part == part) && (s == null || q.N == n));
        if (e == null) throw new Exception("anchor " + ToJson(anchor) + " not found in the pose");
        return e;
    }

    // The sheet-px polygon of a box in an element's (or a sprite's) own space.
    static PointF[] Poly(double[] m, double x0, double y0, double x1, double y1)
    {
        return new[] { Ap(m, x0, y0), Ap(m, x1, y0), Ap(m, x1, y1), Ap(m, x0, y1) };
    }

    static bool[] FillPoly(int w, int h, PointF[] poly, int ox, int oy)
    {
        using (Bitmap b = new Bitmap(w, h, PixelFormat.Format32bppArgb))
        {
            using (Graphics g = Graphics.FromImage(b))
            {
                g.Clear(Color.Transparent);
                g.FillPolygon(Brushes.White, poly.Select(q => new PointF(q.X - ox, q.Y - oy)).ToArray());
            }
            return Mask(Pixels(b), w * h);
        }
    }

    // One cut output: an RGBA layer (premultiplied floats, panel px) and the element whose space it goes into.
    sealed class Layer { public string Id, Part, Note; public El Anchor; public float[] Rgba; public int Pose; }

    // Cuts the returned image of a context sheet (layout: <name>.context.json) into parts: <out>\<id>.png, parts.json /
    // parts.js (merged, like "art.ps1 cut") and _check.png. Two kinds of cut (the job's "cuts"):
    //   region  ("keep": [x0, y0, x1, y1] in the anchor element's space): every non-green pixel in that box, except
    //           unchanged pixels of other elements (a hand beyond the wrist line).
    //   diff    ("within": a symbol, "remove": the symbols the new drawing replaces, "outputs": [{id, anchor}]): the
    //           pixels inside that symbol which differ from our render without the removed symbols, made transparent
    //           where they match it (line art over skin: a face), each blob given to the nearest output's anchor.
    public static string CutContext(string ctxPath, string imagePath, string outDir, string only, int lo, int hi)
    {
        Dictionary<string, object> c = LoadJson(ctxPath);
        int W = (int)Num(c, "width", 0), H = (int)Num(c, "height", 0);
        double scale = Num(c, "scale", 2), density = Num(c, "density", 1);
        string data = Str(c, "data", "game");
        StringBuilder log = new StringBuilder();
        Bitmap src = LoadBitmap(imagePath);
        if (Math.Abs(Math.Log((double)src.Width / src.Height / ((double)W / H))) > 0.02)
            log.AppendLine(string.Format(Inv, "warning: the image is {0}x{1}, the sheet {2}x{3} (other aspect ratio); stretched to fit", src.Width, src.Height, W, H));
        Bitmap img = new Bitmap(W, H, PixelFormat.Format32bppArgb);
        using (Graphics g = Hq(img)) g.DrawImage(src, new Rectangle(0, 0, W, H));
        byte[] px = Pixels(img);

        List<Pose> poses = new List<Pose>();
        foreach (object po in List(c, "poses"))
        {
            Dictionary<string, object> d = Obj(po);
            double[] rr = Nums(d["rect"]), o = Nums(d["origin"]);
            Pose p = new Pose { Els = Elements((object[])d["elements"]), Rect = new Rectangle((int)rr[0], (int)rr[1], (int)rr[2], (int)rr[3]), Ox = o[0], Oy = o[1] };
            p.Orig = RenderPose(p.Els, data, p.Rect.Width, p.Rect.Height, p.Ox, p.Oy, scale, null, null, null, Key);
            poses.Add(p);
        }
        HashSet<string> want = string.IsNullOrWhiteSpace(only) ? null : new HashSet<string>(only.Split(',').Select(s => s.Trim()));
        object[] cuts = List(c, "cuts");

        // Registration per pose, ignoring every area a cut takes new art from.
        for (int pi = 0; pi < poses.Count; pi++)
        {
            Pose p = poses[pi];
            int w = p.Rect.Width, h = p.Rect.Height, n = w * h;
            bool[] ign = new bool[n];
            foreach (object co in cuts)
            {
                Dictionary<string, object> cut = Obj(co);
                if ((int)Num(cut, "pose", 0) != pi) continue;
                bool[] m;
                if (cut.ContainsKey("keep"))
                {
                    double[] k = Nums(cut["keep"]);
                    m = FillPoly(w, h, Poly(SheetM(p, Find(p.Els, Obj(cut["anchor"])), scale), k[0], k[1], k[2], k[3]), p.Rect.X, p.Rect.Y);
                }
                else
                {
                    string within = Str(cut, "within", "");
                    m = Mask(RenderPose(p.Els, data, w, h, p.Ox, p.Oy, scale, e => e.S == within, null, Color.White, Color.Transparent), n);
                }
                m = Morph(m, w, h, 6, true);
                for (int i = 0; i < n; i++) ign[i] |= m[i];
            }
            p.Reg = Register(px, W, H, p, ign);
            log.AppendLine(string.Format(Inv, "pose {0}: {1}", pi + 1, p.Reg.Note));
        }

        List<Layer> layers = new List<Layer>();
        foreach (object co in cuts)
        {
            Dictionary<string, object> cut = Obj(co);
            int pi = (int)Num(cut, "pose", 0);
            Pose p = poses[pi];
            if (cut.ContainsKey("keep"))
            {
                string id = Str(cut, "id", "");
                if (want != null && !want.Contains(id)) continue;
                Layer l = RegionCut(px, W, H, p, cut, data, scale, lo, hi);
                l.Id = id; l.Part = Str(cut, "part", id); l.Pose = pi;
                layers.Add(l);
            }
            else
                foreach (Layer l in DiffCut(px, W, H, p, cut, data, scale))
                    if (want == null || want.Contains(l.Id)) { l.Pose = pi; layers.Add(l); }
        }

        // Each layer into its anchor's space at the game's density.
        Directory.CreateDirectory(outDir);
        string partsPath = Path.Combine(outDir, "parts.json");
        Dictionary<string, object> parts = File.Exists(partsPath) ? LoadJson(partsPath) : new Dictionary<string, object>();
        Dictionary<string, Sprite> made = new Dictionary<string, Sprite>();
        foreach (Layer l in layers)
        {
            Pose p = poses[l.Pose];
            Sprite s = ToPart(l, p, scale, density);
            if (s == null)
            {
                // An earlier cut of this id would otherwise stay in parts\ and pass for this one.
                parts.Remove(l.Id);
                File.Delete(Path.Combine(outDir, l.Id + ".png"));
                log.AppendLine(l.Id + ": EMPTY (nothing new found there; any earlier cut of it removed)" + (l.Note == null ? "" : "; " + l.Note));
                continue;
            }
            s.Image.Save(Path.Combine(outDir, l.Id + ".png"), ImageFormat.Png);
            parts[l.Id] = new object[] { R(s.X0), R(s.Y0), R(s.X1), R(s.Y1), 0, s.Image.Width, s.Image.Height };
            made[l.Id] = s;
            log.AppendLine(string.Format(Inv, "{0}: {1}x{2} px, box [{3:0.#}, {4:0.#}, {5:0.#}, {6:0.#}] in {7} space (pose {8})",
                l.Id, s.Image.Width, s.Image.Height, s.X0, s.Y0, s.X1, s.Y1, l.Anchor.S, l.Pose + 1));
        }
        File.WriteAllText(partsPath, ToJson(parts));
        File.WriteAllText(Path.Combine(outDir, "parts.js"), "window.ART_PARTS=" + ToJson(parts) + ";\n");
        if (made.Count > 0) ContextCheck(px, W, H, poses, layers, made, data, scale, density, Path.Combine(outDir, "_check.png"));
        return log.ToString();
    }

    static Layer RegionCut(byte[] px, int W, int H, Pose p, Dictionary<string, object> cut, string data, double scale, int lo, int hi)
    {
        int w = p.Rect.Width, h = p.Rect.Height, n = w * h;
        El a = Find(p.Els, Obj(cut["anchor"]));
        double[] k = Nums(cut["keep"]), sm = SheetM(p, a, scale), inv = Inv6(sm);
        // Where another symbol shows in our render: in front of the anchor, or behind it outside the anchor's sprite.
        // Other copies of the anchor's symbol (the far hand) are redrawn too, so they are not protected. With a seed
        // the outline already keeps neighbours out; symbols behind the anchor are then left unprotected, so that a part
        // drawn over them in the same colour (a glove over its cuff) keeps its pixels.
        int ai = p.Els.IndexOf(a);
        Func<Func<El, bool>, bool[]> mask = f => Mask(RenderPose(p.Els, data, w, h, p.Ox, p.Oy, scale, f, null, Color.White, Color.Transparent), n);
        bool[] anchorM = mask(e => e == a), frontM = mask(e => p.Els.IndexOf(e) < ai && e.S != a.S), backM = mask(e => p.Els.IndexOf(e) > ai && e.S != a.S);
        bool[] others = new bool[n];
        bool seeded = cut.ContainsKey("seed");
        for (int i = 0; i < n; i++) others[i] = frontM[i] || (!seeded && backM[i] && !anchorM[i]);
        float[] rgba = new float[n * 4];
        double[] col = new double[3];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                double sx = p.Rect.X + x + 0.5, sy = p.Rect.Y + y + 0.5;
                PointF loc = Ap(inv, sx, sy);
                if (loc.X < k[0] || loc.X > k[2] || loc.Y < k[1] || loc.Y > k[3]) continue;
                Sample(px, W, H, p.Reg, sx, sy, col);
                byte r = (byte)col[0], g = (byte)col[1], b = (byte)col[2], al;
                KeyPixel(ref r, ref g, ref b, out al, lo, hi);
                if (al == 0) continue;
                int i = y * w + x;
                // An unchanged pixel of another element (the cuff's end, a sleeve) is not part of the new drawing.
                if (others[i] && NearOrig(p.Orig, w, h, x, y, r, g, b) < 45) continue;
                float fa = al / 255f;
                rgba[i * 4] = r * fa; rgba[i * 4 + 1] = g * fa; rgba[i * 4 + 2] = b * fa; rgba[i * 4 + 3] = fa;
            }
        string note = null;
        if (seeded && !SeedFill(rgba, w, h, p, sm, Nums(cut["seed"]), scale))
            note = "the seed fell on background or a line, not inside a drawing: the new piece is not where the anchor is " +
                "(the model moved it; see the check) or the seed needs moving";
        KeepMain(rgba, w, h);
        return new Layer { Anchor = a, Rgba = rgba, Note = note };
    }

    // Keeps only the drawing enclosed by its own outline around a seed point: the light pixels reachable from the seed
    // ([x, y, r] in the anchor's space) without crossing a dark line, plus the outline around them. Separates a hand
    // from the other hand drawn behind it in the same colours.
    static bool SeedFill(float[] rgba, int w, int h, Pose p, double[] sm, double[] seed, double scale)
    {
        int n = w * h;
        Func<int, double> lum = i => rgba[i * 4 + 3] <= 0 ? 0 : (0.3 * rgba[i * 4] + 0.59 * rgba[i * 4 + 1] + 0.11 * rgba[i * 4 + 2]) / rgba[i * 4 + 3];
        Func<int, bool> open = i => rgba[i * 4 + 3] > 0.5f && lum(i) >= 80;
        bool[] inner = new bool[n];
        Stack<int> st = new Stack<int>();
        PointF c = Ap(sm, seed[0], seed[1]);
        double rad = seed[2] * scale;
        for (int y = Math.Max(0, (int)(c.Y - p.Rect.Y - rad)); y <= Math.Min(h - 1, (int)(c.Y - p.Rect.Y + rad)); y++)
            for (int x = Math.Max(0, (int)(c.X - p.Rect.X - rad)); x <= Math.Min(w - 1, (int)(c.X - p.Rect.X + rad)); x++)
            {
                int i = y * w + x;
                double dx = x + 0.5 - (c.X - p.Rect.X), dy = y + 0.5 - (c.Y - p.Rect.Y);
                if (dx * dx + dy * dy <= rad * rad && open(i) && !inner[i]) { inner[i] = true; st.Push(i); }
            }
        bool found = st.Count > 0;
        while (st.Count > 0)
        {
            int q = st.Pop(), qx = q % w, qy = q / w;
            for (int k = 0; k < 4; k++)
            {
                int nx = qx + (k == 0 ? 1 : k == 1 ? -1 : 0), ny = qy + (k == 2 ? 1 : k == 3 ? -1 : 0);
                if (nx < 0 || ny < 0 || nx >= w || ny >= h) continue;
                int ni = ny * w + nx;
                if (!inner[ni] && open(ni)) { inner[ni] = true; st.Push(ni); }
            }
        }
        // The outline: dark or edge pixels within an outline's width of the inside.
        bool[] near = Morph(inner, w, h, (int)Math.Ceiling(3 * scale), true);
        for (int i = 0; i < n; i++)
            if (!inner[i] && !(near[i] && (lum(i) < 150 || rgba[i * 4 + 3] < 0.9f)))
                rgba[i * 4] = rgba[i * 4 + 1] = rgba[i * 4 + 2] = rgba[i * 4 + 3] = 0;
        return found;
    }

    // Smallest colour distance between (r, g, b) and our render around (x, y) (tolerates a pixel of misregistration).
    static double NearOrig(byte[] o, int w, int h, int x, int y, double r, double g, double b)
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

    // Connected blobs (alpha above 0.25, 8-neighbours) of a layer, as labels; tiny ones get 0.
    static int[] Blobs(float[] rgba, int w, int h, int minArea, out List<int> sizes)
    {
        int[] lab = new int[w * h];
        sizes = new List<int> { 0 };
        Stack<int> st = new Stack<int>();
        for (int i = 0; i < w * h; i++)
        {
            if (lab[i] != 0 || rgba[i * 4 + 3] <= 0.25f) continue;
            int id = sizes.Count, cnt = 0;
            sizes.Add(0);
            lab[i] = id; st.Push(i);
            while (st.Count > 0)
            {
                int q = st.Pop(), qx = q % w, qy = q / w;
                cnt++;
                for (int dy = -1; dy <= 1; dy++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        int nx = qx + dx, ny = qy + dy;
                        if (nx < 0 || ny < 0 || nx >= w || ny >= h) continue;
                        int ni = ny * w + nx;
                        if (lab[ni] != 0 || rgba[ni * 4 + 3] <= 0.25f) continue;
                        lab[ni] = id; st.Push(ni);
                    }
            }
            sizes[id] = cnt;
        }
        for (int i = 0; i < w * h; i++) if (lab[i] != 0 && sizes[lab[i]] < minArea) lab[i] = 0;
        // Faint edge pixels join the blob they touch (2 px).
        for (int pass = 0; pass < 2; pass++)
        {
            int[] nl = (int[])lab.Clone();
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int i = y * w + x;
                    if (lab[i] != 0 || rgba[i * 4 + 3] <= 0) continue;
                    for (int k = 0; k < 9 && nl[i] == 0; k++)
                    {
                        int nx = x + k % 3 - 1, ny = y + k / 3 - 1;
                        if (nx >= 0 && ny >= 0 && nx < w && ny < h && lab[ny * w + nx] != 0) nl[i] = lab[ny * w + nx];
                    }
                }
            lab = nl;
        }
        return lab;
    }

    // Keeps the main drawing (the biggest blob and any other at least a fifth of it); clears stray bits.
    static void KeepMain(float[] rgba, int w, int h)
    {
        List<int> sizes;
        int[] lab = Blobs(rgba, w, h, 1, out sizes);
        int max = sizes.Max();
        for (int i = 0; i < w * h; i++)
            if (lab[i] == 0 || sizes[lab[i]] < max / 5) { rgba[i * 4] = rgba[i * 4 + 1] = rgba[i * 4 + 2] = rgba[i * 4 + 3] = 0; }
    }

    static List<Layer> DiffCut(byte[] px, int W, int H, Pose p, Dictionary<string, object> cut, string data, double scale)
    {
        int w = p.Rect.Width, h = p.Rect.Height, n = w * h;
        string within = Str(cut, "within", "");
        HashSet<string> remove = new HashSet<string>(List(cut, "remove").Select(o => Convert.ToString(o, Inv)));
        int wi = p.Els.FindIndex(e => e.S == within);
        if (wi < 0) throw new Exception("symbol " + within + " not in the pose");
        bool[] inside = Morph(Mask(RenderPose(p.Els, data, w, h, p.Ox, p.Oy, scale, e => e.S == within, null, Color.White, Color.Transparent), n),
            w, h, (int)Num(cut, "erode", 3), false);
        bool[] front = Morph(Mask(RenderPose(p.Els, data, w, h, p.Ox, p.Oy, scale,
            e => p.Els.IndexOf(e) < wi && !remove.Contains(e.S), null, Color.White, Color.Transparent), n), w, h, 2, true);
        byte[] bare = RenderPose(p.Els, data, w, h, p.Ox, p.Oy, scale, e => !remove.Contains(e.S), null, null, Key);
        double dlo = Num(cut, "diffLow", 22), dhi = Num(cut, "diffHigh", 70);

        // Colour drift of the returned image over the area (median per channel): the model may shift the skin a little.
        List<double>[] dif = { new List<double>(), new List<double>(), new List<double>() };
        double[] col = new double[3];
        double[][] ret = new double[n][];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int i = y * w + x;
                if (!inside[i] || front[i]) continue;
                Sample(px, W, H, p.Reg, p.Rect.X + x + 0.5, p.Rect.Y + y + 0.5, col);
                ret[i] = (double[])col.Clone();
                dif[0].Add(col[0] - bare[i * 4 + 2]); dif[1].Add(col[1] - bare[i * 4 + 1]); dif[2].Add(col[2] - bare[i * 4]);
            }
        double[] drift = dif.Select(d => { d.Sort(); return d.Count == 0 ? 0 : d[d.Count / 2]; }).ToArray();
        float[] all = new float[n * 4];
        for (int i = 0; i < n; i++)
        {
            if (ret[i] == null) continue;
            double r = ret[i][0] - drift[0], g = ret[i][1] - drift[1], b = ret[i][2] - drift[2];
            double d = NearOrig(bare, w, h, i % w, i / w, r, g, b);
            double al = Math.Max(0, Math.Min(1, (d - dlo) / (dhi - dlo)));
            if (al <= 0) continue;
            // Unmix from the skin underneath: c = al * f + (1 - al) * skin.
            double br = bare[i * 4 + 2], bg = bare[i * 4 + 1], bb = bare[i * 4];
            double fr = Math.Max(0, Math.Min(255, (r - (1 - al) * br) / al)), fg = Math.Max(0, Math.Min(255, (g - (1 - al) * bg) / al)),
                fb = Math.Max(0, Math.Min(255, (b - (1 - al) * bb) / al));
            all[i * 4] = (float)(fr * al); all[i * 4 + 1] = (float)(fg * al); all[i * 4 + 2] = (float)(fb * al); all[i * 4 + 3] = (float)al;
        }
        List<int> sizes;
        int[] lab = Blobs(all, w, h, (int)Num(cut, "minArea", 8), out sizes);
        // Each blob goes to the output whose anchor (the centre of what its game sprite draws) is nearest. With two
        // outputs (eyes and mouth) only the height in the first anchor's own space counts (its y axis: the face's vertical,
        // tilted with the head), and the blobs are split at the empty gap between the anchors nearest their middle: an
        // eye far to the side, or drawn lower than the game's, stays with the other eye.
        List<Layer> outs = new List<Layer>();
        List<PointF> centres = new List<PointF>();
        foreach (object oo in List(cut, "outputs"))
        {
            Dictionary<string, object> o = Obj(oo);
            El a = Find(p.Els, Obj(o["anchor"]));
            Sprite s = a.Key != null ? GetSprite(data, a.Key) : null;
            double[] sm = SheetM(p, a, scale);
            PointF ctr = s != null ? Ap(sm, DrawnCentre(s).X, DrawnCentre(s).Y) : Ap(sm, 0, 0);
            centres.Add(new PointF(ctr.X - p.Rect.X, ctr.Y - p.Rect.Y));
            outs.Add(new Layer { Id = Str(o, "id", ""), Part = Str(o, "part", Str(o, "id", "")), Anchor = a, Rgba = new float[n * 4] });
        }
        double[] bx = new double[sizes.Count], by = new double[sizes.Count];
        int[] cnt = new int[sizes.Count];
        for (int i = 0; i < n; i++) if (lab[i] != 0) { bx[lab[i]] += i % w; by[lab[i]] += i / w; cnt[lab[i]]++; }
        for (int b = 1; b < sizes.Count; b++) { sizes[b] = cnt[b]; if (cnt[b] > 0) { bx[b] /= cnt[b]; by[b] /= cnt[b]; } }
        int[] owner = new int[sizes.Count];
        if (centres.Count == 2)
        {
            double[] m0 = SheetM(p, outs[0].Anchor, scale);
            double ul = Math.Sqrt(m0[1] * m0[1] + m0[4] * m0[4]), ux = m0[1] / ul, uy = m0[4] / ul;
            double len = (centres[1].X - centres[0].X) * ux + (centres[1].Y - centres[0].Y) * uy;
            // Each blob's extent along the line (0 at the first anchor), then the gaps between them.
            double[] t0 = Enumerable.Repeat(double.MaxValue, sizes.Count).ToArray(), t1 = Enumerable.Repeat(double.MinValue, sizes.Count).ToArray();
            for (int i = 0; i < n; i++)
                if (lab[i] != 0)
                {
                    double t = (i % w - centres[0].X) * ux + (i / w - centres[0].Y) * uy;
                    t0[lab[i]] = Math.Min(t0[lab[i]], t); t1[lab[i]] = Math.Max(t1[lab[i]], t);
                }
            List<int> order = Enumerable.Range(1, sizes.Count - 1).Where(b => t0[b] <= t1[b]).OrderBy(b => t0[b]).ToList();
            double split = len / 2, bestGap = double.MaxValue, reach = double.MinValue;
            foreach (int b in order)
            {
                if (reach > double.MinValue && t0[b] > reach)
                {
                    double mid = (reach + t0[b]) / 2;
                    if (mid > 0 && mid < len && Math.Abs(mid - len / 2) < bestGap) { bestGap = Math.Abs(mid - len / 2); split = mid; }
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
                double cx = bx[b], cy = by[b], bestD = double.MaxValue;
                for (int o = 0; o < centres.Count; o++)
                {
                    double dd = (cx - centres[o].X) * (cx - centres[o].X) + (cy - centres[o].Y) * (cy - centres[o].Y);
                    if (dd < bestD) { bestD = dd; owner[b] = o; }
                }
            }
        for (int i = 0; i < n; i++)
            if (lab[i] != 0) Array.Copy(all, i * 4, outs[owner[lab[i]]].Rgba, i * 4, 4);
        return outs;
    }

    // The alpha-weighted centre of a sprite's drawing, in its own space (its box is often mostly empty).
    static PointF DrawnCentre(Sprite s)
    {
        byte[] px = Pixels(s.Image);
        int w = s.Image.Width, h = s.Image.Height;
        double sx = 0, sy = 0, sa = 0;
        for (int i = 0; i < w * h; i++)
        {
            double a = px[i * 4 + 3];
            sx += a * (i % w + 0.5); sy += a * (i / w + 0.5); sa += a;
        }
        if (sa == 0) return new PointF((float)((s.X0 + s.X1) / 2), (float)((s.Y0 + s.Y1) / 2));
        return new PointF((float)(s.X0 + sx / sa * (s.X1 - s.X0) / w), (float)(s.Y0 + sy / sa * (s.Y1 - s.Y0) / h));
    }

    // Resamples a layer (panel px) into its anchor element's space at density px per anim unit (3x3 supersampling),
    // cropped to the drawing: the format of "art.ps1 cut" (box in anim units around the pivot).
    static Sprite ToPart(Layer l, Pose p, double scale, double density)
    {
        int w = p.Rect.Width, h = p.Rect.Height;
        double[] sm = SheetM(p, l.Anchor, scale), inv = Inv6(sm);
        double lx0 = double.MaxValue, ly0 = double.MaxValue, lx1 = double.MinValue, ly1 = double.MinValue;
        for (int i = 0; i < w * h; i++)
        {
            if (l.Rgba[i * 4 + 3] <= 0.02f) continue;
            double sx = p.Rect.X + i % w, sy = p.Rect.Y + i / w;
            foreach (PointF q in new[] { Ap(inv, sx, sy), Ap(inv, sx + 1, sy), Ap(inv, sx, sy + 1), Ap(inv, sx + 1, sy + 1) })
            { lx0 = Math.Min(lx0, q.X); ly0 = Math.Min(ly0, q.Y); lx1 = Math.Max(lx1, q.X); ly1 = Math.Max(ly1, q.Y); }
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
                    PointF q = Ap(sm, ux, uy);
                    double x = q.X - p.Rect.X - 0.5, y = q.Y - p.Rect.Y - 0.5;
                    int xi = (int)Math.Floor(x), yi = (int)Math.Floor(y);
                    double fx = x - xi, fy = y - yi;
                    for (int c4 = 0; c4 < 4; c4++)
                    {
                        int xx = xi + (c4 & 1), yy = yi + (c4 >> 1);
                        if (xx < 0 || yy < 0 || xx >= w || yy >= h) continue;
                        double wg = ((c4 & 1) == 1 ? fx : 1 - fx) * ((c4 >> 1) == 1 ? fy : 1 - fy) / 9;
                        int s = (yy * w + xx) * 4;
                        r += wg * l.Rgba[s]; g += wg * l.Rgba[s + 1]; b += wg * l.Rgba[s + 2]; a += wg * l.Rgba[s + 3];
                    }
                }
                int d = (j * ow + i) * 4;
                if (a > 0.001) { o[d + 2] = (byte)Math.Min(255, r / a); o[d + 1] = (byte)Math.Min(255, g / a); o[d] = (byte)Math.Min(255, b / a); }
                o[d + 3] = (byte)Math.Min(255, Math.Round(a * 255));
            }
        // Crop to the drawing (alpha above 6, one pixel of margin).
        int minX = ow, minY = oh, maxX = -1, maxY = -1;
        for (int j = 0; j < oh; j++)
            for (int i = 0; i < ow; i++)
                if (o[(j * ow + i) * 4 + 3] > 6) { minX = Math.Min(minX, i); maxX = Math.Max(maxX, i); minY = Math.Min(minY, j); maxY = Math.Max(maxY, j); }
        if (maxX < 0) return null;
        minX = Math.Max(0, minX - 1); minY = Math.Max(0, minY - 1); maxX = Math.Min(ow - 1, maxX + 1); maxY = Math.Min(oh - 1, maxY + 1);
        Rectangle crop = Rectangle.FromLTRB(minX, minY, maxX + 1, maxY + 1);
        Bitmap full = FromPixels(o, ow, oh);
        return new Sprite
        {
            Image = full.Clone(crop, PixelFormat.Format32bppArgb),
            X0 = x0 + crop.Left / density, Y0 = y0 + crop.Top / density, X1 = x0 + crop.Right / density, Y1 = y0 + crop.Bottom / density
        };
    }

    // Per pose: what came back (registered onto our panel), our render, and the pose re-assembled from the cut parts
    // (they should look like what came back); then each part at 2x on dark and light ground with its pivot.
    static void ContextCheck(byte[] px, int W, int H, List<Pose> poses, List<Layer> layers, Dictionary<string, Sprite> made,
        string data, double scale, double density, string path)
    {
        List<int> used = layers.Select(l => l.Pose).Distinct().OrderBy(i => i).ToList();
        const int pad = 10;
        Font f = new Font("Arial", 10);
        Pose p0 = poses[used[0]];
        int pw = p0.Rect.Width, ph = p0.Rect.Height, rowW = 3 * pw + 4 * pad;
        int partsW = made.Values.Sum(s => 2 * (int)Math.Ceiling(s.Image.Width * 2.0) + 3 * pad) + pad;
        int partsH = made.Values.Max(s => s.Image.Height * 2) + 30;
        int sw = Math.Max(rowW, partsW), sh = used.Count * (ph + 24 + pad) + partsH + 2 * pad;
        Bitmap sheet = new Bitmap(sw, sh);
        using (Graphics g = Graphics.FromImage(sheet))
        {
            g.Clear(Color.FromArgb(40, 44, 52));
            int y = pad;
            foreach (int pi in used)
            {
                Pose p = poses[pi];
                int w = p.Rect.Width, h = p.Rect.Height;
                // The parts cut from this pose first, then those from the others.
                Dictionary<string, Sprite> byPart = new Dictionary<string, Sprite>();
                foreach (Layer l in layers.OrderBy(q => q.Pose == pi ? 0 : 1))
                    if (made.ContainsKey(l.Id) && !byPart.ContainsKey(l.Part)) byPart[l.Part] = made[l.Id];
                byte[] back = new byte[w * h * 4];
                double[] col = new double[3];
                for (int yy = 0; yy < h; yy++)
                    for (int xx = 0; xx < w; xx++)
                    {
                        Sample(px, W, H, p.Reg, p.Rect.X + xx + 0.5, p.Rect.Y + yy + 0.5, col);
                        int i = (yy * w + xx) * 4;
                        back[i + 2] = (byte)col[0]; back[i + 1] = (byte)col[1]; back[i] = (byte)col[2]; back[i + 3] = 255;
                    }
                byte[] re = RenderPose(p.Els, data, w, h, p.Ox, p.Oy, scale, null,
                    e => e.Part != null && byPart.ContainsKey(e.Part) ? byPart[e.Part] : null, null, Key);
                string[] labels = { "pose " + (pi + 1) + ": returned (registered)", "our render", "re-assembled from the cut parts" };
                byte[][] imgs = { back, p.Orig, re };
                for (int k = 0; k < 3; k++)
                {
                    int x = pad + k * (w + pad);
                    g.DrawString(labels[k], f, Brushes.White, x, y);
                    using (Bitmap b = FromPixels(imgs[k], w, h)) g.DrawImageUnscaled(b, x, y + 18);
                }
                y += h + 24 + pad;
            }
            int px0 = pad;
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            foreach (KeyValuePair<string, Sprite> kv in made)
            {
                Sprite s = kv.Value;
                int iw = s.Image.Width * 2, ih = s.Image.Height * 2;
                g.DrawString(kv.Key, f, Brushes.White, px0, y);
                for (int bg = 0; bg < 2; bg++)
                {
                    int x = px0 + bg * (iw + pad);
                    using (SolidBrush b = new SolidBrush(bg == 0 ? Color.FromArgb(70, 80, 100) : Color.FromArgb(225, 225, 220))) g.FillRectangle(b, x, y + 18, iw, ih);
                    g.DrawImage(s.Image, x, y + 18, iw, ih);
                    float cx = (float)(x + -s.X0 * density * 2), cy = (float)(y + 18 + -s.Y0 * density * 2);
                    g.DrawLine(Pens.Red, cx - 6, cy, cx + 6, cy);
                    g.DrawLine(Pens.Red, cx, cy - 6, cx, cy + 6);
                }
                px0 += 2 * iw + 3 * pad;
            }
        }
        sheet.Save(path, ImageFormat.Png);
    }
}
