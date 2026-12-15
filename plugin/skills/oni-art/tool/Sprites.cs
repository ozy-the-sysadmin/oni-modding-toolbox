using System.Text.Json.Nodes;
using SkiaSharp;

namespace OniArt;

/// <summary>A part image and its box in anim units around the symbol's pivot (x right, y down).</summary>
sealed record Sprite(SKImage Image, double X0, double Y0, double X1, double Y1)
{
    public static Sprite FromBox(SKImage image, double[] box) => new(image, box[0], box[1], box[2], box[3]);
}

/// <summary>
/// Sprites of an export folder (data.json "sprites", written by ArtExport) or a cut folder (parts.json), loaded once.
/// </summary>
static class Sprites
{
    static readonly Dictionary<string, JsonObject> Indexes = [];
    static readonly Dictionary<string, Sprite?> Cache = [];

    public static Sprite? Get(string dir, string key)
    {
        string cacheKey = dir + "|" + key;
        if (Cache.TryGetValue(cacheKey, out Sprite? s)) return s;
        if (!Indexes.TryGetValue(dir, out JsonObject? index))
        {
            string parts = Path.Combine(dir, "parts.json"), data = Path.Combine(dir, "data.json");
            index = File.Exists(parts) ? Json.Load(parts) : File.Exists(data) ? Json.Obj(Json.Load(data)["sprites"]) : [];
            Indexes[dir] = index;
        }
        string png = Path.Combine(dir, key + ".png");
        s = index[key] is JsonNode box && File.Exists(png) ? Sprite.FromBox(Raster.LoadImage(png), Json.Nums(box)) : null;
        return Cache[cacheKey] = s;
    }

    /// <summary>
    /// A part of a template job: { "sprite": key, "data": folder } (an exported sprite) or { "png": file, "box": [...] }.
    /// </summary>
    public static Sprite OfPart(JsonObject part, string baseDir, string? defaultData)
    {
        if (part.Str("png", null) is string png) return Sprite.FromBox(Raster.LoadImage(Path.Combine(baseDir, png)), Json.Nums(part["box"]));
        string data = Path.Combine(baseDir, part.Str("data", defaultData ?? ".")!);
        string key = part.Str("sprite", "")!;
        return Get(data, key) ?? throw new ArtException($"sprite {key} not found in {data}");
    }

    /// <summary>A template part's anim matrix into its slot ("m"), identity when absent.</summary>
    public static Affine MatrixOf(JsonObject part) => part["m"] is JsonNode m ? Affine.From(Json.Nums(m)) : Affine.Identity;

    /// <summary>
    /// Draws a sprite through its element's matrix and the view (anim units to pixels). filter: a silhouette or tint.
    /// </summary>
    public static void Draw(SKCanvas canvas, Sprite s, Affine element, Affine view, SKColorFilter? filter = null)
    {
        using SKPaint paint = new() { IsAntialias = true, ColorFilter = filter };
        canvas.Save();
        canvas.SetMatrix((view * element).ToSkia());
        canvas.DrawImage(s.Image, new SKRect((float)s.X0, (float)s.Y0, (float)s.X1, (float)s.Y1), new SKSamplingOptions(SKCubicResampler.CatmullRom), paint);
        canvas.Restore();
    }

    /// <summary>The sprite as a flat colour (its alpha kept): guide shapes and masks.</summary>
    public static SKColorFilter Silhouette(SKColor c) => SKColorFilter.CreateBlendMode(c, SKBlendMode.SrcIn);
}
