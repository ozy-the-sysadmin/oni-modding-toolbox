using System.Diagnostics;
using System.Globalization;
using System.Text;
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
    private ModsJson Mods => new(Path.Combine(UserDir, "mods", "mods.json"));
    private string LogPosFile => Path.Combine(StateDir, "log.pos");

    // ------------------------------------------------------------------ this instance's processes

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

    // ------------------------------------------------------------------ start guards

    /// <summary>
    /// Machine-wide: two starts at once would pick the same port, count each other's memory wrong and build into the
    /// same folders. Held from the checks until the game process exists (its command line then identifies it).
    /// </summary>
    private sealed class StartLock : IDisposable
    {
        private Mutex? mutex;

        public StartLock(TextWriter output)
        {
            Mutex m = new(false, @"Global\OniProbeStart");
            bool got;
            try
            {
                got = m.WaitOne(0);
                if (!got)
                {
                    output.WriteLine("another oniprobe start is building or launching; waiting for it (up to 15 min)...");
                    got = m.WaitOne(TimeSpan.FromMinutes(15));
                }
            }
            catch (AbandonedMutexException)
            {
                got = true;
            }
            if (!got)
            {
                m.Dispose();
                throw new HarnessException("gave up waiting for the other oniprobe start");
            }
            mutex = m;
        }

        public void Dispose()
        {
            if (mutex != null)
            {
                mutex.ReleaseMutex();
                mutex.Dispose();
                mutex = null;
            }
        }
    }

    /// <summary>Refuses, changing nothing, when this instance or a non-harness game runs, or memory is short.</summary>
    private void AssertCanStart(StartOptions o)
    {
        IReadOnlyList<GameProcess> procs = platform.GameProcesses();
        List<Process> mine = Processes();
        if (mine.Count > 0)
        {
            StringBuilder sb = new(Background
                ? $"refusing: instance '{Instance}' of this repository is already running; nothing was started or changed:\n"
                : "refusing: the original player (OxygenNotIncluded) is already running; run \"oniprobe stop --foreground\" first, or the player is playing.\n");
            mine.ForEach(p => sb.Append("  ").AppendLine(Describe(p)));
            if (Background)
            {
                sb.Append($"  (stop it with: oniprobe stop --instance {Instance}, or pick another --instance)");
            }
            throw new HarnessException(sb.ToString().TrimEnd(), ExitCode.RefusedOtherGame);
        }
        List<GameProcess> others = Instances.Others(procs);
        if (others.Count > 0 && !o.AllowOthers)
        {
            throw new HarnessException("refusing: a game that is not a harness instance is running (the player, or another tool); nothing was started or changed:\n"
                + string.Join('\n', others.Select(x => "  " + x.Describe())) + "\n  (--allow-others starts anyway)", ExitCode.RefusedOtherGame);
        }
        List<Instance> inst = Instances.Running(procs);
        MemoryInfo mem = platform.Memory();
        MemoryLimits lim = MemoryLimits.For(mem, o.MinFreeGB, o.MaxInstances);
        List<string> why = [];
        if (mem.FreeGB < lim.MinFreeGB)
        {
            why.Add($"only {F(mem.FreeGB)} GB of {F(mem.TotalGB)} GB free, {F(lim.MinFreeGB)} GB needed");
        }
        if (inst.Count >= lim.MaxInstances)
        {
            why.Add($"{inst.Count} harness instance(s) running, at most {lim.MaxInstances} allowed with {F(mem.TotalGB)} GB");
        }
        if (why.Count > 0)
        {
            throw new HarnessException($"refusing to start: {string.Join("; ", why)}. Nothing was started or changed.\n"
                + (inst.Count > 0 ? "harness instances running:\n" + string.Join('\n', inst.Select(i => "  " + i.Describe())) : "harness instances running: none")
                + "\noverride: --min-free-gb <n> and --max-instances <n> (or ONIPROBE_MIN_FREE_GB / ONIPROBE_MAX_INSTANCES), or stop an instance first.", ExitCode.RefusedMemory);
        }
        output.WriteLine($"memory: {F(mem.FreeGB)} GB free of {F(mem.TotalGB)} GB; harness instances running: {inst.Count} (max {lim.MaxInstances})");
    }

    private static string F(double d) => d.ToString(CultureInfo.InvariantCulture);

    // ------------------------------------------------------------------ builds

    // Each instance builds the probe and its tests into its own folder (several instances and repositories share one
    // toolbox). Paths end in '/': MSBuild adds no slash to a global property.
    private void BuildProbe() => Dotnet(true, HarnessFiles.ProbeProject, "-c", "Release", "-nologo", "-v", "q", "-p:Deploy=true",
        $"-p:OniUserDir={UserDir}", $"-p:ModRepo={Config.RepoRoot}",
        $"-p:BaseIntermediateOutputPath={Path.Combine(BuildDir, "probe", "obj")}/", $"-p:OutputPath={Path.Combine(BuildDir, "probe", "bin")}/");

    private void BuildMod(string project, string? userDir)
    {
        if (!File.Exists(project))
        {
            throw new HarnessException($"project not found: {project}", ExitCode.Usage);
        }
        List<string> a = [project, "-c", "Release", "-nologo", "-v", "q", "-p:Deploy=true"];
        if (userDir != null)
        {
            a.Add($"-p:OniUserDir={userDir}");
        }
        Dotnet(true, [.. a]);
    }

    /// <summary>
    /// Runs dotnet build on a project (<paramref name="args"/>: the project, then options); on failure prints its error
    /// lines and throws. Returns its output. No build server: one outliving the build would hold the output pipes open.
    /// </summary>
    private string Dotnet(bool show, params string[] args)
    {
        ProcessStartInfo psi = new("dotnet") { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
        psi.ArgumentList.Add("build");
        psi.ArgumentList.Add("--disable-build-servers");
        foreach (string a in args)
        {
            psi.ArgumentList.Add(a);
        }
        using Process p = Process.Start(psi) ?? throw new HarnessException("cannot start dotnet");
        Task<string> err = p.StandardError.ReadToEndAsync();
        string text = p.StandardOutput.ReadToEnd() + err.GetAwaiter().GetResult();
        p.WaitForExit();
        if (p.ExitCode != 0)
        {
            // The error lines, else the end of the output: MSBuild's failures are not always worded "error".
            List<string> lines = [.. text.Split('\n').Select(l => l.TrimEnd()).Where(l => l.Length > 0)];
            List<string> errors = [.. lines.Where(l => l.Contains("error", StringComparison.OrdinalIgnoreCase)).Distinct()];
            (errors.Count > 0 ? errors : lines.TakeLast(40)).ToList().ForEach(output.WriteLine);
            throw new HarnessException($"build failed: {Path.GetFileName(args[0])}");
        }
        if (show)
        {
            foreach (string line in text.Split('\n').Select(l => l.TrimEnd()).Where(l => l.Length > 0))
            {
                output.WriteLine(line);
            }
        }
        return text;
    }

    /// <summary>Extra mods of this session (start --extra-mod): staticID and DLL, remembered for later test builds.</summary>
    private List<(string Name, string Dll)> ExtraMods()
    {
        string f = Path.Combine(StateDir, "extramods.txt");
        return !File.Exists(f) ? [] : [.. File.ReadLines(f).Where(l => l.Contains('|', StringComparison.Ordinal)).Select(l => (l.Split('|')[0], l.Split('|')[1]))];
    }

    /// <summary>
    /// Compiles test sources (and the toolbox's test kit, the mod's testKit files; for acceptance the Gherkin runner and
    /// common steps too) against the DLLs deployed for this session, into a uniquely named DLL; returns its path. The
    /// 40 newest are kept.
    /// </summary>
    public string BuildTestDll(string stem, IReadOnlyList<string> files, bool acceptance)
    {
        string probeDll = Path.Combine(DevDir, ModConfig.ProbeId, ModConfig.ProbeId + ".dll");
        string modDll = Path.Combine(DevDir, Config.ModId, Config.ModId + ".dll");
        foreach (string d in new[] { probeDll, modDll }.Where(d => !File.Exists(d)))
        {
            throw new HarnessException($"{d} missing (run oniprobe start first)", ExitCode.NotRunning);
        }
        foreach (string f in Config.TestKit.Where(f => !File.Exists(f)))
        {
            throw new HarnessException($"oniprobe.json testKit file not found: {f}", ExitCode.Usage);
        }
        string asm = $"OniTest_{stem}_{DateTime.Now:MMddHHmmssfff}";
        string bin = Path.Combine(BuildDir, "tests", "bin");
        Stopwatch sw = Stopwatch.StartNew();
        // %3B: a ';' would end the -p value.
        List<string> a = [HarnessFiles.TestProject, "-c", "Release", "-nologo", "-v", "q", $"-p:TestAsm={asm}",
            $"-p:ModName={Config.ModId}", $"-p:ModDll={modDll}", $"-p:OniProbeDll={probeDll}", $"-p:ModRepo={Config.RepoRoot}",
            $"-p:TestOut={bin}/", $"-p:BaseIntermediateOutputPath={Path.Combine(BuildDir, "tests", "obj")}/"];
        if (acceptance)
        {
            a.Add("-p:Acceptance=true");
            if (files.Count > 0)
            {
                a.Add($"-p:AcceptanceFiles={string.Join("%3B", files)}");
            }
        }
        else if (files.Count > 0)
        {
            a.Add($"-p:TestFile={files[0]}");
        }
        if (Config.TestKit.Count > 0)
        {
            a.Add($"-p:TestKitFiles={string.Join("%3B", Config.TestKit)}");
        }
        List<(string Name, string Dll)> extra = ExtraMods();
        if (extra.Count > 0)
        {
            a.Add($"-p:ExtraRefs={string.Join("%3B", extra.Select(x => x.Dll))}");
            a.Add($"-p:ExtraNames={string.Join("%3B", extra.Select(x => x.Name))}");
        }
        Dotnet(false, [.. a]);
        string dll = Path.Combine(bin, asm + ".dll");
        if (!File.Exists(dll))
        {
            throw new HarnessException($"build produced no {dll}");
        }
        output.WriteLine($"compiled {asm} in {sw.Elapsed.TotalSeconds.ToString("F1", CultureInfo.InvariantCulture)} s");
        foreach (FileInfo old in new DirectoryInfo(bin).GetFiles("OniTest_*").OrderByDescending(f => f.LastWriteTimeUtc).Skip(40))
        {
            try
            {
                old.Delete();
            }
            catch (IOException)
            {
            }
        }
        return dll;
    }

    // ------------------------------------------------------------------ files written for the game

    private void WriteBackgroundModsJson(StartOptions o)
    {
        // Exactly our Dev mods; the probe first, so it loads before the mod under test and sees its install lines.
        List<ModsJson.DevMod> mods = [new(ModConfig.ProbeId, ProbeTitle, true), new(Config.ModId, Config.Title, !o.WithoutMod)];
        mods.AddRange(ExtraMods().Select(x => new ModsJson.DevMod(x.Name, x.Name, true)));
        Mods.WriteExactly(mods);
    }

    /// <summary>kplayerprefs.yaml of the run home: no intro video, no patch notes, sound off, window size, game mode.</summary>
    private void WritePlayerPrefs(StartOptions o)
    {
        string shortVideo = @"intro\Spaced_Out_Intro", notes = "9";
        string own = Path.Combine(platform.OwnerUserDir, "kplayerprefs.yaml");
        if (File.Exists(own))
        {
            string text = File.ReadAllText(own);   // read only
            Match m = Regex.Match(text, @"(?m)^\s*PlayShortOnLaunch:\s*(.+?)\s*$");
            if (m.Success)
            {
                shortVideo = m.Groups[1].Value;
            }
            m = Regex.Match(text, @"(?m)^\s*PatchNotesVersion:\s*(\d+)\s*$");
            if (m.Success)
            {
                notes = m.Groups[1].Value;
            }
        }
        // A windowed size larger than the work area makes Moono maximise the window when the game applies its
        // resolution at boot, which restores and activates it: a focus grab while loading. Such sizes run as a
        // fullscreen window instead (moved without activation); sizes that fit stay windowed.
        (int Width, int Height)? wa = platform.WorkArea();
        int fullScreen = wa is { } w && (o.Width >= w.Width || o.Height >= w.Height - 40) ? 1 : 0;
        File.WriteAllText(Path.Combine(UserDir, "kplayerprefs.yaml"),
            $"strings:\n  PlayShortOnLaunch: {shortVideo}\nints:\n  EXPANSION1_ID.ENABLED: {(o.BaseGame ? 0 : 1)}\n  PatchNotesVersion: {notes}\n" +
            $"  ResolutionWidth: {o.Width}\n  ResolutionHeight: {o.Height}\n  FullScreen: {fullScreen}\n  LoadScreenCloudTutorialTimes: 5\n  MuteOnFocusLost: 1\n" +
            "floats:\n  Volume_Master: 0\n  Volume_SFX: 0\n  Volume_Music: 0\n  Volume_Ambience: 0\n  Volume_UI: 0\n");
    }

    /// <summary>
    /// The probe's settings ("key=value" lines). The probe never names the mod itself: log tag, feature registry and
    /// test-save folder come from here. Written only when changed.
    /// </summary>
    private void WriteProbeSettings(string file, string? stateDir, StartOptions o)
    {
        StringBuilder t = new();
        if (stateDir != null)
        {
            t.Append("state=").Append(stateDir).Append('\n');
        }
        t.Append($"port={Port}\nlogTag={Config.LogTag}\nfeatureRegistry={Config.FeatureRegistry}\ntestSaves={Config.TestSaves}\n");
        // Background: the probe's focus guard hands the desktop focus back whenever the game takes it.
        t.Append($"focusGuard={(o.KeepOnTop ? 0 : 1)}\nminimise={(o.NoMinimize ? 0 : 1)}\n");
        string text = t.ToString();
        if (!File.Exists(file) || File.ReadAllText(file) != text)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, text);
        }
    }

    /// <summary>The save loaded when none is given: the first configured default present, else the newest save; null when none.</summary>
    private string? DefaultSave(string dir)
    {
        foreach (string n in Config.DefaultSaves.Where(n => File.Exists(Path.Combine(dir, n))))
        {
            return n;
        }
        return Directory.Exists(dir) ? new DirectoryInfo(dir).GetFiles("*.sav").OrderByDescending(f => f.LastWriteTimeUtc).FirstOrDefault()?.Name : null;
    }

    /// <summary>Copies the test saves (read from the real profile, never written); <paramref name="mirror"/> drops other files.</summary>
    private static void CopyTree(string from, string to, bool mirror)
    {
        Directory.CreateDirectory(to);
        HashSet<string> seen = new(StringComparer.OrdinalIgnoreCase);
        foreach (string f in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
        {
            string rel = Path.GetRelativePath(from, f);
            string dest = Path.Combine(to, rel);
            seen.Add(rel);
            FileInfo src = new(f), dst = new(dest);
            if (!dst.Exists || dst.Length != src.Length || dst.LastWriteTimeUtc != src.LastWriteTimeUtc)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                src.CopyTo(dest, true);
            }
        }
        if (mirror)
        {
            foreach (string f in Directory.EnumerateFiles(to, "*", SearchOption.AllDirectories).Where(f => !seen.Contains(Path.GetRelativePath(to, f))))
            {
                File.Delete(f);
            }
        }
    }

    // ------------------------------------------------------------------ start

    /// <summary>Builds, deploys and launches the game, and waits until the colony (or the main menu) is ready.</summary>
    public void Start(StartOptions o)
    {
        if (Background)
        {
            StartBackground(o);
        }
        else
        {
            StartForeground(o);
        }
    }

    private void StartBackground(StartOptions o)
    {
        StartLock? startLock = new(output);
        try
        {
            AssertCanStart(o);
            string saveName = o.Save is null ? "" : Path.GetFileName(o.Save);
            if (o.Save != null && Path.IsPathRooted(o.Save))
            {
                string full = Path.GetFullPath(o.Save);
                if (!IsUnder(full, OwnerTestDir) && !IsUnder(full, TestDir))
                {
                    throw new HarnessException($"refusing: only saves from save_files/{Config.TestSaves} may be loaded (got {full})", ExitCode.Usage);
                }
            }
            if (o.Port is null)
            {
                Port = Instances.FreePort(Instances.Running(platform.GameProcesses()));
            }
            File.WriteAllText(Path.Combine(StateDir, "port.txt"), $"{Port}\n");
            output.WriteLine($"instance '{Instance}' of {Config.RepoRoot}, port {Port}");
            Stopwatch total = Stopwatch.StartNew();
            foreach (string d in new[] { RunHome, DevDir, TestDir, ProbeDir })
            {
                Directory.CreateDirectory(d);
            }
            File.WriteAllLines(Path.Combine(StateDir, "owner-before.txt"), OwnerProfile.Snapshot(platform, Config.ModId));
            if (Directory.Exists(OwnerTestDir))
            {
                CopyTree(OwnerTestDir, TestDir, o.FreshSaves);
            }
            if (saveName.Length == 0)
            {
                saveName = DefaultSave(TestDir) ?? "";
            }
            string savePath = saveName.Length > 0 ? Path.Combine(TestDir, saveName) : "";
            if (!o.MainMenu && !(savePath.Length > 0 && File.Exists(savePath)))
            {
                throw new HarnessException($"no save to load in the run home's {TestDir} (put test saves in {OwnerTestDir}, pass --save, or use --main-menu)", ExitCode.Usage);
            }
            if (!o.NoBuild)
            {
                BuildMod(Config.Project ?? throw new HarnessException("oniprobe.json names no project", ExitCode.Usage), UserDir);
                BuildProbe();
                output.WriteLine($"built and deployed into the run home in {total.Elapsed.TotalSeconds:F0} s");
            }
            List<string> extraLines = [];
            foreach (string proj in o.ExtraMods)
            {
                string projPath = Path.GetFullPath(proj);
                string name = Path.GetFileNameWithoutExtension(projPath);
                if (!o.NoBuild)
                {
                    BuildMod(projPath, UserDir);
                }
                string dll = Path.Combine(DevDir, name, name + ".dll");
                if (!File.Exists(dll))
                {
                    throw new HarnessException($"{dll} missing (run without --no-build)");
                }
                extraLines.Add($"{name}|{dll}");
            }
            File.WriteAllLines(Path.Combine(StateDir, "extramods.txt"), extraLines);
            foreach (string m in new[] { Config.ModId, ModConfig.ProbeId })
            {
                string dll = Path.Combine(DevDir, m, m + ".dll");
                if (!File.Exists(dll))
                {
                    throw new HarnessException($"{dll} missing (run without --no-build; the mod's -p:Deploy=true must copy it into $(OniUserDir)/mods/Dev/{m})");
                }
            }
            WriteBackgroundModsJson(o);
            WritePlayerPrefs(o);
            // The marker the probe looks for in the game's user folder: only ever written inside the run home.
            WriteProbeSettings(Path.Combine(UserDir, "oniprobe-background.cfg"), ProbeDir, o);
            File.WriteAllText(LogPosFile, "0");
            LaunchSpec spec = new()
            {
                RunHome = RunHome, GameDir = platform.FindGameDir(), Width = o.Width, Height = o.Height, MaxFps = o.MaxFps, WindowMode = o.WindowMode,
                Headless = o.Headless, VSyncOff = o.VSyncOff, LockInput = o.LockInput, GameTweak = o.GameTweak, RealSteam = o.RealSteam,
                MoonoExe = o.MoonoExe is null ? null : Path.GetFullPath(o.MoonoExe), ExtraArgs = o.MoonoArgs,
            };
            string reply = "";
            bool ready = false;
            Stopwatch sinceLaunch = Stopwatch.StartNew();
            int fgBefore = 0, fgChecks = 0, fgGame = 0;
            HashSet<IntPtr> backed = [];
            for (int attempt = 1; attempt <= 3 && !ready; attempt++)
            {
                WriteAutoload(o.MainMenu ? null : savePath);
                fgBefore = platform.ForegroundPid();
                sinceLaunch.Restart();
                output.Write($"attempt {attempt}: ");
                platform.LaunchBackground(spec, output);
                // The process exists and names our run home: the next start can count it, and sees its port.
                startLock?.Dispose();
                startLock = null;
                int limit = o.TimeoutSeconds > 0 ? o.TimeoutSeconds : 420;
                bool restart = false, seenProc = false;
                Stopwatch? menuSince = null;
                while (sinceLaunch.Elapsed.TotalSeconds < limit)
                {
                    // Window checks every 250 ms (status every 3 s): a new window is sent back and minimised at once, and a
                    // window found in front is minimised again.
                    for (int tick = 0; tick < 12; tick++)
                    {
                        Thread.Sleep(250);
                        List<Process> ps = Processes(cached: true);
                        if (ps.Count > 0)
                        {
                            seenProc = true;
                        }
                        else if (seenProc || sinceLaunch.Elapsed.TotalSeconds > 90)
                        {
                            output.WriteLine("game process exited / never started");
                            ShowLogTail();
                            throw new HarnessException("game exited before the colony was ready");
                        }
                        int fp = platform.ForegroundPid();
                        bool front = ps.Any(p => p.Id == fp);
                        fgChecks++;
                        if (front)
                        {
                            fgGame++;
                        }
                        foreach (Process p in ps)
                        {
                            platform.SetPriority(p, o.Priority);
                            if (o.KeepOnTop || !OperatingSystem.IsWindows() || p.MainWindowHandle == IntPtr.Zero)
                            {
                                continue;
                            }
                            if (backed.Add(p.MainWindowHandle) || (front && p.Id == fp))
                            {
                                platform.PutBehind(p, !o.NoMinimize);
                            }
                        }
                    }
                    reply = Probe.Send("status", 3) ?? "";
                    if (reply.Length > 0)
                    {
                        if (reply.Contains("state=colony ready=True", StringComparison.Ordinal))
                        {
                            ready = true;
                            break;
                        }
                        if (reply.Contains("state=main_menu", StringComparison.Ordinal))
                        {
                            menuSince ??= Stopwatch.StartNew();
                            if (o.MainMenu && menuSince.Elapsed.TotalSeconds >= 6)
                            {
                                ready = true;
                                break;
                            }
                            if (!o.MainMenu && menuSince.Elapsed.TotalSeconds > 60)
                            {
                                output.WriteLine($"stuck at the main menu (auto-load did not happen):\n{reply}");
                                ShowLogTail();
                                throw new HarnessException($"colony did not load; game left running at the main menu (oniprobe stop --instance {Instance})");
                            }
                        }
                        continue;
                    }
                    if (sinceLaunch.Elapsed.TotalSeconds > 40 && ResetMods(o) is { Count: > 0 } reset)
                    {
                        output.WriteLine($"game reset enabledForDlc of: {string.Join(", ", reset)}; restarting");
                        restart = true;
                        break;
                    }
                }
                if (ready)
                {
                    break;
                }
                if (!restart)
                {
                    output.WriteLine($"not ready after {limit} s. Last status:\n{reply}");
                    ShowLogTail();
                    throw new HarnessException($"colony not ready in time; game left running (oniprobe stop --instance {Instance})");
                }
                output.WriteLine(StopGame());
                WriteBackgroundModsJson(o);
            }
            if (!ready)
            {
                throw new HarnessException("gave up after 3 launches");
            }
            if (!o.KeepOnTop)
            {
                // --no-focus did not always hold (the window took the foreground while loading in early sessions).
                Processes().ForEach(p => platform.PutBehind(p, !o.NoMinimize));
                Thread.Sleep(500);
                int fp = platform.ForegroundPid();
                if (fp != 0)
                {
                    output.WriteLine($"window {(o.NoMinimize ? "sent to the back" : "minimised")}; foreground now pid {fp}{(Processes().Any(p => p.Id == fp) ? " (STILL THE GAME)" : "")}");
                }
            }
            output.WriteLine($"{(o.MainMenu ? "main menu" : "colony")} ready {sinceLaunch.Elapsed.TotalSeconds:F0} s after launch ({total.Elapsed.TotalSeconds:F0} s including build); " +
                $"foreground was the game's in {fgGame} of {fgChecks} checks (pid in front before launch: {fgBefore}); windows sent to the back: {backed.Count}");
            if (!o.KeepDialogs && !reply.Contains("dialogs: none", StringComparison.Ordinal))
            {
                output.WriteLine(Probe.Send("dialogs/close", 10));
            }
            output.WriteLine(Probe.Send("status", 10));
        }
        finally
        {
            startLock?.Dispose();
        }
    }

    /// <summary>Our mods whose enabledForDlc the game reset (files changed): they will not load this run.</summary>
    private List<string> ResetMods(StartOptions o)
    {
        string need = o.BaseGame ? "" : ModsJson.SpacedOut;
        List<string> ours = [ModConfig.ProbeId];
        if (!o.WithoutMod)
        {
            ours.Add(Config.ModId);
        }
        ours.AddRange(ExtraMods().Select(x => x.Name));
        return [.. ours.Where(id => Mods.EnabledFor(id) is not { } e || !e.Contains(need))];
    }

    private void WriteAutoload(string? save)
    {
        string f = Path.Combine(ProbeDir, "autoload.txt");
        if (save is null)
        {
            File.Delete(f);
        }
        else
        {
            Directory.CreateDirectory(ProbeDir);
            File.WriteAllText(f, save.Replace('\\', '/'));
        }
    }

    private static bool IsUnder(string path, string dir) =>
        path.StartsWith(Path.TrimEndingDirectorySeparator(dir) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    /// <summary>The original player through Steam, in the real profile.</summary>
    private void StartForeground(StartOptions o)
    {
        StartLock? startLock = new(output);
        try
        {
            AssertCanStart(o);
            string save = o.Save ?? (DefaultSave(TestDir) is string dn ? Path.Combine(TestDir, dn) : throw new HarnessException($"no save in {TestDir} (put test saves there or pass --save)", ExitCode.Usage));
            save = Path.GetFullPath(Path.IsPathRooted(save) ? save : Path.Combine(TestDir, save));
            if (!IsUnder(save, TestDir))
            {
                throw new HarnessException($"refusing: only saves under {TestDir} may be loaded (got {save})", ExitCode.Usage);
            }
            if (!File.Exists(save))
            {
                throw new HarnessException($"save not found: {save}", ExitCode.Usage);
            }
            Stopwatch total = Stopwatch.StartNew();
            if (!o.NoBuild)
            {
                BuildMod(Config.Project ?? throw new HarnessException("oniprobe.json names no project", ExitCode.Usage), null);
                BuildProbe();
                output.WriteLine($"built and deployed in {total.Elapsed.TotalSeconds:F0} s");
            }
            if (Mods.AddDev(Config.ModId, Config.Title))
            {
                output.WriteLine($"mods.json: added {Config.ModId}");
            }
            if (Mods.AddDev(ModConfig.ProbeId, ProbeTitle))
            {
                output.WriteLine($"mods.json: added {ModConfig.ProbeId}");
            }
            List<string> ours = [ModConfig.ProbeId];
            if (o.WithoutMod)
            {
                Mods.SetEnabledFor(Config.ModId);
            }
            else
            {
                ours.Add(Config.ModId);
            }
            ours.ForEach(id => Mods.SetEnabledFor(id, ModsJson.SpacedOut));
            WriteProbeSettings(Path.Combine(ProbeDir, "oniprobe.cfg"), null, o);
            File.WriteAllText(LogPosFile, "0");
            string reply = "";
            bool ready = false;
            Stopwatch sinceLaunch = Stopwatch.StartNew();
            for (int attempt = 1; attempt <= 3 && !ready; attempt++)
            {
                WriteAutoload(o.MainMenu ? null : save);
                sinceLaunch.Restart();
                Process.Start(new ProcessStartInfo("steam://rungameid/457140") { UseShellExecute = true })?.Dispose();
                startLock?.Dispose();
                startLock = null;
                output.WriteLine($"attempt {attempt}: launched through Steam, waiting for the colony...");
                int limit = o.TimeoutSeconds > 0 ? o.TimeoutSeconds : 300;
                bool restart = false, seenProc = false;
                Stopwatch? menuSince = null;
                while (sinceLaunch.Elapsed.TotalSeconds < limit)
                {
                    Thread.Sleep(3000);
                    if (Game() != null)
                    {
                        seenProc = true;
                    }
                    else if (seenProc || sinceLaunch.Elapsed.TotalSeconds > 60)
                    {
                        output.WriteLine("game process exited / never started");
                        ShowLogTail();
                        throw new HarnessException("game exited before the colony was ready");
                    }
                    reply = Probe.Send("status", 3) ?? "";
                    if (reply.Length > 0)
                    {
                        if (reply.Contains("state=colony ready=True", StringComparison.Ordinal))
                        {
                            ready = true;
                            break;
                        }
                        if (reply.Contains("state=main_menu", StringComparison.Ordinal))
                        {
                            menuSince ??= Stopwatch.StartNew();
                            if (o.MainMenu && menuSince.Elapsed.TotalSeconds >= 6)
                            {
                                ready = true;
                                break;
                            }
                            if (!o.MainMenu && menuSince.Elapsed.TotalSeconds > 40)
                            {
                                output.WriteLine($"stuck at the main menu (auto-load did not happen):\n{reply}");
                                ShowLogTail();
                                throw new HarnessException("colony did not load; game left running at the main menu (oniprobe stop --foreground)");
                            }
                        }
                        continue;
                    }
                    if (sinceLaunch.Elapsed.TotalSeconds > 25 && ours.Where(id => Mods.EnabledFor(id) is not { } e || !e.Contains(ModsJson.SpacedOut)).ToList() is { Count: > 0 } reset)
                    {
                        output.WriteLine($"game reset enabledForDlc of: {string.Join(", ", reset)}; restarting");
                        restart = true;
                        break;
                    }
                }
                if (ready)
                {
                    break;
                }
                if (!restart)
                {
                    output.WriteLine($"not ready after {limit} s. Last status:\n{reply}");
                    ShowLogTail();
                    throw new HarnessException("colony not ready in time; game left running (oniprobe stop --foreground)");
                }
                output.WriteLine(StopGame());
                ours.ForEach(id => Mods.SetEnabledFor(id, ModsJson.SpacedOut));
            }
            if (!ready)
            {
                throw new HarnessException("gave up after 3 launches");
            }
            output.WriteLine($"{(o.MainMenu ? "main menu" : "colony")} ready {sinceLaunch.Elapsed.TotalSeconds:F0} s after launch ({total.Elapsed.TotalSeconds:F0} s including build)");
            if (!o.KeepDialogs && !reply.Contains("dialogs: none", StringComparison.Ordinal))
            {
                output.WriteLine(Probe.Send("dialogs/close", 10));
            }
            output.WriteLine(Probe.Send("status", 10));
        }
        finally
        {
            startLock?.Dispose();
        }
    }

    // ------------------------------------------------------------------ stop, restore, reports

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

    // ------------------------------------------------------------------ send, test, log

    /// <summary>Sends one probe command; screenshots without path= land in the instance's out folder. Returns the reply.</summary>
    public string Send(string command, int timeoutSeconds = 0)
    {
        AssertRunning();
        if (command.StartsWith("screenshot", StringComparison.Ordinal) && !Regex.IsMatch(command, "[?&]path="))
        {
            string shot = Path.Combine(OutDir, $"shot-{DateTime.Now:HHmmss-fff}.png");
            command += (command.Contains('?', StringComparison.Ordinal) ? "&" : "?") + "path=" + shot;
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
        string reply = Probe.Send($"run?dll={dll}&type={type}&method={method}&arg={arg}&timeout={timeout}", timeout + 15)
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
