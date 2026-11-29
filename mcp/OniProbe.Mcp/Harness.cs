using System.Diagnostics;
using System.Text;

namespace OniProbe.Mcp;

/// <summary>
/// Runs the harness script (harness/oniprobe.ps1) in Windows PowerShell and returns what it printed. The script owns
/// every rule (instances, ports, the memory guard, refusing while the player's own game runs); this server only calls it.
/// </summary>
internal static class Harness
{
    /// <summary>The toolbox root: ONIPROBE_TOOLBOX, else two folders above this server's build output.</summary>
    private static string ToolboxRoot()
    {
        string? fromEnv = Environment.GetEnvironmentVariable("ONIPROBE_TOOLBOX");
        if (!string.IsNullOrEmpty(fromEnv))
        {
            return fromEnv;
        }
        DirectoryInfo? dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "harness", "oniprobe.ps1")))
        {
            dir = dir.Parent;
        }
        return dir?.FullName ?? throw new InvalidOperationException("harness\\oniprobe.ps1 not found above " + AppContext.BaseDirectory + "; set ONIPROBE_TOOLBOX.");
    }

    /// <summary>The mod repository a call works on: the given path, else the folder Claude Code started the server in.</summary>
    public static string Repo(string? repo)
    {
        if (!string.IsNullOrWhiteSpace(repo))
        {
            return Path.GetFullPath(repo);
        }
        string? project = Environment.GetEnvironmentVariable("CLAUDE_PROJECT_DIR");
        return !string.IsNullOrEmpty(project) ? project : Environment.CurrentDirectory;
    }

    public sealed record Result(int ExitCode, string Output)
    {
        public bool Ok => ExitCode == 0;
    }

    /// <summary>Runs oniprobe.ps1 with the arguments, in the mod repository, and waits at most <paramref name="timeout"/>.</summary>
    public static async Task<Result> RunAsync(string repo, IEnumerable<string> arguments, TimeSpan timeout, CancellationToken cancel)
    {
        string script = Path.Combine(ToolboxRoot(), "harness", "oniprobe.ps1");
        ProcessStartInfo start = new ProcessStartInfo("powershell.exe")
        {
            WorkingDirectory = repo,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (string a in new[] { "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-File", script })
        {
            start.ArgumentList.Add(a);
        }
        foreach (string a in arguments)
        {
            start.ArgumentList.Add(a);
        }
        start.ArgumentList.Add("-Repo");
        start.ArgumentList.Add(repo);

        using Process process = new Process { StartInfo = start };
        StringBuilder output = new StringBuilder();
        object gate = new object();
        process.OutputDataReceived += (_, e) => { if (e.Data != null) { lock (gate) { output.AppendLine(e.Data); } } };
        process.ErrorDataReceived += (_, e) => { if (e.Data != null) { lock (gate) { output.AppendLine(e.Data); } } };
        process.Start();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        limit.CancelAfter(timeout);
        try
        {
            await process.WaitForExitAsync(limit.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // The script is stopped; a game it launched keeps running and is reported by "instances" / stopped by "stop".
            try
            {
                process.Kill(entireProcessTree: false);
            }
            catch (InvalidOperationException)
            {
            }
            lock (gate)
            {
                output.AppendLine("(harness script stopped after " + timeout.TotalSeconds + " s)");
            }
            return new Result(-1, Trim(output));
        }
        process.WaitForExit();
        lock (gate)
        {
            return new Result(process.ExitCode, Trim(output));
        }
    }

    /// <summary>Keeps tool results readable: the last 200 lines at most.</summary>
    private static string Trim(StringBuilder output)
    {
        string[] lines = output.ToString().TrimEnd().Split('\n');
        if (lines.Length <= 200)
        {
            return string.Join('\n', lines);
        }
        return "(" + (lines.Length - 200) + " earlier lines omitted)\n" + string.Join('\n', lines[^200..]);
    }
}
