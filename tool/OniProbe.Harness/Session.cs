using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;
using OniProbe.Harness.Platform;

namespace OniProbe.Harness;

/// <summary>
/// One instance of one mod repository. In background mode (the default) everything the game writes lives in the
/// instance's run home, &lt;repo&gt;/.oniprobe/&lt;instance&gt;/home; the real profile is only read (test saves, two
/// kplayerprefs values) and compared before and after. Foreground mode drives the player's own game in the real
/// profile (Windows, through Steam) and is for checks only the original player can make.
/// </summary>
public sealed partial class Session
{
    private const string ProbeTitle = "ONI Probe";
    private readonly IPlatform platform;
    private readonly TextWriter output;
    private int[] cachedPids = [];
    private DateTime cachedAt = DateTime.MinValue;

    public Session(ModConfig config, string instance, bool background, TextWriter output, IPlatform? platform = null, int? port = null)
    {
        if (!InstanceName().IsMatch(instance))
        {
            throw new HarnessException($"instance '{instance}': letters, digits, _ and - only, starting with a letter or digit", ExitCode.Usage);
        }
        Config = config;
        Instance = instance;
        Background = background;
        this.output = output;
        this.platform = platform ?? IPlatform.Current;
        string oniDir = Path.Combine(config.RepoRoot, Instances.FolderName);
        OwnerTestDir = Path.Combine(this.platform.OwnerUserDir, "save_files", config.TestSaves);
        if (background)
        {
            InstDir = Path.Combine(oniDir, instance);
            RunHome = Path.Combine(InstDir, "home");
            UserDir = this.platform.UserDirIn(RunHome);
            LogFile = this.platform.LogFileIn(RunHome);
            ProbeDir = Path.Combine(InstDir, "probe");
        }
        else
        {
            InstDir = Path.Combine(oniDir, "_foreground");
            RunHome = "";
            UserDir = this.platform.OwnerUserDir;
            LogFile = this.platform.OwnerLogFile;
            ProbeDir = Path.Combine(Path.GetTempPath(), ModConfig.ProbeId);
        }
        StateDir = Path.Combine(InstDir, "state");
        OutDir = Path.Combine(InstDir, "out");
        BuildDir = Path.Combine(InstDir, "build");
        DevDir = Path.Combine(UserDir, "mods", "Dev");
        TestDir = background ? Path.Combine(UserDir, "save_files", config.TestSaves) : OwnerTestDir;
        Directory.CreateDirectory(StateDir);
        Directory.CreateDirectory(OutDir);
        // The whole .oniprobe folder stays out of git without touching the repository's own .gitignore.
        string ignore = Path.Combine(oniDir, ".gitignore");
        if (!File.Exists(ignore))
        {
            File.WriteAllText(ignore, "*\n");
        }
        string portFile = Path.Combine(StateDir, "port.txt");
        Port = port ?? (!background ? Instances.ForegroundPort
            : File.Exists(portFile) && int.TryParse(File.ReadLines(portFile).FirstOrDefault(), out int p) ? p : Instances.FirstBackgroundPort);
    }

    public ModConfig Config { get; }
    public string Instance { get; }
    public bool Background { get; }
    public string InstDir { get; }
    public string RunHome { get; }
    /// <summary>The game's user folder for this session: the run home's, or the real one in foreground mode.</summary>
    public string UserDir { get; }
    public string LogFile { get; }
    public string StateDir { get; }
    /// <summary>The probe's own folder: autoload.txt and test state files.</summary>
    public string ProbeDir { get; }
    public string OutDir { get; }
    public string BuildDir { get; }
    public string DevDir { get; }
    public string TestDir { get; }
    public string OwnerTestDir { get; }
    public int Port { get; private set; }
    public ProbeClient Probe => new(Port);
    /// <summary>A file of this machine as the game has to name it.</summary>
    public string GamePath(string path) => platform.GamePath(path);
    private ModsJson Mods => new(Path.Combine(UserDir, "mods", "mods.json"));
    private string LogPosFile => Path.Combine(StateDir, "log.pos");

