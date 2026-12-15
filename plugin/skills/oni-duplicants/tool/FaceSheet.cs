using System.Text.Json.Nodes;
using OniArt;
using SkiaSharp;

namespace OniDuplicants;

/// <summary>
/// "face-sheet": the sheet the image model draws catalog faces on. Pairs in rows: each Duplicant as the game draws it
/// (its render fitted into the cell), an arrow, and a blank catalog head in its skin colour, sampled from the render at
/// a pixel. Writes the sheet and &lt;sheet&gt;.json, the ids in order (cut-faces and icons read it).
/// </summary>
static class FaceSheet
{
    const int Fit = 232;

    public static string Write(string rendersDir, IReadOnlyList<string> ids, int pairs, (int X, int Y) skinAt, string outPng)
    {
        const int C = CatalogHead.Cell;
        int rows = (ids.Count + pairs - 1) / pairs;
        using SKBitmap sheet = Raster.Surface(2 * pairs * C, rows * C);
        using (SKCanvas g = new(sheet))
        using (SKPaint arrow = new() { Color = new SKColor(150, 150, 150), IsAntialias = true })
        {
            g.Clear(SKColors.White);
            for (int i = 0; i < ids.Count; i++)
            {
                int x = i % pairs * 2 * C, y = i / pairs * C;
                using SKBitmap render = Raster.Load(Path.Combine(rendersDir, ids[i] + ".png"));
                if (skinAt.X >= render.Width || skinAt.Y >= render.Height)
                    throw new ArtException($"{ids[i]}.png is {render.Width}x{render.Height}: no pixel {skinAt.X},{skinAt.Y} to take the skin from");
                byte[] rpx = Raster.Pixels(render);
                int k = (skinAt.Y * render.Width + skinAt.X) * 4;
                SKColor skin = new(rpx[k + 2], rpx[k + 1], rpx[k]);
                if (PartImages.Trim(rpx, render.Width, render.Height) is (byte[] trimmed, var r))
                {
                    double s = Math.Min((double)Fit / r.Width, (double)Fit / r.Height);
                    int fw = (int)Math.Round(r.Width * s), fh = (int)Math.Round(r.Height * s);
                    using SKBitmap fitted = Raster.FromPixels(Resample.Resize(trimmed, r.Width, r.Height, fw, fh), fw, fh);
                    Raster.Place(g, fitted, x + (C - fw) / 2, y + (C - fh) / 2);
                }
                using SKBitmap head = CatalogHead.Draw(skin);
                Raster.Place(g, head, x + C, y);
                using SKPathBuilder builder = new();
                builder.AddPoly([new(x + C - 8, y + C / 2 - 12), new(x + C + 4, y + C / 2), new(x + C - 8, y + C / 2 + 12)], true);
                using SKPath tip = builder.Detach();
                g.DrawPath(tip, arrow);
            }
        }
        Directory.CreateDirectory(Path.GetDirectoryName(outPng)!);
        Raster.SavePng(sheet, outPng);
        Json.Write(Path.ChangeExtension(outPng, ".json"), new JsonArray([.. ids.Select(id => JsonValue.Create(id))]));
        return $"{outPng}: {ids.Count} faces, {sheet.Width}x{sheet.Height}; ids in {Path.ChangeExtension(outPng, ".json")}";
    }
}
