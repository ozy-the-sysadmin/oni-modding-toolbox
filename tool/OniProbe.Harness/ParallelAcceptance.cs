using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace OniProbe.Harness;

/// <summary>The result records of an acceptance folder (results/*.json), and what changed between two readings.</summary>
public static class ResultRecords
{
    /// <summary>Record file name → scenario name → verdict.</summary>
    public static Dictionary<string, Dictionary<string, string>> Read(string dir)
    {
        Dictionary<string, Dictionary<string, string>> all = new(StringComparer.OrdinalIgnoreCase);
        if (!Directory.Exists(dir))
        {
            return all;
        }
        foreach (string f in Directory.EnumerateFiles(dir, "*.json"))
        {
            try
            {
                using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(f));
                Dictionary<string, string> byName = new(StringComparer.Ordinal);
                foreach (JsonElement s in doc.RootElement.GetProperty("scenarios").EnumerateArray())
                {
                    byName[s.GetProperty("name").GetString() ?? ""] = s.GetProperty("verdict").GetString() ?? "";
                }
                all[Path.GetFileName(f)] = byName;
            }
            catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException)
            {
            }
        }
        return all;
    }

    /// <summary>
    /// Prints the scenarios whose verdict changed between the records before and after a run: after a game update, the
    /// "now failing" lines are what the update broke.
    /// </summary>
    public static void WriteChanges(Dictionary<string, Dictionary<string, string>> before, Dictionary<string, Dictionary<string, string>> after, TextWriter output)
    {
        List<string> worse = [], better = [], fresh = [];
        foreach ((string file, Dictionary<string, string> scenarios) in after)
        {
            before.TryGetValue(file, out Dictionary<string, string>? old);
            foreach ((string name, string verdict) in scenarios)
            {
                string line = $"{Path.GetFileNameWithoutExtension(file)} / {name}";
                if (old == null || !old.TryGetValue(name, out string? was))
                {
                    fresh.Add($"{line}: {verdict}");
                }
                else if (was != verdict)
                {
                    (Good(verdict) && !Good(was) ? better : !Good(verdict) && Good(was) ? worse : fresh).Add($"{line}: {was} -> {verdict}");
                }
            }
        }
        if (worse.Count + better.Count + fresh.Count == 0)
        {
            output.WriteLine("since the last run: no verdict changed");
            return;
        }
        void Section(string title, List<string> lines)
        {
            if (lines.Count > 0)
            {
                output.WriteLine($"{title} ({lines.Count}):");
                lines.Order(StringComparer.Ordinal).ToList().ForEach(l => output.WriteLine("  " + l));
            }
        }
        Section("since the last run, now failing", worse);
        Section("since the last run, now passing", better);
        Section("new or otherwise changed", fresh);
    }

    private static bool Good(string verdict) => verdict is "pass" or "flaky";
}

/// <summary>
/// An acceptance run split over several instances at once: the features are shared out by their weight (scenarios,
/// and a launch of their own for those that need one), each instance runs its share as an ordinary acceptance run in
/// its own oniprobe process, and the result records are compared before and after. Starts wait for memory.
/// </summary>
public sealed class ParallelAcceptance(Func<string, Session> open, TextWriter output)
{
    private readonly Lock gate = new();