    /// <summary>
    /// The processes of this instance: in background mode those whose command line (or a parent's) names this run
    /// home; other instances and the player may run games on this machine. <paramref name="cached"/> reuses the pid
    /// list for 2 s.
    /// </summary>
    public List<Process> Processes(bool cached = false)
    {
        if (!Background)
        {
            return [.. Process.GetProcessesByName("OxygenNotIncluded")];
        }
        if (!cached || (DateTime.UtcNow - cachedAt).TotalSeconds >= 2)
        {
            Dictionary<int, string> homes = Instances.ResolveRunHomes(platform.GameProcesses());
            cachedPids = [.. homes.Where(kv => string.Equals(kv.Value, RunHome, StringComparison.OrdinalIgnoreCase)).Select(kv => kv.Key)];
            cachedAt = DateTime.UtcNow;
        }
        List<Process> list = [];
        foreach (int pid in cachedPids)
        {
            try
            {
                Process p = Process.GetProcessById(pid);
                if (!p.HasExited)
                {
                    list.Add(p);
                }
            }
            catch (ArgumentException)
            {
            }
        }
        return list;
    }

    public bool IsRunning => Processes().Count > 0;

    /// <summary>The instance's main game process (the one with a window first), or null.</summary>
    public Process? Game() => Processes().OrderByDescending(p => OperatingSystem.IsWindows() && p.MainWindowHandle != IntPtr.Zero).FirstOrDefault();

    /// <summary>A port may since belong to another instance or tool: only talk to it while this instance runs.</summary>
    public void AssertRunning()
    {
        if (Background && !IsRunning)
        {
            throw new HarnessException($"instance '{Instance}' of {Config.RepoRoot} is not running (oniprobe list shows what runs)", ExitCode.NotRunning);
        }
    }

