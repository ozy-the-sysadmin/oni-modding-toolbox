using System.Reflection;
using SkiaSharp;

namespace OniArt;

/// <summary>What the sheets and check pictures share: colours, the ratios an image model keeps, rectangles.</summary>
static class Sheet
{
    public static readonly SKColor ReferenceBack = new(205, 205, 200);
    public static readonly SKColor CheckBack = new(40, 44, 52);
    public static readonly SKColor PartOnDark = new(70, 80, 100);
    public static readonly SKColor PartOnLight = new(225, 225, 220);
    public static readonly SKColor DimText = new(105, 105, 105);

    // Sheet aspect ratios image models return without cropping; a sheet is padded to the nearest one.
    static readonly double[] Ratios = [1.0, 4.0 / 3, 3.0 / 4, 3.0 / 2, 2.0 / 3, 16.0 / 9, 9.0 / 16, 5.0 / 4, 4.0 / 5];

    /// <summary>The sheet grown (never shrunk) to the nearest ratio an image model keeps.</summary>
    public static (int W, int H) PadToRatio(int w, int h)
    {
        double best = Ratios.OrderBy(r => Math.Abs(Math.Log(r * h / w))).First();
        return best * h > w ? ((int)Math.Ceiling(best * h), h) : (w, (int)Math.Ceiling(w / best));
    }

    /// <summary>"#RRGGBB", "#RGB" (with or without alpha) or a colour name such as "white".</summary>
    public static SKColor ParseColor(string text)
    {
        if (SKColor.TryParse(text, out SKColor c)) return c;
        if (typeof(SKColors).GetField(text.Trim(), BindingFlags.Public | BindingFlags.Static | BindingFlags.IgnoreCase)?.GetValue(null) is SKColor named)
            return named;
        throw new ArtException($"not a colour: {text}");
    }

    /// <summary>A rectangle written as [x, y, width, height].</summary>
    public static SKRectI Rect(double[] r) => SKRectI.Create((int)r[0], (int)r[1], (int)r[2], (int)r[3]);

    public static int[] ToList(SKRectI r) => [r.Left, r.Top, r.Width, r.Height];

    /// <summary>A small red cross on a pivot.</summary>
    public static void Cross(SKCanvas canvas, float x, float y)
    {
        using SKPaint red = new() { Color = SKColors.Red, StrokeWidth = 1, IsAntialias = false, Style = SKPaintStyle.Stroke };
        canvas.DrawLine(x - 6, y, x + 6, y, red);
        canvas.DrawLine(x, y - 6, x, y + 6, red);
    }

    public static void Fill(SKCanvas canvas, SKRect r, SKColor color)
    {
        using SKPaint paint = new() { Color = color };
        canvas.DrawRect(r, paint);
    }
}
