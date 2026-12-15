using SkiaSharp;

namespace OniArt;

/// <summary>
/// _check.png of a context cut: per pose, what came back (registered onto our panel), our render, and the pose
/// re-assembled from the cut parts (it should look like what came back); then each part at 2x on dark and light
/// ground with its pivot.
/// </summary>
static class ContextCheck
{
    const int Pad = 10;

    public static void Write(byte[] px, int W, int H, List<ContextPose> poses, List<CutLayer> layers, Dictionary<string, Sprite> made,
        string data, double scale, double density, string path)
    {
        List<int> used = [.. layers.Select(l => l.Pose).Distinct().Order()];
        ContextPose p0 = poses[used[0]];
        int rowW = 3 * p0.Width + 4 * Pad;
        int partsW = made.Values.Sum(s => 2 * (int)Math.Ceiling(s.Image.Width * 2.0) + 3 * Pad) + Pad;
        int partsH = made.Values.Max(s => s.Image.Height * 2) + 30;
        int sw = Math.Max(rowW, partsW), sh = used.Count * (p0.Height + 24 + Pad) + partsH + 2 * Pad;
        using SKBitmap sheet = Raster.Surface(sw, sh);
        using (SKCanvas g = new(sheet))
        {
            g.Clear(Sheet.CheckBack);
            int y = Pad;
            double[] col = new double[3];
            foreach (int pi in used)
            {
                ContextPose p = poses[pi];
                int w = p.Width, h = p.Height;
                // The parts cut from this pose first, then those from the others.
                Dictionary<string, Sprite> byPart = [];
                foreach (CutLayer l in layers.OrderBy(q => q.Pose == pi ? 0 : 1))
                    if (made.TryGetValue(l.Id, out Sprite? s)) byPart.TryAdd(l.Part, s);
                byte[] back = new byte[w * h * 4];
                for (int yy = 0; yy < h; yy++)
                    for (int xx = 0; xx < w; xx++)
                    {
                        p.Sample(px, W, H, p.Rect.Left + xx + 0.5, p.Rect.Top + yy + 0.5, col);
                        int i = (yy * w + xx) * 4;
                        back[i + 2] = (byte)col[0];
                        back[i + 1] = (byte)col[1];
                        back[i] = (byte)col[2];
                        back[i + 3] = 255;
                    }
                byte[] reassembled = p.Render(data, scale, null, e => e.Part is not null ? byPart.GetValueOrDefault(e.Part) : null);
                (string Label, byte[] Pixels)[] panels = [($"pose {pi + 1}: returned (registered)", back), ("our render", p.Rendered), ("re-assembled from the cut parts", reassembled)];
                for (int k = 0; k < 3; k++)
                {
                    int x = Pad + k * (w + Pad);
                    Text.Draw(g, panels[k].Label, x, y, 10, false, SKColors.White);
                    using SKBitmap b = Raster.FromPixels(panels[k].Pixels, w, h);
                    Raster.Place(g, b, x, y + 18);
                }
                y += h + 24 + Pad;
            }
            int px0 = Pad;
            SKSamplingOptions nearest = new(SKFilterMode.Nearest);
            foreach ((string id, Sprite s) in made)
            {
                int iw = s.Image.Width * 2, ih = s.Image.Height * 2;
                Text.Draw(g, id, px0, y, 10, false, SKColors.White);
                foreach ((SKColor ground, int i) in new[] { (Sheet.PartOnDark, 0), (Sheet.PartOnLight, 1) })
                {
                    int x = px0 + i * (iw + Pad);
                    Sheet.Fill(g, SKRect.Create(x, y + 18, iw, ih), ground);
                    g.DrawImage(s.Image, SKRect.Create(x, y + 18, iw, ih), nearest);
                    Sheet.Cross(g, (float)(x - s.X0 * density * 2), (float)(y + 18 - s.Y0 * density * 2));
                }
                px0 += 2 * iw + 3 * Pad;
            }
        }
        Raster.SavePng(sheet, path);
    }
}
