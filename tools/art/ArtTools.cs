// Template sheets for image-model art jobs, cutting the returned image into game parts, and rendering game frames.
// Compiled by art.ps1 with Add-Type (Windows PowerShell 5.1: C# 5, System.Drawing, System.Web.Extensions).
// The process: the oni-modding skill, reference/art-with-gemini.md.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

public static partial class ArtTools
{
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    // The key colour the image model paints on, and the darker green of the guide silhouettes (keyed out as well).
    static readonly Color Key = Color.FromArgb(0, 255, 0);
    static readonly Color RefBack = Color.FromArgb(205, 205, 200);

    // Sheet aspect ratios image models return without cropping; a sheet is padded to the nearest one.
    static readonly double[] Ratios = { 1.0, 4.0 / 3, 3.0 / 4, 3.0 / 2, 2.0 / 3, 16.0 / 9, 9.0 / 16, 5.0 / 4, 4.0 / 5 };

    // ---- JSON ------------------------------------------------------------------------------------------------------

    public static Dictionary<string, object> LoadJson(string path)
    {
        string t = File.ReadAllText(path);
        int i = t.IndexOf('{'), j = t.LastIndexOf('}');
        JavaScriptSerializer js = new JavaScriptSerializer();
        js.MaxJsonLength = int.MaxValue;
        return (Dictionary<string, object>)js.DeserializeObject(t.Substring(i, j - i + 1));
    }

    static string ToJson(object o)
    {
        JavaScriptSerializer js = new JavaScriptSerializer();
        js.MaxJsonLength = int.MaxValue;
        return js.Serialize(o);
    }

    static double D(object o) { return Convert.ToDouble(o, Inv); }

    static double[] Nums(object o)
    {
        object[] a = (object[])o;
        double[] r = new double[a.Length];
        for (int i = 0; i < a.Length; i++) r[i] = D(a[i]);
        return r;
    }

    static Dictionary<string, object> Obj(object o) { return (Dictionary<string, object>)o; }

    static object[] List(Dictionary<string, object> d, string k)
    {
        object v;
        return d.TryGetValue(k, out v) && v != null ? (object[])v : new object[0];
    }

    static string Str(Dictionary<string, object> d, string k, string def)
    {
        object v;
        return d.TryGetValue(k, out v) && v != null ? Convert.ToString(v, Inv) : def;
    }

    static double Num(Dictionary<string, object> d, string k, double def)
    {
        object v;
        return d.TryGetValue(k, out v) && v != null ? D(v) : def;
    }

    static double R(double v) { return Math.Round(v, 3); }

    // ---- sprites -----------------------------------------------------------------------------------------------------

    // A part image and its box in anim units relative to the symbol pivot (x right, y down).
    public sealed class Sprite
    {
        public Bitmap Image;
        public double X0, Y0, X1, Y1;
    }

    // Sprites of an export folder (data.json "sprites" from ArtExport) or a cut folder (parts.json), cached by path.
    static readonly Dictionary<string, Dictionary<string, object>> Indexes = new Dictionary<string, Dictionary<string, object>>();
    static readonly Dictionary<string, Sprite> Cache = new Dictionary<string, Sprite>();

    public static Sprite GetSprite(string dir, string key)
    {
        string cacheKey = dir + "|" + key;
        Sprite s;
        if (Cache.TryGetValue(cacheKey, out s)) return s;
        Dictionary<string, object> idx;
        if (!Indexes.TryGetValue(dir, out idx))
        {
            string pj = Path.Combine(dir, "parts.json"), dj = Path.Combine(dir, "data.json");
            idx = File.Exists(pj) ? LoadJson(pj) : File.Exists(dj) ? Obj(LoadJson(dj)["sprites"]) : new Dictionary<string, object>();
            Indexes[dir] = idx;
        }
        object box;
        string png = Path.Combine(dir, key + ".png");
        if (!idx.TryGetValue(key, out box) || !File.Exists(png)) return Cache[cacheKey] = null;
        double[] b = Nums(box);
        s = new Sprite { Image = LoadBitmap(png), X0 = b[0], Y0 = b[1], X1 = b[2], Y1 = b[3] };
        return Cache[cacheKey] = s;
    }

