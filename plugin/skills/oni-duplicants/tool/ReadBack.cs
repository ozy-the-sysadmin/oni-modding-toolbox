using System.Text;
using System.Text.Json.Nodes;
using OniArt;

namespace OniDuplicants;

/// <summary>
/// "read-psd": the hair layers of an arranged mannequin back into parts at 1 px per anim unit, merged into the parts
/// folder: &lt;style&gt;_front (over the body), _front_low (behind the body), _back, _profile. An older PSD with a single
/// "Hair front" gives _front only. Uses the &lt;style&gt;.fit.json written with the PSD (beside it or in fit/). Hidden
/// layers are reported, not skipped: a hidden "Body over hair" means the owner wants that style's fronts over the body.
/// </summary>
static class ReadBack
{
    public const string BodyOverHair = "Body over hair (do not move)";

    static readonly (string Layer, string Suffix, int View)[] HairLayers =
    [
        ("Hair front (over body)", "front", 0), ("Hair front (behind body)", "front_low", 0), ("Hair front", "front", 0),
        ("Hair back", "back", 1), ("Hair profile", "profile", 2),
    ];

    /// <summary>A PSD, or every PSD of a folder.</summary>
    public static string Run(string psdOrDir, string outDir)
    {
        string[] psds = Directory.Exists(psdOrDir) ? [.. Directory.GetFiles(psdOrDir, "*.psd").Order(StringComparer.Ordinal)] : [psdOrDir];
        if (psds.Length == 0) throw new ArtException($"no PSD in {psdOrDir}");
        PartsFile parts = PartsFile.Open(outDir);
        StringBuilder report = new();
        List<string> fronts = [];
        foreach (string psd in psds) report.Append(One(psd, parts, outDir, fronts));
        parts.Save();
        PadMarks.Clear(outDir, fronts);
        return report.Append($"{psds.Length} PSDs read into {outDir}").ToString();
    }

    static string FitFile(string psd)
    {
        string beside = Path.ChangeExtension(psd, ".fit.json");
        string inFit = Path.Combine(Path.GetDirectoryName(psd)!, "fit", Path.GetFileName(beside));
        return File.Exists(beside) ? beside : File.Exists(inFit) ? inFit
            : throw new ArtException($"no {Path.GetFileName(beside)} beside {psd} or in its fit folder: it is written with the mannequin");
    }

    static string One(string psd, PartsFile parts, string outDir, List<string> fronts)
    {
        JsonObject fit = Json.Load(FitFile(psd));
        string style = fit.Str("style", null) ?? throw new ArtException($"{psd}: the fit file names no style");
        double scale = fit.Num("scale", Mannequin.Scale);
        double[][] origins = [.. fit.List("origins").Select(Json.Nums)];
        List<PsdLayer> layers = PsdReader.Read(psd);
        StringBuilder report = new();
        foreach (PsdLayer hidden in layers.Where(l => l.Hidden && l.Name.Trim() != "Game hair (guide)"))
            report.AppendLine(hidden.Name.Trim() == BodyOverHair
                ? $"{style}: \"{BodyOverHair}\" is hidden: the fronts are wanted over the body"
                : $"{style}: layer \"{hidden.Name.Trim()}\" is hidden");
        HashSet<string> done = [];
        foreach ((string name, string suffix, int v) in HairLayers)
        {
            if (done.Contains(suffix) || layers.FirstOrDefault(x => x.Name.Trim().Equals(name, StringComparison.OrdinalIgnoreCase)) is not PsdLayer l) continue;
            done.Add(suffix);
            string key = style + "_" + suffix;
            if (suffix == "front") fronts.Add(key);
            if (PartImages.Trim(l.Px, l.W, l.H, 8) is not (byte[] px, var r))
            {
                report.AppendLine($"{key}: layer \"{name}\" is empty");
                parts.Remove(key);
                continue;
            }
            double bx0 = (l.Left + r.Left - origins[v][0]) / scale, by0 = (l.Top + r.Top - origins[v][1]) / scale;
            double bx1 = bx0 + r.Width / scale, by1 = by0 + r.Height / scale;
            int ow = Math.Max(1, (int)Math.Round(r.Width / scale)), oh = Math.Max(1, (int)Math.Round(r.Height / scale));
            byte[] small = Resample.Resize(px, r.Width, r.Height, ow, oh);
            FixFringe.Fix(small, ow, oh, 3);
            PartImages.Save(small, ow, oh, Path.Combine(outDir, key + ".png"));
            parts.Set(key, bx0, by0, bx1, by1, ow, oh);
            report.AppendLine($"{key}: box [{bx0:0.#}, {by0:0.#}, {bx1:0.#}, {by1:0.#}]{(l.Hidden ? " (layer hidden)" : "")}");
        }
        return report.ToString();
    }
}
