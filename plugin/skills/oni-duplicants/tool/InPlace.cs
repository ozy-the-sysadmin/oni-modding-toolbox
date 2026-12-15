using System.Text;

namespace OniDuplicants;

/// <summary>Repairs that rewrite PNG files in place: one report line per file with what changed.</summary>
static class InPlace
{
    /// <summary>fix gets each image's BGRA pixels, width and height, changes them and returns the pixels changed.</summary>
    public static string Apply(IEnumerable<string> files, Func<byte[], int, int, int> fix)
    {
        StringBuilder report = new();
        foreach (string file in files)
        {
            (byte[] px, int w, int h) = ImageFile.Read(file);
            int n = fix(px, w, h);
            if (n > 0) PartImages.Save(px, w, h, file);
            report.AppendLine($"{file}: {n} px");
        }
        return report.ToString().TrimEnd();
    }
}