    static Bitmap LoadBitmap(string path)
    {
        using (Bitmap b = new Bitmap(path)) return new Bitmap(b);
    }

    static Sprite PartSprite(Dictionary<string, object> part, string baseDir, string defaultData)
    {
        string png = Str(part, "png", null);
        if (png != null)
        {
            double[] b = Nums(part["box"]);
            return new Sprite { Image = LoadBitmap(Path.Combine(baseDir, png)), X0 = b[0], Y0 = b[1], X1 = b[2], Y1 = b[3] };
        }
        string data = Path.Combine(baseDir, Str(part, "data", defaultData ?? "."));
        Sprite s = GetSprite(data, Str(part, "sprite", ""));
        if (s == null) throw new Exception("sprite " + Str(part, "sprite", "?") + " not found in " + data);
        return s;
    }

    static Matrix PartMatrix(Dictionary<string, object> part)
    {
        object m;
        if (!part.TryGetValue("m", out m) || m == null) return new Matrix();
        double[] a = Nums(m);
        // Anim matrices: x' = m00 x + m01 y + m02, y' = m10 x + m11 y + m12 (order m00 m01 m02 m10 m11 m12).
        return new Matrix((float)a[0], (float)a[3], (float)a[1], (float)a[4], (float)a[2], (float)a[5]);
    }

    static void DrawSprite(Graphics g, Sprite s, Matrix element, Matrix view, ImageAttributes attr)
    {
        Matrix m = element.Clone();
        m.Multiply(view, MatrixOrder.Append);
        g.Transform = m;
        RectangleF dest = new RectangleF((float)s.X0, (float)s.Y0, (float)(s.X1 - s.X0), (float)(s.Y1 - s.Y0));
        if (attr == null) g.DrawImage(s.Image, dest);
        else
        {
            PointF[] pts = { new PointF(dest.Left, dest.Top), new PointF(dest.Right, dest.Top), new PointF(dest.Left, dest.Bottom) };
            g.DrawImage(s.Image, pts, new RectangleF(0, 0, s.Image.Width, s.Image.Height), GraphicsUnit.Pixel, attr);
        }
        g.ResetTransform();
    }

    static ImageAttributes Silhouette(Color c)
    {
        ColorMatrix cm = new ColorMatrix(new float[][]
        {
            new float[] { 0, 0, 0, 0, 0 }, new float[] { 0, 0, 0, 0, 0 }, new float[] { 0, 0, 0, 0, 0 },
            new float[] { 0, 0, 0, 1, 0 }, new float[] { c.R / 255f, c.G / 255f, c.B / 255f, 0, 1 }
        });
        ImageAttributes a = new ImageAttributes();
        a.SetColorMatrix(cm);
        return a;
    }

    static Graphics Hq(Image b)
    {
        Graphics g = Graphics.FromImage(b);
        g.SmoothingMode = SmoothingMode.HighQuality;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        return g;
    }

    // ---- template ----------------------------------------------------------------------------------------------------

