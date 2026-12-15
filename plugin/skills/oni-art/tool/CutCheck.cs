using SkiaSharp;

namespace OniArt;

/// <summary>_check.png of a box cut: per part, the returned cell, then the part at 2x on dark and light ground with its pivot.</summary>
static class CutCheck
{
    const int Pad = 10;

    public static void Write(List<BoxCut.Checked> checks, double density, string path)
    {
        int rowH = 0, W = 0;
        List<(int Width, int Height, int CanvasWidth)> sizes = [];
        foreach (BoxCut.Checked c in checks)
        {
            double[] cv = c.Canvas;
            int cw = (int)Math.Round((cv[2] - cv[0]) * density * 2), ch = (int)Math.Round((cv[3] - cv[1]) * density * 2);
            double k = (double)ch / c.Cell.Height;
            int w = (int)(c.Cell.Width * k) + 2 * cw + 4 * Pad;
            sizes.Add((w, ch, cw));
            W = Math.Max(W, w);
            rowH += ch + 24 + Pad;
        }
        using SKBitmap sheet = Raster.Surface(W + Pad, rowH + Pad);
        using SKCanvas g = new(sheet);
        g.Clear(Sheet.CheckBack);
        SKSamplingOptions nearest = new(SKFilterMode.Nearest);
        int y = Pad;
        for (int i = 0; i < checks.Count; i++)
        {
            BoxCut.Checked c = checks[i];
            (int _, int ch, int cw) = sizes[i];
            Text.Draw(g, c.Id, Pad, y, 10, false, SKColors.White);
            y += 18;
            int x = Pad, w0 = (int)(c.Cell.Width * (double)ch / c.Cell.Height);
            using (SKBitmap cell = Raster.Resized(c.Cell, Math.Max(1, w0), Math.Max(1, ch))) Raster.Place(g, cell, x, y);
            x += w0 + Pad;
            using SKImage part = SKImage.FromBitmap(c.Part);
            foreach (SKColor ground in new[] { Sheet.PartOnDark, Sheet.PartOnLight })
            {
                Sheet.Fill(g, SKRect.Create(x, y, cw, ch), ground);
                g.DrawImage(part, SKRect.Create(x + c.Crop.Left * 2, y + c.Crop.Top * 2, c.Crop.Width * 2, c.Crop.Height * 2), nearest);
                Sheet.Cross(g, (float)(x - c.Canvas[0] * density * 2), (float)(y - c.Canvas[1] * density * 2));
                x += cw + Pad;
            }
            y += ch + Pad + 6;
        }
        Raster.SavePng(sheet, path);
    }
}
