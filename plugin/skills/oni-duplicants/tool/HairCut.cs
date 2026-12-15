using System.Text;
using System.Text.Json.Nodes;
using OniArt;
using SkiaSharp;

namespace OniDuplicants;

/// <summary>
/// "hair-cut": cuts the hairstyle triples out of a returned hair sheet by its layout. Per slot: the cell's real edges
/// near the expected rectangle, its art (CellMatte), resampled to 1 px per anim unit over the slot's canvas. Writes
/// &lt;prefix&gt;_&lt;slot&gt;.png, parts.json / parts.js (the format mannequin reads) and _check.png.
/// </summary>
static class HairCut
{
    public static string Run(string layoutPath, string imagePath, string outDir, string prefix, bool green, int minSpeck, int enclosedArea)
    {
        JsonObject layout = Json.Load(layoutPath);
        SheetImage sheet;
        using (SKBitmap b = Raster.Load(imagePath)) sheet = new(Raster.Pixels(b), b.Width, b.Height, green);
        double sx = sheet.W / layout.Num("width", 0), sy = sheet.H / layout.Num("height", 0);
        PartsFile parts = PartsFile.Open(outDir);
        List<(string Id, SKBitmap Image)> cut = [];
        StringBuilder report = new();
        foreach (JsonNode? node in layout.List("slots"))
        {
            JsonObject slot = Json.Obj(node);
            double[] q = Json.Nums(slot["rect"]), cv = Json.Nums(slot["canvas"]);
            int ex = Round(q[0] * sx), ey = Round(q[1] * sy);
            (int x, int y, int w, int h) = sheet.FindCell(ex, ey, Round(q[2] * sx), Round(q[3] * sy), Round(12 * sx + 4));
            // 2 px off each side: the cell's own frame line.
            (x, y, w, h) = (x + 2, y + 2, w - 4, h - 4);
            (byte[] art, double br, double bgc, double bb) = CellMatte.Cut(sheet, x, y, w, h, minSpeck, Round(enclosedArea * sx * sy));
            double ux = (cv[2] - cv[0]) / (w + 4), uy = (cv[3] - cv[1]) / (h + 4);
            string id = $"{prefix}_{slot.Str("id", "")}";
            if (ToCanvas(art, w, h, cv[0] + 2 * ux, cv[1] + 2 * uy, cv[2] - 2 * ux, cv[3] - 2 * uy) is not (byte[] px, int u0, int v0, int ow, int oh))
            {
                report.AppendLine($"{id}: empty");
                continue;
            }
            SKBitmap image = Raster.FromPixels(px, ow, oh);
            Raster.SavePng(image, Path.Combine(outDir, id + ".png"));
            parts.Set(id, u0, v0, u0 + ow, v0 + oh, ow, oh);
            cut.Add((id, image));
            report.AppendLine($"{id}: cell {x},{y} {w}x{h} (expected {ex},{ey}), bg {br:0},{bgc:0},{bb:0}, part {ow}x{oh}");
        }
        parts.Save();
        WriteCheck(cut, Path.Combine(outDir, "_check.png"));
        foreach ((string _, SKBitmap image) in cut) image.Dispose();
        return report.Append($"{outDir}: {cut.Count} parts").ToString();
    }

    // PowerShell's [int] cast, which the layouts' numbers were made with: to nearest, halves to even.
    static int Round(double v) => (int)Math.Round(v);

    /// <summary>
    /// The cell's art resampled (bilinear, premultiplied) to 1 px per anim unit; the cell spans canvas c0..c2 x c1..c3.
    /// Returns the pixels and their top-left in anim units, or null when the cell is empty.
    /// </summary>
    static (byte[] Px, int U0, int V0, int W, int H)? ToCanvas(byte[] o, int cw, int ch, double c0, double c1, double c2, double c3)
    {
        if (PartImages.Trim(o, cw, ch, 8) is not (_, var r)) return null;
        double ux = (c2 - c0) / cw, uy = (c3 - c1) / ch;
        int u0 = (int)Math.Floor(c0 + r.Left * ux) - 1, v0 = (int)Math.Floor(c1 + r.Top * uy) - 1;
        int u1 = (int)Math.Ceiling(c0 + r.Right * ux) + 1, v1 = (int)Math.Ceiling(c1 + r.Bottom * uy) + 1;
        int ow = u1 - u0, oh = v1 - v0;
        byte[] px = new byte[ow * oh * 4];
        for (int j = 0; j < oh; j++)
            for (int i = 0; i < ow; i++)
            {
                double sx = (u0 + i + 0.5 - c0) / ux - 0.5, sy = (v0 + j + 0.5 - c1) / uy - 0.5;
                int x0 = (int)Math.Floor(sx), y0 = (int)Math.Floor(sy);
                double tx = sx - x0, ty = sy - y0, a = 0, rr = 0, g = 0, b = 0;
                for (int c = 0; c < 4; c++)
                {
                    int xx = x0 + (c & 1), yy = y0 + (c >> 1);
                    if (xx < 0 || yy < 0 || xx >= cw || yy >= ch) continue;
                    double wgt = ((c & 1) == 1 ? tx : 1 - tx) * ((c >> 1) == 1 ? ty : 1 - ty);
                    int k = (yy * cw + xx) * 4;
                    double al = o[k + 3] / 255.0 * wgt;
                    a += al;
                    b += o[k] * al;
                    g += o[k + 1] * al;
                    rr += o[k + 2] * al;
                }
                if (a <= 0.003) continue;
                int p = (j * ow + i) * 4;
                px[p] = (byte)Math.Round(b / a);
                px[p + 1] = (byte)Math.Round(g / a);
                px[p + 2] = (byte)Math.Round(rr / a);
                px[p + 3] = (byte)Math.Round(Math.Min(1, a) * 255);
            }
        return (px, u0, v0, ow, oh);
    }

    // Three parts a row (front, back, profile), each on dark then on light.
    static void WriteCheck(List<(string Id, SKBitmap Image)> cut, string path)
    {
        const int Cell = 320;
        int rows = Math.Max(1, (cut.Count + 2) / 3);
        using SKBitmap check = Raster.Surface(Cell * 6, Cell * rows);
        using (SKCanvas g = new(check))
        {
            g.Clear(SKColors.Transparent);
            for (int i = 0; i < cut.Count; i++)
                for (int half = 0; half < 2; half++)
                {
                    int x = (i % 3 * 2 + half) * Cell, y = i / 3 * Cell;
                    Sheet.Fill(g, SKRect.Create(x, y, Cell, Cell), half == 1 ? new SKColor(235, 228, 205) : new SKColor(38, 43, 56));
                    SKBitmap p = cut[i].Image;
                    float k = Math.Min(1f, (Cell - 10f) / Math.Max(p.Width, p.Height)), pw = p.Width * k, ph = p.Height * k;
                    using SKImage image = SKImage.FromBitmap(p);
                    g.DrawImage(image, SKRect.Create((int)(x + (Cell - pw) / 2), (int)(y + (Cell - ph) / 2), (int)pw, (int)ph), new SKSamplingOptions(SKFilterMode.Linear), null);
                }
        }
        Raster.SavePng(check, path);
    }
}
