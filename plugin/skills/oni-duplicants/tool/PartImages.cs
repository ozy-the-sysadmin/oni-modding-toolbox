using OniArt;
using SkiaSharp;

namespace OniDuplicants;

/// <summary>Hair parts of a parts folder (parts.json + &lt;style&gt;_&lt;view&gt;.png), as pixels in a grid.</summary>
static class PartImages
{
    /// <summary>The styles of a parts folder: every key that ends in one of the suffixes, the suffix taken off.</summary>
    public static List<string> Styles(string partsDir, params string[] suffixes)
    {
        string path = Path.Combine(partsDir, "parts.json");
        if (!File.Exists(path)) throw new ArtException($"no parts.json in {partsDir}");
        return [.. Json.Load(path).Select(p => p.Key).SelectMany(k => suffixes.Where(s => k.EndsWith(s, StringComparison.Ordinal)).Select(s => k[..^s.Length]))
            .Distinct().Order(StringComparer.Ordinal)];
    }

    /// <summary>A sprite drawn onto a w x h grid through view (anim units to grid pixels); null draws nothing.</summary>
    public static byte[] Render(int w, int h, Affine view, params (Sprite? Sprite, Affine M)[] sprites)
    {
        using SKBitmap b = Raster.Surface(w, h);
        using (SKCanvas g = new(b))
        {
            g.Clear(SKColors.Transparent);
            foreach ((Sprite? s, Affine m) in sprites)
                if (s is not null) Sprites.Draw(g, s, m, view);
        }
        return Raster.Pixels(b);
    }

    public static void Save(byte[] px, int w, int h, string path)
    {
        using SKBitmap b = Raster.FromPixels(px, w, h);
        Raster.SavePng(b, path);
    }

    /// <summary>Trims transparent borders; null when nothing is left.</summary>
    public static (byte[] Px, SKRectI Box)? Trim(byte[] px, int w, int h, int above = 0)
    {
        SKRectI r = Masks.Bounds(px, w, h, above);
        return r.IsEmpty ? null : (Raster.Crop(px, w, r), r);
    }
}
