using System.Text;
using OniArt;

namespace OniDuplicants;

/// <summary>
/// "icons": the catalog icon of each face of a returned face sheet, on the game's 128 x 128 canvas like its
/// dreamIcon: the head 88 px wide, centred, the chin at y 115, the whole shrunk further only when the hair would leave
/// the canvas sideways or at the top. Writes dreamicon_&lt;id&gt;.png (lower case). close: ids whose art reaches the
/// bottom edge get a black band there, so the silhouette is closed.
/// </summary>
static class CatalogIcon
{
    const int Size = 128, HeadWidth = 88, ChinRow = 115, Band = 4;

    public static string Run(string sheetPath, IReadOnlyList<string> ids, int pairs, string outDir, IReadOnlySet<string> close)
    {
        Directory.CreateDirectory(outDir);
        StringBuilder report = new();
        foreach ((string id, byte[] cell, int w, int h, double unit, double cx) in FaceCells.Cut(sheetPath, ids, pairs))
        {
            if (PartImages.Trim(cell, w, h) is not (_, var bb))
            {
                report.AppendLine($"{id}: empty");
                continue;
            }
            double s = HeadWidth / ((CatalogHead.Right - CatalogHead.Left) * unit), chin = CatalogHead.Chin * unit;
            double half = Math.Max(cx - bb.Left, bb.Right - cx) * s, top = (chin - bb.Top) * s;
            double f = Math.Min(1, Math.Min(half > Size / 2 ? Size / 2 / half : 1, top > ChinRow ? ChinRow / top : 1));
            s *= f;
            int sw = (int)Math.Round(w * s), sh = (int)Math.Round(h * s);
            byte[] scaled = Resample.Resize(cell, w, h, sw, sh);
            int ox = (int)Math.Round(Size / 2 - cx * s), oy = (int)Math.Round(ChinRow - chin * s);
            byte[] icon = new byte[Size * Size * 4];
            for (int y = 0; y < Size; y++)
                for (int x = 0; x < Size; x++)
                {
                    int sx = x - ox, sy = y - oy;
                    if (sx >= 0 && sy >= 0 && sx < sw && sy < sh) Array.Copy(scaled, (sy * sw + sx) * 4, icon, (y * Size + x) * 4, 4);
                }
            if (close.Contains(id))
                for (int x = 0; x < Size; x++)
                {
                    if (icon[((Size - 1) * Size + x) * 4 + 3] <= 128) continue;
                    for (int y = Size - Band; y < Size; y++) (icon[(y * Size + x) * 4], icon[(y * Size + x) * 4 + 1], icon[(y * Size + x) * 4 + 2], icon[(y * Size + x) * 4 + 3]) = (0, 0, 0, 255);
                }
            PartImages.Save(icon, Size, Size, Path.Combine(outDir, $"dreamicon_{id.ToLowerInvariant()}.png"));
            report.AppendLine(f < 1 ? $"{id}: shrunk to {f:0.000} to fit" : $"{id}");
        }
        return report.Append($"{ids.Count} icons in {outDir}").ToString();
    }
}
