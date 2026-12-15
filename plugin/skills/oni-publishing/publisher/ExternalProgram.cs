using System.Diagnostics;
using System.Text;

namespace OniPublish;

internal sealed record ProgramResult(int ExitCode, IReadOnlyList<string> Output, string Errors);

/// <summary>Runs another program (git, dotnet) with its arguments passed as they are, never through a shell.</summary>
internal static class ExternalProgram
{
    /// <summary>Runs <paramref name="file"/> and collects what it writes.</summary>
    public static ProgramResult Capture(string file, IEnumerable<string> arguments)
    {
        using Process process = Start(file, arguments, redirect: true);
        Task<string> errors = process.StandardError.ReadToEndAsync();
        List<string> output = [];
        while (process.StandardOutput.ReadLine() is string line)
        {
            output.Add(line);
        }
        process.WaitForExit();
        return new ProgramResult(process.ExitCode, output, errors.Result.TrimEnd());
    }

    /// <summary>Runs <paramref name="file"/> with its output going straight to this program's console.</summary>
    public static int Show(string file, IEnumerable<string> arguments)
    {
        using Process process = Start(file, arguments, redirect: false);
        process.WaitForExit();
        return process.ExitCode;
    }

    private static Process Start(string file, IEnumerable<string> arguments, bool redirect)
    {
        ProcessStartInfo start = new(file)
        {
            UseShellExecute = false,
            RedirectStandardOutput = redirect,
            RedirectStandardError = redirect,
        };
        if (redirect)
        {
            start.StandardOutputEncoding = Encoding.UTF8;
            start.StandardErrorEncoding = Encoding.UTF8;
        }
        foreach (string argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }
        try
        {
            return Process.Start(start) ?? throw new PublishException($"Could not start {file}.");
        }
        catch (System.ComponentModel.Win32Exception e)
        {
            throw new PublishException($"Could not start {file} ({e.Message}): is it installed and on the PATH?");
        }
    }
}
