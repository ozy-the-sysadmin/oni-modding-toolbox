using OniArt;
using SkiaSharp;

namespace OniDuplicants;

/// <summary>
/// The faces of a returned face sheet: the right-hand cell of each pair, cut by FaceMatte, with the cell's size in
/// template units (the sheet may come back at another size than it was sent).
/// </summary>
static class FaceCells
{
    /// <summary>Each id's cut cell, the sheet pixels per template unit, and the head centre's x in the cut.</summary>
    public static IEnumerable<(string Id, byte[] Px, int W, int H, double Unit, double CentreX)> Cut(string sheetPath, IReadOnlyList<string> ids, int pairs)
    {
        byte[] px;
        int sw, sh;
        using (SKBitmap b = Raster.Load(sheetPath))
        {
            px = Raster.Pixels(b);
            sw = b.Width;
            sh = b.Height;
        }
        int rows = (ids.Count + pairs - 1) / pairs;
        double cw = sw / (2.0 * pairs), ch = sh / (double)rows, unit = cw / CatalogHead.Cell;
        for (int i = 0; i < ids.Count; i++)
        {
            double x0 = (i % pairs * 2 + 1) * cw, y0 = i / pairs * ch;
            SKRectI cell = new((int)x0, (int)y0, Math.Min(sw, (int)(x0 + cw)), Math.Min(sh, (int)(y0 + ch)));
            // The head's centre and the middle of the face, in cell pixels.
            double centreX = CatalogHead.CentreX * unit - (x0 - (int)x0);
            byte[] cut = FaceMatte.Cut(px, sw, cell, (cell.Width / 2, (int)(cell.Height * 0.62)));
            yield return (ids[i], cut, cell.Width, cell.Height, unit, centreX);
        }
    }
}