    // Writes <out>\template.png and <out>\layout.json from a job file (format: reference/art-with-gemini.md).
    public static string Template(string jobPath, string outDir)
    {
        Dictionary<string, object> job = LoadJson(jobPath);
        string baseDir = Path.GetDirectoryName(Path.GetFullPath(jobPath));
        string data = Str(job, "data", null);
        double scale = Num(job, "scale", 2), density = Num(job, "density", 1);
        int maxW = (int)Num(job, "maxWidth", 1500), margin = 16, gap = 14, labelH = 20, ctxW = (int)Num(job, "contextWidth", 0);
        Color guide = ColorTranslator.FromHtml(Str(job, "guideColor", "#008000"));
        Font titleFont = new Font("Arial", 18, FontStyle.Bold), secFont = new Font("Arial", 14, FontStyle.Bold), labFont = new Font("Arial", 11, FontStyle.Bold);

        // Pass 1: layout.
        int x0 = margin + (ctxW > 0 ? ctxW + 2 * gap : 0), y = margin + 34;
        List<object[]> cells = new List<object[]>(); // {slot, refIndex(-1 = new), rect}
        List<object[]> titles = new List<object[]>();
        int right = x0;
        foreach (object so in List(job, "sections"))
        {
            Dictionary<string, object> sec = Obj(so);
            string st = Str(sec, "title", null);
            if (st != null) { titles.Add(new object[] { st, new Point(x0, y) }); y += 26; }
            int x = x0, rowH = 0;
            foreach (object lo in List(sec, "slots"))
            {
                Dictionary<string, object> slot = Obj(lo);
                double[] cv = Nums(slot["canvas"]);
                int cw = (int)Math.Round((cv[2] - cv[0]) * scale), ch = (int)Math.Round((cv[3] - cv[1]) * scale);
                int n = List(slot, "refs").Length + 1, gw = n * cw + (n - 1) * 6;
                if (x > x0 && x + gw > maxW - margin) { x = x0; y += rowH + gap; rowH = 0; }
                for (int i = 0; i < n; i++)
                    cells.Add(new object[] { slot, i == n - 1 ? -1 : i, new Rectangle(x + i * (cw + 6), y + labelH, cw, ch) });
                x += gw + gap * 2;
                right = Math.Max(right, x - gap * 2);
                rowH = Math.Max(rowH, labelH + ch);
            }
            y += rowH + gap + 6;
        }
        int ctxH = margin + 34;
        List<object[]> ctx = new List<object[]>();
        foreach (object co in List(job, "context"))
        {
            Dictionary<string, object> c = Obj(co);
            Bitmap img = LoadBitmap(Path.Combine(baseDir, Str(c, "image", "")));
            int w = ctxW, h = (int)Math.Round(img.Height * (double)ctxW / img.Width);
            ctx.Add(new object[] { img, Str(c, "label", ""), new Rectangle(margin, ctxH + labelH, w, h) });
            ctxH += labelH + h + gap;
        }
        int W = Math.Max(right + margin, 400), H = Math.Max(y, ctxH) + margin;
        // Pad to the nearest standard ratio (only grows).
        double best = Ratios.OrderBy(r => Math.Abs(Math.Log(r * H / W))).First();
        if (best * H > W) W = (int)Math.Ceiling(best * H); else H = (int)Math.Ceiling(W / best);

        // Pass 2: draw.
        Bitmap sheet = new Bitmap(W, H, PixelFormat.Format32bppArgb);
        Graphics g = Hq(sheet);
        g.Clear(Color.White);
        g.DrawString(Str(job, "title", ""), titleFont, Brushes.Black, margin, margin);
        foreach (object[] t in titles) g.DrawString((string)t[0], secFont, Brushes.Black, (Point)t[1]);
        foreach (object[] c in ctx)
        {
            Rectangle r = (Rectangle)c[2];
            g.DrawString((string)c[1], labFont, Brushes.Black, r.X, r.Y - labelH + 2);
            g.DrawImage((Bitmap)c[0], r);
        }
        List<object> slotsOut = new List<object>();
        foreach (object[] cell in cells)
        {
            Dictionary<string, object> slot = (Dictionary<string, object>)cell[0];
            int ri = (int)cell[1];
            Rectangle r = (Rectangle)cell[2];
            double[] cv = Nums(slot["canvas"]);
            Matrix view = new Matrix();
            view.Translate((float)(r.X - cv[0] * scale), (float)(r.Y - cv[1] * scale));
            view.Scale((float)scale, (float)scale);
            g.SetClip(r);
            List<object> guides = new List<object>(List(slot, "guides"));
            string label;
            if (ri >= 0)
            {
                Dictionary<string, object> rf = Obj(List(slot, "refs")[ri]);
                label = Str(rf, "label", "game");
                using (SolidBrush b = new SolidBrush(RefBack)) g.FillRectangle(b, r);
                List<Tuple<int, Dictionary<string, object>>> parts = new List<Tuple<int, Dictionary<string, object>>>();
                foreach (object go in guides) parts.Add(Tuple.Create((int)Num(Obj(go), "z", 0), Obj(go)));
                foreach (object po in List(rf, "parts")) parts.Add(Tuple.Create((int)Num(Obj(po), "z", 1), Obj(po)));
                foreach (Tuple<int, Dictionary<string, object>> p in parts.OrderBy(p => p.Item1))
                    DrawSprite(g, PartSprite(p.Item2, baseDir, data), PartMatrix(p.Item2), view, null);
            }
            else
            {
                label = Str(slot, "label", Str(slot, "id", "?"));
                using (SolidBrush b = new SolidBrush(Key)) g.FillRectangle(b, r);
                using (ImageAttributes sil = Silhouette(guide))
                    foreach (object go in guides) DrawSprite(g, PartSprite(Obj(go), baseDir, data), PartMatrix(Obj(go)), view, sil);
                slotsOut.Add(new Dictionary<string, object>
                {
                    { "id", Str(slot, "id", "") }, { "label", label },
                    { "rect", new[] { r.X, r.Y, r.Width, r.Height } },
                    { "canvas", cv.Select(R).ToArray() }
                });
                if (slot.ContainsKey("partScale")) ((Dictionary<string, object>)slotsOut[slotsOut.Count - 1])["partScale"] = Num(slot, "partScale", 1);
            }
            g.ResetClip();
            g.DrawString(label, labFont, ri >= 0 ? Brushes.DimGray : Brushes.Black, r.X, r.Y - labelH + 2);
        }
        g.Dispose();
        Directory.CreateDirectory(outDir);
        string name = Str(job, "name", "template");
        sheet.Save(Path.Combine(outDir, name + ".png"), ImageFormat.Png);
        Dictionary<string, object> layout = new Dictionary<string, object>
        {
            { "name", name }, { "template", name + ".png" }, { "width", W }, { "height", H },
            { "scale", scale }, { "density", density }, { "slots", slotsOut }
        };
        File.WriteAllText(Path.Combine(outDir, name + ".layout.json"), ToJson(layout));
        return string.Format(Inv, "{0}.png {1}x{2}, {3} slots to draw", name, W, H, slotsOut.Count);
    }

