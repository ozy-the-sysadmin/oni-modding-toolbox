using System.Text;
using OniArt;

namespace OniDuplicants;

/// <summary>
/// "back-fill": fills the gaps inside a front hairstyle (behind the face, neck and body) with the hair's own dark
/// shade, so the behind-body layer has hair wherever an arm or the body moves away. Row by row between the outermost
/// hair pixels, only on rows with hair on both sides of the head's centre line. Writes &lt;key&gt;_fill.png beside each
/// &lt;style&gt;_front.png.
/// </summary>
static class BackFill
{
    public static string Run(string partsDir, string outDir, double centreX)
    {
        Directory.CreateDirectory(outDir);
        StringBuilder report = new();
        foreach (string style in PartImages.Styles(partsDir, "_front"))
        {
            string key = style + "_front";
            if (Sprites.Get(partsDir, key) is not Sprite s) continue;
            (byte[] px, int w, int h) = ImageFile.Read(Path.Combine(partsDir, key + ".png"));
            int cx = (int)((centreX - s.X0) * w / (s.X1 - s.X0));
            PartImages.Save(Fill(px, w, h, cx), w, h, Path.Combine(outDir, key + "_fill.png"));
            report.AppendLine($"{key}_fill (centre px {cx})");
        }
        return report.ToString().TrimEnd();
    }

    static byte[] Fill(byte[] px, int w, int h, int cx)
    {
        // The fill: the darkest quarter of the hair's opaque pixels that are not outline, averaged, at 80 %.
        List<int> lit = [];
        for (int i = 0; i < w * h * 4; i += 4)
            if (px[i + 3] >= 200 && Masks.Luma(px, i) > 40) lit.Add(i);
        lit.Sort((p, q) => Masks.Luma(px, p).CompareTo(Masks.Luma(px, q)));
        int n = Math.Max(1, lit.Count / 4);
        double[] fill = new double[3];
        if (lit.Count > 0)
            for (int c = 0; c < 3; c++) fill[c] = (int)(lit.Take(n).Sum(i => (long)px[i + c]) / n * 0.8);
        byte[] o = (byte[])px.Clone();
        for (int y = 0; y < h; y++)
        {
            int left = -1, right = -1;
            for (int x = 0; x < w; x++)
                if (px[(y * w + x) * 4 + 3] >= 128)
                {
                    if (left < 0) left = x;
                    right = x;
                }
            if (left < 0 || left >= cx || right <= cx) continue;
            for (int x = left; x <= right; x++)
            {
                int i = (y * w + x) * 4;
                if (px[i + 3] == 255) continue;
                float a = px[i + 3] / 255f;
                for (int c = 0; c < 3; c++) o[i + c] = (byte)(int)(px[i + c] * a + fill[c] * (1 - a));
                o[i + 3] = 255;
            }
        }
        return o;
    }
}
