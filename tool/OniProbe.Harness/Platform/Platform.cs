using System.Diagnostics;

namespace OniProbe.Harness.Platform;

/// <summary>A game-like process (the game, Moono, a restarter), whoever started it.</summary>
public sealed record GameProcess(int Pid, int ParentPid, string Name, string? CommandLine, string? ExePath, DateTime? Started, long WorkingSetBytes)
{
    public string Describe() => $"{Name}#{Pid} started {Started?.ToString("yyyy-MM-dd HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture) ?? "?"} from {ExePath ?? "?"}";
}

public readonly record struct MemoryInfo(double FreeGB, double TotalGB);

/// <summary>How a background game is launched.</summary>
public sealed record LaunchSpec
{
    public required string RunHome { get; init; }
    public required string GameDir { get; init; }
    public int Width { get; init; } = 2560;
    public int Height { get; init; } = 1440;
    public int MaxFps { get; init; } = 60;
    public string WindowMode { get; init; } = "borderless";
    public bool Headless { get; init; }
    public bool VSyncOff { get; init; }
    public bool LockInput { get; init; }
    public string GameTweak { get; init; } = "none";
    public bool RealSteam { get; init; }
    public string? MoonoExe { get; init; }
    public IReadOnlyList<string> ExtraArgs { get; init; } = [];
}

/// <summary>
/// What differs between operating systems: where the game keeps its files, how game processes are found, how a
/// background game is launched and kept away from the desktop.
/// </summary>
public interface IPlatform
{
    /// <summary>The game's user folder of the real profile (saves, mods, kplayerprefs.yaml).</summary>
    string OwnerUserDir { get; }

    /// <summary>The real profile's Player.log.</summary>
    string OwnerLogFile { get; }

    /// <summary>Folders of the real profile that a session could touch, besides the user folder, for the before/after check.</summary>
    IReadOnlyList<(string Tag, string Dir)> OwnerWatchedDirs { get; }

    /// <summary>The game's user folder inside a run home.</summary>
    string UserDirIn(string runHome);

    /// <summary>Player.log inside a run home.</summary>
    string LogFileIn(string runHome);

    /// <summary>A file or folder of this machine as the game has to name it.</summary>
    string GamePath(string path) => path;

    IReadOnlyList<GameProcess> GameProcesses();

    MemoryInfo Memory();

    /// <summary>The game's install folder: ONIPROBE_GAME_DIR, else the Steam library that holds it.</summary>
    string FindGameDir();

    /// <summary>Starts a background game for <paramref name="spec"/>; its process names the run home on its command line.</summary>
    void LaunchBackground(LaunchSpec spec, TextWriter output);

    /// <summary>Ends what a background game leaves running once it has exited (Wine's own processes).</summary>
    void EndRun(string runHome)
    {
    }

    /// <summary>The pid owning the desktop's foreground window, or 0 where there is no such notion.</summary>
    int ForegroundPid();

    /// <summary>Sends a game window behind every other window, and minimises it unless <paramref name="minimise"/> is false.</summary>
    void PutBehind(Process game, bool minimise);

    /// <summary>The primary screen's work area (without the taskbar), when the platform has one.</summary>
    (int Width, int Height)? WorkArea();

    /// <summary>Real mouse and keyboard input to a game window on the desktop (foreground mode).</summary>
    IDesktopInput DesktopInput { get; }

    /// <summary>Sets the process priority by name (Idle, BelowNormal, Normal); ignored where not allowed.</summary>
    void SetPriority(Process game, string priority);

    // Lazy, as a static initializer would hide what is wrong with ONIPROBE_PLATFORM in a TypeInitializationException.
    private static readonly Lazy<IPlatform> Chosen = new(() =>
        OperatingSystem.IsWindows() ? new WindowsPlatform()
        : OperatingSystem.IsLinux() ? ProtonPlatform.IsChosen() ? new ProtonPlatform() : new LinuxPlatform()
        : throw new PlatformNotSupportedException("oniprobe runs on Windows and Linux"));

    public static IPlatform Current => Chosen.Value;
}

internal static class CommandLine
{
    /// <summary>An argument as it must appear on a command line: quoted when it holds a space, tab or quote.</summary>
    public static string Quote(string a) => a.Length > 0 && a.IndexOfAny([' ', '\t', '"']) < 0 ? a : "\"" + a.Replace("\"", "\\\"", StringComparison.Ordinal) + "\"";
}

internal static class SteamLibraries
{
    public const string GameFolder = "OxygenNotIncluded";
    public const string DataFolder = "OxygenNotIncluded_Data";

    /// <summary>The game's folder in the first of the Steam libraries listed by <paramref name="steamRoots"/> that has it.</summary>
    public static string Find(IEnumerable<string> steamRoots)
    {
        string? fromEnv = Environment.GetEnvironmentVariable("ONIPROBE_GAME_DIR");
        if (!string.IsNullOrEmpty(fromEnv))
        {
            return fromEnv;
        }
        List<string> libraries = [];
        foreach (string steam in steamRoots.Where(Directory.Exists))
        {
            libraries.Add(steam);
            string vdf = Path.Combine(steam, "steamapps", "libraryfolders.vdf");
            if (File.Exists(vdf))
            {
                libraries.AddRange(ParseLibraryFolders(File.ReadAllText(vdf)));
            }
        }
        foreach (string lib in libraries)
        {
            string dir = Path.Combine(lib, "steamapps", "common", GameFolder);
            if (Directory.Exists(Path.Combine(dir, DataFolder)))
            {
                return dir;
            }
        }
        throw new HarnessException("Oxygen Not Included not found in the Steam libraries: set ONIPROBE_GAME_DIR to its install folder", ExitCode.Usage);
    }

    /// <summary>The "path" values of Steam's libraryfolders.vdf, unescaped.</summary>
    internal static IEnumerable<string> ParseLibraryFolders(string vdf) =>
        System.Text.RegularExpressions.Regex.Matches(vdf, "\"path\"\\s+\"([^\"]+)\"").Select(m => m.Groups[1].Value.Replace(@"\\", @"\"));
}
