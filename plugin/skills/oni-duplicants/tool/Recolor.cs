using System.Text;
using System.Text.Json.Nodes;
using OniArt;
using SkiaSharp;

namespace OniDuplicants;

/// <summary>
/// "recolor": hair colour variants. Each pixel's lightness is mapped onto a three-stop palette (shadow, mid,
/// highlight), outline ink kept dark. Lightness is stretched per hairstyle between the 3rd and 98th percentile of all
/// its views, so one palette gives the same result whatever colour the drawing had. Writes
/// &lt;part&gt;__&lt;colour&gt;.png and colors.js (window.HAIR_COLORS, window.HAIR_COLORED).
/// </summary>
static class Recolor
{
    static readonly string[] Views = ["front", "front_low", "back", "profile"];

    static readonly (string Name, string[] Stops)[] DefaultPalette =
    [
        ("black", ["#141217", "#26232b", "#4a4652"]),
        ("brown", ["#5a3c26", "#8a6446", "#b8946e"]),
        ("auburn", ["#6a3024", "#a4503c", "#d08470"]),
        ("ginger", ["#9a5226", "#d4844a", "#f0b884"]),
        ("blonde", ["#9a804a", "#d4bc7a", "#f4e4b4"]),
        ("platinum", ["#8a8a92", "#c8c8ce", "#f2f2f4"]),
        ("blue", ["#34507a", "#5a80b8", "#98b8e0"]),
        ("pink", ["#9a5274", "#d688ae", "#f4c0d8"]),
        ("purple", ["#4a2a5e", "#7c529c", "#b490d4"]),
    ];

    public static string Run(string partsDir, IReadOnlyCollection<string> styles, string outDir, string? paletteFile)
    {
        List<(string Name, SKColor[] Stops)> palette = [.. (paletteFile is null ? DefaultPalette : Load(paletteFile))
            .Select(p => (p.Name, p.Stops.Select(Sheet.ParseColor).ToArray()))];
        Directory.CreateDirectory(outDir);
        StringBuilder report = new();
        foreach (string style in styles)
        {
            List<string> files = [.. Views.Select(v => Path.Combine(partsDir, $"{style}_{v}.png")).Where(File.Exists)];
            if (files.Count == 0) throw new ArtException($"no {style}_<view>.png in {partsDir}");
            (double lo, double hi) = LightRange(files);
            foreach (string file in files)
            {
                (byte[] src, int w, int h) = ImageFile.Read(file);
                foreach ((string name, SKColor[] stops) in palette)
                    PartImages.Save(Map((byte[])src.Clone(), lo, hi, stops), w, h, Path.Combine(outDir, $"{Path.GetFileNameWithoutExtension(file)}__{name}.png"));
            }
            report.AppendLine($"{style}: {files.Count} parts, lightness {lo}-{hi}");
        }
        JsonArray names = [.. palette.Select(p => JsonValue.Create(p.Name))], colored = [.. styles.Select(s => JsonValue.Create(s))];
        File.WriteAllText(Path.Combine(outDir, "colors.js"), $"window.HAIR_COLORS={Json.Text(names)};window.HAIR_COLORED={Json.Text(colored)};\n");
        return report.Append($"{styles.Count} styles x {palette.Count} colours in {outDir}").ToString();
    }

    // A palette file: { "name": ["#shadow", "#mid", "#highlight"], ... }.
    static IEnumerable<(string Name, string[] Stops)> Load(string path) =>
        Json.Load(path).Select(p => (p.Key, p.Value is JsonArray a && a.Count == 3
            ? a.Select(v => Json.AsString(v!)).ToArray()
            : throw new ArtException($"{path}: {p.Key} needs three colours (shadow, mid, highlight)")));

    static double Light(byte[] px, int i) => 0.3 * px[i + 2] + 0.59 * px[i + 1] + 0.11 * px[i];

    static (double Lo, double Hi) LightRange(List<string> files)
    {
        long[] hist = new long[256];
        long n = 0;
        foreach (string f in files)
        {
            byte[] px = ImageFile.Read(f).Px;
            for (int i = 0; i < px.Length; i += 4)
            {
                if (px[i + 3] <= 200) continue;
                int l = (int)Light(px, i);
                if (l <= 40) continue;
                hist[l]++;
                n++;
            }
        }
        long acc = 0;
        double lo = 0, hi = 255;
        for (int l = 0; l < 256; l++)
        {
            acc += hist[l];
            if (acc >= n * 0.03 && lo == 0) lo = l;
            if (acc >= n * 0.98)
            {
                hi = l;
                break;
            }
        }
        return (lo, Math.Max(hi, lo + 1));
    }

    static byte[] Map(byte[] px, double lo, double hi, SKColor[] stops)
    {
        // Only real ink stays dark: below this lightness, relative to the style's own range, pixels blend to ink.
        double inkL = Math.Min(40, lo - 10);
        for (int i = 0; i < px.Length; i += 4)
        {
            if (px[i + 3] == 0) continue;
            double l = Light(px, i);
            double t = Math.Pow(Math.Clamp((l - lo) / (hi - lo), 0, 1), 0.85);
            SKColor a0 = t < 0.5 ? stops[0] : stops[1], a1 = t < 0.5 ? stops[1] : stops[2];
            double u = t < 0.5 ? t * 2 : (t - 0.5) * 2;
            double r = a0.Red + (a1.Red - a0.Red) * u, g = a0.Green + (a1.Green - a0.Green) * u, b = a0.Blue + (a1.Blue - a0.Blue) * u;
            if (inkL > 0 && l < inkL)
            {
                double ink = l / inkL, k = 0.3;
                r = stops[0].Red * k + (r - stops[0].Red * k) * ink;
                g = stops[0].Green * k + (g - stops[0].Green * k) * ink;
                b = stops[0].Blue * k + (b - stops[0].Blue * k) * ink;
            }
            px[i] = (byte)b;
            px[i + 1] = (byte)g;
            px[i + 2] = (byte)r;
        }
        return px;
    }
}
