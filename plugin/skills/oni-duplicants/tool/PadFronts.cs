using System.Text;
using OniArt;

namespace OniDuplicants;

/// <summary>
/// "pad-fronts": copies the behind-body hair that lies within a band of the head's outline (above the mouth line) into
/// the over-head part too, so the head's contour, drawn between the two parts, never shows as a line across the hair.
/// Pixels end up in both parts; nothing is taken from the behind part. Each front is padded once (PadMarks).
/// </summary>
static class PadFronts
{
    public static string Run(string dataDir, string partsDir, double band)
    {
        HairSpace space = HairSpace.Open(dataDir);
        (Sprite head, Affine headM) = space.Head();
        PartsFile parts = PartsFile.Open(partsDir);
        HashSet<string> marks = PadMarks.Read(partsDir);
        StringBuilder report = new();
        int count = 0;
        foreach (string style in PartImages.Styles(partsDir, "_front_low"))
        {
            string key = style + "_front";
            if (marks.Contains(key))
            {
                report.AppendLine($"{key}: already padded (listed in padded.json), skipped");
                continue;
            }
            if (Sprites.Get(partsDir, key) is not Sprite u || Sprites.Get(partsDir, key + "_low") is not Sprite l) continue;
            double gx0 = Math.Floor(Math.Min(u.X0, l.X0)), gy0 = Math.Floor(Math.Min(u.Y0, l.Y0));
            int w = (int)Math.Ceiling(Math.Max(u.X1, l.X1) - gx0), h = (int)Math.Ceiling(Math.Max(u.Y1, l.Y1) - gy0);
            Affine grid = Affine.ScaleThenMove(1, -gx0, -gy0);
            byte[] up = PartImages.Render(w, h, grid, (u, Affine.Identity));
            byte[] low = PartImages.Render(w, h, grid, (l, Affine.Identity));
            byte[] mask = PartImages.Render(w, h, grid, (head, headM));
            byte[] both = (byte[])low.Clone();
            for (int i = 3; i < both.Length; i += 4) both[i] = Math.Max(both[i], up[i]);
            bool[] near = FrontRule.OverHead(mask, both, w, h, y => gy0 + y + 0.5, (int)Math.Ceiling(band), FrontRule.FaceInner);
            for (int p = 0; p < w * h; p++)
            {
                int i = p * 4, au = up[i + 3], al = low[i + 3];
                if (!near[p] || al == 0 || au == 255) continue;
                // The over-head part laid over the behind part.
                double fu = au / 255.0, fl = al / 255.0 * (1 - fu), fa = fu + fl;
                for (int c = 0; c < 3; c++) up[i + c] = (byte)Math.Round((up[i + c] * fu + low[i + c] * fl) / fa);
                up[i + 3] = (byte)Math.Round(fa * 255);
            }
            if (PartImages.Trim(up, w, h) is not (byte[] trimmed, var r)) continue;
            PartImages.Save(trimmed, r.Width, r.Height, Path.Combine(partsDir, key + ".png"));
            parts.Set(key, gx0 + r.Left, gy0 + r.Top, gx0 + r.Right, gy0 + r.Bottom, r.Width, r.Height);
            marks.Add(key);
            count++;
            report.AppendLine($"{key}: padded");
        }
        parts.Save();
        PadMarks.Write(partsDir, marks);
        return report.Append($"{count} fronts padded").ToString();
    }
}
