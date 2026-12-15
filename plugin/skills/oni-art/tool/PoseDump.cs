using System.Diagnostics;
using System.Net;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace OniArt;

/// <summary>
/// The posed frames of a context job, taken from its animated preview (preview.html #pose, run in a headless Edge or
/// Chrome), so the character is posed exactly as job.js poses it in the preview.
/// </summary>
static partial class PoseDump
{
    /// <summary>Writes &lt;name&gt;.poses.json into outDir: {"poses": [one entry per job pose]}.</summary>
    public static string Write(JsonObject job, string jobDir, string outDir)
    {
        string page = PreviewPage.WriteTo(jobDir);
        string browser = FindBrowser();
        string profile = Path.Combine(Path.GetTempPath(), "art-pose-browser");
        List<string> poses = [];
        foreach (JsonNode? po in job.List("poses"))
        {
            JsonObject p = Json.Obj(po);
            string hash = $"pose&panel={p.Str("panel", "")}&frames={p.Str("frame", "")}&newart=0";
            if (p["params"] is JsonObject ps)
                foreach ((string k, JsonNode? v) in ps) hash += $"&{k}={(v is null ? "" : Json.AsString(v))}";
            string url = new Uri(page).AbsoluteUri + "#" + hash;
            Match m = PoseBlock().Match(DumpDom(browser, profile, url));
            if (!m.Success) throw new ArtException($"no pose from {url}");
            poses.Add(WebUtility.HtmlDecode(m.Groups[1].Value).Trim().TrimStart('[').TrimEnd(']'));
        }
        Directory.CreateDirectory(outDir);
        string path = Path.Combine(outDir, job.Str("name", "context") + ".poses.json");
        File.WriteAllText(path, "{\"poses\":[" + string.Join(",", poses) + "]}");
        return path;
    }

    [GeneratedRegex("<pre id=\"pose\">([^<]*)</pre>")]
    private static partial Regex PoseBlock();

    static string DumpDom(string browser, string profile, string url)
    {
        ProcessStartInfo start = new(browser)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        foreach (string a in new[] { "--headless=new", "--dump-dom", "--virtual-time-budget=5000", "--user-data-dir=" + profile, url })
            start.ArgumentList.Add(a);
        using Process p = Process.Start(start) ?? throw new ArtException($"cannot start {browser}");
        Task<string> err = p.StandardError.ReadToEndAsync();
        string dom = p.StandardOutput.ReadToEnd();
        p.WaitForExit();
        _ = err.Result;
        return dom;
    }

    /// <summary>Edge or Chrome (Windows), Chrome, Chromium or Edge on the PATH (Linux).</summary>
    static string FindBrowser()
    {
        IEnumerable<string> candidates;
        if (OperatingSystem.IsWindows())
        {
            string?[] roots = [Environment.GetEnvironmentVariable("ProgramFiles(x86)"), Environment.GetEnvironmentVariable("ProgramFiles"), Environment.GetEnvironmentVariable("LOCALAPPDATA")];
            candidates = roots.OfType<string>().Select(r => Path.Combine(r, "Microsoft", "Edge", "Application", "msedge.exe"))
                .Concat(roots.OfType<string>().Select(r => Path.Combine(r, "Google", "Chrome", "Application", "chrome.exe")));
        }
        else
        {
            string[] names = ["google-chrome", "google-chrome-stable", "chromium", "chromium-browser", "microsoft-edge", "microsoft-edge-stable"];
            string[] path = (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries);
            candidates = names.SelectMany(n => path.Select(d => Path.Combine(d, n)));
        }
        return candidates.FirstOrDefault(File.Exists) ?? throw new ArtException("no Edge, Chrome or Chromium found for the headless pose dump");
    }
}
