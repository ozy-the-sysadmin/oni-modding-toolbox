using SkiaSharp;

namespace OniArt;

/// <summary>"key": the green taken out of a whole image (a concept, a single part): transparent, or laid on a colour.</summary>
static class KeyImage
{
    public static string Write(string imagePath, string outPath, string? background, int lo, int hi)
    {
        using SKBitmap src = Raster.Load(imagePath);
        byte[] px = Raster.Pixels(src);
        for (int i = 0; i < px.Length; i += 4) Keying.KeyPixel(px, i, lo, hi);
        using SKBitmap keyed = Raster.FromPixels(px, src.Width, src.Height);
        if (string.IsNullOrEmpty(background)) Raster.SavePng(keyed, outPath);
        else
        {
            using SKBitmap flat = Raster.Surface(src.Width, src.Height);
            using (SKCanvas g = new(flat))
            {
                g.Clear(Sheet.ParseColor(background));
                Raster.Place(g, keyed, 0, 0);
            }
            Raster.SavePng(flat, outPath);
        }
        return outPath;
    }
}
