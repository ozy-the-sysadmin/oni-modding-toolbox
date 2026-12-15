using System.Globalization;
using System.Net.NetworkInformation;
using System.Text.RegularExpressions;
using OniProbe.Harness.Platform;

namespace OniProbe.Harness;

/// <summary>A running harness instance, of any repository on this machine.</summary>
public sealed record Instance(string Name, string Repo, string Port, IReadOnlyList<int> Pids, double RamGB, string RunHome)
{
    public string Describe() => $"instance '{Name}' of {Repo}, port {(Port.Length > 0 ? Port : "?")}, pid {string.Join(',', Pids)}, RAM {RamGB.ToString(CultureInfo.InvariantCulture)} GB";
}

/// <summary>How many games may run: free memory needed for one more, and the most at once.</summary>
/// <param name="MinFreeGB">Free memory a new game needs for itself.</param>
/// <param name="MaxInstances">The most games at once.</param>
/// <param name="GameGB">What one game grows to with a colony loaded a few times: a running game smaller than that
/// still needs the difference, so it counts against the free memory a new start needs.</param>
public sealed record MemoryLimits(double MinFreeGB, int MaxInstances, double GameGB)
{
    /// <summary>
    /// Overrides, else ONIPROBE_MIN_FREE_GB / ONIPROBE_MAX_INSTANCES / ONIPROBE_GAME_GB, else 9 GB free, one game per
    /// 12 GB of RAM and 9 GB a game.
    /// </summary>
    public static MemoryLimits For(MemoryInfo mem, double? minFreeGB = null, int? maxInstances = null)
    {
        double min = minFreeGB ?? Env("ONIPROBE_MIN_FREE_GB") ?? 9;
        int max = maxInstances ?? (int.TryParse(Environment.GetEnvironmentVariable("ONIPROBE_MAX_INSTANCES"), CultureInfo.InvariantCulture, out int m) && m > 0
            ? m : Math.Max(1, (int)Math.Floor(mem.TotalGB / 12)));
        return new MemoryLimits(min, max, Env("ONIPROBE_GAME_GB") ?? 9);
    }

    /// <summary>Free memory a new game needs: its own, plus what the running games have still to grow.</summary>
    public double NeededGB(IEnumerable<Instance> running) => MinFreeGB + running.Sum(i => Math.Max(0, GameGB - i.RamGB));

    private static double? Env(string name) =>
        double.TryParse(Environment.GetEnvironmentVariable(name), CultureInfo.InvariantCulture, out double v) && v > 0 ? v : null;
}

/// <summary>
/// Which game processes belong to which harness instance. A harness game names its run home (a folder under some
/// repository's .oniprobe folder) on its command line; a process without one (Moono's crash watcher, a restarter,
/// xvfb-run's child) belongs to the instance of its nearest ancestor that has one.
/// </summary>
public static partial class Instances
{
    public const string FolderName = ".oniprobe";
    public const int ForegroundPort = 8770;
    public const int FirstBackgroundPort = 8771;

    /// <summary>The run home a process was started with, when it is a harness run home; else null.</summary>
    public static string? RunHomeOf(string? commandLine)
    {
        if (string.IsNullOrEmpty(commandLine))
        {
            return null;
        }
        Match m = RunHomeArg().Match(commandLine);
        if (!m.Success)
        {
            return null;
        }
        string path = Path.TrimEndingDirectorySeparator(m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value);
        string sep = Path.DirectorySeparatorChar.ToString();
        bool harness = path.Contains(sep + FolderName + sep, StringComparison.OrdinalIgnoreCase)
            || path.Contains('/' + FolderName + '/', StringComparison.OrdinalIgnoreCase);
        return harness ? path : null;
    }

    /// <summary>pid → run home for every process that belongs to a harness instance.</summary>
    public static Dictionary<int, string> ResolveRunHomes(IReadOnlyList<GameProcess> procs)
    {
        Dictionary<int, GameProcess> byPid = procs.ToDictionary(p => p.Pid);
        Dictionary<int, string> result = [];
        foreach (GameProcess p in procs)
        {
            GameProcess? c = p;
            for (int depth = 0; c != null && depth < 4; depth++)
            {
                if (RunHomeOf(c.CommandLine) is string h)
                {
                    result[p.Pid] = h;
                    break;
                }
                c = byPid.GetValueOrDefault(c.ParentPid);
            }
        }
        return result;
    }

