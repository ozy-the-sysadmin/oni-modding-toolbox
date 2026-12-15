using SkiaSharp;

namespace OniArt;

/// <summary>
/// Images and their pixels. Pixel buffers are BGRA bytes, not premultiplied, row after row; drawing surfaces are
/// premultiplied BGRA bitmaps (the same layout on every system).
/// </summary>
static class Raster
{
    static SKImageInfo Info(int w, int h, SKAlphaType alpha) => new(w, h, SKColorType.Bgra8888, alpha);

    public static SKBitmap Load(string path) =>
        File.Exists(path) ? SKBitmap.Decode(path) ?? throw new ArtException($"not an image this tool can read: {path}")
            : throw new ArtException($"no such image: {path}");

    public static SKImage LoadImage(string path)
    {
        using SKBitmap b = Load(path);
        return SKImage.FromBitmap(b);
    }

    /// <summary>A blank drawing surface.</summary>
    public static SKBitmap Surface(int w, int h) => new(Info(w, h, SKAlphaType.Premul));

    public static byte[] Pixels(SKBitmap b)
    {
        using SKBitmap dst = new(Info(b.Width, b.Height, SKAlphaType.Unpremul));
        using SKPixmap src = b.PeekPixels();
        using SKPixmap to = dst.PeekPixels();
        if (!src.ReadPixels(to)) throw new ArtException("cannot convert the image's pixels");
        return to.GetPixelSpan<byte>().ToArray();
    }

    public static byte[] Pixels(SKImage image)
    {
        using SKBitmap b = SKBitmap.FromImage(image);
        return Pixels(b);
    }

    public static SKBitmap FromPixels(byte[] px, int w, int h)
    {
        SKBitmap b = new(Info(w, h, SKAlphaType.Unpremul));
        using SKPixmap to = b.PeekPixels();
        px.AsSpan(0, w * h * 4).CopyTo(to.GetPixelSpan<byte>());
        return b;
    }

    public static SKImage ImageFromPixels(byte[] px, int w, int h)
    {
        using SKBitmap b = FromPixels(px, w, h);
        return SKImage.FromBitmap(b);
    }

    public static byte[] Crop(byte[] px, int w, SKRectI r)
    {
        byte[] o = new byte[r.Width * r.Height * 4];
        for (int y = 0; y < r.Height; y++) Array.Copy(px, ((r.Top + y) * w + r.Left) * 4, o, y * r.Width * 4, r.Width * 4);
        return o;
    }

    public static void SavePng(SKBitmap b, string path)
    {
        using SKData data = b.Encode(SKEncodedImageFormat.Png, 100);
        using FileStream f = File.Create(path);
        data.SaveTo(f);
    }

    public static void SavePng(SKImage image, string path)
    {
        using SKData data = image.Encode(SKEncodedImageFormat.Png, 100);
        using FileStream f = File.Create(path);
        data.SaveTo(f);
    }

    /// <summary>Draws a bitmap unscaled with its top-left corner at (x, y).</summary>
    public static void Place(SKCanvas canvas, SKBitmap b, float x, float y) => canvas.DrawBitmap(b, x, y, new SKSamplingOptions(SKFilterMode.Nearest), null);

    /// <summary>An image resized with <see cref="Resample"/>, ready to draw at its place unscaled.</summary>
    public static SKBitmap Resized(SKBitmap b, int w, int h) => FromPixels(Resample.Resize(Pixels(b), b.Width, b.Height, w, h), w, h);
}
