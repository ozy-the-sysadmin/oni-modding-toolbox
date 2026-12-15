using System.Text;
using System.Text.RegularExpressions;

namespace OniPublish.Release;

/// <summary>
/// A change waiting for the next release: changes/&lt;topic&gt;.&lt;kind&gt;.md, holding one line or more for players (a
/// leading "- " is optional). One file per change, so agents working in parallel never conflict over them. A release
/// gathers them into CHANGELOG.md and the Workshop change note, and deletes them.
/// </summary>
/// <param name="File">The note's full path, or its path in the repository when read from a commit.</param>
/// <param name="Kind">new, changed or fixed.</param>
/// <param name="Lines">The lines for players, without list markers.</param>
internal sealed partial record ChangeNote(string File, string Kind, IReadOnlyList<string> Lines)
{
    /// <summary>The notes waiting in the working tree's changes folder, by file name. Refuses a file not named or filled as a note.</summary>
    public static IReadOnlyList<ChangeNote> InWorkingTree(string repo)
    {
        string folder = Path.Combine(repo, "changes");
        if (!Directory.Exists(folder))
        {
            return [];
        }
        List<ChangeNote> notes = [];
        IEnumerable<string> files = Directory.EnumerateFiles(folder, "*.md")
            .Where(f => !Path.GetFileName(f).Equals("README.md", StringComparison.OrdinalIgnoreCase))
            .Order(StringComparer.Ordinal);
        foreach (string file in files)
        {
            string name = Path.GetFileName(file);
            Match match = NoteFileName().Match(name);
            string kind = match.Success ? match.Groups[1].Value.ToLowerInvariant() : "";
            if (!ChangeKinds.IsKnown(kind))
            {
                throw new PublishException($"changes/{name}: name it <topic>.<kind>.md, kind one of: {ChangeKinds.Names}.");
            }
            List<string> lines = PlayerLines(System.IO.File.ReadAllLines(file, Encoding.UTF8));
            if (lines.Count == 0)
            {
                throw new PublishException($"changes/{name} is empty.");
            }
            notes.Add(new ChangeNote(file, kind, lines));
        }
        return notes;
    }

    /// <summary>The notes as they are in the tree of <paramref name="reference"/> (a note added in a commit is in that commit's tree).</summary>
    public static IReadOnlyList<ChangeNote> AtCommit(Git git, string reference)
    {
        List<ChangeNote> notes = [];
        IEnumerable<string> paths = git.Run("ls-tree", "-r", "--name-only", reference, "--", "changes/")
            .Where(p => p.EndsWith(".md", StringComparison.OrdinalIgnoreCase) && !p.EndsWith("README.md", StringComparison.OrdinalIgnoreCase));
        foreach (string path in paths)
        {
            Match match = NotePath().Match(path);
            if (match.Success)
            {
                notes.Add(new ChangeNote(path, match.Groups[1].Value.ToLowerInvariant(), PlayerLines(git.Run("show", $"{reference}:{path}"))));
            }
        }
        return notes;
    }

    /// <summary>The lines of <paramref name="notes"/> of one kind, in order.</summary>
    public static IEnumerable<string> LinesOfKind(IEnumerable<ChangeNote> notes, string kind) =>
        notes.Where(n => n.Kind == kind).SelectMany(n => n.Lines);

    private static List<string> PlayerLines(IEnumerable<string> lines) =>
        [.. lines.Select(l => ListMarker().Replace(l, "").Trim()).Where(l => l.Length > 0)];

    [GeneratedRegex(@"^.+\.(\w+)\.md$", RegexOptions.IgnoreCase)]
    private static partial Regex NoteFileName();

    [GeneratedRegex(@"/.+\.(\w+)\.md$", RegexOptions.IgnoreCase)]
    private static partial Regex NotePath();

    [GeneratedRegex(@"^\s*[-*]\s+")]
    private static partial Regex ListMarker();
}
