using OniPublish.Release;

namespace OniPublish.Commands;

/// <summary>
/// What is new on a mod's branch since its last release: the commits, the change notes waiting in changes/, the
/// version the next release would get, and the commits that carry no change note. Reads only; fetches origin first.
/// </summary>
internal static class WhatsNewCommand
{
    /// <summary>Writes the report for <paramref name="reference"/> (origin/main, HEAD), counting from <paramref name="since"/> (null: the last release).</summary>
    public static int Run(string repo, string reference, string? since, TextWriter output)
    {
        Git git = new(repo);
        git.TryRun("fetch", "--quiet", "--tags", "origin");

        IReadOnlyList<string> tags = ReleaseTags.HighestFirst(git);
        string? lastRelease = tags.Count > 0 ? tags[0] : null;
        string? from = since ?? lastRelease;
        string range = from is null ? reference : $"{from}..{reference}";

        IReadOnlyList<ChangeNote> notes = ChangeNote.AtCommit(git, reference);
        string next = NextVersion.After(lastRelease, notes, bump: null);

        output.WriteLine($"{reference} since {from ?? "the first commit"}; next release: v{next}");
        output.WriteLine();
        output.WriteLine("Change notes waiting:");
        if (notes.Count == 0)
        {
            output.WriteLine("  (none)");
        }
        foreach ((string kind, string heading) in ChangeKinds.All)
        {
            foreach (string line in ChangeNote.LinesOfKind(notes, kind))
            {
                output.WriteLine($"  [{heading}] {line}");
            }
        }

        output.WriteLine();
        output.WriteLine("Commits (* = adds a change note):");
        IReadOnlyList<string> commits = git.Run("log", "--no-merges", "--format=%h %s", range);
        foreach (string commit in commits)
        {
            string hash = commit.Split(' ')[0];
            bool addsNote = git.Run("diff-tree", "--no-commit-id", "--name-only", "--diff-filter=A", "-r", hash, "--", "changes/")
                .Any(path => !path.EndsWith("README.md", StringComparison.OrdinalIgnoreCase));
            output.WriteLine($"  {(addsNote ? "* " : "  ")}{commit}");
        }
        if (commits.Count == 0)
        {
            output.WriteLine("  (none)");
        }
        return 0;
    }
}
