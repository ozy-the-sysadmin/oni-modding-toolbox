using System.Diagnostics;
using System.Management;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32;

namespace OniProbe.Harness.Platform;

/// <summary>
/// Windows: background games run under Moono, whose --run-home moves Documents, LocalAppData and LocalLow into the
/// run home. Games are launched through WMI so they get no right to take the foreground from the terminal that
/// started them.
/// </summary>
[SupportedOSPlatform("windows")]
internal sealed partial class WindowsPlatform : IPlatform
{
    private static readonly string LocalLow = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "AppData", "LocalLow", "Klei", "Oxygen Not Included");

    // Windows' Documents folder wherever it is redirected (OneDrive), as the game resolves it.
    public string OwnerUserDir { get; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Klei", "OxygenNotIncluded");

    public string OwnerLogFile => Path.Combine(LocalLow, "Player.log");

    public IReadOnlyList<(string Tag, string Dir)> OwnerWatchedDirs =>
    [
        ("LL", LocalLow),
        ("TMPPROBE", Path.Combine(Path.GetTempPath(), "OniProbe")),
        ("TMPKLEI", Path.Combine(Path.GetTempPath(), "Klei")),
    ];

    public string UserDirIn(string runHome) => Path.Combine(runHome, "Documents", "Klei", "OxygenNotIncluded");

    public string LogFileIn(string runHome) => Path.Combine(runHome, "AppData", "LocalLow", "Klei", "Oxygen Not Included", "Player.log");

    public IReadOnlyList<GameProcess> GameProcesses()
    {
        List<GameProcess> list = [];
        using ManagementObjectSearcher searcher = new(
            "SELECT ProcessId, ParentProcessId, Name, CommandLine, ExecutablePath, CreationDate, WorkingSetSize FROM Win32_Process " +
            "WHERE Name='OxygenNotIncluded.exe' OR Name='OniMoono.exe' OR Name='OniMoono.Restarter.exe' OR Name='Restarter.exe'");
        foreach (ManagementBaseObject o in searcher.Get())
        {
            using (o)
            {
                DateTime? started = o["CreationDate"] is string cd ? ManagementDateTimeConverter.ToDateTime(cd) : null;
                list.Add(new GameProcess(
                    Convert.ToInt32(o["ProcessId"], System.Globalization.CultureInfo.InvariantCulture),
                    Convert.ToInt32(o["ParentProcessId"], System.Globalization.CultureInfo.InvariantCulture),
                    (string)o["Name"], o["CommandLine"] as string, o["ExecutablePath"] as string, started,
                    Convert.ToInt64(o["WorkingSetSize"] ?? 0L, System.Globalization.CultureInfo.InvariantCulture)));
            }
        }
        return list;
    }

    public MemoryInfo Memory()
    {
        MemoryStatusEx s = new() { Length = (uint)Marshal.SizeOf<MemoryStatusEx>() };
        if (!GlobalMemoryStatusEx(ref s))
        {
            throw new HarnessException("cannot read the memory status");
        }
        return new MemoryInfo(Math.Round(s.AvailPhys / 1073741824.0, 1), Math.Round(s.TotalPhys / 1073741824.0, 1));
    }

    public string FindGameDir()
    {
        string? steam = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string;
        return SteamLibraries.Find(steam is null ? [] : [steam.Replace('/', '\\')]);
    }

    public void LaunchBackground(LaunchSpec spec, TextWriter output)
    {
        string moono = spec.MoonoExe ?? DefaultMoono();
        if (!File.Exists(moono))
        {
            throw new HarnessException($"Moono player not found: {moono}. Background runs on Windows need Moono: subscribe to Moono on the Oxygen Not Included Steam Workshop and start it once (its launcher installs the player), or pass --moono <OniMoono.exe>", ExitCode.Usage);
        }
        List<string> args = ["--run-home", spec.RunHome, "--no-focus", "--splash", "none", "--log-paths", "full", "--crash-dialog", "off",
            "--no-tweaks-menu", "-screen-width", $"{spec.Width}", "-screen-height", $"{spec.Height}", "-window-mode", spec.WindowMode];
        args.AddRange(spec.Headless ? ["--headless"] : ["--renderer", "vulkan"]);
        if (spec.MaxFps > 0)
        {
            args.AddRange(["--max-frame-rate", $"{spec.MaxFps}"]);
        }
        if (spec.LockInput)
        {
            args.Add("--background");
        }
        if (spec.GameTweak != "default")
        {
            args.AddRange(["--game-tweak", spec.GameTweak]);
        }
        if (spec.VSyncOff)
        {
            args.AddRange(["--vsync-count", "0"]);
        }
        // Steam lets one device play at a time: a test game signed in as the player would disconnect the player's own
        // game (a Steam Deck). The stand-in answers for Steam; Moono takes it only in a test run (ONI_HOST_NO_DIALOG=1,
        // which also keeps its dialogs and launcher away).
        Dictionary<string, string> env = [];
        if (!spec.RealSteam)
        {
            string standIn = SteamStandIn.Build(spec.GameDir, output, windowsGame: true);
            args.AddRange(["--native-override", $"steam_api64={standIn}"]);
            env["ONI_HOST_NO_DIALOG"] = "1";
            output.WriteLine($"Steam: offline stand-in ({standIn}); --real-steam signs the test game into Steam");
        }
        args.AddRange(spec.ExtraArgs);
        string argLine = string.Join(' ', args.Select(CommandLine.Quote));
        output.WriteLine($"{moono} {argLine}");
        if (TryLaunchThroughWmi(moono, argLine, env, out int pid, out string? why))
        {
            output.WriteLine($"started through WMI (no foreground right), pid {pid}");
            return;
        }
        output.WriteLine($"WMI start failed ({why}); starting directly");
        ProcessStartInfo psi = new(moono, argLine) { WorkingDirectory = Path.GetDirectoryName(moono)!, UseShellExecute = false };
        foreach (KeyValuePair<string, string> kv in env)
        {
            psi.Environment[kv.Key] = kv.Value;
        }
        Process.Start(psi)?.Dispose();
    }

    // Started through WMI, not as our child: Windows lets a process take the foreground when the foreground process (our
    // terminal) started it, and --no-focus alone did not hold while loading. A process whose creator is WmiPrvSE has no
    // such right, so any activation becomes a taskbar flash. SW_SHOWMINNOACTIVE as well.
    private static bool TryLaunchThroughWmi(string exe, string argLine, Dictionary<string, string> extraEnv, out int pid, out string? why)
    {
        pid = 0;
        why = null;
        try
        {
            using ManagementClass startup = new("Win32_ProcessStartup");
            using ManagementObject si = startup.CreateInstance();
            si["ShowWindow"] = (ushort)7;
            if (extraEnv.Count > 0)
            {
                // A process WMI creates does not inherit ours: the whole environment is passed.
                Dictionary<string, string> all = Environment.GetEnvironmentVariables().Cast<System.Collections.DictionaryEntry>()
                    .ToDictionary(e => (string)e.Key, e => (string?)e.Value ?? "", StringComparer.OrdinalIgnoreCase);
                foreach (KeyValuePair<string, string> kv in extraEnv)
                {
                    all[kv.Key] = kv.Value;
                }
                si["EnvironmentVariables"] = all.Select(kv => $"{kv.Key}={kv.Value}").ToArray();
            }
            using ManagementClass proc = new("Win32_Process");
            using ManagementBaseObject inParams = proc.GetMethodParameters("Create");
            inParams["CommandLine"] = $"{CommandLine.Quote(exe)} {argLine}";
            inParams["CurrentDirectory"] = Path.GetDirectoryName(exe);
            inParams["ProcessStartupInformation"] = si;
            using ManagementBaseObject result = proc.InvokeMethod("Create", inParams, null);
            uint rv = Convert.ToUInt32(result["ReturnValue"], System.Globalization.CultureInfo.InvariantCulture);
            if (rv != 0)
            {
                why = $"return value {rv}";
                return false;
            }
            pid = Convert.ToInt32(result["ProcessId"], System.Globalization.CultureInfo.InvariantCulture);
            return true;
        }
        catch (ManagementException e)
        {
            why = e.Message;
            return false;
        }
        catch (COMException e)
        {
            why = e.Message;
            return false;
        }
    }

    /// <summary>
    /// The newest player the Workshop item installed under oni-moono\versioned\player\&lt;version&gt;, started directly
    /// (versioned\OniMoono.exe is a launcher that stays running beside a child and may update itself), else the older
    /// oni-moono\player install.
    /// </summary>
    private static string DefaultMoono()
    {
        string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "oni-moono");
        string versioned = Path.Combine(root, "versioned", "player");
        if (Directory.Exists(versioned))
        {
            string? newest = new DirectoryInfo(versioned).GetDirectories()
                .Where(d => Version.TryParse(d.Name, out _) && File.Exists(Path.Combine(d.FullName, "OniMoono.exe")))
                .OrderByDescending(d => Version.Parse(d.Name)).Select(d => Path.Combine(d.FullName, "OniMoono.exe")).FirstOrDefault();
            if (newest != null)
            {
                return newest;
            }
        }
        return Path.Combine(root, "player", "OniMoono.exe");
    }

    public int ForegroundPid()
    {
        _ = GetWindowThreadProcessId(GetForegroundWindow(), out uint pid);
        return (int)pid;
    }

    public (int Width, int Height)? WorkArea()
    {
        Rect r = default;
        return SystemParametersInfo(0x30, 0, ref r, 0) ? (r.Right - r.Left, r.Bottom - r.Top) : null;   // SPI_GETWORKAREA
    }

    public void PutBehind(Process game, bool minimise)
    {
        IntPtr h = game.MainWindowHandle;
        if (h == IntPtr.Zero)
        {
            return;
        }
        // Behind every other window, without activating it or moving the focus (SWP_NOSIZE|SWP_NOMOVE|SWP_NOACTIVATE).
        _ = SetWindowPos(h, new IntPtr(1), 0, 0, 0, 0, 0x13);
        if (minimise)
        {
            // SW_MINIMIZE: Windows activates the next window, which undoes a focus grab without any input. Moono keeps
            // rendering minimised.
            _ = ShowWindow(h, 6);
        }
    }

    public IDesktopInput DesktopInput => new WindowsDesktopInput();

    public void SetPriority(Process game, string priority)
    {
        try
        {
            ProcessPriorityClass want = Enum.Parse<ProcessPriorityClass>(priority);
            if (game.PriorityClass != want)
            {
                game.PriorityClass = want;
            }
        }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception or ArgumentException)
        {
            // The process exited, or belongs to someone else.
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatusEx
    {
        public uint Length;
        public uint MemoryLoad;
        public ulong TotalPhys;
        public ulong AvailPhys;
        public ulong TotalPageFile;
        public ulong AvailPageFile;
        public ulong TotalVirtual;
        public ulong AvailVirtual;
        public ulong AvailExtendedVirtual;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [LibraryImport("user32.dll", EntryPoint = "SystemParametersInfoW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SystemParametersInfo(uint action, uint param, ref Rect value, uint winIni);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GlobalMemoryStatusEx(ref MemoryStatusEx buffer);

    [LibraryImport("user32.dll")]
    private static partial IntPtr GetForegroundWindow();

    [LibraryImport("user32.dll")]
    private static partial uint GetWindowThreadProcessId(IntPtr window, out uint pid);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int cx, int cy, uint flags);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ShowWindow(IntPtr window, int command);
}
