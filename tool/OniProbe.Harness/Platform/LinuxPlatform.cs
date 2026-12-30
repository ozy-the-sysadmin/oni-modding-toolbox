using System.Diagnostics;
using System.Runtime.Versioning;

namespace OniProbe.Harness.Platform;

/// <summary>
/// The game's Linux version (for its Windows version see ProtonPlatform). It keeps everything (saves, mods, settings,
/// Player.log) in Unity's data folder,
/// $XDG_CONFIG_HOME/unity3d/Klei/Oxygen Not Included, so a background game is isolated by pointing XDG_CONFIG_HOME
/// into its run home. It runs on a virtual display (xvfb-run) when one is available, which keeps it off the desktop
/// entirely; else in a normal window. Steam is the offline stand-in (SteamStandIn): the game runs from a copy of its
/// install folder made of links, in the run home, where the stand-in replaces libsteam_api.so.
/// </summary>
[SupportedOSPlatform("linux")]
internal class LinuxPlatform : IPlatform
{
    private const string UnityDataFolder = "unity3d/Klei/Oxygen Not Included";
    protected static readonly string Home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    private static string ConfigHome =>
        Environment.GetEnvironmentVariable("XDG_CONFIG_HOME") is { Length: > 0 } x ? x : Path.Combine(Home, ".config");

    public virtual string OwnerUserDir => Path.Combine(ConfigHome, UnityDataFolder);

    public virtual string OwnerLogFile => Path.Combine(OwnerUserDir, "Player.log");

    public IReadOnlyList<(string Tag, string Dir)> OwnerWatchedDirs => [("TMPPROBE", Path.Combine(Path.GetTempPath(), "OniProbe"))];

    public virtual string UserDirIn(string runHome) => Path.Combine(runHome, ".config", UnityDataFolder);

    public virtual string LogFileIn(string runHome) => Path.Combine(UserDirIn(runHome), "Player.log");

    public virtual string GamePath(string path) => path;

