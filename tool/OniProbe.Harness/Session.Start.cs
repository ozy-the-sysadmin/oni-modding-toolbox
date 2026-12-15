using System.Diagnostics;
using System.Globalization;
using System.Text;
using OniProbe.Harness.Platform;

namespace OniProbe.Harness;

// Starting a session: the guards, the launch and the wait until the game is ready.
public sealed partial class Session
{
    /// <summary>How long a launch may take, in seconds, before the wait gives up or looks for a cause.</summary>
    private sealed record WaitLimits(int Total, int StuckAtMenu, int ResetCheckAfter, int NoProcess);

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
        double needed = lim.NeededGB(inst);
        if (mem.FreeGB < needed)
        {
            why.Add($"only {F(mem.FreeGB)} GB of {F(mem.TotalGB)} GB free, {F(needed)} GB needed"
                + (needed > lim.MinFreeGB ? $" ({F(lim.MinFreeGB)} for this game, the rest for the running ones to grow to {F(lim.GameGB)} GB each)" : ""));
        }
        if (inst.Count >= lim.MaxInstances)
        {
            why.Add($"{inst.Count} harness instance(s) running, at most {lim.MaxInstances} allowed with {F(mem.TotalGB)} GB");
        }
        if (why.Count > 0)
        {
            throw new HarnessException($"refusing to start: {string.Join("; ", why)}. Nothing was started or changed.\n"
                + (inst.Count > 0 ? "harness instances running:\n" + string.Join('\n', inst.Select(i => "  " + i.Describe())) : "harness instances running: none")
                + "\noverride: --min-free-gb <n> and --max-instances <n> (or ONIPROBE_MIN_FREE_GB / ONIPROBE_MAX_INSTANCES / ONIPROBE_GAME_GB), or stop an instance first.", ExitCode.RefusedMemory);
        }
        output.WriteLine($"memory: {F(mem.FreeGB)} GB free of {F(mem.TotalGB)} GB; harness instances running: {inst.Count} (max {lim.MaxInstances})");
    }

    private static string F(double d) => d.ToString(CultureInfo.InvariantCulture);

    private void StartBackground(StartOptions o)
    {
        using StartLock startLock = new(output);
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
        if (Background && Config.RepoSaves != null && Directory.Exists(Config.RepoSaves))
        {
            CopyTree(Config.RepoSaves, TestDir, mirror: false);
        }
        if (saveName.Length == 0)
        {
            saveName = DefaultSave(TestDir) ?? "";
        }
        string savePath = saveName.Length > 0 ? Path.Combine(TestDir, saveName) : "";
        if (!o.MainMenu && !(savePath.Length > 0 && File.Exists(savePath)))
        {
            string others = Directory.Exists(Path.GetDirectoryName(OwnerTestDir)) ? string.Join(", ", Directory.EnumerateDirectories(Path.GetDirectoryName(OwnerTestDir)!).Select(Path.GetFileName).Where(n => n is not ("auto_save" or null)).Order(StringComparer.OrdinalIgnoreCase)) : "";
            throw new HarnessException($"no save to load in the run home's {TestDir} (put test saves in {OwnerTestDir}, pass --save, or use --main-menu"
                + (others.Length > 0 ? $"; on a machine whose test saves sit in another save_files folder ({others}), set ONIPROBE_TEST_SAVES to its name)" : ")"), ExitCode.Usage);
        }
        if (!o.NoBuild)
        {
            BuildMod(Config.Project ?? throw new HarnessException("oniprobe.json names no project", ExitCode.Usage), UserDir);
            BuildProbe();
            output.WriteLine($"built and deployed into the run home in {total.Elapsed.TotalSeconds:F0} s");
        }
        DeployExtraMods(o);
        DeployContentMods(o);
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
            RunHome = RunHome,
            GameDir = platform.FindGameDir(),
            Width = o.Width,
            Height = o.Height,
            MaxFps = o.MaxFps,
            WindowMode = o.WindowMode,
            Headless = o.Headless,
            VSyncOff = o.VSyncOff,
            LockInput = o.LockInput,
            GameTweak = o.GameTweak,
            RealSteam = o.RealSteam,
            MoonoExe = o.MoonoExe is null ? null : Path.GetFullPath(o.MoonoExe),
            ExtraArgs = o.MoonoArgs,
        };

        // The foreground is sampled every 250 ms while loading: a new game window is sent back (and minimised) at
        // once, and a window found in front is sent back again.
        int fgBefore = 0, fgChecks = 0, fgGame = 0;
        HashSet<IntPtr> backed = [];
        void KeepWindowsBack()
        {
            for (int tick = 0; tick < 12; tick++)
            {
                Thread.Sleep(250);
                List<Process> ps = Processes(cached: true);
                int fp = platform.ForegroundPid();
                bool front = ps.Any(p => p.Id == fp);
                fgChecks++;
                fgGame += front ? 1 : 0;
                foreach (Process p in ps)
                {
                    platform.SetPriority(p, o.Priority);
                    if (!o.KeepOnTop && OperatingSystem.IsWindows() && p.MainWindowHandle != IntPtr.Zero && (backed.Add(p.MainWindowHandle) || (front && p.Id == fp)))
                    {
                        platform.PutBehind(p, !o.NoMinimize);
                    }
                }
            }
        }

        (string reply, Stopwatch sinceLaunch) = LaunchUntilReady(o, startLock, o.MainMenu ? null : savePath,
            launch: () =>
            {
                fgBefore = platform.ForegroundPid();
                platform.LaunchBackground(spec, output);
            },
            repair: () => WriteBackgroundModsJson(o),
            betweenPolls: KeepWindowsBack,
            new WaitLimits(o.TimeoutSeconds > 0 ? o.TimeoutSeconds : 420, StuckAtMenu: 60, ResetCheckAfter: 40, NoProcess: 90),
            $"oniprobe stop --instance {Instance}");
        if (!o.KeepOnTop)
        {
            // Moono's --no-focus alone does not always hold while the game loads.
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
        FinishStart(o, reply);
    }

    /// <summary>The original player through Steam, in the real profile.</summary>
    private void StartForeground(StartOptions o)
    {
        if (o.ContentMods.Count > 0)
        {
            throw new HarnessException("content mods are installed only into a background run home, never into the player's profile", ExitCode.Usage);
        }
        using StartLock startLock = new(output);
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
        foreach ((string id, string title) in new[] { (Config.ModId, Config.Title), (ModConfig.ProbeId, ProbeTitle) })
        {
            if (Mods.AddDev(id, title))
            {
                output.WriteLine($"mods.json: added {id}");
            }
        }
        if (o.WithoutMod)
        {
            Mods.SetEnabledFor(Config.ModId);
        }
        void EnableOurs() => OurMods(o).ForEach(id => Mods.SetEnabledFor(id, ModsJson.SpacedOut));
        EnableOurs();
        WriteProbeSettings(Path.Combine(ProbeDir, "oniprobe.cfg"), null, o);
        File.WriteAllText(LogPosFile, "0");
        (string reply, Stopwatch sinceLaunch) = LaunchUntilReady(o, startLock, o.MainMenu ? null : save,
            launch: () =>
            {
                Process.Start(new ProcessStartInfo("steam://rungameid/457140") { UseShellExecute = true })?.Dispose();
                output.WriteLine("launched through Steam, waiting for the colony...");
            },
            repair: EnableOurs,
            betweenPolls: () => Thread.Sleep(3000),
            new WaitLimits(o.TimeoutSeconds > 0 ? o.TimeoutSeconds : 300, StuckAtMenu: 40, ResetCheckAfter: 25, NoProcess: 60),
            "oniprobe stop --foreground");
        output.WriteLine($"{(o.MainMenu ? "main menu" : "colony")} ready {sinceLaunch.Elapsed.TotalSeconds:F0} s after launch ({total.Elapsed.TotalSeconds:F0} s including build)");
        FinishStart(o, reply);
    }

    /// <summary>
    /// Launches up to three times: after a launch the game may reset our Dev mods' enabledForDlc (their files changed),
    /// and they would not load; <paramref name="repair"/> enables them again before the next launch. The start lock is
    /// released once a game process exists, as its command line then identifies it to other starts. Returns the last
    /// status reply and the time since the successful launch.
    /// </summary>
    private (string Reply, Stopwatch SinceLaunch) LaunchUntilReady(StartOptions o, StartLock startLock, string? save,
        Action launch, Action repair, Action betweenPolls, WaitLimits limits, string stopCommand)
    {
        for (int attempt = 1; attempt <= 3; attempt++)
        {
            WriteAutoload(save);
            output.Write($"attempt {attempt}: ");
            launch();
            startLock.Dispose();
            Stopwatch sinceLaunch = Stopwatch.StartNew();
            if (WaitUntilReady(o, sinceLaunch, limits, betweenPolls, stopCommand, out string reply))
            {
                return (reply, sinceLaunch);
            }
            output.WriteLine(StopGame());
            repair();
        }
        throw new HarnessException("gave up after 3 launches");
    }

    /// <summary>
    /// Polls the probe until the colony (or, with --main-menu, the main menu) is ready: true. False when our mods'
    /// enabledForDlc was reset, so the game must be launched again. Throws when the game exits, stays at the main menu
    /// or takes too long, leaving a running game for <paramref name="stopCommand"/>.
    /// </summary>
    private bool WaitUntilReady(StartOptions o, Stopwatch sinceLaunch, WaitLimits limits, Action betweenPolls, string stopCommand, out string reply)
    {
        reply = "";
        bool seenProcess = false;
        Stopwatch? atMenu = null;
        while (sinceLaunch.Elapsed.TotalSeconds < limits.Total)
        {
            betweenPolls();
            if (Processes(cached: true).Count > 0)
            {
                seenProcess = true;
            }
            else if (seenProcess || sinceLaunch.Elapsed.TotalSeconds > limits.NoProcess)
            {
                output.WriteLine("game process exited / never started");
                ShowLogTail();
                throw new HarnessException("game exited before the colony was ready");
            }
            reply = Probe.Send("status", 3) ?? "";
            if (reply.Contains("state=colony ready=True", StringComparison.Ordinal))
            {
                return true;
            }
            if (reply.Contains("state=main_menu", StringComparison.Ordinal))
            {
                atMenu ??= Stopwatch.StartNew();
                if (o.MainMenu && atMenu.Elapsed.TotalSeconds >= 6)
                {
                    return true;
                }
                if (!o.MainMenu && atMenu.Elapsed.TotalSeconds > limits.StuckAtMenu)
                {
                    output.WriteLine($"stuck at the main menu (auto-load did not happen):\n{reply}");
                    ShowLogTail();
                    throw new HarnessException($"colony did not load; game left running at the main menu ({stopCommand})");
                }
            }
            if (reply.Length == 0 && sinceLaunch.Elapsed.TotalSeconds > limits.ResetCheckAfter
                && OurMods(o).Where(id => Mods.EnabledFor(id) is not { } e || !e.Contains(Background && o.BaseGame ? "" : ModsJson.SpacedOut)).ToList() is { Count: > 0 } reset)
            {
                output.WriteLine($"game reset enabledForDlc of: {string.Join(", ", reset)}; restarting");
                return false;
            }
        }
        output.WriteLine($"not ready after {limits.Total} s. Last status:\n{reply}");
        ShowLogTail();
        throw new HarnessException($"colony not ready in time; game left running ({stopCommand})");
    }

    /// <summary>Closes the dialogs a loaded save opens (the probe is not in the save's mod list) and prints the status.</summary>
    private void FinishStart(StartOptions o, string reply)
    {
        if (!o.KeepDialogs && !reply.Contains("dialogs: none", StringComparison.Ordinal))
        {
            output.WriteLine(Probe.Send("dialogs/close", 10));
        }
        output.WriteLine(Probe.Send("status", 10));
    }

    /// <summary>The Dev mods this session enables: the probe, the mod unless --without-mod, the extra mods.</summary>
    private List<string> OurMods(StartOptions o)
    {
        List<string> ours = [ModConfig.ProbeId];
        if (!o.WithoutMod)
        {
            ours.Add(Config.ModId);
        }
        ours.AddRange(ExtraMods().Select(x => x.Name));
        ours.AddRange(ContentModNames(o));
        return ours;
    }

    private static bool IsUnder(string path, string dir) =>
        path.StartsWith(Path.TrimEndingDirectorySeparator(dir) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
}
