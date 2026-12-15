using System.Globalization;
using System.Text.Json.Nodes;
using SkiaSharp;

namespace OniArt;

/// <summary>
/// "render": frames of an exported anim (data.json from ArtExport) side by side on a transparent ground, at scale
/// pixels per anim unit. A parts folder (a cut) replaces the sprites with the same key "&lt;symbol&gt;_&lt;frame&gt;".
/// </summary>
static class FrameRender
{
    public static string Write(string dataDir, string anim, string frames, double scale, string? partsDir, string outPath)
    {
        JsonObject data = Json.Load(Path.Combine(dataDir, "data.json"));
        JsonArray all = Json.Obj(Json.Obj(data["anims"])[anim] ?? throw new ArtException($"no anim {anim} in {dataDir}"))["frames"] as JsonArray
            ?? throw new ArtException($"anim {anim} has no frames");
        List<int> indices = [];
        foreach (string p in frames.Split(','))
        {
            string[] ab = p.Split('-');
            int a = int.Parse(ab[0], CultureInfo.InvariantCulture), b = ab.Length > 1 ? int.Parse(ab[1], CultureInfo.InvariantCulture) : a;
            for (int i = a; i <= b; i++) indices.Add(i);
        }
        // Back to front (the export lists elements front to back), and the bounds over all chosen frames.
        double bx0 = double.MaxValue, by0 = double.MaxValue, bx1 = double.MinValue, by1 = double.MinValue;
        List<List<(Sprite, Affine)>> drawn = [];
        foreach (int fi in indices)
        {
            if (fi < 0 || fi >= all.Count) throw new ArtException($"anim {anim} has frames 0-{all.Count - 1}, not {fi}");
            List<(Sprite, Affine)> els = [];
            JsonArray elements = (JsonArray)all[fi]!;
            for (int e = elements.Count - 1; e >= 0; e--)
            {
                JsonArray el = (JsonArray)elements[e]!;
                string key = Json.AsString(el[0]!) + "_" + (int)Json.Number(el[1]);
                Sprite? s = (partsDir is not null ? Sprites.Get(partsDir, key) : null) ?? Sprites.Get(dataDir, key);
                if (s is null) continue;
                Affine m = new(Json.Number(el[2]), Json.Number(el[3]), Json.Number(el[4]), Json.Number(el[5]), Json.Number(el[6]), Json.Number(el[7]));
                foreach ((double x, double y) in new[] { m.Apply(s.X0, s.Y0), m.Apply(s.X1, s.Y0), m.Apply(s.X0, s.Y1), m.Apply(s.X1, s.Y1) })
                {
                    bx0 = Math.Min(bx0, x);
                    by0 = Math.Min(by0, y);
                    bx1 = Math.Max(bx1, x);
                    by1 = Math.Max(by1, y);
                }
                els.Add((s, m));
            }
            drawn.Add(els);
        }
        if (bx0 > bx1) throw new ArtException($"nothing to draw: no sprite of those frames found in {dataDir}");
        int fw = (int)Math.Ceiling((bx1 - bx0) * scale) + 8, fh = (int)Math.Ceiling((by1 - by0) * scale) + 8;
        using SKBitmap strip = Raster.Surface(fw * drawn.Count, fh);
        using (SKCanvas g = new(strip))
            for (int i = 0; i < drawn.Count; i++)
            {
                Affine view = Affine.ScaleThenMove(scale, i * fw + 4 - bx0 * scale, 4 - by0 * scale);
                foreach ((Sprite s, Affine m) in drawn[i]) Sprites.Draw(g, s, m, view);
            }
        Raster.SavePng(strip, outPath);
        return $"{outPath}: {drawn.Count} frames, {strip.Width}x{strip.Height}";
    }
}