    private static string Describe(Process p)
    {
        string path = "?", start = "?";
        try
        {
            path = p.MainModule?.FileName ?? "?";
            start = p.StartTime.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
        }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
        }
        return $"{p.ProcessName}#{p.Id} started {start} from {path}";
    }

    /// <summary>Asks the game to quit; closes, then kills it (only when its command line names this run home).</summary>
    public string StopGame()
    {
        string how = QuitGame();
        if (Background)
        {
            platform.EndRun(RunHome);
        }
        return how;
    }

    private string QuitGame()
    {
        Process? p = Game();
        if (p == null)
        {
            return "not running";
        }
        string? reply = Probe.Send("quit", 5);
        // Moono's quit took up to ~60 s in earlier sessions.
        if (p.WaitForExit(Background ? 90_000 : 30_000))
        {
            return $"quit cleanly ({reply})";
        }
        p.CloseMainWindow();
        if (p.WaitForExit(10_000))
        {
            return "closed via window close";
        }
        if (Background && !string.Equals(Instances.RunHomeOf(platform.GameProcesses().FirstOrDefault(g => g.Pid == p.Id)?.CommandLine), RunHome, StringComparison.OrdinalIgnoreCase))
        {
            return $"NOT killed: {Describe(p)} does not name our run home";
        }
        p.Kill(entireProcessTree: true);
        p.WaitForExit(5_000);
        return "killed";
    }

    /// <summary>Quits the instance and reports what is left: processes, the real profile's difference, the log.</summary>
    public void Stop()
    {
        if (Background && Probe.Send("focusguard", 5) is string fg)
        {
            output.WriteLine($"desktop focus during the session: {fg} (expect focus_grabs=0)");
        }
        output.WriteLine(StopGame());
        if (!Background)
        {
            if (IsRunning)
            {
                throw new HarnessException("game still running");
            }
            return;
        }
        for (Stopwatch w = Stopwatch.StartNew(); IsRunning && w.Elapsed.TotalSeconds < 30;)
        {
            Thread.Sleep(1000);
        }
        File.Delete(Path.Combine(ProbeDir, "autoload.txt"));
        ReportEnd();
        if (IsRunning)
        {
            throw new HarnessException($"instance '{Instance}' is still running");
        }
    }

    /// <summary>Foreground: removes the probe from the real profile (the mod stays). Background: stops and reports.</summary>
    public void Restore()
    {
        if (Game() != null)
        {
            output.WriteLine(StopGame());
        }
        if (Background)
        {
            ReportEnd();
            output.WriteLine($"instance folder kept: {InstDir} (delete it to start from nothing; --fresh-saves copies the test saves again)");
            return;
        }
        if (Mods.RemoveDev(ModConfig.ProbeId))
        {
            output.WriteLine($"mods.json: removed {ModConfig.ProbeId}");
        }
        string probeDev = Path.Combine(DevDir, ModConfig.ProbeId);
        if (Directory.Exists(probeDev))
        {
            Directory.Delete(probeDev, true);
            output.WriteLine($"removed {probeDev}");
        }
        foreach (string f in new[] { "autoload.txt", "oniprobe.cfg" })
        {
            File.Delete(Path.Combine(ProbeDir, f));
        }
        output.WriteLine($"restored ({Config.ModId} left installed and enabled)");
    }

    private void ReportEnd()
    {
        List<Process> left = Processes();
        if (left.Count > 0)
        {
            output.WriteLine($"WARNING processes of instance '{Instance}' still running:");
            left.ForEach(p => output.WriteLine("  " + Describe(p)));
        }
        else
        {
            output.WriteLine($"no process of instance '{Instance}' left");
        }
        HashSet<int> ours = [.. left.Select(p => p.Id)];
        int others = platform.GameProcesses().Count(p => !ours.Contains(p.Pid));
        if (others > 0)
        {
            output.WriteLine($"other game processes still running (other instances or the player; left alone): {others}");
        }
        string beforeFile = Path.Combine(StateDir, "owner-before.txt");
        if (File.Exists(beforeFile))
        {
            List<string> diff = OwnerProfile.Diff(File.ReadAllLines(beforeFile), OwnerProfile.Snapshot(platform, Config.ModId));
            output.WriteLine($"player profile before/after this session: {diff.Count} difference(s){(diff.Count > 0 ? " (if the player played meanwhile, they may be theirs; the temp folder is shared with other instances)" : "")}");
            diff.Take(20).ToList().ForEach(d => output.WriteLine("  " + d));
            File.WriteAllLines(Path.Combine(StateDir, "owner-diff.txt"), diff);
        }
        if (File.Exists(LogFile))
        {
            int errors = ReadShared(LogFile, 0).Text.Split('\n').Count(l => ErrorLine().IsMatch(l));
            output.WriteLine($"Player.log: {LogFile} ({new FileInfo(LogFile).Length} B, {errors} error/exception lines)");
        }
        else
        {
            output.WriteLine($"Player.log not found at {LogFile}");
        }
    }

    private void ShowLogTail()
    {
        if (!File.Exists(LogFile))
        {
            output.WriteLine("Player.log missing");
            return;
        }
        output.WriteLine("--- relevant Player.log lines ---");
        Regex rx = new(@"\[OniProbe\]|\[" + Regex.Escape(Config.LogTag) + @"\].*(warn|fail|broken|error)|\[ERROR\]|Exception|Failed to load mod|crash|restart");
        foreach (string line in ReadShared(LogFile, 0).Text.Split('\n').Where(l => rx.IsMatch(l)).TakeLast(40))
        {
            output.WriteLine(line.TrimEnd());
        }
    }

    /// <summary>Sends one probe command; screenshots without path= land in the instance's out folder. Returns the reply.</summary>
    public string Send(string command, int timeoutSeconds = 0)
    {
        AssertRunning();
        if (command.StartsWith("screenshot", StringComparison.Ordinal) && !Regex.IsMatch(command, "[?&]path="))
        {
            string shot = Path.Combine(OutDir, $"shot-{DateTime.Now:HHmmss-fff}.png");
            command += (command.Contains('?', StringComparison.Ordinal) ? "&" : "?") + "path=" + shot;
        }
        if (Regex.IsMatch(command, "^(screenshot|run)\\b"))
        {
            command = Regex.Replace(command, "(?<=[?&](path|dll)=)[^&]+", m => platform.GamePath(m.Value));
        }
        int timeout = timeoutSeconds > 0 ? timeoutSeconds : Regex.IsMatch(command, "^(run|input|click|key|hover)") ? 330 : 60;
        string? reply = Probe.Send(command, timeout);
        if (reply is null)
        {
            throw Game() is null
                ? new HarnessException("game is not running", ExitCode.NotRunning)
                : new HarnessException($"no reply from {Probe.Base} within {timeout} s (probe not loaded, or the main thread is busy)", ExitCode.NotRunning);
        }
        return reply;
    }

    /// <summary>Compiles one test file and runs it in the game; true when it ends with RESULT PASS and no failure.</summary>
    public bool Test(string file, string? typeAndMethod = null, string arg = "", int timeoutSeconds = 0)
    {
        file = Path.GetFullPath(file);
        string src = File.ReadAllText(file);
        string type, method = "Run";
        if (!string.IsNullOrEmpty(typeAndMethod))
        {
            int k = typeAndMethod.LastIndexOf('.');
            (type, method) = k > 0 ? (typeAndMethod[..k], typeAndMethod[(k + 1)..]) : (typeAndMethod, "Run");
        }
        else
        {
            Match mt = Regex.Match(src, @"public\s+static\s+class\s+(\w+)");
            if (!mt.Success)
            {
                throw new HarnessException($"no 'public static class' in {file}; pass Type.Method", ExitCode.Usage);
            }
            Match ns = Regex.Match(src, @"namespace\s+([\w\.]+)");
            type = ns.Success ? ns.Groups[1].Value + "." + mt.Groups[1].Value : mt.Groups[1].Value;
        }
        string stem = Regex.Replace(Path.GetFileNameWithoutExtension(file), "[^A-Za-z0-9_]", "_");
        string dll = BuildTestDll(stem, [file], acceptance: false);
        int timeout = Math.Min(timeoutSeconds > 0 ? timeoutSeconds : 120, 320);
        AssertRunning();
        string reply = Probe.Send($"run?dll={GamePath(dll)}&type={type}&method={method}&arg={arg}&timeout={timeout}", timeout + 15)
            ?? throw new HarnessException($"no reply from {Probe.Base} (game not running or main thread blocked)", ExitCode.NotRunning);
        output.WriteLine(reply);
        if (reply.Contains("RESULT PASS", StringComparison.Ordinal) && !reply.Contains("RESULT FAIL", StringComparison.Ordinal))
        {
            return true;
        }
        return !Regex.IsMatch(reply, "RESULT FAIL|EXCEPTION|TIMEOUT|^ERR", RegexOptions.Multiline);
    }

    /// <summary>
    /// New lines of Player.log that matter (the mod's tag, the probe's, errors, exceptions, asserts): since the last
    /// call, since a marker line, or all.
    /// </summary>
    public IReadOnlyList<string> Log(string? since = null, bool all = false)
    {
        if (!File.Exists(LogFile))
        {
            throw new HarnessException($"no {LogFile}", ExitCode.NotRunning);
        }
        string text;
        if (!string.IsNullOrEmpty(since))
        {
            string whole = ReadShared(LogFile, 0).Text;
            int k = whole.LastIndexOf(since, StringComparison.Ordinal);
            if (k < 0)
            {
                throw new HarnessException($"marker '{since}' not found in Player.log");
            }
            text = whole[(whole.LastIndexOf('\n', k) + 1)..];
        }
        else
        {
            long pos = !all && File.Exists(LogPosFile) && long.TryParse(File.ReadAllText(LogPosFile).Trim(), out long p) ? p : 0;
            (text, long end) = ReadShared(LogFile, pos);
            File.WriteAllText(LogPosFile, end.ToString(CultureInfo.InvariantCulture));
        }
        Regex rx = new(@"\[" + Regex.Escape(Config.LogTag) + @"\]|\[OniProbe\]|\[ERROR\]|Exception|Assert");
        return [.. text.Split('\n').Select(l => l.TrimEnd('\r')).Where(l => rx.IsMatch(l))];
    }

    /// <summary>The file's text from <paramref name="from"/> (from the start when the file got shorter), and its length.</summary>
    internal static (string Text, long End) ReadShared(string file, long from)
    {
        using FileStream fs = new(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        if (from > fs.Length)
        {
            from = 0;
        }
        fs.Seek(from, SeekOrigin.Begin);
        using StreamReader sr = new(fs);
        return (sr.ReadToEnd(), fs.Length);
    }

    [GeneratedRegex("^[A-Za-z0-9][A-Za-z0-9_-]*$")]
    private static partial Regex InstanceName();

    [GeneratedRegex(@"Exception|\[ERROR\]|access violation")]
    private static partial Regex ErrorLine();
}