    // ---- cut ---------------------------------------------------------------------------------------------------------

    // Alpha from green dominance (G over max(R, B)): opaque below lo, clear above hi; green spill removed.
    static void KeyPixel(ref byte r, ref byte gr, ref byte b, out byte a, int lo, int hi)
    {
        int mx = Math.Max(r, b), dom = gr - mx;
        a = (byte)(dom <= lo ? 255 : dom >= hi ? 0 : 255 * (hi - dom) / (hi - lo));
        if (gr > mx) gr = (byte)mx;
    }

    static bool IsKey(byte r, byte g, byte b) { return g >= 140 && g - Math.Max(r, b) >= 90; }

    // Finds the green cell near the expected rectangle: the bounding box of the largest bright-green component in a
    // window around it, so a sheet that came back shifted or slightly rescaled still cuts right.
    static Rectangle FindCell(byte[] px, int W, int H, Rectangle expect, out string note)
    {
        int pad = Math.Max(24, Math.Min(expect.Width, expect.Height) / 4);
        Rectangle win = Rectangle.Intersect(new Rectangle(0, 0, W, H), Rectangle.Inflate(expect, pad, pad));
        int[] comp = new int[win.Width * win.Height];
        int bestId = 0, bestN = 0, id = 0;
        Rectangle bestBox = Rectangle.Empty;
        Stack<int> st = new Stack<int>();
        for (int sy = 0; sy < win.Height; sy++)
            for (int sx = 0; sx < win.Width; sx++)
            {
                int si = sy * win.Width + sx;
                if (comp[si] != 0 || !IsKeyAt(px, W, win.X + sx, win.Y + sy)) continue;
                id++;
                int n = 0, minX = sx, maxX = sx, minY = sy, maxY = sy;
                comp[si] = id; st.Push(si);
                while (st.Count > 0)
                {
                    int c = st.Pop(), cx = c % win.Width, cy = c / win.Width;
                    n++;
                    if (cx < minX) minX = cx; if (cx > maxX) maxX = cx; if (cy < minY) minY = cy; if (cy > maxY) maxY = cy;
                    for (int k = 0; k < 4; k++)
                    {
                        int nx = cx + (k == 0 ? 1 : k == 1 ? -1 : 0), ny = cy + (k == 2 ? 1 : k == 3 ? -1 : 0);
                        if (nx < 0 || ny < 0 || nx >= win.Width || ny >= win.Height) continue;
                        int ni = ny * win.Width + nx;
                        if (comp[ni] != 0 || !IsKeyAt(px, W, win.X + nx, win.Y + ny)) continue;
                        comp[ni] = id; st.Push(ni);
                    }
                }
                if (n > bestN) { bestN = n; bestId = id; bestBox = Rectangle.FromLTRB(win.X + minX, win.Y + minY, win.X + maxX + 1, win.Y + maxY + 1); }
            }
        note = null;
        if (bestN == 0) { note = "no green found, cut at the expected place"; return expect; }
        double dw = Math.Abs(bestBox.Width - expect.Width) / (double)expect.Width, dh = Math.Abs(bestBox.Height - expect.Height) / (double)expect.Height;
        if (dw > 0.2 || dh > 0.2)
        {
            note = string.Format(Inv, "green area {0}x{1} differs from the expected {2}x{3}, cut at the expected place", bestBox.Width, bestBox.Height, expect.Width, expect.Height);
            return expect;
        }
        return bestBox;
    }

