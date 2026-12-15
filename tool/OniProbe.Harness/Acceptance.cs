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
    /// <summary>The launch it needs: "default", or its sorted launch tags (base-game, without-mod, save:...).</summary>
    public required string Launch { get; set; }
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

public sealed record AcceptanceResult(IReadOnlyList<ScenarioRun> Scenarios, string ReportPath, string JUnitPath)
{
    public int Count(string verdict) => Scenarios.Count(s => s.Verdict == verdict);

    public bool Passed => Count("fail") == 0;

    public string Summary => $"RESULT {(Passed ? "PASS" : "FAIL")}: {Count("pass")} pass, {Count("fail")} fail, {Count("flaky")} flaky, {Count("blocked")} blocked, {Count("skipped")} skipped";
}

/// <summary>
/// An acceptance run (harness/ACCEPTANCE.md): the Gherkin features of the mod's acceptance folder, or those given,
/// each scenario in the launch its tags ask for; a failure is run again once (flaky when it then passes); a passing
/// scenario with @option: tags runs again with those options off and must fail then. Writes report.md and junit.xml in
/// &lt;instance&gt;/acceptance/&lt;time&gt;/, and one result record per feature in the acceptance folder's results/.
/// </summary>
public sealed partial class Acceptance(Session session, TextWriter output)
{
    private const string RunnerType = "OniTests.Acceptance.Runner";
    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };
    private string dll = "";

    /// <param name="paths">Feature files or folders; none: the acceptance folder.</param>
    /// <param name="options">Only the scenarios tagged <c>@option:</c> one of these (on the feature or the scenario); none: all.</param>
    public AcceptanceResult Run(IReadOnlyList<string> paths, IReadOnlyList<string>? options = null)
    {
        options ??= [];
        if (!session.Background)
        {
            throw new HarnessException("acceptance runs are background only", ExitCode.Usage);
        }
        ModConfig cfg = session.Config;
        if (!Directory.Exists(cfg.AcceptanceDir))
        {
            throw new HarnessException($"no acceptance folder {cfg.AcceptanceDir} (oniprobe.json acceptance)", ExitCode.Usage);
        }
        List<string> features = paths.Count == 0 ? FeaturesIn(cfg.AcceptanceDir)
            : [.. paths.Select(Path.GetFullPath).SelectMany(p => Directory.Exists(p) ? FeaturesIn(p) : [p])];
        if (features.Count == 0)
        {
            throw new HarnessException($"no .feature files in {cfg.AcceptanceDir}", ExitCode.Usage);
        }
        if (options.Count > 0)
        {
            features = SpecsFor(features, options);
        }
        List<string> stepFiles = [.. Directory.EnumerateFiles(cfg.AcceptanceDir, "*.cs", SearchOption.AllDirectories)
            .Where(f => !Regex.IsMatch(f, @"[\\/](obj|bin|results)[\\/]"))];
        string runDir = Path.Combine(session.InstDir, "acceptance", DateTime.Now.ToString("yyyy-MM-dd_HHmmss", CultureInfo.InvariantCulture));
        Directory.CreateDirectory(runDir);

        bool startedHere = false;
        string current = "default";
        if (!session.IsRunning)
        {
            output.WriteLine("== launch: default (build, deploy)");
            session.Start(new StartOptions());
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
        // An option that needs a restart cannot be turned on in a running colony: its scenarios run in a launch that
        // starts with it on.
        string[] optionIds = [.. scenarios.SelectMany(s => s.Options).Select(o => o["option:".Length..]).Distinct(StringComparer.Ordinal)];
        if (optionIds.Length > 0)
        {
            HashSet<string> restart = [.. Regex.Matches(Runner("restart:" + string.Join(',', optionIds), 60) ?? "", @"(?m)^RESTART (\S+)").Select(m => m.Groups[1].Value)];
            foreach (ScenarioRun s in scenarios)
            {
                string[] atLoad = [.. s.Options.Select(o => o["option:".Length..]).Where(restart.Contains).Order(StringComparer.Ordinal)];
                if (atLoad.Length > 0)
                {
                    s.Launch = s.Launch == "default" ? "options:" + string.Join(',', atLoad) : s.Launch + " options:" + string.Join(',', atLoad);
                }
            }
        }
        foreach (ScenarioRun s in scenarios.Where(s => s.Tags.Contains("original-player") || s.Tags.Contains("skip")))
        {
            s.Verdict = "skipped";
            s.Reason = s.Tags.Contains("original-player") ? "for the original player" : "@skip";
        }
        output.WriteLine($"{scenarios.Count} scenarios in {features.Count} features, {undefined.Count} undefined steps");

        IEnumerable<string> order = scenarios.Select(s => s.Launch).Where(l => l != "default").Distinct().Order(StringComparer.Ordinal).Prepend("default");
        foreach (string launch in order)
        {
            List<ScenarioRun> todo = [.. scenarios.Where(s => s.Launch == launch && s.Verdict.Length == 0)];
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
            foreach (ScenarioRun s in todo)
            {
                output.WriteLine($"-- {featureNames.GetValueOrDefault(s.File)} / {s.Name}");
                Stopwatch sw = Stopwatch.StartNew();
                (string v, string why, IReadOnlyList<string> errs) = RunScenario(s, runDir, control: false);
                if (v == "fail")
                {
                    (string again, _, _) = RunScenario(s, runDir, control: false);
                    if (again == "pass")
                    {
                        (v, why) = ("flaky", "failed, then passed: " + why);
                    }
                }
                (s.Verdict, s.Reason, s.LogErrors, s.Duration) = (v, why, errs, sw.Elapsed);
                if (s.Verdict == "pass" && s.Options.Count > 0)
                {
                    (string cv, string cwhy, _) = RunScenario(s, runDir, control: true);
                    s.Control = cv switch { "fail" => "ok", "pass" => "weak: passes with the option off", "skipped" => "n/a: " + cwhy, _ => "blocked: " + cwhy };
                }
                output.WriteLine($"   {s.Verdict}{(s.Control.Length > 0 ? ", control " + s.Control : "")}{(s.Reason.Length > 0 ? " -- " + s.Reason : "")}");
            }
        }
        RestoreOptions();
        if (startedHere)
        {
            session.Stop();
        }

        WriteRecords(features, featureNames, scenarios, gameBuild, modVersion);
        string report = Path.Combine(runDir, "report.md");
        File.WriteAllText(report, Markdown(scenarios, featureNames, undefined, gameBuild, modVersion));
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
        List<string> k = [.. tags.Where(t => t is "base-game" or "without-mod" || t.StartsWith("save:", StringComparison.Ordinal)).Order(StringComparer.Ordinal)];
        return k.Count == 0 ? "default" : string.Join(' ', k);
    }

    private void StartLaunch(string key)
    {
        RestoreOptions();
        string[] parts = key.Split(' ');
        string? atLoad = parts.FirstOrDefault(t => t.StartsWith("options:", StringComparison.Ordinal))?[8..];
        if (atLoad != null)
        {
            WriteOptionsAtLoad(atLoad.Split(',').ToDictionary(id => id, _ => true));
        }
        string? save = parts.FirstOrDefault(t => t.StartsWith("save:", StringComparison.Ordinal))?[5..];
        bool baseGame = parts.Contains("base-game");
        StartOptions o = new()
        {
            NoBuild = true,
            BaseGame = baseGame,
            WithoutMod = parts.Contains("without-mod"),
            Save = save ?? (baseGame && key != "default" ? session.Config.AcceptanceBaseGameSave : null),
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

    private void WriteOptionsAtLoad(Dictionary<string, bool> values)
    {
        if (!session.IsRunning)
        {
            session.Start(new StartOptions { NoBuild = true, MainMenu = true });
        }
        string spec = string.Join(',', values.Select(kv => kv.Key + "=" + (kv.Value ? "1" : "0")));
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

    private string? Runner(string arg, int timeoutSeconds) =>
        session.Probe.Send($"run?dll={dll}&type={RunnerType}&method=Run&arg={arg}&timeout={timeoutSeconds}", timeoutSeconds + 30);

    private (string Verdict, string Reason, IReadOnlyList<string> LogErrors) RunScenario(ScenarioRun s, string runDir, bool control)
    {
        string? reply = Runner($"run:{s.File}#{s.Index}{(control ? ":control" : "")}", s.TimeoutSeconds);
        if (!control)
        {
            s.Runs++;
        }
        reply ??= $"VERDICT blocked no reply from the game within {s.TimeoutSeconds + 30} s";
        File.WriteAllText(Path.Combine(runDir, $"{Path.GetFileNameWithoutExtension(s.File)}-{s.Index}-{(control ? "control" : "run" + s.Runs)}.txt"), reply);
        return ParseVerdict(reply);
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

    internal string Markdown(List<ScenarioRun> scenarios, Dictionary<string, string> names, List<string> undefined, string gameBuild, string modVersion)
    {
        StringBuilder md = new();
        int Count(string v) => scenarios.Count(s => s.Verdict == v);
        md.AppendLine(CultureInfo.InvariantCulture, $"# Acceptance run {DateTime.Now:yyyy-MM-dd HH:mm}").AppendLine();
        md.AppendLine(CultureInfo.InvariantCulture, $"Game build {gameBuild}, {session.Config.ModId} {modVersion}. {Count("pass")} pass, {Count("fail")} fail, {Count("flaky")} flaky, {Count("blocked")} blocked, {Count("skipped")} skipped.").AppendLine();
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
