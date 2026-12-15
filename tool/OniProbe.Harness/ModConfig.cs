using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace OniProbe.Harness;

/// <summary>
/// The mod under test, from the oniprobe.json at the root of its repository (format: harness/README.md). Machine
/// settings that differ per computer come from environment variables, never from the file.
/// </summary>
public sealed partial class ModConfig
{
    public const string FileName = "oniprobe.json";
    public const string ProbeId = "OniProbe";

    public required string RepoRoot { get; init; }
    /// <summary>The mod's staticID: its Dev folder, assembly and mods.json id.</summary>
    public required string ModId { get; init; }
    public required string Title { get; init; }
    /// <summary>Absolute path of the mod's .csproj, or null when the file names none.</summary>
    public string? Project { get; init; }
    /// <summary>The folder under save_files holding the test saves.</summary>
    public required string TestSaves { get; init; }
    /// <summary>The mod's log prefix, without brackets.</summary>
    public required string LogTag { get; init; }
    public string FeatureRegistry { get; init; } = "";
    public IReadOnlyList<string> DefaultSaves { get; init; } = [];
    /// <summary>Absolute paths of the mod's own test helpers, compiled into every test.</summary>
    public IReadOnlyList<string> TestKit { get; init; } = [];
    /// <summary>Absolute path of the acceptance folder (features, step files, results).</summary>
    public required string AcceptanceDir { get; init; }
    /// <summary>The save loaded for @base-game scenarios that name none.</summary>
    public string? AcceptanceBaseGameSave { get; init; }
    /// <summary>The save an acceptance run's other launches load (a base save: map revealed, nothing pending); null:
    /// the instance's default save.</summary>
    public string? AcceptanceSave { get; init; }
    /// <summary>Absolute path of a folder of the repository whose saves are copied into every run home's test-save
    /// folder (after the player's test saves, so a repository save wins); null when the file names none.</summary>
    public string? RepoSaves { get; init; }

    /// <summary>Reads the configuration of the repository at <paramref name="repoRoot"/>.</summary>
    public static ModConfig Load(string repoRoot)
    {
        string file = Path.Combine(repoRoot, FileName);
        if (!File.Exists(file))
        {
            throw new HarnessException($"no {FileName} in {repoRoot}", ExitCode.Usage);
        }
        using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(file), new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        JsonElement root = doc.RootElement;
        string modId = Str(root, "modId") ?? "";
        if (!IdPattern().IsMatch(modId))
        {
            throw new HarnessException($"{FileName}: modId '{modId}' must be the mod's staticID (letters, digits, _ . -)", ExitCode.Usage);
        }
        if (modId == ProbeId)
        {
            throw new HarnessException($"{FileName}: modId cannot be {ProbeId}", ExitCode.Usage);
        }
        string testSaves = Environment.GetEnvironmentVariable("ONIPROBE_TEST_SAVES") is { Length: > 0 } fromEnv ? fromEnv : Str(root, "testSaves") ?? "OniProbeTest";
        if (testSaves.StartsWith('.') || testSaves.IndexOfAny(['\\', '/', ':', '*', '?', '"', '<', '>', '|']) >= 0)
        {
            throw new HarnessException($"{FileName}: testSaves '{testSaves}' must be a plain folder name", ExitCode.Usage);
        }
        string? project = Str(root, "project");
        return new ModConfig
        {
            RepoRoot = repoRoot,
            ModId = modId,
            Title = Str(root, "title") ?? modId,
            Project = project is null ? null : Path.GetFullPath(Path.Combine(repoRoot, project)),
            TestSaves = testSaves,
            LogTag = Str(root, "logTag") ?? modId,
            FeatureRegistry = Str(root, "featureRegistry") ?? "",
            DefaultSaves = Strs(root, "defaultSaves"),
            TestKit = [.. Strs(root, "testKit").Select(p => Path.GetFullPath(Path.Combine(repoRoot, p)))],
            AcceptanceDir = Path.GetFullPath(Path.Combine(repoRoot, Str(root, "acceptance") ?? "tests/acceptance")),
            AcceptanceBaseGameSave = Str(root, "acceptanceBaseGameSave"),
            AcceptanceSave = Str(root, "acceptanceSave"),
            RepoSaves = Str(root, "saves") is string saves ? Path.GetFullPath(Path.Combine(repoRoot, saves)) : null,
        };
    }

    /// <summary>
    /// The mod repository to work on: the given path; else the git repository of the current folder (its superproject
    /// when the current folder is a toolbox placed inside it) when it holds oniprobe.json; else the nearest folder
    /// above holding oniprobe.json.
    /// </summary>
    public static string FindRepo(string? given, string currentDir)
    {
        if (!string.IsNullOrWhiteSpace(given))
        {
            return Path.TrimEndingDirectorySeparator(Path.GetFullPath(given));
        }
        foreach (string q in new[] { "--show-superproject-working-tree", "--show-toplevel" })
        {
            string? d = Git(currentDir, "rev-parse", q);
            if (d != null && File.Exists(Path.Combine(d, FileName)))
            {
                return Path.TrimEndingDirectorySeparator(Path.GetFullPath(d));
            }
        }
        for (DirectoryInfo? d = new(currentDir); d != null; d = d.Parent)
        {
            if (File.Exists(Path.Combine(d.FullName, FileName)))
            {
                return Path.TrimEndingDirectorySeparator(d.FullName);
            }
        }
        throw new HarnessException($"no {FileName} found: run from the mod repository or pass --repo <mod repository>", ExitCode.Usage);
    }

    private static string? Git(string dir, params string[] args)
    {
        try
        {
            ProcessStartInfo psi = new("git") { WorkingDirectory = dir, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
            foreach (string a in args)
            {
                psi.ArgumentList.Add(a);
            }
            using Process? p = Process.Start(psi);
            if (p == null)
            {
                return null;
            }
            string line = p.StandardOutput.ReadLine() ?? "";
            p.WaitForExit(10_000);
            return p.ExitCode == 0 && line.Length > 0 ? line : null;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return null;   // git not installed
        }
    }

    private static string? Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out JsonElement v) && v.ValueKind == JsonValueKind.String && v.GetString() is { Length: > 0 } s ? s : null;

    private static List<string> Strs(JsonElement e, string name) =>
        e.TryGetProperty(name, out JsonElement v) && v.ValueKind == JsonValueKind.Array
            ? [.. v.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()!).Where(s => s.Length > 0)]
            : [];

    [GeneratedRegex("^[A-Za-z0-9_.-]+$")]
    private static partial Regex IdPattern();
}
