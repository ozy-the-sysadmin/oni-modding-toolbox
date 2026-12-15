using System.Text.Json.Nodes;
using SkiaSharp;

namespace OniArt;

/// <summary>
/// "template": a sheet of empty green boxes beside grey boxes of the game's own parts, for pieces with no character
/// around them (icons, stand-alone sprites). Writes &lt;name&gt;.png and &lt;name&gt;.layout.json (job format:
/// reference/art-with-gemini.md, "Empty-box template").
/// </summary>
static class TemplateSheet
{
    const int Margin = 16, Gap = 14, LabelHeight = 20;

    sealed record Cell(JsonObject Slot, int Reference, SKRectI Rect);

    public static string Write(string jobPath, string outDir)
    {
        JsonObject job = Json.Load(jobPath);
        string baseDir = Path.GetDirectoryName(Path.GetFullPath(jobPath))!;
        string? data = job.Str("data", null);
        double scale = job.Num("scale", 2), density = job.Num("density", 1);
        int maxW = (int)job.Num("maxWidth", 1500), ctxW = (int)job.Num("contextWidth", 0);
        SKColor guide = Sheet.ParseColor(job.Str("guideColor", "#008000")!);

        // Layout: each slot's reference boxes (Reference 0, 1, ...) then its green box (-1), in rows.
        int x0 = Margin + (ctxW > 0 ? ctxW + 2 * Gap : 0), y = Margin + 34, right = x0;
        List<Cell> cells = [];
        List<(string Text, int X, int Y)> titles = [];
        foreach (JsonNode? so in job.List("sections"))
        {
            JsonObject sec = Json.Obj(so);
            if (sec.Str("title", null) is string st)
            {
                titles.Add((st, x0, y));
                y += 26;
            }
            int x = x0, rowH = 0;
            foreach (JsonNode? lo in sec.List("slots"))
            {
                JsonObject slot = Json.Obj(lo);
                double[] cv = Json.Nums(slot["canvas"]);
                int cw = (int)Math.Round((cv[2] - cv[0]) * scale), ch = (int)Math.Round((cv[3] - cv[1]) * scale);
                int n = slot.List("refs").Count + 1, gw = n * cw + (n - 1) * 6;
                if (x > x0 && x + gw > maxW - Margin)
                {
                    x = x0;
                    y += rowH + Gap;
                    rowH = 0;
                }
                for (int i = 0; i < n; i++) cells.Add(new(slot, i == n - 1 ? -1 : i, SKRectI.Create(x + i * (cw + 6), y + LabelHeight, cw, ch)));
                x += gw + Gap * 2;
                right = Math.Max(right, x - Gap * 2);
                rowH = Math.Max(rowH, LabelHeight + ch);
            }
            y += rowH + Gap + 6;
        }
        int ctxH = Margin + 34;
        List<(SKBitmap Image, string Label, SKRectI Rect)> pictures = [];
        foreach (JsonNode? co in job.List("context"))
        {
            JsonObject c = Json.Obj(co);
            using SKBitmap img = Raster.Load(Path.Combine(baseDir, c.Str("image", "")!));
            int h = (int)Math.Round(img.Height * (double)ctxW / img.Width);
            pictures.Add((Raster.Resized(img, ctxW, h), c.Str("label", "")!, SKRectI.Create(Margin, ctxH + LabelHeight, ctxW, h)));
            ctxH += LabelHeight + h + Gap;
        }
        (int W, int H) = Sheet.PadToRatio(Math.Max(right + Margin, 400), Math.Max(y, ctxH) + Margin);

        using SKBitmap sheet = Raster.Surface(W, H);
        using SKCanvas g = new(sheet);
        g.Clear(SKColors.White);
        Text.Draw(g, job.Str("title", "")!, Margin, Margin, 18, true, SKColors.Black);
        foreach ((string text, int tx, int ty) in titles) Text.Draw(g, text, tx, ty, 14, true, SKColors.Black);
        foreach ((SKBitmap image, string label, SKRectI r) in pictures)
        {
            Text.Draw(g, label, r.Left, r.Top - LabelHeight + 2, 11, true, SKColors.Black);
            Raster.Place(g, image, r.Left, r.Top);
            image.Dispose();
        }
        JsonArray slotsOut = [];
        foreach (Cell cell in cells)
        {
            JsonObject slot = cell.Slot;
            SKRectI r = cell.Rect;
            double[] cv = Json.Nums(slot["canvas"]);
            Affine view = Affine.ScaleThenMove(scale, r.Left - cv[0] * scale, r.Top - cv[1] * scale);
            g.Save();
            g.ClipRect(r);
            string label;
            if (cell.Reference >= 0)
            {
                JsonObject rf = Json.Obj(slot.List("refs")[cell.Reference]);
                label = rf.Str("label", "game")!;
                Sheet.Fill(g, r, Sheet.ReferenceBack);
                IEnumerable<(int Z, JsonObject Part)> parts = slot.List("guides").Select(go => ((int)Json.Obj(go).Num("z", 0), Json.Obj(go)))
                    .Concat(rf.List("parts").Select(po => ((int)Json.Obj(po).Num("z", 1), Json.Obj(po))));
                foreach ((int _, JsonObject part) in parts.OrderBy(p => p.Z))
                    Sprites.Draw(g, Sprites.OfPart(part, baseDir, data), Sprites.MatrixOf(part), view);
            }
            else
            {
                label = slot.Str("label", slot.Str("id", "?"))!;
                Sheet.Fill(g, r, Keying.Key);
                using SKColorFilter silhouette = Sprites.Silhouette(guide);
                foreach (JsonNode? go in slot.List("guides"))
                    Sprites.Draw(g, Sprites.OfPart(Json.Obj(go), baseDir, data), Sprites.MatrixOf(Json.Obj(go)), view, silhouette);
                JsonObject o = new()
                {
                    ["id"] = slot.Str("id", ""),
                    ["label"] = label,
                    ["rect"] = new JsonArray([.. Sheet.ToList(r).Select(v => JsonValue.Create(v))]),
                    ["canvas"] = new JsonArray([.. cv.Select(v => JsonValue.Create(Json.Round(v)))]),
                };
                if (slot.ContainsKey("partScale")) o["partScale"] = slot.Num("partScale", 1);
                slotsOut.Add(o);
            }
            g.Restore();
            Text.Draw(g, label, r.Left, r.Top - LabelHeight + 2, 11, true, cell.Reference >= 0 ? Sheet.DimText : SKColors.Black);
        }
        Directory.CreateDirectory(outDir);
        string name = job.Str("name", "template")!;
        Raster.SavePng(sheet, Path.Combine(outDir, name + ".png"));
        JsonObject layout = new()
        {
            ["name"] = name,
            ["template"] = name + ".png",
            ["width"] = W,
            ["height"] = H,
            ["scale"] = scale,
            ["density"] = density,
            ["slots"] = slotsOut,
        };
        Json.Write(Path.Combine(outDir, name + ".layout.json"), layout);
        return $"{name}.png {W}x{H}, {slotsOut.Count} slots to draw";
    }
}