    public bool Run(AcceptRequest request, IReadOnlyList<string> instances)
    {
        Session first = open(instances[0]);
        Acceptance planner = new(first, output);
        List<string> features = planner.Features(request);
        string resultsDir = Path.Combine(first.Config.AcceptanceDir, "results");
        int seed = request.Seed ?? Random.Shared.Next(1, 100_000);

        // Heaviest first, each to the lightest share: a feature's scenarios with their control runs, plus a launch.
        List<List<string>> shares = [.. instances.Select(_ => new List<string>())];
        double[] load = new double[instances.Count];
        foreach ((string f, double w) in features.Select(f => (f, Weight(f))).OrderByDescending(x => x.Item2))
        {
            int i = Array.IndexOf(load, load.Min());
            shares[i].Add(f);
            load[i] += w;
        }
        output.WriteLine($"{features.Count} feature(s) over {instances.Count} instance(s), seed {seed} (--seed {seed} repeats each share's order):");
        for (int i = 0; i < instances.Count; i++)
        {
            output.WriteLine($"  {instances[i]}: {shares[i].Count} feature(s), weight {load[i].ToString("0", CultureInfo.InvariantCulture)}");
        }

        // One build of the mod (its project folder is shared), deployed into each run home.
        foreach (string inst in instances)
        {
            output.WriteLine($"== building into instance '{inst}'");
            open(inst).BuildAndDeploy();
        }

        Dictionary<string, Dictionary<string, string>> before = ResultRecords.Read(resultsDir);
        string logDir = Path.Combine(first.InstDir, "acceptance", "parallel-" + DateTime.Now.ToString("yyyy-MM-dd_HHmmss", CultureInfo.InvariantCulture));
        Directory.CreateDirectory(logDir);
        DateTime started = DateTime.UtcNow;
        List<Task<int>> workers = [];
        for (int i = 0; i < instances.Count; i++)
        {
            if (shares[i].Count == 0)
            {
                continue;
            }
            List<string> args = ["accept", .. shares[i], "--seed", seed.ToString(CultureInfo.InvariantCulture), "--no-build", "-i", instances[i]];
            if (request.AllowOthers)
            {
                args.Add("--allow-others");
            }
            string inst = instances[i], log = Path.Combine(logDir, inst + ".log");
            // Staggered: each start needs the free memory its game will grow into, so the next waits for the last.
            TimeSpan delay = TimeSpan.FromSeconds(90 * workers.Count);
            workers.Add(Task.Run(() => Worker(inst, args, log, delay)));
        }
        int[] codes = Task.WhenAll(workers).GetAwaiter().GetResult();

        output.WriteLine();
        output.WriteLine($"logs: {logDir}");
        ResultRecords.WriteChanges(before, ResultRecords.Read(resultsDir), output);
        Dictionary<string, Dictionary<string, string>> now = ResultRecords.Read(resultsDir);
        // A record a worker did not write is an earlier run's: it says nothing about this one.
        List<string> records = [.. features.Select(f => Path.GetFileNameWithoutExtension(f) + ".json")];
        List<string> ran = [.. records.Where(r => File.GetLastWriteTimeUtc(Path.Combine(resultsDir, r)) >= started)];
        List<string> missing = [.. records.Except(ran)];
        List<string> verdicts = [.. ran.Where(now.ContainsKey).SelectMany(r => now[r].Values)];
        int Count(string v) => verdicts.Count(x => x == v);
        bool passed = missing.Count == 0 && Count("fail") == 0 && codes.All(c => c is ExitCode.Ok or ExitCode.Failed);
        output.WriteLine($"RESULT {(passed ? "PASS" : "FAIL")}: {Count("pass")} pass, {Count("fail")} fail, {Count("flaky")} flaky, {Count("blocked")} blocked, {Count("skipped")} skipped"
            + (codes.Any(c => c is not (ExitCode.Ok or ExitCode.Failed)) ? $"; a worker ended with exit code {string.Join(", ", codes)}" : "")
            + (missing.Count > 0 ? $"; {missing.Count} feature(s) did not run, see the logs: {string.Join(", ", missing.Select(Path.GetFileNameWithoutExtension))}" : ""));
        return passed;
    }

    /// <summary>One instance's share, in its own process; a start refused for memory is tried again.</summary>
    private int Worker(string inst, List<string> args, string log, TimeSpan delay)
    {
        Thread.Sleep(delay);
        for (int attempt = 1; ; attempt++)
        {
            ProcessStartInfo psi = new(Environment.ProcessPath ?? "oniprobe") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
            // Run as a dotnet tool, this process is dotnet itself and the tool is its first argument.
            if (Path.GetFileNameWithoutExtension(psi.FileName).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
            {
                psi.ArgumentList.Add(Environment.GetCommandLineArgs()[0]);
            }
            args.ForEach(psi.ArgumentList.Add);
            using Process p = Process.Start(psi) ?? throw new HarnessException("could not start a worker process");
            using StreamWriter file = new(log, append: attempt > 1);
            p.ErrorDataReceived += (_, e) => Line(e.Data);
            p.BeginErrorReadLine();
            string? l;
            while ((l = p.StandardOutput.ReadLine()) != null)
            {
                Line(l);
            }
            p.WaitForExit();
            if (p.ExitCode != ExitCode.RefusedMemory || attempt >= 40)
            {
                return p.ExitCode;
            }
            Echo(inst, "(not enough free memory yet: trying again in 60 s)");
            Thread.Sleep(TimeSpan.FromSeconds(60));

            void Line(string? text)
            {
                if (text == null)
                {
                    return;
                }
                lock (gate)
                {
                    file.WriteLine(text);
                    file.Flush();
                }
                // The progress worth seeing live: launches, scenarios and their verdicts.
                if (Regex.IsMatch(text, @"^(== |-- |   (pass|fail|flaky|blocked|skipped|\()|RESULT|refusing)"))
                {
                    Echo(inst, text);
                }
            }
        }
    }

    private void Echo(string inst, string text)
    {
        lock (gate)
        {
            output.WriteLine($"[{inst}] {text}");
        }
    }

    /// <summary>A feature's expected cost: two runs per scenario (run and control), and a launch when it needs its own.</summary>
    private static double Weight(string feature)
    {
        string text = File.ReadAllText(feature);
        int scenarios = Regex.Count(text, @"(?m)^\s*(Scenario|Example)\b");
        bool ownLaunch = Regex.IsMatch(text, @"@(save:|base-game|without-mod|every-option-)");
        return (scenarios * 2) + (ownLaunch ? 3 : 0);
    }
}
