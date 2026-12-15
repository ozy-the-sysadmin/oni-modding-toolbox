using SkiaSharp;

namespace OniArt;

/// <summary>
/// Labels on sheets. Arial where it is installed (Windows), else a Linux font with the same metrics or a common one,
/// else the system's default font (with a warning: the labels may then not show).
/// </summary>
static class Text
{
    static readonly string[] Families = ["Arial", "Liberation Sans", "Arimo", "DejaVu Sans", "Noto Sans", "FreeSans"];
    static readonly Dictionary<bool, SKTypeface> Faces = [];

    /// <summary>Draws text with its top-left corner at (x, y); size in points at 96 dpi, as on Windows.</summary>
    public static void Draw(SKCanvas canvas, string text, float x, float y, float points, bool bold, SKColor color)
    {
        using SKFont font = new(Face(bold), points * 96 / 72) { Edging = SKFontEdging.Antialias, Subpixel = true };
        using SKPaint paint = new() { Color = color, IsAntialias = true };
        font.GetFontMetrics(out SKFontMetrics metrics);
        // GDI+ starts the text a sixth of an em in from the point it is given.
        canvas.DrawText(text, x + font.Size / 6, y - metrics.Ascent, SKTextAlign.Left, font, paint);
    }

    static SKTypeface Face(bool bold)
    {
        if (Faces.TryGetValue(bold, out SKTypeface? face)) return face;
        SKFontStyle style = bold ? SKFontStyle.Bold : SKFontStyle.Normal;
        face = Families.Select(f => SKFontManager.Default.MatchFamily(f, style)).FirstOrDefault(t => t is not null);
        if (face is null)
        {
            Console.Error.WriteLine($"warning: none of the fonts {string.Join(", ", Families)} is installed; labels use the system's default font");
            face = SKTypeface.Default;
        }
        return Faces[bold] = face;
    }
}
