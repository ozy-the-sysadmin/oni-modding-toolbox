using OniArt;
using SkiaSharp;

namespace OniDuplicants;

/// <summary>
/// The blank catalog head the face sheet gives the image model to draw a hairstyle on, and the geometry the icon is
/// built from: a 256-unit square cell, the head a rounded square (x 53-203, y 92-232) with a thick black outline,
/// facing straight forward, dot eyes and a smile, the lower part of the face a shade darker, like the game's
/// catalog faces (dreamIcon).
/// </summary>
static class CatalogHead
{
    public const int Cell = 256;
    public const double Left = 53, Right = 203, Top = 92, Chin = 232;
    public const double CentreX = (Left + Right) / 2;
    const int Supersample = 4;

    /// <summary>The head in a transparent Cell x Cell square, filled with skin (its shade 85 % of it).</summary>
    public static SKBitmap Draw(SKColor skin)
    {
        const int S = Supersample, C = Cell * S;
        SKColor shade = new((byte)(skin.Red * 0.85), (byte)(skin.Green * 0.85), (byte)(skin.Blue * 0.85));
        using SKBitmap big = Raster.Surface(C, C);
        using (SKCanvas g = new(big))
        {
            g.Clear(SKColors.Transparent);
            using SKPaint black = new() { Color = SKColors.Black, IsAntialias = true };
            SKRect head = new((float)Left * S, (float)Top * S, (float)Right * S, (float)Chin * S), face = head;
            face.Inflate(-12 * S, -12 * S);
            g.DrawRoundRect(head, 62 * S, 62 * S, black);
            using SKPaint skinPaint = new() { Color = skin, IsAntialias = true }, shadePaint = new() { Color = shade, IsAntialias = true };
            g.DrawRoundRect(face, 50 * S, 50 * S, skinPaint);
            g.Save();
            g.ClipRect(new SKRect(0, 192 * S, C, C));
            g.DrawRoundRect(face, 50 * S, 50 * S, shadePaint);
            g.Restore();
            foreach (int ex in new[] { 100, 156 }) g.DrawOval(new SKRect((ex - 11) * S, 152 * S, (ex + 11) * S, 174 * S), black);
            // The smile: the lower arc (20 to 160 degrees) of an ellipse, its 5-unit stroke inside the ellipse's box.
            using SKPaint smile = new() { Color = SKColors.Black, IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 5 * S };
            SKRect arc = new(110 * S, 168 * S, 146 * S, 190 * S);
            arc.Inflate(-2.5f * S, -2.5f * S);
            g.DrawArc(arc, 20, 140, false, smile);
        }
        return Raster.Resized(big, Cell, Cell);
    }
}
