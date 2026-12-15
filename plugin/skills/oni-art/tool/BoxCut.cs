using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using SkiaSharp;

namespace OniArt;

/// <summary>
/// "cut": cuts the image returned for a template sheet into its slots' parts: &lt;id&gt;.png at the job's density,
/// parts.json / parts.js and _check.png.
/// </summary>
static class BoxCut
{
    /// <summary>A cut part for the check sheet: the returned cell, the part, its slot canvas and its crop.</summary>
    public sealed record Checked(string Id, SKBitmap Cell, SKBitmap Part, double[] Canvas, SKRectI Crop);

    public static string Run(string layoutPath, string imagePath, string outDir, ISet<string>? only, int lo, int hi)
    {
        JsonObject layout = Json.Load(layoutPath);
        int W = (int)layout.Num("width", 0), H = (int)layout.Num("height", 0);
        double density = layout.Num("density", 1);
        StringBuilder log = new();
        byte[] px = FitToSheet(imagePath, W, H, "template", log);
        PartsFile parts = PartsFile.Open(outDir);
        List<Checked> checks = [];
        foreach (JsonNode? so in layout.List("slots"))
        {
            JsonObject slot = Json.Obj(so);
            string id = slot.Str("id", "")!;
            if (only is not null && !only.Contains(id)) continue;
            double[] cv = Json.Nums(slot["canvas"]);
            SKRectI cell = Keying.FindCell(px, W, H, Sheet.Rect(Json.Nums(slot["rect"])), out string? note);
            // The rim blends into the white sheet: leave it out (and the same strip of the canvas).
            double kx = (cv[2] - cv[0]) / cell.Width, ky = (cv[3] - cv[1]) / cell.Height;
            cell = SKRectI.Inflate(cell, -3, -3);
            // partScale: the drawing came back bigger or smaller than the game's parts; shrink it about the pivot.
            double ps = slot.Num("partScale", 1);
            cv = [(cv[0] + 3 * kx) * ps, (cv[1] + 3 * ky) * ps, (cv[2] - 3 * kx) * ps, (cv[3] - 3 * ky) * ps];
            byte[] keyed = Raster.Crop(px, W, cell);
            for (int i = 0; i < keyed.Length; i += 4) Keying.KeyPixel(keyed, i, lo, hi);
            int ow = Math.Max(1, (int)Math.Round((cv[2] - cv[0]) * density)), oh = Math.Max(1, (int)Math.Round((cv[3] - cv[1]) * density));
            byte[] small = Resample.Resize(keyed, cell.Width, cell.Height, ow, oh);
            if (DrawnBox(small, ow, oh) is not SKRectI crop)
            {
                log.AppendLine(id + ": EMPTY (nothing drawn in the green area)");
                continue;
            }
            SKBitmap part = Raster.FromPixels(Raster.Crop(small, ow, crop), crop.Width, crop.Height);
            Raster.SavePng(part, Path.Combine(outDir, id + ".png"));
            double bx0 = cv[0] + crop.Left / density, by0 = cv[1] + crop.Top / density;
            double bx1 = cv[0] + crop.Right / density, by1 = cv[1] + crop.Bottom / density;
            parts.Set(id, bx0, by0, bx1, by1, crop.Width, crop.Height);
            bool touches = crop.Left == 0 || crop.Top == 0 || crop.Right == ow || crop.Bottom == oh;
            log.AppendLine(string.Create(CultureInfo.InvariantCulture,
                $"{id}: {crop.Width}x{crop.Height} px, box [{bx0:0.#}, {by0:0.#}, {bx1:0.#}, {by1:0.#}]{(touches ? "; touches the cell edge (cut off?)" : "")}{(note is null ? "" : "; " + note)}"));
            checks.Add(new(id, Raster.FromPixels(Raster.Crop(px, W, cell), cell.Width, cell.Height), part, cv, crop));
        }
        parts.Save();
        if (checks.Count > 0) CutCheck.Write(checks, density, Path.Combine(outDir, "_check.png"));
        foreach (Checked c in checks)
        {
            c.Cell.Dispose();
            c.Part.Dispose();
        }
        return log.ToString();
    }

    /// <summary>The returned image stretched to the sheet's size (with a warning when its aspect differs).</summary>
    public static byte[] FitToSheet(string imagePath, int w, int h, string sheetName, StringBuilder log)
    {
        using SKBitmap src = Raster.Load(imagePath);
        if (Math.Abs(Math.Log((double)src.Width / src.Height / ((double)w / h))) > 0.02)
            log.AppendLine($"warning: the image is {src.Width}x{src.Height}, the {sheetName} {w}x{h} (other aspect ratio); stretched to fit");
        return Resample.Resize(Raster.Pixels(src), src.Width, src.Height, w, h);
    }

    /// <summary>The box around what is drawn (alpha above 6) with one pixel of margin, or null when nothing is.</summary>
    public static SKRectI? DrawnBox(byte[] px, int w, int h)
    {
        int minX = w, minY = h, maxX = -1, maxY = -1;
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                if (px[(y * w + x) * 4 + 3] > 6)
                {
                    minX = Math.Min(minX, x);
                    maxX = Math.Max(maxX, x);
                    minY = Math.Min(minY, y);
                    maxY = Math.Max(maxY, y);
                }
        if (maxX < 0) return null;
        return new SKRectI(Math.Max(0, minX - 1), Math.Max(0, minY - 1), Math.Min(w - 1, maxX + 1) + 1, Math.Min(h - 1, maxY + 1) + 1);
    }
}
