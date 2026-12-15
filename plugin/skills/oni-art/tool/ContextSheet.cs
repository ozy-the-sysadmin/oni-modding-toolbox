using System.Globalization;
using System.Text.Json.Nodes;
using SkiaSharp;

namespace OniArt;

/// <summary>
/// "context": the posed character (poses from <see cref="PoseDump"/>) rendered from the game's parts on flat green at
/// an integer scale, beside the job's target pictures. Writes &lt;name&gt;.png and &lt;name&gt;.context.json (the
/// panels, their poses and the job's cuts, for <see cref="ContextCut"/>).
/// </summary>
static class ContextSheet
{
    const int Margin = 16, Gap = 18, LabelHeight = 22, Top = Margin + 34;

    public static string Write(string jobPath, string outDir)
    {
        string jobDir = Path.GetDirectoryName(Path.GetFullPath(jobPath))!;
        JsonObject job = Json.Load(jobPath);
        string posesPath = PoseDump.Write(job, jobDir, outDir);
        string data = Path.Combine(jobDir, job.Str("data", "game")!);
        double scale = job.Num("scale", 2);
        double[] pad = job["pad"] is JsonNode pn ? Json.Nums(pn) : [30, 20, 60, 30];
        JsonArray jobPoses = job.List("poses"), dumped = Json.Load(posesPath).List("poses");
        List<List<PosedElement>> poses = [.. dumped.Select(p => PosedElement.ListOf(Json.Obj(p).List("elements")))];

        // One panel size for every pose: the union of their drawn pixels, plus pad (room for the new parts).
        double bx0 = double.MaxValue, by0 = double.MaxValue, bx1 = double.MinValue, by1 = double.MinValue;
        foreach (PosedElement e in poses.SelectMany(els => els))
        {
            if (e.Key is null || Sprites.Get(data, e.Key) is not Sprite s) continue;
            foreach ((double x, double y) in new[] { e.M.Apply(s.X0, s.Y0), e.M.Apply(s.X1, s.Y0), e.M.Apply(s.X0, s.Y1), e.M.Apply(s.X1, s.Y1) })
            {
                bx0 = Math.Min(bx0, x);
                by0 = Math.Min(by0, y);
                bx1 = Math.Max(bx1, x);
                by1 = Math.Max(by1, y);
            }
        }
        if (bx0 > bx1) throw new ArtException($"the poses draw nothing: no sprite of theirs found in {data}");
        int bw = (int)Math.Ceiling((bx1 - bx0) * scale) + 2, bh = (int)Math.Ceiling((by1 - by0) * scale) + 2;
        int minX = bw, minY = bh, maxX = -1, maxY = -1;
        foreach (List<PosedElement> els in poses)
        {
            bool[] m = PoseRender.Mask(PoseRender.Render(els, data, bw, bh, -bx0 * scale + 1, -by0 * scale + 1, scale, null, null, SKColors.White, SKColors.Transparent), bw * bh);
            for (int i = 0; i < m.Length; i++)
                if (m[i])
                {
                    minX = Math.Min(minX, i % bw);
                    maxX = Math.Max(maxX, i % bw);
                    minY = Math.Min(minY, i / bw);
                    maxY = Math.Max(maxY, i / bw);
                }
        }
        int pw = maxX - minX + 1 + (int)Math.Round((pad[0] + pad[2]) * scale), ph = maxY - minY + 1 + (int)Math.Round((pad[1] + pad[3]) * scale);
        int ox = (int)Math.Round(pad[0] * scale) - minX + (int)Math.Round(-bx0 * scale + 1), oy = (int)Math.Round(pad[1] * scale) - minY + (int)Math.Round(-by0 * scale + 1);

        List<SKRectI> rects = [];
        int px = Margin;
        foreach (List<PosedElement> _ in poses)
        {
            rects.Add(SKRectI.Create(px, Top + LabelHeight, pw, ph));
            px += pw + Gap;
        }
        List<(SKBitmap Image, string Label, SKRectI Rect)> pictures = [];
        foreach (JsonNode? co in job.List("context"))
        {
            JsonObject c = Json.Obj(co);
            using SKBitmap loaded = Raster.Load(Path.Combine(jobDir, c.Str("image", "")!));
            byte[] pixels = Raster.Pixels(loaded);
            if (c.Str("background", null) is string bg) pixels = Keying.Flatten(pixels, Sheet.ParseColor(bg));
            int h = (int)Math.Round(ph * c.Num("height", 1)), w = (int)Math.Round(loaded.Width * (double)h / loaded.Height);
            pictures.Add((Raster.FromPixels(Resample.Resize(pixels, loaded.Width, loaded.Height, w, h), w, h), c.Str("label", "")!, SKRectI.Create(px, Top + LabelHeight, w, h)));
            px += w + Gap;
        }
        (int W, int H) = Sheet.PadToRatio(px - Gap + Margin, Top + LabelHeight + ph + Margin);

        using SKBitmap sheet = Raster.Surface(W, H);
        JsonArray posesOut = [];
        using (SKCanvas g = new(sheet))
        {
            g.Clear(SKColors.White);
            Text.Draw(g, job.Str("title", "")!, Margin, Margin, 18, true, SKColors.Black);
            for (int i = 0; i < poses.Count; i++)
            {
                SKRectI r = rects[i];
                using (SKBitmap panel = Raster.FromPixels(PoseRender.Render(poses[i], data, pw, ph, ox, oy, scale, null, null, null, Keying.Key), pw, ph))
                    Raster.Place(g, panel, r.Left, r.Top);
                JsonObject jp = i < jobPoses.Count ? Json.Obj(jobPoses[i]) : [];
                string label = jp.Str("label", null) ?? $"Pose {i + 1}";
                Text.Draw(g, label, r.Left, r.Top - LabelHeight + 2, 12, true, SKColors.Black);
                posesOut.Add(new JsonObject
                {
                    ["label"] = label,
                    ["rect"] = new JsonArray([.. Sheet.ToList(r).Select(v => JsonValue.Create(v))]),
                    ["origin"] = new JsonArray(ox, oy),
                    ["elements"] = Json.Obj(dumped[i]).List("elements").DeepClone(),
                });
            }
            foreach ((SKBitmap image, string label, SKRectI r) in pictures)
            {
                Text.Draw(g, label, r.Left, r.Top - LabelHeight + 2, 12, true, SKColors.Black);
                Raster.Place(g, image, r.Left, r.Top);
                image.Dispose();
            }
        }
        Directory.CreateDirectory(outDir);
        string name = job.Str("name", "context")!;
        Raster.SavePng(sheet, Path.Combine(outDir, name + ".png"));
        JsonObject context = new()
        {
            ["name"] = name,
            ["template"] = name + ".png",
            ["width"] = W,
            ["height"] = H,
            ["scale"] = scale,
            ["density"] = job.Num("density", 1),
            ["data"] = Path.GetFullPath(data),
            ["poses"] = posesOut,
            ["cuts"] = job.List("cuts").DeepClone(),
        };
        Json.Write(Path.Combine(outDir, name + ".context.json"), context);
        double maxW = job.Num("maxWidth", 1600);
        string warn = W > maxW || H > maxW ? " (bigger than maxWidth: lower scale or pad)" : "";
        return string.Create(CultureInfo.InvariantCulture, $"{name}.png {W}x{H}, {poses.Count} poses of {pw}x{ph} px at {scale} px per anim unit{warn}");
    }
}