    public IReadOnlyList<GameProcess> GameProcesses()
    {
        List<GameProcess> list = [];
        foreach (string dir in Directory.EnumerateDirectories("/proc"))
        {
            if (!int.TryParse(Path.GetFileName(dir), out int pid))
            {
                continue;
            }
            try
            {
                string[] argv = File.ReadAllText(Path.Combine(dir, "cmdline")).Split('\0', StringSplitOptions.RemoveEmptyEntries);
                if (argv.Length == 0)
                {
                    continue;
                }
                // Wine shows a Windows game with its Windows path (Z:\...\OxygenNotIncluded.exe).
                string name = Path.GetFileName(argv[0].Replace('\\', '/'));
                bool isGame = name is "OxygenNotIncluded" or "OxygenNotIncluded.x86_64" or "OxygenNotIncluded.exe";
                // xvfb-run is a shell script and proton a Python one: their command lines name the game, and they are its ancestors.
                bool isWrapper = name is "xvfb-run" or "sh" or "bash" or "python3"
                    && argv.Any(a => a.EndsWith("/OxygenNotIncluded", StringComparison.Ordinal) || a.EndsWith("/OxygenNotIncluded.exe", StringComparison.Ordinal));
                if (!isGame && !isWrapper)
                {
                    continue;
                }
                int ppid = 0;
                long rss = 0;
                foreach (string line in File.ReadLines(Path.Combine(dir, "status")))
                {
                    if (line.StartsWith("PPid:", StringComparison.Ordinal))
                    {
                        ppid = int.Parse(line.AsSpan(5).Trim(), System.Globalization.CultureInfo.InvariantCulture);
                    }
                    else if (line.StartsWith("VmRSS:", StringComparison.Ordinal))
                    {
                        rss = long.Parse(line.AsSpan(6).Trim().TrimEnd("kB").Trim(), System.Globalization.CultureInfo.InvariantCulture) * 1024;
                    }
                }
                string? exe = null;
                try
                {
                    exe = new FileInfo(Path.Combine(dir, "exe")).LinkTarget;
                }
                catch (UnauthorizedAccessException)
                {
                }
                list.Add(new GameProcess(pid, ppid, name, string.Join(' ', argv.Select(CommandLine.Quote)), exe, Directory.GetCreationTime(dir), rss));
            }
            catch (IOException)
            {
                // The process ended while being read.
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
        return list;
    }

    public MemoryInfo Memory()
    {
        long total = 0, available = 0;
        foreach (string line in File.ReadLines("/proc/meminfo"))
        {
            if (line.StartsWith("MemTotal:", StringComparison.Ordinal))
            {
                total = KiB(line);
            }
            else if (line.StartsWith("MemAvailable:", StringComparison.Ordinal))
            {
                available = KiB(line);
            }
        }
        return new MemoryInfo(Math.Round(available / 1048576.0, 1), Math.Round(total / 1048576.0, 1));

        static long KiB(string line) => long.Parse(line.Split(' ', StringSplitOptions.RemoveEmptyEntries)[1], System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>Where Steam keeps its own files: the distribution's package, then Flatpak.</summary>
    protected static readonly string[] SteamRoots =
    [
        Path.Combine(Home, ".local", "share", "Steam"),
        Path.Combine(Home, ".steam", "steam"),
        Path.Combine(Home, ".var", "app", "com.valvesoftware.Steam", ".local", "share", "Steam"),
    ];

    public string FindGameDir() => SteamLibraries.Find(SteamRoots);

    private const string GameExe = "OxygenNotIncluded";

    public virtual void LaunchBackground(LaunchSpec spec, TextWriter output)
    {
        if (!File.Exists(Path.Combine(spec.GameDir, GameExe)))
        {
            throw new HarnessException($"the game's Linux executable was not found: {Path.Combine(spec.GameDir, GameExe)}", ExitCode.Usage);
        }
        string gameDir = spec.GameDir;
        if (spec.RealSteam)
        {
            output.WriteLine("Steam: the running Steam client (--real-steam)");
        }
        else
        {
            string standIn = SteamStandIn.Build(spec.GameDir, output, windowsGame: false);
            gameDir = GameMirror.Make(spec.GameDir, Path.Combine(spec.RunHome, "game"), GameExe, "libsteam_api.so", standIn);
            output.WriteLine($"Steam: offline stand-in ({standIn}); --real-steam signs the test game into Steam");
        }
        StartGame(spec, gameDir, [Path.Combine(gameDir, GameExe)], new() { ["XDG_CONFIG_HOME"] = Path.Combine(spec.RunHome, ".config") }, output);
    }

    /// <summary>Starts <paramref name="command"/> (the game, or what runs it) with the game's arguments, on a virtual display when there is one.</summary>
    protected static void StartGame(LaunchSpec spec, string gameDir, IReadOnlyList<string> command, Dictionary<string, string> env, TextWriter output)
    {
        // Unity ignores arguments it does not know: --run-home only marks the process as this instance's.
        List<string> gameArgs = ["-screen-width", $"{spec.Width}", "-screen-height", $"{spec.Height}", "-screen-fullscreen", "0", "--run-home", spec.RunHome];
        gameArgs.AddRange(spec.ExtraArgs);
        string? xvfb = Which("xvfb-run");
        if (xvfb != null)
        {
            command = [xvfb, "-a", "-s", $"-screen 0 {spec.Width}x{spec.Height}x24", .. command];
            output.WriteLine("display: virtual (xvfb-run)");
        }
        else
        {
            output.WriteLine("display: the desktop (install xvfb to run test games off screen)");
        }
        ProcessStartInfo psi = new(command[0]) { UseShellExecute = false };
        foreach (string a in command.Skip(1).Concat(gameArgs))
        {
            psi.ArgumentList.Add(a);
        }
        psi.WorkingDirectory = gameDir;
        foreach (KeyValuePair<string, string> kv in env)
        {
            psi.Environment[kv.Key] = kv.Value;
        }
        psi.Environment["SteamAppId"] = "457140";
        psi.Environment["SteamGameId"] = "457140";
        output.WriteLine(string.Join(' ', command.Concat(gameArgs).Select(CommandLine.Quote)));
        Process.Start(psi)?.Dispose();
    }

    protected static string? Which(string name) =>
        (Environment.GetEnvironmentVariable("PATH") ?? "").Split(':', StringSplitOptions.RemoveEmptyEntries)
            .Select(d => Path.Combine(d, name)).FirstOrDefault(File.Exists);

    public virtual void EndRun(string runHome)
    {
    }

    public int ForegroundPid() => 0;

    public (int Width, int Height)? WorkArea() => null;

    public void PutBehind(Process game, bool minimise)
    {
    }

    public IDesktopInput DesktopInput => new LinuxDesktopInput();

    public void SetPriority(Process game, string priority)
    {
        try
        {
            game.PriorityClass = priority switch { "Idle" => ProcessPriorityClass.Idle, "Normal" => ProcessPriorityClass.Normal, _ => ProcessPriorityClass.BelowNormal };
        }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
        }
    }
}
