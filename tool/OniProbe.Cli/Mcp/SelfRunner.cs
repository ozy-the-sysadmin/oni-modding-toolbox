using System.Diagnostics;
using System.Text;

namespace OniProbe.Cli.Mcp;

/// <summary>
/// Runs one oniprobe command in a child process of this same tool and returns what it printed. The command owns every
/// rule (instances, ports, the memory guard, refusing while the player's own game runs); the MCP server only calls it,
/// so a command that fails or hangs never takes the server down.
/// </summary>
internal static class SelfRunner
{
    /// <summary>The mod repository a call works on: the given path, else the project the MCP client started the server in.</summary>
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

    /// <summary>Runs <c>oniprobe &lt;arguments&gt; --repo &lt;repo&gt;</c> and waits at most <paramref name="timeout"/>.</summary>
    public static async Task<Result> RunAsync(string repo, IEnumerable<string> arguments, TimeSpan timeout, CancellationToken cancel)
    {
        // Run as an apphost (oniprobe.exe, the installed tool) or through dotnet (oniprobe.dll).
        string self = Environment.ProcessPath ?? "dotnet";
        ProcessStartInfo start = new(self)
        {
            WorkingDirectory = repo,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        if (Path.GetFileNameWithoutExtension(self).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
        {
            start.ArgumentList.Add(typeof(SelfRunner).Assembly.Location);
        }
        foreach (string a in arguments)
        {
            start.ArgumentList.Add(a);
        }
        start.ArgumentList.Add("--repo");
        start.ArgumentList.Add(repo);

        using Process process = new() { StartInfo = start };
        StringBuilder output = new();
        object gate = new();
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
            // The command is stopped; a game it launched keeps running and is reported by "instances" / stopped by "stop".
            try
            {
                process.Kill(entireProcessTree: false);
            }
            catch (InvalidOperationException)
            {
            }
            lock (gate)
            {
                output.AppendLine("(oniprobe stopped after " + timeout.TotalSeconds + " s)");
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
        return lines.Length <= 200 ? string.Join('\n', lines) : "(" + (lines.Length - 200) + " earlier lines omitted)\n" + string.Join('\n', lines[^200..]);
    }
}