    /// <summary>Every running harness instance on this machine, sorted by repository and name.</summary>
    public static List<Instance> Running(IReadOnlyList<GameProcess> procs)
    {
        Dictionary<int, string> homes = ResolveRunHomes(procs);
        return [.. procs.Where(p => homes.ContainsKey(p.Pid))
            .GroupBy(p => homes[p.Pid], StringComparer.OrdinalIgnoreCase)
            .Select(g =>
            {
                string instDir = Path.GetDirectoryName(g.Key)!;
                string portFile = Path.Combine(instDir, "state", "port.txt");
                string port = File.Exists(portFile) ? File.ReadLines(portFile).FirstOrDefault()?.Trim() ?? "" : "";
                return new Instance(Path.GetFileName(instDir), Path.GetDirectoryName(Path.GetDirectoryName(instDir)!)!, port,
                    [.. g.Select(p => p.Pid)], Math.Round(g.Sum(p => p.WorkingSetBytes) / 1073741824.0, 1), g.Key);
            })
            .OrderBy(i => i.Repo, StringComparer.OrdinalIgnoreCase).ThenBy(i => i.Name, StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>Game processes that are not harness instances: the player's own game, or another tool's.</summary>
    public static List<GameProcess> Others(IReadOnlyList<GameProcess> procs)
    {
        Dictionary<int, string> homes = ResolveRunHomes(procs);
        return [.. procs.Where(p => !homes.ContainsKey(p.Pid))];
    }

    /// <summary>The first port from 8771 that no listener and no running instance uses.</summary>
    public static int FreePort(IEnumerable<Instance> running)
    {
        HashSet<int> used = [.. running.Select(i => int.TryParse(i.Port, out int p) ? p : 0)];
        try
        {
            used.UnionWith(IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Select(e => e.Port));
        }
        catch (NetworkInformationException)
        {
        }
        for (int p = FirstBackgroundPort; p < FirstBackgroundPort + 200; p++)
        {
            if (!used.Contains(p))
            {
                return p;
            }
        }
        throw new HarnessException($"no free port from {FirstBackgroundPort} to {FirstBackgroundPort + 199}");
    }

    /// <summary>The text of the list command.</summary>
    public static void WriteList(IPlatform platform, TextWriter output, MemoryLimits? limits = null)
    {
        IReadOnlyList<GameProcess> procs = platform.GameProcesses();
        List<Instance> inst = Running(procs);
        List<GameProcess> other = Others(procs);
        MemoryInfo mem = platform.Memory();
        MemoryLimits lim = limits ?? MemoryLimits.For(mem);
        output.WriteLine($"harness instances on this machine: {inst.Count}");
        foreach (Instance i in inst)
        {
            output.WriteLine(string.Format(CultureInfo.InvariantCulture, "  {0,-10} port {1,-5} pid {2,-12} RAM {3,5} GB  {4}", i.Name, i.Port, string.Join(',', i.Pids), i.RamGB, i.Repo));
        }
        if (other.Count > 0)
        {
            output.WriteLine("other game processes (not harness instances):");
            other.ForEach(p => output.WriteLine("  " + p.Describe()));
        }
        else
        {
            output.WriteLine("other game processes: none");
        }
        output.WriteLine(string.Format(CultureInfo.InvariantCulture, "memory: {0} GB free of {1} GB; a start needs {2} GB free (a game grows to about {4} GB); at most {3} instance(s) at once", mem.FreeGB, mem.TotalGB, Math.Round(lim.NeededGB(inst), 1), lim.MaxInstances, lim.GameGB));
    }

    [GeneratedRegex("""--run-home\s+(?:"([^"]+)"|(\S+))""")]
    private static partial Regex RunHomeArg();
}
