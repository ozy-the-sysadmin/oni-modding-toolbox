namespace OniPublish;

/// <summary>git in one repository.</summary>
internal sealed class Git(string repo)
{
    public string Repo { get; } = repo;

    /// <summary>The repository holding <paramref name="folder"/>.</summary>
    public static string TopLevel(string folder)
    {
        ProgramResult result = ExternalProgram.Capture("git", ["-C", folder, "rev-parse", "--show-toplevel"]);
        if (result.ExitCode != 0 || result.Output.Count == 0)
        {
            throw new PublishException($"{folder} is not in a git repository: give --repo.");
        }
        return Path.GetFullPath(result.Output[0].Trim());
    }

    /// <summary>git with the exit code checked: its output lines, or a <see cref="PublishException"/> with what it said.</summary>
    public IReadOnlyList<string> Run(params string[] arguments)
    {
        ProgramResult result = TryRun(arguments);
        if (result.ExitCode != 0)
        {
            string said = string.Join("\n", result.Output.Append(result.Errors).Where(s => s.Length > 0));
            throw new PublishException($"git {string.Join(' ', arguments)} failed:\n{said}");
        }
        return result.Output;
    }

    /// <summary>git whose failure the caller handles.</summary>
    public ProgramResult TryRun(params string[] arguments) =>
        ExternalProgram.Capture("git", ["-C", Repo, .. arguments]);
}
