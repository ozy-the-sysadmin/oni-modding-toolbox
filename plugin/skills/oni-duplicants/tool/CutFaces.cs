using System.Text;

namespace OniDuplicants;

/// <summary>"cut-faces": each face of a returned face sheet, trimmed, as &lt;ID&gt;.png for review.</summary>
static class CutFaces
{
    public static string Run(string sheetPath, IReadOnlyList<string> ids, int pairs, string outDir)
    {
        Directory.CreateDirectory(outDir);
        StringBuilder report = new();
        foreach ((string id, byte[] px, int w, int h, double _, double _) in FaceCells.Cut(sheetPath, ids, pairs))
        {
            if (PartImages.Trim(px, w, h) is not (byte[] trimmed, var r))
            {
                report.AppendLine($"{id}: empty");
                continue;
            }
            PartImages.Save(trimmed, r.Width, r.Height, Path.Combine(outDir, id + ".png"));
            report.AppendLine($"{id}: {r.Width}x{r.Height}");
        }
        return report.Append($"{ids.Count} faces in {outDir}").ToString();
    }
}
