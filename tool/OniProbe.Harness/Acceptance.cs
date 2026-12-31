using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace OniProbe.Harness;

/// <summary>One scenario of an acceptance run and what became of it.</summary>
public sealed class ScenarioRun
{
    public required string File { get; init; }
    public required int Index { get; init; }
    public required int Line { get; init; }
    public required string Name { get; init; }
    public required IReadOnlyList<string> Tags { get; init; }
    /// <summary>The launch it needs: "default", or its sorted launch tags (base-game, every-option-off, every-option-on,
    /// without-mod, save:...).</summary>
    public required string Launch { get; set; }
    /// <summary>Runs with every option but its own turned off (it is in the every-option-on launch for an option that
    /// needs a restart).</summary>
    public bool Isolate { get; set; }
    /// <summary>What the scenario left changed in the colony outside its lab (LEAK lines).</summary>
    public List<string> Leaks { get; } = [];
    public required IReadOnlyList<string> Options { get; init; }
    public required int TimeoutSeconds { get; init; }
    /// <summary>pass, fail, flaky, blocked or skipped; empty until run.</summary>
    public string Verdict { get; set; } = "";
    public string Reason { get; set; } = "";
    /// <summary>The control run (its options off): ok when it failed as it should.</summary>
    public string Control { get; set; } = "";
    public int Runs { get; set; }
    public TimeSpan Duration { get; set; }
    public IReadOnlyList<string> LogErrors { get; set; } = [];
}

/// <summary>What an acceptance run runs.</summary>
/// <param name="Paths">Feature files or folders; none: the acceptance folder, with the toolbox's generic health specs.</param>
/// <param name="Options">Only the scenarios tagged <c>@option:</c> one of these (on the feature or the scenario); none: all.</param>
/// <param name="Seed">The seed of the scenarios' random order within each launch; null: a new one; 0: the files' order.</param>
/// <param name="HealthOnly">Only the toolbox's generic health specs.</param>
/// <param name="CompileOnly">Build the mod and compile the step files, without the game (no instance slot taken).</param>
/// <param name="NoBuild">The mod and the probe are already built into the instance's run home (a parallel run's worker).</param>
/// <param name="AllowOthers">Launch even while a game that is not a harness instance runs (the player's own); the memory guard still holds.</param>
public sealed record AcceptRequest(IReadOnlyList<string> Paths, IReadOnlyList<string> Options, int? Seed = null, bool HealthOnly = false, bool CompileOnly = false, bool NoBuild = false, bool AllowOthers = false);

public sealed record AcceptanceResult(IReadOnlyList<ScenarioRun> Scenarios, string ReportPath, string JUnitPath)
{
    public int Count(string verdict) => Scenarios.Count(s => s.Verdict == verdict);

    public bool Passed => Count("fail") == 0;

    public string Summary => $"RESULT {(Passed ? "PASS" : "FAIL")}: {Count("pass")} pass, {Count("fail")} fail, {Count("flaky")} flaky, {Count("blocked")} blocked, {Count("skipped")} skipped";
}

