namespace OniProbe.Harness;

/// <summary>
/// The harness sources compiled on the user's machine against their copy of the game: the probe mod, the test kit,
/// the acceptance runner, the Steam stand-in generator. The tool package carries them in a "harness" folder beside
/// the tool; in a toolbox checkout they are the repository's harness folder.
/// </summary>
public static class HarnessFiles
{
    private static readonly Lazy<string> RootLazy = new(FindRoot);

    /// <summary>The harness folder: ONIPROBE_HARNESS, else the first "harness" folder holding OniProbe at or above the tool.</summary>
    public static string Root => RootLazy.Value;

    public static string ProbeProject => Path.Combine(Root, "OniProbe", "OniProbe.csproj");

    public static string TestProject => Path.Combine(Root, "tests", "TestBuild.csproj");

    public static string StandInGenerator => Path.Combine(Root, "SteamStandIn", "gen.cs");

    private static string FindRoot()
    {
        string? fromEnv = Environment.GetEnvironmentVariable("ONIPROBE_HARNESS");
        if (!string.IsNullOrEmpty(fromEnv))
        {
            return Path.GetFullPath(fromEnv);
        }
        for (DirectoryInfo? d = new(AppContext.BaseDirectory); d != null; d = d.Parent)
        {
            string candidate = Path.Combine(d.FullName, "harness");
            if (File.Exists(Path.Combine(candidate, "OniProbe", "OniProbe.csproj")))
            {
                return candidate;
            }
        }
        throw new HarnessException("the harness sources were not found beside the tool; reinstall it, or set ONIPROBE_HARNESS to a toolbox's harness folder", ExitCode.Usage);
    }

    /// <summary>The machine-wide cache of the toolbox (compilers, the Steam stand-in).</summary>
    public static string CacheRoot
    {
        get
        {
            string? fromEnv = Environment.GetEnvironmentVariable("ONIPROBE_CACHE");
            return !string.IsNullOrEmpty(fromEnv) ? fromEnv
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "oni-modding-toolbox");
        }
    }
}