    static bool IsKeyAt(byte[] px, int W, int x, int y)
    {
        int i = (y * W + x) * 4;
        return IsKey(px[i + 2], px[i + 1], px[i]);
    }

    static byte[] Pixels(Bitmap b)
    {
        BitmapData d = b.LockBits(new Rectangle(0, 0, b.Width, b.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        byte[] px = new byte[b.Width * b.Height * 4];
        for (int y = 0; y < b.Height; y++) System.Runtime.InteropServices.Marshal.Copy(d.Scan0 + y * d.Stride, px, y * b.Width * 4, b.Width * 4);
        b.UnlockBits(d);
        return px;
    }

    static Bitmap FromPixels(byte[] px, int w, int h)
    {
        Bitmap b = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        BitmapData d = b.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        for (int y = 0; y < h; y++) System.Runtime.InteropServices.Marshal.Copy(px, y * w * 4, d.Scan0 + y * d.Stride, w * 4);
        b.UnlockBits(d);
        return b;
    }

    // Cuts a returned sheet: <out>\<slot id>.png at the game's density, parts.json / parts.js (boxes in anim units
    // relative to the pivot, like ArtExport's sprites) and _check.png. only: comma-separated slot ids (others kept).
    public static string Cut(string layoutPath, string imagePath, string outDir, string only, int lo, int hi)
    {
        Dictionary<string, object> layout = LoadJson(layoutPath);
        int W = (int)Num(layout, "width", 0), H = (int)Num(layout, "height", 0);
        double density = Num(layout, "density", 1), scale = Num(layout, "scale", 2);
        StringBuilder log = new StringBuilder();
        Bitmap src = LoadBitmap(imagePath);
        double ra = (double)src.Width / src.Height, ta = (double)W / H;
        if (Math.Abs(Math.Log(ra / ta)) > 0.02)
            log.AppendLine(string.Format(Inv, "warning: the image is {0}x{1}, the template {2}x{3} (other aspect ratio); stretched to fit", src.Width, src.Height, W, H));
        Bitmap img = new Bitmap(W, H, PixelFormat.Format32bppArgb);
        using (Graphics g = Hq(img)) g.DrawImage(src, new Rectangle(0, 0, W, H));
        byte[] px = Pixels(img);
        Directory.CreateDirectory(outDir);
        string partsPath = Path.Combine(outDir, "parts.json");
        Dictionary<string, object> parts = File.Exists(partsPath) ? LoadJson(partsPath) : new Dictionary<string, object>();
        HashSet<string> want = only == null || only.Trim() == "" ? null : new HashSet<string>(only.Split(',').Select(s => s.Trim()));
        List<object[]> checks = new List<object[]>();
        foreach (object so in List(layout, "slots"))
        {
            Dictionary<string, object> slot = Obj(so);
            string id = Str(slot, "id", "");
            if (want != null && !want.Contains(id)) continue;
            double[] rr = Nums(slot["rect"]), cv = Nums(slot["canvas"]);
            Rectangle expect = new Rectangle((int)rr[0], (int)rr[1], (int)rr[2], (int)rr[3]);
            string note;
            Rectangle cell = FindCell(px, W, H, expect, out note);
            // The rim blends into the white sheet: leave it out (and the same strip of the canvas).
            double kx = (cv[2] - cv[0]) / cell.Width, ky = (cv[3] - cv[1]) / cell.Height;
            cell.Inflate(-3, -3);
            cv = new[] { cv[0] + 3 * kx, cv[1] + 3 * ky, cv[2] - 3 * kx, cv[3] - 3 * ky };
            // partScale: the drawing came back bigger or smaller than the game's parts; shrink it about the pivot.
            double ps = Num(slot, "partScale", 1);
            cv = cv.Select(v => v * ps).ToArray();
            // Key the cell at sheet resolution.
            byte[] cpx = new byte[cell.Width * cell.Height * 4];
            for (int y = 0; y < cell.Height; y++)
                for (int x = 0; x < cell.Width; x++)
                {
                    int si = ((cell.Y + y) * W + cell.X + x) * 4, di = (y * cell.Width + x) * 4;
                    byte b = px[si], gg = px[si + 1], r = px[si + 2], a;
                    KeyPixel(ref r, ref gg, ref b, out a, lo, hi);
                    cpx[di] = b; cpx[di + 1] = gg; cpx[di + 2] = r; cpx[di + 3] = a;
                }
            Bitmap keyed = FromPixels(cpx, cell.Width, cell.Height);
            // Scale to the game's density over the slot canvas (premultiplied, so edges do not darken).
            int ow = Math.Max(1, (int)Math.Round((cv[2] - cv[0]) * density)), oh = Math.Max(1, (int)Math.Round((cv[3] - cv[1]) * density));
            Bitmap pm = new Bitmap(ow, oh, PixelFormat.Format32bppPArgb);
            using (Graphics g = Hq(pm))
            {
                g.CompositingMode = CompositingMode.SourceCopy;
                using (ImageAttributes wrap = new ImageAttributes())
                {
                    wrap.SetWrapMode(WrapMode.TileFlipXY);
                    g.DrawImage(keyed, new Rectangle(0, 0, ow, oh), 0, 0, keyed.Width, keyed.Height, GraphicsUnit.Pixel, wrap);
                }
            }
            Bitmap small = new Bitmap(ow, oh, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(small)) { g.CompositingMode = CompositingMode.SourceCopy; g.DrawImageUnscaled(pm, 0, 0); }
            byte[] spx = Pixels(small);
            int minX = ow, minY = oh, maxX = -1, maxY = -1;
            for (int y = 0; y < oh; y++)
                for (int x = 0; x < ow; x++)
                    if (spx[(y * ow + x) * 4 + 3] > 6) { minX = Math.Min(minX, x); maxX = Math.Max(maxX, x); minY = Math.Min(minY, y); maxY = Math.Max(maxY, y); }
            if (maxX < 0) { log.AppendLine(id + ": EMPTY (nothing drawn in the green area)"); continue; }
            minX = Math.Max(0, minX - 1); minY = Math.Max(0, minY - 1); maxX = Math.Min(ow - 1, maxX + 1); maxY = Math.Min(oh - 1, maxY + 1);
            Rectangle crop = Rectangle.FromLTRB(minX, minY, maxX + 1, maxY + 1);
            Bitmap part = small.Clone(crop, PixelFormat.Format32bppArgb);
            part.Save(Path.Combine(outDir, id + ".png"), ImageFormat.Png);
            double bx0 = cv[0] + crop.Left / density, by0 = cv[1] + crop.Top / density;
            double bx1 = cv[0] + crop.Right / density, by1 = cv[1] + crop.Bottom / density;
            parts[id] = new object[] { R(bx0), R(by0), R(bx1), R(by1), 0, crop.Width, crop.Height };
            bool touches = crop.Left == 0 || crop.Top == 0 || crop.Right == ow || crop.Bottom == oh;
            log.AppendLine(string.Format(Inv, "{0}: {1}x{2} px, box [{3:0.#}, {4:0.#}, {5:0.#}, {6:0.#}]{7}{8}", id, crop.Width, crop.Height,
                bx0, by0, bx1, by1, touches ? "; touches the cell edge (cut off?)" : "", note == null ? "" : "; " + note));
            checks.Add(new object[] { id, img.Clone(cell, PixelFormat.Format32bppArgb), part, cv, crop });
        }
        File.WriteAllText(partsPath, ToJson(parts));
        File.WriteAllText(Path.Combine(outDir, "parts.js"), "window.ART_PARTS=" + ToJson(parts) + ";\n");
        if (checks.Count > 0) CheckSheet(checks, density, Path.Combine(outDir, "_check.png"));
        return log.ToString();
    }

    // Each cut part: the returned cell, then the part at 2x on dark and light grounds with its pivot (red cross).
    static void CheckSheet(List<object[]> checks, double density, string path)
    {
        const int pad = 10;
        int rowH = 0, W = 0;
        List<int[]> sizes = new List<int[]>();
        foreach (object[] c in checks)
        {
            Bitmap cell = (Bitmap)c[1], part = (Bitmap)c[2];
            double[] cv = (double[])c[3];
            int cw = (int)Math.Round((cv[2] - cv[0]) * density * 2), ch = (int)Math.Round((cv[3] - cv[1]) * density * 2);
            double k = (double)ch / cell.Height;
            int w = (int)(cell.Width * k) + 2 * cw + 4 * pad;
            sizes.Add(new[] { w, ch, cw });
            W = Math.Max(W, w); rowH += ch + 24 + pad;
        }
        Bitmap sheet = new Bitmap(W + pad, rowH + pad);
        Graphics g = Graphics.FromImage(sheet);
        g.Clear(Color.FromArgb(40, 44, 52));
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        Font f = new Font("Arial", 10);
        int y = pad;
        for (int i = 0; i < checks.Count; i++)
        {
            object[] c = checks[i];
            Bitmap cell = (Bitmap)c[1], part = (Bitmap)c[2];
            double[] cv = (double[])c[3];
            Rectangle crop = (Rectangle)c[4];
            int ch = sizes[i][1], cw = sizes[i][2];
            g.DrawString((string)c[0], f, Brushes.White, pad, y);
            y += 18;
            int x = pad, w0 = (int)(cell.Width * (double)ch / cell.Height);
            g.DrawImage(cell, x, y, w0, ch);
            x += w0 + pad;
            for (int bg = 0; bg < 2; bg++)
            {
                using (SolidBrush b = new SolidBrush(bg == 0 ? Color.FromArgb(70, 80, 100) : Color.FromArgb(225, 225, 220))) g.FillRectangle(b, x, y, cw, ch);
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.DrawImage(part, x + crop.X * 2, y + crop.Y * 2, crop.Width * 2, crop.Height * 2);
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                float px = (float)(x + (0 - cv[0]) * density * 2), py = (float)(y + (0 - cv[1]) * density * 2);
                g.DrawLine(Pens.Red, px - 6, py, px + 6, py);
                g.DrawLine(Pens.Red, px, py - 6, px, py + 6);
                x += cw + pad;
            }
            y += ch + pad + 6;
        }
        g.Dispose();
        sheet.Save(path, ImageFormat.Png);
    }

    // Keys the green out of a whole image (a concept, a single part): transparent, or flattened on a colour.
    public static string KeyImage(string imagePath, string outPath, string background, int lo, int hi)
    {
        Bitmap src = LoadBitmap(imagePath);
        byte[] px = Pixels(src);
        for (int i = 0; i < px.Length; i += 4)
        {
            byte b = px[i], g = px[i + 1], r = px[i + 2], a;
            KeyPixel(ref r, ref g, ref b, out a, lo, hi);
            px[i] = b; px[i + 1] = g; px[i + 2] = r; px[i + 3] = a;
        }
        Bitmap keyed = FromPixels(px, src.Width, src.Height);
        if (!string.IsNullOrEmpty(background))
        {
            Bitmap flat = new Bitmap(src.Width, src.Height, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(flat)) { g.Clear(ColorTranslator.FromHtml(background)); g.DrawImageUnscaled(keyed, 0, 0); }
            keyed = flat;
        }
        keyed.Save(outPath, ImageFormat.Png);
        return outPath;
    }

    // ---- render ------------------------------------------------------------------------------------------------------

    // Renders frames of an exported anim (data.json from ArtExport) side by side on a transparent ground, at
    // scale pixels per anim unit; parts (a cut folder) replaces sprites with the same key "<symbol>_<frame>".
    public static string Render(string dataDir, string anim, string frames, double scale, string partsDir, string outPath)
    {
        Dictionary<string, object> data = LoadJson(Path.Combine(dataDir, "data.json"));
        object[] all = (object[])Obj(Obj(data["anims"])[anim])["frames"];
        List<int> idx = new List<int>();
        foreach (string p in frames.Split(','))
        {
            string[] ab = p.Split('-');
            int a = int.Parse(ab[0], Inv), b = ab.Length > 1 ? int.Parse(ab[1], Inv) : a;
            for (int i = a; i <= b; i++) idx.Add(i);
        }
        // Bounds over all chosen frames.
        float bx0 = float.MaxValue, by0 = float.MaxValue, bx1 = float.MinValue, by1 = float.MinValue;
        List<List<Tuple<Sprite, Matrix>>> drawn = new List<List<Tuple<Sprite, Matrix>>>();
        foreach (int fi in idx)
        {
            List<Tuple<Sprite, Matrix>> els = new List<Tuple<Sprite, Matrix>>();
            object[] elements = (object[])all[fi];
            for (int e = elements.Length - 1; e >= 0; e--)
            {
                object[] el = (object[])elements[e];
                string key = (string)el[0] + "_" + Convert.ToInt32(el[1], Inv);
                Sprite s = partsDir != null ? GetSprite(partsDir, key) : null;
                if (s == null) s = GetSprite(dataDir, key);
                if (s == null) continue;
                Matrix m = new Matrix((float)D(el[2]), (float)D(el[5]), (float)D(el[3]), (float)D(el[6]), (float)D(el[4]), (float)D(el[7]));
                PointF[] c = { new PointF((float)s.X0, (float)s.Y0), new PointF((float)s.X1, (float)s.Y0), new PointF((float)s.X0, (float)s.Y1), new PointF((float)s.X1, (float)s.Y1) };
                m.TransformPoints(c);
                foreach (PointF p in c) { bx0 = Math.Min(bx0, p.X); by0 = Math.Min(by0, p.Y); bx1 = Math.Max(bx1, p.X); by1 = Math.Max(by1, p.Y); }
                els.Add(Tuple.Create(s, m));
            }
            drawn.Add(els);
        }
        int fw = (int)Math.Ceiling((bx1 - bx0) * scale) + 8, fh = (int)Math.Ceiling((by1 - by0) * scale) + 8;
        Bitmap b2 = new Bitmap(fw * drawn.Count, fh, PixelFormat.Format32bppArgb);
        using (Graphics g = Hq(b2))
            for (int i = 0; i < drawn.Count; i++)
            {
                Matrix view = new Matrix();
                view.Translate((float)(i * fw + 4 - bx0 * scale), (float)(4 - by0 * scale));
                view.Scale((float)scale, (float)scale);
                foreach (Tuple<Sprite, Matrix> t in drawn[i]) DrawSprite(g, t.Item1, t.Item2, view, null);
            }
        b2.Save(outPath, ImageFormat.Png);
        return string.Format(Inv, "{0}: {1} frames, {2}x{3}", outPath, drawn.Count, b2.Width, b2.Height);
    }
}
