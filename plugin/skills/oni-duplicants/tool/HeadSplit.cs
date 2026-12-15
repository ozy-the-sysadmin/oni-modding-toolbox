using System.Text;
using OniArt;

namespace OniDuplicants;

/// <summary>
/// "head-split": the layered set of hairstyles. The front of each style is split by FrontRule into &lt;style&gt;_front
/// (over the head) and &lt;style&gt;_front_low (behind the body), both on the drawing's box; back and profile are copied
/// whole (the second layer draws them in front of the Duplicant).
/// </summary>
static class HeadSplit
{
    public static string Run(string dataDir, string partsDir, IReadOnlyCollection<string>? styles, string outDir)
    {
        HairSpace space = HairSpace.Open(dataDir);
        (Sprite head, Affine headM) = space.Head();
        PartsFile parts = PartsFile.Open(outDir);
        StringBuilder report = new();
        List<string> written = [];
        foreach (string style in styles is { Count: > 0 } ? styles : PartImages.Styles(partsDir, "_front"))
        {
            Sprite front = Sprites.Get(partsDir, style + "_front") ?? throw new ArtException($"{style}_front not found in {partsDir}");
            int w = front.Image.Width, h = front.Image.Height;
            double sx = w / (front.X1 - front.X0), sy = h / (front.Y1 - front.Y0);
            Affine view = new(sx, 0, -front.X0 * sx, 0, sy, -front.Y0 * sy);
            byte[] mask = PartImages.Render(w, h, view, (head, headM));
            (byte[] up, byte[] low) = FrontRule.Split(mask, ImageFile.Read(Path.Combine(partsDir, style + "_front.png")).Px, w, h, y => front.Y0 + (y + 0.5) / sy, sx);
            PartImages.Save(up, w, h, Path.Combine(outDir, style + "_front.png"));
            PartImages.Save(low, w, h, Path.Combine(outDir, style + "_front_low.png"));
            parts.Set(style + "_front", front.X0, front.Y0, front.X1, front.Y1, w, h);
            parts.Set(style + "_front_low", front.X0, front.Y0, front.X1, front.Y1, w, h);
            written.Add(style + "_front");
            foreach (string v in new[] { "back", "profile" })
            {
                string key = style + "_" + v;
                if (Sprites.Get(partsDir, key) is not Sprite s) continue;
                File.Copy(Path.Combine(partsDir, key + ".png"), Path.Combine(outDir, key + ".png"), overwrite: true);
                parts.Set(key, s.X0, s.Y0, s.X1, s.Y1, s.Image.Width, s.Image.Height);
            }
            report.AppendLine($"{style}: front split, back and profile copied");
        }
        parts.Save();
        PadMarks.Clear(outDir, written);
        return report.Append($"{written.Count} styles in {outDir}").ToString();
    }
}