/// <summary>
/// An acceptance run (harness/ACCEPTANCE.md): the Gherkin features of the mod's acceptance folder, or those given,
/// each scenario in the launch its tags ask for; a failure is run again once (flaky when it then passes); a passing
/// scenario with @option: tags runs again with those options off and must fail then. Within a launch the scenarios run
/// in a random order (a seed repeats it); a scenario that leaves the colony changed outside its lab is reported, and the
/// launch's save is loaded again before the next one. Writes report.md and junit.xml in
/// &lt;instance&gt;/acceptance/&lt;time&gt;/, and one result record per feature in the acceptance folder's results/.
/// </summary>
public sealed partial class Acceptance(Session session, TextWriter output)
{
    private const string RunnerType = "OniTests.Acceptance.Runner";
    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };
    private string dll = "";

    /// <summary>The feature files a request runs: those given, those of its options, or the acceptance folder's and the
    /// toolbox's generic ones.</summary>
    public List<string> Features(AcceptRequest request)
    {
        ModConfig cfg = session.Config;
        if (!Directory.Exists(cfg.AcceptanceDir))
        {
            throw new HarnessException($"no acceptance folder {cfg.AcceptanceDir} (oniprobe.json acceptance)", ExitCode.Usage);
        }
        IReadOnlyList<string> paths = request.Paths, options = request.Options;
        string generic = Path.Combine(HarnessFiles.Root, "acceptance", "generic");
        List<string> features = request.HealthOnly ? FeaturesIn(generic)
            : paths.Count > 0 ? [.. paths.SelectMany(p => FeaturesNamed(p, cfg.AcceptanceDir))]
            : options.Count > 0 ? FeaturesIn(cfg.AcceptanceDir)
            : [.. FeaturesIn(cfg.AcceptanceDir), .. FeaturesIn(generic)];
        if (features.Count == 0)
        {
            throw new HarnessException($"no .feature files in {cfg.AcceptanceDir}", ExitCode.Usage);
        }
        return options.Count > 0 ? SpecsFor(features, options) : features;
    }

    /// <summary>
    /// The specs a command-line argument names: a .feature file, a folder of them, or a feature's file name without its
    /// folder and extension (<c>AutoEject</c> for the acceptance folder's <c>AutoEject.feature</c>).
    /// </summary>
    private static List<string> FeaturesNamed(string arg, string acceptanceDir)
    {
        string full = Path.GetFullPath(arg);
        if (Directory.Exists(full)) return FeaturesIn(full);
        if (File.Exists(full)) return [full];
        string named = Path.Combine(acceptanceDir, arg.EndsWith(".feature", StringComparison.OrdinalIgnoreCase) ? arg : arg + ".feature");
        if (File.Exists(named)) return [Path.GetFullPath(named)];
        throw new HarnessException($"no spec {arg}: give a .feature file, a folder, or a feature name in {acceptanceDir} (--option selects by option)", ExitCode.Usage);
    }

    public AcceptanceResult Run(AcceptRequest request)
    {
        allowOthers = request.AllowOthers;
        if (!session.Background)
        {
            throw new HarnessException("acceptance runs are background only", ExitCode.Usage);
        }
        ModConfig cfg = session.Config;
        IReadOnlyList<string> options = request.Options;
        List<string> features = Features(request);
        List<string> stepFiles = [.. Directory.EnumerateFiles(cfg.AcceptanceDir, "*.cs", SearchOption.AllDirectories)
            .Where(f => !Regex.IsMatch(f, @"[\\/](obj|bin|results)[\\/]") && !IsContentModFile(cfg, f))];
        if (request.CompileOnly)
        {
            session.BuildAndDeploy();
            dll = session.BuildTestDll("Acceptance", stepFiles, acceptance: true);
            output.WriteLine($"compiled {stepFiles.Count} step file(s) with the runner and common steps: {dll}");
            output.WriteLine("(step text is matched in the game: a full run lists undefined steps)");
            return new AcceptanceResult([], "", "");
        }
        string runDir = Path.Combine(session.InstDir, "acceptance", DateTime.Now.ToString("yyyy-MM-dd_HHmmss", CultureInfo.InvariantCulture));
        Directory.CreateDirectory(runDir);

        bool startedHere = false;
        string current = "default";
        if (!session.IsRunning)
        {
            output.WriteLine(request.NoBuild ? "== launch: default" : "== launch: default (build, deploy)");
            session.Start(new StartOptions { NoBuild = request.NoBuild, Save = cfg.AcceptanceSave, AllowOthers = allowOthers });
            startedHere = true;
        }
        else
        {
            output.WriteLine($"== using the running instance '{session.Instance}' as the default launch");
        }
        dll = session.BuildTestDll("Acceptance", stepFiles, acceptance: true);

        // What the game and the mod are: in every record.
        string gameBuild = Regex.Replace(session.Probe.Send("get?p=KleiVersion.ChangeList", 10) ?? "?", @"^(ok\s*)?", "").Trim();
        string modVersion = ModVersion();

        // The scenarios, from the game (the same reader that runs them).
        List<ScenarioRun> scenarios = [];
        List<string> undefined = [];
        Dictionary<string, string> featureNames = [];
        foreach (string f in features)
        {
            string reply = Runner($"list:{f}", 60) ?? throw new HarnessException($"no reply listing {f}", ExitCode.NotRunning);
            foreach (string line in reply.Split('\n').Select(l => l.TrimEnd('\r')))
            {
                string[] c = line.Split('\t');
                switch (c[0])
                {
                    case "FEATURE":
                        featureNames[f] = c[1];
                        break;
                    case "SCENARIO":
                        string[] tags = c[3].Split(',', StringSplitOptions.RemoveEmptyEntries);
                        scenarios.Add(new ScenarioRun
                        {
                            File = f,
                            Index = int.Parse(c[1], CultureInfo.InvariantCulture),
                            Line = int.Parse(c[2], CultureInfo.InvariantCulture),
                            Name = c[4],
                            Tags = tags,
                            Launch = LaunchKey(tags),
                            Options = [.. tags.Where(t => t.StartsWith("option:", StringComparison.Ordinal))],
                            TimeoutSeconds = tags.Where(t => t.StartsWith("timeout:", StringComparison.Ordinal)).Select(t => int.Parse(t[8..], CultureInfo.InvariantCulture)).DefaultIfEmpty(600).Last(),
                        });
                        break;
                    case "UNDEFINED":
                        undefined.Add($"{Path.GetFileName(f)}:{c[2]} {c[3]} -- {c[4]}");
                        break;
                    default:
                        if (line.StartsWith("ERR", StringComparison.Ordinal))
                        {
                            undefined.Add($"{Path.GetFileName(f)}: {line}");
                        }
                        break;
                }
            }
        }
        if (options.Count > 0)
        {
            scenarios.RemoveAll(s => !s.Options.Any(o => options.Contains(o["option:".Length..], StringComparer.OrdinalIgnoreCase)));
        }
        // An option that needs a restart cannot be turned on in a running colony: its scenarios all run in one launch
        // started with every option on, each with the options it does not test turned off.
        string[] optionIds = [.. scenarios.SelectMany(s => s.Options).Select(o => o["option:".Length..]).Distinct(StringComparer.Ordinal)];
        if (optionIds.Length > 0)
        {
            HashSet<string> restart = [.. Regex.Matches(Runner("restart:" + string.Join(',', optionIds), 60) ?? "", @"(?m)^RESTART (\S+)").Select(m => m.Groups[1].Value)];
            foreach (ScenarioRun s in scenarios.Where(s => !s.Tags.Contains("every-option-on") && s.Options.Any(o => restart.Contains(o["option:".Length..]))))
            {
                s.Launch = LaunchKey([.. s.Tags, "every-option-on"]);
                s.Isolate = true;
            }
        }
        foreach (ScenarioRun s in scenarios.Where(s => s.Tags.Contains("original-player") || s.Tags.Contains("skip")))
        {
            s.Verdict = "skipped";
            s.Reason = s.Tags.Contains("original-player") ? "for the original player" : "@skip";
        }
        int seed = request.Seed ?? Random.Shared.Next(1, 100_000);
        output.WriteLine($"{scenarios.Count} scenarios in {features.Count} features, {undefined.Count} undefined steps; "
            + (seed == 0 ? "in the files' order" : $"random order, seed {seed} (--seed {seed} repeats it)"));
        Random rng = new(seed);

        // The default launch first, then the others; those loading a save come last, as an earlier launch may make it.
        IEnumerable<string> order = scenarios.Select(s => s.Launch).Where(l => l != "default").Distinct()
            .OrderBy(l => l.Contains("save:", StringComparison.Ordinal)).ThenBy(l => l, StringComparer.Ordinal).Prepend("default");
        foreach (string launch in order)
        {
            List<ScenarioRun> todo = [.. scenarios.Where(s => s.Launch == launch && s.Verdict.Length == 0)];
            if (seed != 0)
            {
                todo = [.. todo.OrderBy(_ => rng.Next())];
            }
            if (todo.Count == 0)
            {
                continue;
            }
            if (launch != current)
            {
                try
                {
                    StartLaunch(launch);
                    current = launch;
                    startedHere = true;
                }
                catch (HarnessException e)
                {
                    todo.ForEach(s => (s.Verdict, s.Reason) = ("blocked", $"launch '{launch}' failed: {e.Message}"));
                    current = "";
                    continue;
                }
            }
            bool dirty = false, reload = false;
            foreach (ScenarioRun s in todo)
            {
                output.WriteLine($"-- {featureNames.GetValueOrDefault(s.File)} / {s.Name}");
                if (!session.IsRunning)
                {
                    output.WriteLine("   (the game had stopped: starting the launch again)");
                    try
                    {
                        // A crashed game's process can linger a few seconds, read as a game not of the harness.
                        Thread.Sleep(TimeSpan.FromSeconds(20));
                        StartLaunch(launch);
                    }
                    catch (HarnessException e)
                    {
                        (s.Verdict, s.Reason) = ("blocked", $"launch '{launch}' failed: {e.Message}");
                        output.WriteLine($"   blocked -- {s.Reason}");
                        continue;
                    }
                    (dirty, reload) = (false, false);
                }
                double gameGB = GameMemoryGB();
                if (gameGB > restartAboveGB)
                {
                    // What a game keeps after many loads comes back only with a new process.
                    output.WriteLine($"   (the game had grown to {gameGB.ToString("0.0", CultureInfo.InvariantCulture)} GB: starting the launch again)");
                    StartLaunch(launch);
                    (dirty, reload) = (false, false);
                }
                if (dirty && (reload || s.Tags.Contains("fresh")))
                {
                    Reload(launch);
                }
                (dirty, reload) = (true, false);
                Stopwatch sw = Stopwatch.StartNew();
                (string v, string why, IReadOnlyList<string> errs) = RunScenario(s, runDir, control: false);
                if (v == "blocked" && why.Contains("no room for a", StringComparison.Ordinal))
                {
                    Reload(launch);
                    (v, why, errs) = RunScenario(s, runDir, control: false);
                }
                if (v == "fail")
                {
                    (string again, _, _) = RunScenario(s, runDir, control: false);
                    if (again == "pass")
                    {
                        (v, why) = ("flaky", "failed, then passed: " + why);
                    }
                }
                (s.Verdict, s.Reason, s.LogErrors, s.Duration) = (v, why, errs, sw.Elapsed);
                if (s.Verdict == "pass" && s.Options.Count > 0 && s.Tags.Contains("no-control"))
                {
                    s.Control = "n/a: by design (@no-control)";
                }
                else if (s.Verdict == "pass" && s.Options.Count > 0)
                {
                    (string cv, string cwhy, _) = RunScenario(s, runDir, control: true);
                    s.Control = cv switch { "fail" => "ok", "pass" => "weak: passes with the option off", "skipped" => "n/a: " + cwhy, _ => "blocked: " + cwhy };
                }
                output.WriteLine($"   {s.Verdict}{(s.Control.Length > 0 ? ", control " + s.Control : "")}{(s.Reason.Length > 0 ? " -- " + s.Reason : "")}");
                if (s.Leaks.Count > 0)
                {
                    output.WriteLine($"   left the colony changed: {string.Join("; ", s.Leaks)}");
                    reload = true;
                }
            }
        }
        RestoreOptions();
        if (startedHere)
        {
            session.Stop();
        }

        Dictionary<string, Dictionary<string, string>> before = ResultRecords.Read(Path.Combine(cfg.AcceptanceDir, "results"));
        WriteRecords(features, featureNames, scenarios, gameBuild, modVersion);
        ResultRecords.WriteChanges(before, ResultRecords.Read(Path.Combine(cfg.AcceptanceDir, "results")), output);
        string report = Path.Combine(runDir, "report.md");
        File.WriteAllText(report, Markdown(scenarios, featureNames, undefined, gameBuild, modVersion, seed));
        string junit = Path.Combine(runDir, "junit.xml");
        JUnit(scenarios, featureNames).Save(junit);
        AcceptanceResult result = new(scenarios, report, junit);
        output.WriteLine();
        output.WriteLine($"report: {report}");
        output.WriteLine($"junit: {junit}");
        output.WriteLine(result.Summary);
        return result;
    }

    /// <summary>The feature files that tag one of the options, found before any launch; names the options no spec covers.</summary>
    private List<string> SpecsFor(List<string> features, IReadOnlyList<string> options)
    {
        Dictionary<string, List<string>> byOption = new(StringComparer.OrdinalIgnoreCase);
        foreach (string f in features)
        {
            foreach (Match m in Regex.Matches(File.ReadAllText(f), @"@option:([A-Za-z0-9_]+)"))
            {
                string id = m.Groups[1].Value;
                if (!byOption.TryGetValue(id, out List<string>? files))
                {
                    byOption[id] = files = [];
                }
                if (!files.Contains(f))
                {
                    files.Add(f);
                }
            }
        }
        List<string> missing = [.. options.Where(o => !byOption.ContainsKey(o))];
        string covered = byOption.Count == 0 ? "none" : string.Join(", ", byOption.Keys.Order(StringComparer.OrdinalIgnoreCase));
        if (missing.Count == options.Count)
        {
            throw new HarnessException($"no spec covers {string.Join(", ", missing)}; options with specs: {covered}", ExitCode.Usage);
        }
        if (missing.Count > 0)
        {
            output.WriteLine($"no spec covers {string.Join(", ", missing)} (options with specs: {covered}); running the others");
        }
        return [.. features.Where(f => options.Any(o => byOption.TryGetValue(o, out List<string>? files) && files.Contains(f)))];
    }

    private static List<string> FeaturesIn(string dir) => [.. Directory.EnumerateFiles(dir, "*.feature", SearchOption.AllDirectories).Order(StringComparer.Ordinal)];

    internal static string LaunchKey(IEnumerable<string> tags)
    {
        List<string> k = [.. tags.Where(t => t is "base-game" or "without-mod" or "every-option-on" or "every-option-off"
            || t.StartsWith("save:", StringComparison.Ordinal) || t.StartsWith(WithModTag, StringComparison.Ordinal))
            .Distinct().Order(StringComparer.Ordinal)];
        return k.Count == 0 ? "default" : string.Join(' ', k);
    }

    /// <summary>A launch tag: <c>@with-mod:&lt;name&gt;</c> installs and enables the content mod in the acceptance folder's
    /// <c>mods/&lt;name&gt;/</c> for that launch.</summary>
    private const string WithModTag = "with-mod:";

    /// <summary>The folder of the acceptance folder holding the content mods of <c>@with-mod:</c> launches.</summary>
    private static string ContentModsDir(ModConfig cfg) => Path.Combine(cfg.AcceptanceDir, "mods");

    /// <summary>A file of a content mod (its make.cs is no step file).</summary>
    private static bool IsContentModFile(ModConfig cfg, string file) =>
        file.StartsWith(ContentModsDir(cfg) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    /// <summary>A game over this restarts before its next scenario: the per-game budget and a margin.</summary>
    private readonly double restartAboveGB = MemoryLimits.For(new Platform.MemoryInfo(0, 0)).GameGB + 1.5;

    private double GameMemoryGB()
    {
        double bytes = 0;
        foreach (Process p in session.Processes())
        {
            try
            {
                bytes += p.PrivateMemorySize64;
            }
            catch (InvalidOperationException)
            {
            }
        }
        return bytes / (1024.0 * 1024 * 1024);
    }

    /// <summary>Loads the launch's save again in the running game; restarts the launch if that fails.</summary>
    private void Reload(string launch)
    {
        string reply = Runner("reload:", 300) ?? "";
        if (reply.Contains("ok reloaded", StringComparison.Ordinal))
        {
            output.WriteLine("   (save loaded again)");
            return;
        }
        output.WriteLine($"   could not load the save again ({reply.Trim()}): starting the launch again");
        StartLaunch(launch);
    }

    private bool allowOthers;

    private void StartLaunch(string key)
    {
        RestoreOptions();
        string[] parts = key.Split(' ');
        if (parts.Contains("every-option-on") || parts.Contains("every-option-off"))
        {
            WriteOptionsAtLoad(parts.Contains("every-option-on") ? "*=1" : "*=0");
        }
        string? save = parts.FirstOrDefault(t => t.StartsWith("save:", StringComparison.Ordinal))?[5..];
        bool baseGame = parts.Contains("base-game");
        StartOptions o = new()
        {
            NoBuild = true,
            AllowOthers = allowOthers,
            BaseGame = baseGame,
            WithoutMod = parts.Contains("without-mod"),
            ContentMods = [.. parts.Where(t => t.StartsWith(WithModTag, StringComparison.Ordinal)).Select(t => Path.Combine(ContentModsDir(session.Config), t[WithModTag.Length..]))],
            Save = save ?? (baseGame ? session.Config.AcceptanceBaseGameSave : session.Config.AcceptanceSave),
        };
        if (session.IsRunning)
        {
            session.Stop();
        }
        output.WriteLine($"== launch: {key}");
        session.Start(o);
    }

    // The options a launch turned on, with the values they had: written back before the next launch and at the end, so
    // the run home keeps its settings.
    private Dictionary<string, bool> optionsToRestore = [];

    /// <param name="spec">id=0|1,... or *=0|1 for every option.</param>
    private void WriteOptionsAtLoad(string spec)
    {
        if (!session.IsRunning)
        {
            session.Start(new StartOptions { NoBuild = true, MainMenu = true, AllowOthers = allowOthers });
        }
        string reply = Runner("atload:" + spec, 60) ?? "";
        if (!reply.Contains("ok", StringComparison.Ordinal))
        {
            throw new HarnessException($"could not set the options {spec} for the next start: {reply.Trim()}", ExitCode.Failed);
        }
        foreach (Match m in Regex.Matches(reply, @"(?m)^WAS (\S+)=([01])"))
        {
            optionsToRestore.TryAdd(m.Groups[1].Value, m.Groups[2].Value == "1");
        }
        session.Stop();
    }

    private void RestoreOptions()
    {
        if (optionsToRestore.Count == 0 || !session.IsRunning)
        {
            return;
        }
        string spec = string.Join(',', optionsToRestore.Select(kv => kv.Key + "=" + (kv.Value ? "1" : "0")));
        if (!(Runner("atload:" + spec, 60) ?? "").Contains("ok", StringComparison.Ordinal))
        {
            output.WriteLine($"could not put the options back ({spec}): set them in the run home's settings");
        }
        optionsToRestore = [];
    }

    /// <summary>A runner call; null without a reply, at once when the game stopped meanwhile (a crash).</summary>
    private string? Runner(string arg, int timeoutSeconds)
    {
        Task<string?> call = session.Probe.SendAsync($"run?dll={dll}&type={RunnerType}&method=Run&arg={arg}&timeout={timeoutSeconds}", TimeSpan.FromSeconds(timeoutSeconds + 30));
        while (!call.Wait(TimeSpan.FromSeconds(5)))
        {
            if (!session.IsRunning)
            {
                return null;
            }
        }
        return call.GetAwaiter().GetResult();
    }

    private (string Verdict, string Reason, IReadOnlyList<string> LogErrors) RunScenario(ScenarioRun s, string runDir, bool control)
    {
        string? reply = Runner($"run:{s.File}#{s.Index}{(control ? ":control" : "")}{(s.Isolate ? ";isolate" : "")}", s.TimeoutSeconds);
        if (!control)
        {
            s.Runs++;
        }
        reply ??= session.IsRunning ? $"VERDICT blocked no reply from the game within {s.TimeoutSeconds + 30} s"
            : $"VERDICT blocked the game stopped during the scenario (a crash: {session.LogFile}){Progress()}";
        File.WriteAllText(Path.Combine(runDir, $"{Path.GetFileNameWithoutExtension(s.File)}-{s.Index}-{(control ? "control" : "run" + s.Runs)}.txt"), reply);
        foreach (Match m in Regex.Matches(reply, "(?m)^LEAK (.+)$"))
        {
            string leak = m.Groups[1].Value.Trim();
            if (!s.Leaks.Contains(leak))
            {
                s.Leaks.Add(leak);
            }
        }
        return ParseVerdict(reply);
    }

    /// <summary>The last progress line a step wrote beside Player.log (acceptance-progress.txt), if any.</summary>
    private string Progress()
    {
        string f = Path.Combine(Path.GetDirectoryName(session.LogFile) ?? "", "acceptance-progress.txt");
        return File.Exists(f) ? "; last step progress: " + File.ReadAllText(f).Trim() : "";
    }

    internal static (string Verdict, string Reason, IReadOnlyList<string> LogErrors) ParseVerdict(string reply)
    {
        Match vm = VerdictLine().Match(reply);
        Match timeout = Regex.Match(reply, "TIMEOUT[^\r\n]*");
        string verdict = vm.Success ? vm.Groups[1].Value : "blocked";
        string reason = vm.Success ? vm.Groups[2].Value.Trim() : timeout.Success ? timeout.Value : reply.Split('\n').Last().Trim();
        return (verdict, reason, [.. Regex.Matches(reply, "(?m)^LOGERR (.+)$").Select(m => m.Groups[1].Value.Trim())]);
    }

    private string ModVersion()
    {
        string info = Path.Combine(session.DevDir, session.Config.ModId, "mod_info.yaml");
        if (!File.Exists(info))
        {
            return "?";
        }
        Match m = Regex.Match(File.ReadAllText(info), @"(?m)^\s*version:\s*(.+)$");
        return m.Success ? m.Groups[1].Value.Trim().Trim('\'', '"') : "?";
    }

    /// <summary>One record per feature, committed with the mod: which game build and mod version it last ran on.</summary>
    private void WriteRecords(List<string> features, Dictionary<string, string> names, List<ScenarioRun> scenarios, string gameBuild, string modVersion)
    {
        string dir = Path.Combine(session.Config.AcceptanceDir, "results");
        Directory.CreateDirectory(dir);
        string today = DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        foreach (string f in features)
        {
            var record = new
            {
                feature = names.GetValueOrDefault(f, ""),
                file = Path.GetRelativePath(session.Config.RepoRoot, f).Replace('\\', '/'),
                date = today,
                gameBuild,
                modVersion,
                scenarios = scenarios.Where(s => s.File == f).Select(s => new { name = s.Name, verdict = s.Verdict, control = s.Control, reason = s.Reason }),
            };
            File.WriteAllText(Path.Combine(dir, Path.GetFileNameWithoutExtension(f) + ".json"), JsonSerializer.Serialize(record, Indented) + "\n");
        }
    }

    internal string Markdown(List<ScenarioRun> scenarios, Dictionary<string, string> names, List<string> undefined, string gameBuild, string modVersion, int seed)
    {
        StringBuilder md = new();
        int Count(string v) => scenarios.Count(s => s.Verdict == v);
        md.AppendLine(CultureInfo.InvariantCulture, $"# Acceptance run {DateTime.Now:yyyy-MM-dd HH:mm}").AppendLine();
        md.AppendLine(CultureInfo.InvariantCulture, $"Game build {gameBuild}, {session.Config.ModId} {modVersion}. {Count("pass")} pass, {Count("fail")} fail, {Count("flaky")} flaky, {Count("blocked")} blocked, {Count("skipped")} skipped. {(seed == 0 ? "In the files' order." : $"Random order, seed {seed}.")}").AppendLine();
        md.AppendLine("| Feature | Scenario | Verdict | Control | Why |").AppendLine("|---|---|---|---|---|");
        foreach (ScenarioRun s in scenarios)
        {
            md.AppendLine(CultureInfo.InvariantCulture, $"| {names.GetValueOrDefault(s.File)} | {s.Name} | {s.Verdict} | {s.Control} | {s.Reason.Replace('|', '/')} |");
        }
        List<string> errs = [.. scenarios.SelectMany(s => s.LogErrors).Distinct().Order(StringComparer.Ordinal)];
        if (errs.Count > 0)
        {
            md.AppendLine().AppendLine("## New error signatures in the log").AppendLine();
            errs.ForEach(e => md.AppendLine(CultureInfo.InvariantCulture, $"- `{e}`"));
        }
        List<ScenarioRun> leaky = [.. scenarios.Where(s => s.Leaks.Count > 0)];
        if (leaky.Count > 0)
        {
            md.AppendLine().AppendLine("## Left the colony changed outside the lab (the save was loaded again after)").AppendLine();
            leaky.ForEach(s => md.AppendLine(CultureInfo.InvariantCulture, $"- {names.GetValueOrDefault(s.File)} / {s.Name}: {string.Join("; ", s.Leaks)}"));
        }
        if (undefined.Count > 0)
        {
            md.AppendLine().AppendLine("## Undefined steps").AppendLine();
            undefined.ForEach(u => md.AppendLine("- " + u));
        }
        List<ScenarioRun> orig = [.. scenarios.Where(s => s.Tags.Contains("original-player"))];
        if (orig.Count > 0)
        {
            md.AppendLine().AppendLine("## For the original player").AppendLine();
            orig.ForEach(s => md.AppendLine(CultureInfo.InvariantCulture, $"- {names.GetValueOrDefault(s.File)}: {s.Name}"));
        }
        md.AppendLine().AppendLine("Each run's output: the .txt files beside this report.");
        return md.ToString();
    }

    /// <summary>
    /// JUnit XML, read by GitHub, GitLab, Jenkins and most CI: one suite per feature, one case per scenario. A fail is
    /// a failure, blocked an error, skipped skipped; flaky passes with a note; the control verdict is a property.
    /// </summary>
    internal static XDocument JUnit(IReadOnlyList<ScenarioRun> scenarios, IReadOnlyDictionary<string, string> names)
    {
        static string Secs(TimeSpan t) => t.TotalSeconds.ToString("F3", CultureInfo.InvariantCulture);
        XElement suites = new("testsuites",
            new XAttribute("name", "acceptance"),
            new XAttribute("tests", scenarios.Count),
            new XAttribute("failures", scenarios.Count(s => s.Verdict == "fail")),
            new XAttribute("errors", scenarios.Count(s => s.Verdict == "blocked")),
            new XAttribute("skipped", scenarios.Count(s => s.Verdict == "skipped")),
            new XAttribute("time", Secs(TimeSpan.FromTicks(scenarios.Sum(s => s.Duration.Ticks)))));
        foreach (IGrouping<string, ScenarioRun> g in scenarios.GroupBy(s => s.File))
        {
            string feature = names.GetValueOrDefault(g.Key) ?? Path.GetFileNameWithoutExtension(g.Key);
            XElement suite = new("testsuite",
                new XAttribute("name", feature),
                new XAttribute("file", Path.GetFileName(g.Key)),
                new XAttribute("tests", g.Count()),
                new XAttribute("failures", g.Count(s => s.Verdict == "fail")),
                new XAttribute("errors", g.Count(s => s.Verdict == "blocked")),
                new XAttribute("skipped", g.Count(s => s.Verdict == "skipped")),
                new XAttribute("time", Secs(TimeSpan.FromTicks(g.Sum(s => s.Duration.Ticks)))));
            foreach (ScenarioRun s in g)
            {
                XElement tc = new("testcase", new XAttribute("classname", feature), new XAttribute("name", s.Name),
                    new XAttribute("file", Path.GetFileName(s.File)), new XAttribute("line", s.Line), new XAttribute("time", Secs(s.Duration)));
                if (s.Control.Length > 0)
                {
                    tc.Add(new XElement("properties", new XElement("property", new XAttribute("name", "control"), new XAttribute("value", s.Control))));
                }
                switch (s.Verdict)
                {
                    case "fail":
                        tc.Add(new XElement("failure", new XAttribute("message", s.Reason)));
                        break;
                    case "blocked":
                        tc.Add(new XElement("error", new XAttribute("message", s.Reason)));
                        break;
                    case "skipped":
                        tc.Add(new XElement("skipped", new XAttribute("message", s.Reason)));
                        break;
                    case "flaky":
                        tc.Add(new XElement("system-out", "flaky: " + s.Reason));
                        break;
                    default:
                        break;
                }
                if (s.LogErrors.Count > 0)
                {
                    tc.Add(new XElement("system-err", string.Join('\n', s.LogErrors)));
                }
                suite.Add(tc);
            }
            suites.Add(suite);
        }
        return new XDocument(new XDeclaration("1.0", "utf-8", null), suites);
    }

    [GeneratedRegex(@"(?m)^VERDICT (\w+)[ \t]*([^\r\n]*)")]
    private static partial Regex VerdictLine();
}
